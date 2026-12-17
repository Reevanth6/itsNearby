using System.Globalization;
using System.Text.RegularExpressions;
using Dapper;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>
/// A table partitioned by UTC month on <c>occurred_at</c> (03 §3.9 analytics events, §3.11 audit events), with one
/// partition a month named <c>{table}_yYYYYmMM</c>. Its maintenance makes the months <see cref="MonthsFrom"/> names
/// if missing and drops each month that ended before a given time. A month is made as a table of its own and
/// attached (<c>SHARE UPDATE EXCLUSIVE</c> on the parent; it is empty, so nothing is scanned), so inserts don't queue
/// behind it. A drop takes <c>ACCESS EXCLUSIVE</c> briefly, under a 1 s lock timeout: past it the caller's job fails
/// and runs again (CS-45). Names and bounds come from the clock and the code, never from input.
/// </summary>
public sealed partial class MonthlyPartitions
{
    /// <summary>How many months, from the current one, always exist.</summary>
    public const int MonthsAhead = 3;

    // Postgres cuts identifiers at 63 bytes; the longest name made is ck_{table}_yYYYYmMM_month.
    private const int MaxIdentifierLength = 63;
    private const int LongestSuffixLength = 20;

    private readonly string schema;
    private readonly string table;

    /// <summary>
    /// <paramref name="schema"/> and <paramref name="table"/> go into DDL as they are, so they must be plain
    /// lower-case identifiers, short enough for every name made from them.
    /// </summary>
    public MonthlyPartitions(string schema, string table)
    {
        if (!IdentifierRegex().IsMatch(schema) || !IdentifierRegex().IsMatch(table)
            || table.Length + LongestSuffixLength > MaxIdentifierLength)
            throw new ArgumentException($"{schema}.{table} is not a partitioned table name this class can use.");
        this.schema = schema;
        this.table = table;
    }

    // The months attached now, with their upper bounds, read from the catalog.
    private const string MonthsSql = """
        SELECT child.relname AS name,
               (regexp_match(pg_get_expr(child.relpartbound, child.oid), 'TO \(''([^'']*)''\)'))[1]::timestamptz
                 AS endsAt
        FROM pg_inherits link
        JOIN pg_class child ON child.oid = link.inhrelid
        JOIN pg_class parent ON parent.oid = link.inhparent
        JOIN pg_namespace parent_schema ON parent_schema.oid = parent.relnamespace
        WHERE parent_schema.nspname = @schema AND parent.relname = @table
        """;

    /// <summary>The first day (UTC) of the month of <paramref name="now"/> and of the months after it.</summary>
    public static IReadOnlyList<DateTimeOffset> MonthsFrom(DateTimeOffset now)
    {
        var month = new DateTimeOffset(now.UtcDateTime.Year, now.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero);
        return Enumerable.Range(0, MonthsAhead).Select(month.AddMonths).ToList();
    }

    public string NameOf(DateTimeOffset monthStart) =>
        string.Create(CultureInfo.InvariantCulture, $"{table}_y{monthStart:yyyy}m{monthStart:MM}");

    /// <summary>
    /// Makes the missing months from <paramref name="now"/>, running <paramref name="afterCreate"/>'s DDL on each new
    /// one, and drops the months that ended at or before <paramref name="keptSince"/>. <paramref name="afterCreate"/>
    /// runs only on months made here: a migration that makes the first months applies the same DDL to them itself.
    /// </summary>
    public async Task MaintainAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, DateTimeOffset now,
        DateTimeOffset keptSince, Func<string, string>? afterCreate, CancellationToken ct)
    {
        var attached = (await connection.QueryAsync<AttachedMonth>(new CommandDefinition(MonthsSql,
            new { schema, table }, transaction, cancellationToken: ct))).ToList();
        var names = attached.Select(month => month.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var monthStart in MonthsFrom(now))
        {
            var name = NameOf(monthStart);
            if (names.Contains(name)) continue;
            await ExecuteAsync(connection, transaction, AttachSql(name, monthStart), ct);
            if (afterCreate is not null) await ExecuteAsync(connection, transaction, afterCreate(name), ct);
        }

        foreach (var expired in attached.Where(month => month.EndsAt <= keptSince.UtcDateTime))
            await ExecuteAsync(connection, transaction, $"""
                SET LOCAL lock_timeout = '1s';
                DROP TABLE IF EXISTS {schema}.{expired.Name};
                """, ct);
    }

    /// <summary>
    /// How many months after the current one have their partition, counting on from the current month until one is
    /// missing (ST-090's alert gauge): 2 when maintenance is up to date (<see cref="MonthsAhead"/> months exist), and
    /// -1 when the current month itself is missing, so its writes fail.
    /// </summary>
    public async Task<int> MonthsReadyAheadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        DateTimeOffset now, CancellationToken ct)
    {
        var names = (await connection.QueryAsync<AttachedMonth>(new CommandDefinition(MonthsSql,
                new { schema, table }, transaction, cancellationToken: ct)))
            .Select(month => month.Name).ToHashSet(StringComparer.Ordinal);
        var month = MonthsFrom(now)[0];
        var monthsReady = 0;
        while (names.Contains(NameOf(month.AddMonths(monthsReady)))) monthsReady++;
        return monthsReady - 1;
    }

    private string AttachSql(string name, DateTimeOffset monthStart)
    {
        var from = monthStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var to = monthStart.AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // The bounds must be literals in DDL.
        return $"""
            CREATE TABLE IF NOT EXISTS {schema}.{name}
              (LIKE {schema}.{table} INCLUDING DEFAULTS INCLUDING CONSTRAINTS);
            ALTER TABLE {schema}.{name} ADD CONSTRAINT ck_{name}_month
              CHECK (occurred_at >= '{from} 00:00:00+00' AND occurred_at < '{to} 00:00:00+00');
            ALTER TABLE {schema}.{table} ATTACH PARTITION {schema}.{name}
              FOR VALUES FROM ('{from} 00:00:00+00') TO ('{to} 00:00:00+00');
            """;
    }

    private static Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql,
        CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(sql, transaction: transaction, cancellationToken: ct));

    [GeneratedRegex("^[a-z_][a-z0-9_]*$")]
    private static partial Regex IdentifierRegex();

    // Npgsql reads timestamptz as a UTC DateTime.
    private sealed record AttachedMonth(string Name, DateTime EndsAt);
}
