using ItsNearby.Modules.Trust.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>Trust's serious reports as a test sets them, and the moments a search asked about.</summary>
internal sealed class TestSeriousReports : ISeriousReports
{
    public HashSet<Guid> Subjects { get; set; } = [];

    public List<DateTimeOffset> AskedAt { get; } = [];

    public Task<IReadOnlySet<Guid>> SubjectsAsync(DateTimeOffset at, CancellationToken ct)
    {
        AskedAt.Add(at);
        return Task.FromResult<IReadOnlySet<Guid>>(Subjects);
    }
}
