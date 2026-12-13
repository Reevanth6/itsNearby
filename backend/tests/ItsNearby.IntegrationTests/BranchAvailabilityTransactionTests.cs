using System.Data;
using System.Data.Common;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-040 slice 2: the availability reader and writer run in the caller's transaction (07 SD-7). A transaction whose
/// connection is gone is refused with a message, before any statement, never a null reference. No database: it
/// sits here, not in the unit tests, because coverage keeps one side of a branch per test project, and the other
/// side, a live transaction, is the refresh tests' (developer notes).
/// </summary>
public sealed class BranchAvailabilityTransactionTests
{
    private const string Ended = "The transaction has already ended.";
    private static readonly Guid Branch = Guid.Parse("0194c040-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 6, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_reader_refuses_a_transaction_without_a_connection()
    {
        var reader = new BranchAvailabilityReader();

        var reading = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reader.ReadAsync([Branch], Now, Now.AddDays(8), new ConnectionlessTransaction(), CancellationToken.None));
        var listing = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            reader.ListPublicBranchIdsAsync(Guid.Empty, 10, new ConnectionlessTransaction(), CancellationToken.None));

        Assert.Equal((Ended, Ended), (reading.Message, listing.Message));
    }

    [Fact]
    public async Task The_writer_refuses_a_transaction_without_a_connection()
    {
        var writer = new BranchAvailabilityWriter(new BranchAvailabilityReader(), new BranchAvailabilityOptions());

        var writing = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.WriteAsync([Branch], Now, new ConnectionlessTransaction(), CancellationToken.None));

        Assert.Equal(Ended, writing.Message);
    }

    /// <summary>A transaction whose connection has gone, as <see cref="DbTransaction.Connection"/> allows.</summary>
    private sealed class ConnectionlessTransaction : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;

        protected override DbConnection? DbConnection => null;

        public override void Commit() => throw new NotSupportedException();

        public override void Rollback() => throw new NotSupportedException();
    }
}
