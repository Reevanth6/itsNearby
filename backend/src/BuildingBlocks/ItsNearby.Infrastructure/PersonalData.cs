using Dapper;
using Npgsql;

namespace ItsNearby.Infrastructure;

/// <summary>
/// One module's part of the file a person downloads with everything we have about them (ID-05.3, DEC-092; ST-115 design
/// §4). The host registers every part in one place, in the file's order; <c>PersonalDataCoverageTests</c> maps each
/// column that names a person to a part, or to why it isn't in the file.
/// </summary>
public interface IPersonalDataPart
{
    /// <summary>The section's name in the file, in camelCase.</summary>
    string Section { get; }

    /// <summary>
    /// What the module has about the person, as records the file shows as they are: allowlists, never a row. It only
    /// reads, and takes no lock (ARC-02.3).
    /// </summary>
    Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct);
}

/// <summary>
/// Reads for one file, in the job's transaction. Every list goes through <see cref="ListAsync{T}"/>, which holds it to
/// <see cref="MaxRows"/>, as the job holds the person's row while it reads (architect review ST-115 A-8, CS-42).
/// </summary>
public sealed class PersonalDataReader(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId)
{
    /// <summary>The most rows of one list in a file; the file names the lists it cut.</summary>
    public const int MaxRows = 5_000;

    private readonly List<string> _shortened = [];

    public NpgsqlConnection Connection { get; } = connection;
    public NpgsqlTransaction Transaction { get; } = transaction;
    public Guid UserId { get; } = userId;

    /// <summary>The lists that had more than <see cref="MaxRows"/> rows.</summary>
    public IReadOnlyList<string> Shortened => _shortened;

    /// <summary>
    /// The rows of <paramref name="sql"/>, a SELECT that ends with its ORDER BY, newest first, so that a list that is
    /// cut keeps the newest.
    /// </summary>
    public async Task<IReadOnlyList<T>> ListAsync<T>(string list, string sql, object parameters, CancellationToken ct)
    {
        var rows = (await Connection.QueryAsync<T>(new CommandDefinition($"{sql}\nLIMIT {MaxRows + 1}", parameters,
            Transaction, cancellationToken: ct))).AsList();
        if (rows.Count <= MaxRows) return rows;
        MarkShortened(list);
        return rows.GetRange(0, MaxRows);
    }

    /// <summary>Names a list that a part itself had to cut; the file never drops anything in silence.</summary>
    public void MarkShortened(string list) => _shortened.Add(list);
}
