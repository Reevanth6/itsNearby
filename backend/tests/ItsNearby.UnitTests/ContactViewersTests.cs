using ItsNearby.Infrastructure;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-041, ADR-12, API-21.0: who may see a branch's contacts on an endpoint open to guests. Only a caller who meets the
/// default policy (DEC-006, <see cref="ConsentedCallers"/>); a guest costs no check, and a check that fails or is slow
/// shows no contacts and never fails the answer.
/// </summary>
public sealed class ContactViewersTests : IDisposable
{
    private static readonly Guid User = Guid.Parse("00000000-0000-0000-0000-00000000c041");

    private readonly ConsentedCallers callers = new();
    private readonly MessageLogger<ContactViewers> logger = new();
    private readonly ContactViewers viewers;

    public ContactViewersTests() =>
        viewers = new ContactViewers(new ContactGateOptions { CheckTimeoutMs = 50 }, logger);

    public void Dispose() => callers.Dispose();

    [Fact]
    public async Task A_caller_who_meets_the_policy_may_view_contacts()
    {
        Assert.Equal(User, await viewers.ViewerOfAsync(callers.Request(ConsentedCallers.Consented(User))));
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_signed_in_user_without_the_required_consents_may_not()
    {
        Assert.Null(await viewers.ViewerOfAsync(callers.Request(ConsentedCallers.WithoutConsents(User))));
    }

    [Fact]
    public async Task A_guest_is_answered_without_a_check()
    {
        // Search speed first (owner, 2026-12-10): a guest never pays for the policy's database reads.
        callers.Check.Failure = new InvalidOperationException("A guest must not be checked.");

        Assert.Null(await viewers.ViewerOfAsync(callers.Request(ConsentedCallers.Guest)));
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public async Task A_check_that_fails_shows_no_contacts_and_is_logged()
    {
        callers.Check.Failure = new NpgsqlException("connection refused");

        Assert.Null(await viewers.ViewerOfAsync(callers.Request(ConsentedCallers.Consented(User))));
        Assert.Equal(["Checking the caller's consents failed; the answer shows no contacts"], logger.Messages);
    }

    [Fact]
    public async Task A_check_slower_than_its_timeout_shows_no_contacts_and_is_logged()
    {
        callers.Check.IsHanging = true;

        Assert.Null(await viewers.ViewerOfAsync(callers.Request(ConsentedCallers.Consented(User))));
        Assert.Equal(["Checking the caller's consents timed out; the answer shows no contacts"], logger.Messages);
    }

    [Fact]
    public async Task An_aborted_request_stops_the_check()
    {
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        callers.Check.IsHanging = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            viewers.ViewerOfAsync(callers.Request(ConsentedCallers.Consented(User), aborted.Token)));
        Assert.Empty(logger.Messages);
    }

    [Fact]
    public void Phones_shown_to_a_viewer_are_counted_without_the_numbers()
    {
        // Security review ST-041 S-3, DEC-034.
        viewers.RecordPhonesShown(User, 3);
        viewers.RecordPhonesShown(User, 0);
        viewers.RecordPhonesShown(null, 5);

        Assert.Equal([$"Showed 3 phones to user {User}"], logger.Messages);
    }

    [Fact]
    public void The_default_check_timeout_is_300_ms()
    {
        var options = new ContactGateOptions();

        options.EnsureValid();

        Assert.Equal(300, options.CheckTimeoutMs);
    }

    [Fact]
    public void A_check_timeout_that_is_not_positive_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => new ContactGateOptions { CheckTimeoutMs = 0 }.EnsureValid());
    }
}
