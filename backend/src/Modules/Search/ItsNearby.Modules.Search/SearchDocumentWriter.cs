using System.Text.Json;
using Dapper;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Writes search documents from their sources' facts (07 SD-1..7, DEC-018), in the caller's transaction.
/// Concurrency (CS-45, CS-46): it first locks each document's <c>search.search_index_state</c> row, in key order, so
/// two writers of one document (runners, worker replicas, a rebuild) take turns, and only then reads the source. Under
/// READ COMMITTED each statement sees everything committed before it started, so the later writer reads the later
/// state and the last write wins with the newest facts. The upsert also refuses an older source version (07 SD-7).
/// </summary>
public sealed class SearchDocumentWriter
{
    /// <summary>snake_case, so the JSON keys are the column names jsonb_to_recordset reads.</summary>
    private static readonly JsonSerializerOptions FactsJson =
        new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly Dictionary<string, ISearchDocumentSource> _sourcesByKind = [];

    public SearchDocumentWriter(IEnumerable<ISearchDocumentSource> sources)
    {
        foreach (var source in sources)
        {
            if (!_sourcesByKind.TryAdd(source.DocKind, source))
                throw new InvalidOperationException($"Two search document sources load '{source.DocKind}' documents.");
        }
    }

    public IReadOnlyCollection<ISearchDocumentSource> Sources => _sourcesByKind.Values;

    /// <exception cref="InvalidOperationException">No source loads this kind of document.</exception>
    public ISearchDocumentSource GetSourceFor(string docKind) =>
        _sourcesByKind.GetValueOrDefault(docKind)
        ?? throw new InvalidOperationException($"No search document source loads '{docKind}' documents.");

    /// <summary>
    /// Rewrites these documents from their sources: upserts those the source has, deletes those it no longer has.
    /// Documents of a kind no source loads yet (seeded ones, DEC-018 §3) are left as they are.
    /// </summary>
    /// <param name="documents">The documents to rewrite.</param>
    /// <param name="eventId">The event that changed them; null for a rebuild or a category reindex.</param>
    /// <param name="transaction">The indexing transaction the writes join.</param>
    /// <param name="ct">Cancels the rewrite.</param>
    public async Task ReindexAsync(IEnumerable<SearchDocumentKey> documents, Guid? eventId,
        IndexingTransaction transaction, CancellationToken ct)
    {
        var indexedDocuments = documents.Where(document => _sourcesByKind.ContainsKey(document.DocKind)).Distinct()
            .ToList();
        if (indexedDocuments.Count == 0) return;

        await LockIndexStatesAsync(indexedDocuments, transaction, ct);
        var loaded =
            new List<(ISearchDocumentSource Source, List<Guid> Ids, IReadOnlyList<SearchDocumentFacts> Facts)>();
        foreach (var documentsOfKind in indexedDocuments.GroupBy(document => document.DocKind))
        {
            var source = _sourcesByKind[documentsOfKind.Key];
            var ids = documentsOfKind.Select(document => document.Id).ToList();
            loaded.Add((source, ids, await LoadAsync(source, ids, transaction, ct)));
        }

        // All of the batch's branches in one sorted step, as the availability writer locks them (CS-45, design §12).
        await LockBranchAvailabilityAsync(loaded.SelectMany(kind => kind.Facts).Select(fact => fact.BranchId),
            transaction, ct);
        var writtenVersions = new List<(SearchDocumentKey Document, long SourceVersion)>();
        foreach (var (source, ids, facts) in loaded)
        {
            writtenVersions.AddRange(await WriteAsync(source.DocKind, ids, facts, transaction, ct));
        }
        await RecordIndexStatesAsync(writtenVersions, eventId, transaction, ct);
    }

