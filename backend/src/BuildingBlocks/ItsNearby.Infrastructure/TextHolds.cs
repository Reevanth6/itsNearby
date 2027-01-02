using System.Security.Cryptography;
using System.Text;
using Dapper;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>The states of a held text (BUG-100 design §5, migration 0099).</summary>
public static class HoldStates
{
    public const string Waiting = "WAITING";
    public const string Cleared = "CLEARED";
    public const string Refused = "REFUSED";

    /// <summary>The owner changed or removed the text.</summary>
    public const string Ended = "ENDED";
}

/// <summary>The texts that are held on their own, by the code in <c>words_hidden</c>.</summary>
public static class HeldTexts
{
    public const string Description = "DESCRIPTION";
    public const string Name = "NAME";
    public const string Address = "ADDRESS";
    public const string Label = "LABEL";
    public const string Item = "ITEM";

    public static TextScope ScopeOf(string field) => field switch
    {
        Item => TextScope.Item,
        Address => TextScope.Address,
        _ => TextScope.General
    };
}

/// <summary>
/// A table whose rows hold public texts, and the table of their holds. Both belong to the calling module (ARC-02.3).
/// <paramref name="TextsSql"/> reads <c>id, businessId, field, texts</c>, one row for each field, of the rows in
/// <c>@ids</c>. All four are constants of the module, never input.
/// </summary>
public sealed record ScreenedTable(string Table, string HoldsTable, string TextsSql)
{
    /// <summary>
    /// A condition on the row that makes it due again although its texts and the list are the same: what is shown of
    /// it can also change with the day. It must be false once the row was read, or the job takes the row in every run.
    /// </summary>
    public string AlsoDueSql { get; init; } = "false";

    /// <summary>The rows to read, for <c>@listVersion</c>.</summary>
    internal string DueSql => $"(words_list_version < @listVersion OR {AlsoDueSql})";
}

/// <summary>A text as it was just read. <paramref name="Hash"/> is null when there is none.</summary>
public sealed record CheckedText(byte[]? Hash, IReadOnlyList<string> Words);

/// <summary>The newest hold of a text's place.</summary>
public sealed record LatestHold
{
    public Guid Id { get; init; }
    public Guid SubjectId { get; init; }
    public required string Field { get; init; }
    public required string State { get; init; }
    public required byte[] TextHash { get; init; }
    public required string[] WordsFound { get; init; }
    public bool IsAfterRefusal { get; init; }

    public bool IsStanding => State != HoldStates.Ended;
}

/// <summary>What a check does with a text's place.</summary>
/// <param name="IsHidden">Customers don't see the text.</param>
/// <param name="EndsHold">The standing hold was about another text.</param>
/// <param name="OpensHold">Staff have to see this text.</param>
/// <param name="IsAfterRefusal">Staff refused a text here and have allowed none since.</param>
public sealed record HoldStep(bool IsHidden, bool EndsHold, bool OpensHold, bool IsAfterRefusal);

/// <summary>The rule of BUG-100 (design §6), without the database.</summary>
public static class HoldRules
{
    public static HoldStep StepFor(CheckedText text, LatestHold? latest)
    {
        // Once staff refused a text here, the next one waits whatever the list says, also when the place was empty
        // in between.
        var isAfterRefusal = latest is not null && latest.State != HoldStates.Cleared
                             && (latest.State == HoldStates.Refused || latest.IsAfterRefusal);
        var isStanding = latest is { IsStanding: true };
        if (text.Hash is null) return new HoldStep(false, isStanding, false, isAfterRefusal);

        if (isStanding && latest!.TextHash.AsSpan().SequenceEqual(text.Hash))
        {
            // Allowed for what staff saw in it: a newer list may find more.
            var isStillDecided = latest.State != HoldStates.Cleared || text.Words.All(latest.WordsFound.Contains);
            if (isStillDecided)
                return new HoldStep(latest.State != HoldStates.Cleared, false, false, latest.IsAfterRefusal);
        }
        var waits = text.Words.Count > 0 || isAfterRefusal;
        return new HoldStep(waits, isStanding, waits, isAfterRefusal);
    }
}

