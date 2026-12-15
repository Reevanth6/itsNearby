using System.Security.Claims;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-052 slice 1: the staff queue's small rules (design §3, UX-AD-05).</summary>
public sealed class VerificationRulesTests
{
    private static readonly DateTimeOffset Due = new(2026, 12, 20, 6, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(-48, "ON_TRACK")]
    [InlineData(-24, "DUE_SOON")]
    [InlineData(-1, "DUE_SOON")]
    [InlineData(0, "BREACHED")]
    [InlineData(5, "BREACHED")]
    public void A_case_is_due_soon_in_its_last_day_and_breached_from_its_due_time(int hoursFromDue, string state) =>
        Assert.Equal(state, SlaStates.Of(Due, Due.AddHours(hoursFromDue)));

    [Theory]
    [InlineData("+919876543210", "ACTIVE", "+91XXXXXX3210")]
    [InlineData("+919876543210", "CLOSED", "former user")]
    [InlineData("+919876543210", "ANONYMISED", "former user")]
    [InlineData("deleted:0194c040", "DELETION_PENDING", "former user")]
    [InlineData("+9112", "ACTIVE", "former user")]
    public void Staff_see_a_phone_masked_and_a_closed_account_as_a_former_user(string phone, string status,
        string shown) =>
        Assert.Equal(shown, StaffQueries.MaskOf(phone, status));

    [Fact]
    public void A_session_id_is_read_from_its_claim_and_required_behind_a_live_session_policy()
    {
        var sessionId = Guid.NewGuid();
        var withSession = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sid", sessionId.ToString())]));
        var withBadSession = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sid", "not-a-guid")]));

        Assert.Equal(sessionId, SignedInUsers.SessionIdOf(withSession));
        Assert.Equal(sessionId, SignedInUsers.RequiredSessionIdOf(withSession));
        Assert.Null(SignedInUsers.SessionIdOf(withBadSession));
        Assert.Throws<InvalidOperationException>(() => SignedInUsers.RequiredSessionIdOf(new ClaimsPrincipal()));
    }
}