    private static async Task<IReadOnlyList<SearchDocumentFacts>> LoadAsync(ISearchDocumentSource source,
        List<Guid> ids, IndexingTransaction transaction, CancellationToken ct)
    {
        var facts = await source.LoadAsync(ids, transaction, ct);
        var unaskedId = facts.Select(fact => fact.Id).Except(ids).Select(id => (Guid?)id).FirstOrDefault();
        if (unaskedId is not null)
            throw new InvalidOperationException(
                $"The '{source.DocKind}' source returned document {unaskedId}, which wasn't asked for.");
        return facts;
    }

    private static async Task<IEnumerable<(SearchDocumentKey, long)>> WriteAsync(string docKind, List<Guid> ids,
        IReadOnlyList<SearchDocumentFacts> facts, IndexingTransaction transaction, CancellationToken ct)
    {
        var removedIds = ids.Except(facts.Select(fact => fact.Id)).ToArray();
        if (facts.Count > 0) await UpsertAsync(docKind, facts, transaction, ct);
        if (removedIds.Length > 0) await DeleteAsync(docKind, removedIds, transaction, ct);
        return facts.Select(fact => (new SearchDocumentKey(docKind, fact.Id), fact.SourceVersion))
            .Concat(removedIds.Select(id => (new SearchDocumentKey(docKind, id), 0L)));
    }