/// <summary>
/// Reads the texts of rows that were written or never checked, and holds the ones with a barred word (BUG-100 design
/// §6), in the caller's transaction. The caller holds the rows locked, because it wrote them or took them for the job,
/// so the text read here is the one that commits with the answer. Rows already read with this list are left alone: a
/// price change costs one short query.
/// </summary>
public static class TextHolds
{
    private const char Separator = '\u001F';

    private static readonly UuidV7Generator Ids = new();

    public static async Task CheckAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        ScreenedTable table, IReadOnlyCollection<Guid> rowIds, CancellationToken ct)
    {
        var uncheckedIds = (await connection.QueryAsync<Guid>(new CommandDefinition($"""
            SELECT id FROM {table.Table} WHERE id = ANY(@rowIds) AND {table.DueSql}
            """, new { rowIds = rowIds.ToArray(), listVersion = ScreenedText.Version }, transaction,
            cancellationToken: ct))).ToArray();
        if (uncheckedIds.Length == 0) return;

        var check = new Check(connection, transaction, table, ct);
        var texts = (await connection.QueryAsync<TextRow>(new CommandDefinition(table.TextsSql,
            new { ids = uncheckedIds }, transaction, cancellationToken: ct))).ToList();
        var latest = await check.LatestHoldsAsync(uncheckedIds);
        var hidden = uncheckedIds.ToDictionary(id => id, _ => new List<string>());
        foreach (var text in texts)
            if (await check.ApplyAsync(text, latest.GetValueOrDefault((text.Id, text.Field))))
                hidden[text.Id].Add(text.Field);
        await check.StoreAsync(hidden);
    }

    private static CheckedText Read(TextRow row) => row.Texts.Length == 0
        ? new CheckedText(null, [])
        : new CheckedText(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(Separator, row.Texts))),
            // Each text on its own: the last word of a title is no neighbour of the first of a description.
            row.Texts.SelectMany(text => ScreenedText.WordsFoundIn(text, HeldTexts.ScopeOf(row.Field)))
                .Distinct(StringComparer.Ordinal).ToList());

    private sealed record TextRow
    {
        public Guid Id { get; init; }
        public Guid BusinessId { get; init; }
        public required string Field { get; init; }
        public required string[] Texts { get; init; }
    }

    private sealed record Check(NpgsqlConnection Connection, NpgsqlTransaction Transaction, ScreenedTable Table,
        CancellationToken Ct)
    {
        public async Task<Dictionary<(Guid, string), LatestHold>> LatestHoldsAsync(Guid[] rowIds) =>
            (await Connection.QueryAsync<LatestHold>(Command($"""
                SELECT DISTINCT ON (subject_id, field) id, subject_id AS subjectId, field, state,
                       text_hash AS textHash, words_found AS wordsFound, is_after_refusal AS isAfterRefusal
                FROM {Table.HoldsTable} WHERE subject_id = ANY(@rowIds)
                ORDER BY subject_id, field, created_at DESC, id DESC
                """, new { rowIds }))).ToDictionary(hold => (hold.SubjectId, hold.Field));

        /// <summary>Whether customers don't see the text.</summary>
        public async Task<bool> ApplyAsync(TextRow row, LatestHold? latest)
        {
            var text = Read(row);
            var step = HoldRules.StepFor(text, latest);
            if (step.EndsHold) await EndAsync(latest!.Id, step.IsAfterRefusal);
            if (!step.OpensHold) return step.IsHidden;
            if (!step.IsAfterRefusal && await TakeOverClearedAsync(row, text)) return false;
            await Connection.ExecuteAsync(Command($"""
                INSERT INTO {Table.HoldsTable} (id, subject_id, business_id, field, state, text_hash, words_found,
                  list_version, is_after_refusal)
                VALUES (@id, @subjectId, @BusinessId, @Field, '{HoldStates.Waiting}', @hash, @words, @listVersion,
                  @IsAfterRefusal)
                """, new
            {
                id = Ids.NewId(), subjectId = row.Id, row.BusinessId, row.Field, hash = text.Hash,
                words = text.Words.ToArray(), listVersion = ScreenedText.Version, step.IsAfterRefusal
            }));
            return true;
        }

        public Task StoreAsync(Dictionary<Guid, List<string>> hidden) =>
            Connection.ExecuteAsync(Command($"""
                UPDATE {Table.Table} AS subject
                SET words_list_version = @listVersion, words_checked_at = clock_timestamp(),
                    words_hidden = string_to_array(result.hidden, ',')
                FROM unnest(@rowIds, @hidden) AS result(id, hidden)
                WHERE subject.id = result.id
                """, new
            {
                listVersion = ScreenedText.Version, rowIds = hidden.Keys.ToArray(),
                hidden = hidden.Values.Select(fields => string.Join(',', fields)).ToArray()
            }));

        private Task EndAsync(Guid holdId, bool isAfterRefusal) =>
            Connection.ExecuteAsync(Command($"""
                UPDATE {Table.HoldsTable}
                SET state = '{HoldStates.Ended}', ended_at = now(), words_found = ARRAY[]::text[],
                    is_after_refusal = @isAfterRefusal
                WHERE id = @holdId
                """, new { holdId, isAfterRefusal }));

        /// <summary>
        /// The very same text that staff allowed elsewhere in this business, such as a copy of an item in another
        /// branch, is allowed here too, by the same decision.
        /// </summary>
        private async Task<bool> TakeOverClearedAsync(TextRow row, CheckedText text) =>
            await Connection.ExecuteAsync(Command($"""
                INSERT INTO {Table.HoldsTable} (id, subject_id, business_id, field, state, text_hash, words_found,
                  list_version, is_after_refusal, reason_code, decided_by, decided_at)
                SELECT @id, @subjectId, business_id, field, state, text_hash, words_found, @listVersion, false,
                       reason_code, decided_by, decided_at
                FROM {Table.HoldsTable}
                WHERE business_id = @BusinessId AND state = '{HoldStates.Cleared}' AND field = @Field
                  AND text_hash = @hash AND @words::text[] <@ words_found
                ORDER BY decided_at DESC
                LIMIT 1
                """, new
            {
                id = Ids.NewId(), subjectId = row.Id, row.BusinessId, row.Field, hash = text.Hash,
                words = text.Words.ToArray(), listVersion = ScreenedText.Version
            })) > 0;

        private CommandDefinition Command(string sql, object parameters) =>
            new(sql, parameters, Transaction, cancellationToken: Ct);
    }
}