    /// <summary>
    /// Shares the lock on the branches' <c>search.branch_availability</c> rows, inserting a placeholder for a branch
    /// without one, in branch id order (ST-040 slice 2, design §12). The availability writer locks them for update
    /// before it writes their documents, so the values the upsert copies from them can't change before this
    /// transaction ends, and a branch's first availability write either waits for these documents or comes first.
    /// A placeholder is written for any branch of the batch, public or not: one of a branch that isn't public has no
    /// pattern, so its documents fail closed, and the next daily refresh deletes it.
    /// </summary>
    private static Task LockBranchAvailabilityAsync(IEnumerable<Guid> branchIds, IndexingTransaction transaction,
        CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO search.branch_availability (branch_id, open_periods, periods_until, computed_at)
            SELECT branch_id, '{}', now(), now() - interval '1 millisecond'
            FROM unnest(@branchIds::uuid[]) AS ids(branch_id) ORDER BY branch_id
            ON CONFLICT (branch_id) DO NOTHING;

            SELECT branch_id FROM search.branch_availability WHERE branch_id = ANY(@branchIds::uuid[])
            ORDER BY branch_id FOR SHARE;
            """, new { branchIds = branchIds.Distinct().ToArray() }, transaction.Transaction, cancellationToken: ct));

    /// <summary>
    /// Inserts missing state rows and locks existing ones, in key order so concurrent writers can't deadlock (CS-45).
    /// A row inserted here is locked too: another inserter of the key waits for this transaction.
    /// </summary>
    private static Task LockIndexStatesAsync(List<SearchDocumentKey> documents, IndexingTransaction transaction,
        CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO search.search_index_state AS state (aggregate_type, aggregate_id, source_version, indexed_at)
            SELECT document.kind, document.id, 0, now()
            FROM unnest(@kinds::text[], @ids::uuid[]) AS document(kind, id)
            ORDER BY document.kind, document.id
            ON CONFLICT (aggregate_type, aggregate_id) DO UPDATE SET indexed_at = state.indexed_at
            """, new
        {
            kinds = documents.Select(document => document.DocKind).ToArray(),
            ids = documents.Select(document => document.Id).ToArray()
        }, transaction.Transaction, cancellationToken: ct));

    private static Task RecordIndexStatesAsync(List<(SearchDocumentKey Document, long SourceVersion)> writtenVersions,
        Guid? eventId, IndexingTransaction transaction, CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE search.search_index_state AS state
            SET source_version = greatest(state.source_version, written.source_version),
                last_event_id = coalesce(@eventId, state.last_event_id), indexed_at = now()
            FROM unnest(@kinds::text[], @ids::uuid[], @versions::bigint[]) AS written(kind, id, source_version)
            WHERE state.aggregate_type = written.kind AND state.aggregate_id = written.id
            """, new
        {
            eventId,
            kinds = writtenVersions.Select(written => written.Document.DocKind).ToArray(),
            ids = writtenVersions.Select(written => written.Document.Id).ToArray(),
            versions = writtenVersions.Select(written => written.SourceVersion).ToArray()
        }, transaction.Transaction, cancellationToken: ct));

    private static Task DeleteAsync(string docKind, Guid[] ids, IndexingTransaction transaction,
        CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM search.search_documents WHERE doc_kind = @docKind AND id = ANY(@ids)",
            new { docKind, ids }, transaction.Transaction, cancellationToken: ct));

    private static Task UpsertAsync(string docKind, IReadOnlyList<SearchDocumentFacts> facts,
        IndexingTransaction transaction, CancellationToken ct) =>
        transaction.Connection.ExecuteAsync(new CommandDefinition(UpsertSql,
            new { docKind, facts = JsonSerializer.Serialize(facts, FactsJson) }, transaction.Transaction,
            cancellationToken: ct));

    /// <summary>
    /// One statement per batch. 07 SD-2..6: the point and the coverage polygon as geography; the geohash cells from
    /// the storefront point, else from the coverage centroid, never from a private base (SD-4); the text columns
    /// from normalised text (SD-5), with the categories' names and aliases from Taxonomy's public view (ARC-02.3)
    /// and the Kannada title in Latin letters as title text too (DB-00.13);
    /// freshness as raw timestamps (SD-6). is_searchable as 03 §3.13 defines it.
    /// </summary>
    private const string UpsertSql = """
        INSERT INTO search.search_documents AS document (
          id, doc_kind, branch_id, business_id, catalog_item_id, category_ids, region_code, location_type,
          public_point, coverage, coverage_area_km2, geohash6, geohash7, title, title_kn, brand, model, identity_key,
          tsv, trigram_text, search_text_translit, price_type, price_amount, price_confirmed_at, stock_status,
          stock_confirmed_at, service_confirmed_at, valid_until, is_verified_provider, rating_avg, review_count,
          management_status, operational_status, quality_score, is_searchable, source_version, hours_pattern_id,
          hours_override_dates, live_available_until)
        SELECT facts.id, @docKind, facts.branch_id, facts.business_id, facts.catalog_item_id, facts.category_ids,
          facts.region_code, facts.location_type, place.public_point, place.coverage,
          ST_Area(place.coverage) / 1e6, left(cell.geohash7, 6), cell.geohash7, facts.title, facts.title_kn,
          facts.brand, facts.model, facts.identity_key,
          setweight(to_tsvector('public.itsnearby_simple', searchable.title_text), 'A')
            || setweight(to_tsvector('public.itsnearby_simple', searchable.category_text), 'B')
            || setweight(to_tsvector('public.itsnearby_simple', searchable.detail_text), 'C'),
          searchable.title_text, searchable.translit_text, facts.price_type, facts.price_amount,
          facts.price_confirmed_at, facts.stock_status, facts.stock_confirmed_at, facts.service_confirmed_at,
          facts.valid_until, facts.is_verified_provider, facts.rating_avg, facts.review_count,
          facts.management_status, facts.operational_status, facts.quality_score,
          facts.is_published AND facts.operational_status <> 'SUSPENDED'
            AND (facts.valid_until IS NULL OR facts.valid_until > now()),
          facts.source_version, availability.hours_pattern_id, availability.hours_override_dates,
          availability.live_available_until
        FROM jsonb_to_recordset(@facts::jsonb) AS facts(
          id uuid, branch_id uuid, business_id uuid, catalog_item_id uuid, category_ids uuid[], region_code text,
          location_type text, public_point jsonb, coverage_geo_json text, title text, title_kn text,
          title_transliterated text, brand text, model text, identity_key text, description text,
          attributes_text text, price_type text, price_amount numeric(12, 2), price_confirmed_at timestamptz,
          stock_status text, stock_confirmed_at timestamptz, service_confirmed_at timestamptz, valid_until timestamptz,
          is_verified_provider boolean, rating_avg numeric(3, 2), review_count int, management_status text,
          operational_status text, quality_score real, is_published boolean, source_version bigint)
        CROSS JOIN LATERAL (SELECT
            ST_SetSRID(ST_MakePoint((facts.public_point ->> 'lon')::float8, (facts.public_point ->> 'lat')::float8),
              4326)::geography AS public_point,
            ST_Multi(ST_GeomFromGeoJSON(facts.coverage_geo_json))::geography AS coverage) AS place
        CROSS JOIN LATERAL (SELECT ST_GeoHash(
            coalesce(place.public_point::geometry, ST_Centroid(place.coverage::geometry)), 7) AS geohash7) AS cell
        CROSS JOIN LATERAL (SELECT
            search.normalize_search_text(concat_ws(' ', facts.title, facts.title_kn, facts.title_transliterated,
              facts.brand, facts.model)) AS title_text,
            search.normalize_search_text(facts.title_transliterated) AS translit_text,
            coalesce(search.normalize_search_text((
              SELECT string_agg(term.term, ' ' ORDER BY term.category_id, term.term)
              FROM taxonomy.v_public_category_terms term
              WHERE term.category_id = ANY(facts.category_ids))), '') AS category_text,
            search.normalize_search_text(concat_ws(' ', facts.description, facts.attributes_text))
              AS detail_text) AS searchable
        -- Locked FOR SHARE by LockBranchAvailabilityAsync, so these are the branch's latest values (design §12).
        LEFT JOIN search.branch_availability AS availability ON availability.branch_id = facts.branch_id
        ORDER BY facts.id
        ON CONFLICT (id) DO UPDATE SET
          doc_kind = EXCLUDED.doc_kind, branch_id = EXCLUDED.branch_id, business_id = EXCLUDED.business_id,
          catalog_item_id = EXCLUDED.catalog_item_id, category_ids = EXCLUDED.category_ids,
          region_code = EXCLUDED.region_code, location_type = EXCLUDED.location_type,
          public_point = EXCLUDED.public_point, coverage = EXCLUDED.coverage,
          coverage_area_km2 = EXCLUDED.coverage_area_km2, geohash6 = EXCLUDED.geohash6,
          geohash7 = EXCLUDED.geohash7, title = EXCLUDED.title, title_kn = EXCLUDED.title_kn,
          brand = EXCLUDED.brand, model = EXCLUDED.model, identity_key = EXCLUDED.identity_key, tsv = EXCLUDED.tsv,
          trigram_text = EXCLUDED.trigram_text, search_text_translit = EXCLUDED.search_text_translit,
          price_type = EXCLUDED.price_type,
          price_amount = EXCLUDED.price_amount, price_confirmed_at = EXCLUDED.price_confirmed_at,
          stock_status = EXCLUDED.stock_status, stock_confirmed_at = EXCLUDED.stock_confirmed_at,
          service_confirmed_at = EXCLUDED.service_confirmed_at, valid_until = EXCLUDED.valid_until,
          is_verified_provider = EXCLUDED.is_verified_provider, rating_avg = EXCLUDED.rating_avg,
          review_count = EXCLUDED.review_count, management_status = EXCLUDED.management_status,
          operational_status = EXCLUDED.operational_status, quality_score = EXCLUDED.quality_score,
          is_searchable = EXCLUDED.is_searchable, source_version = EXCLUDED.source_version,
          hours_pattern_id = EXCLUDED.hours_pattern_id, hours_override_dates = EXCLUDED.hours_override_dates,
          live_available_until = EXCLUDED.live_available_until, indexed_at = now(),
          doc_version = document.doc_version + 1
        WHERE document.source_version <= EXCLUDED.source_version
        """;
}