/// <summary>
/// The safety net of the check on save (BUG-100 design §6): rows that no save checked (an older release, a bulk write)
/// and, after the list changed, all rows once. One batch of each table a run; a full batch queues the next at once.
/// Rows are taken <c>FOR NO KEY UPDATE SKIP LOCKED</c>, so it never waits for an owner's save and can't be part of a
/// lock cycle; a later run takes what it skipped.
/// </summary>
public sealed class WordCheckJob(string jobType, IReadOnlyList<ScreenedTable> tables, JobScheduler jobs,
    int batchSize = WordCheckJob.DefaultBatchSize) : IJobHandler
{
    public const int DefaultBatchSize = 200;

    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    public string JobType => jobType;

    public async Task HandleAsync(JobExecution job, CancellationToken ct)
    {
        var hasMore = false;
        foreach (var table in tables)
        {
            var rowIds = (await job.Connection.QueryAsync<Guid>(new CommandDefinition($"""
                SELECT id FROM {table.Table} WHERE {table.DueSql}
                ORDER BY words_list_version
                LIMIT @batchSize
                FOR NO KEY UPDATE SKIP LOCKED
                """, new { listVersion = ScreenedText.Version, batchSize }, job.Transaction,
                cancellationToken: ct))).ToList();
            if (rowIds.Count > 0) await TextHolds.CheckAsync(job.Connection, job.Transaction, table, rowIds, ct);
            hasMore |= rowIds.Count == batchSize;
        }
        if (hasMore) await jobs.EnqueueAsync(job.Connection, job.Transaction, new NewJob(jobType, new { }), ct);
    }
}
