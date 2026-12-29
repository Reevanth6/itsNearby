using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-121 design §5 (DEC-107): what a staff decision on a link, and its removal, must say.</summary>
public sealed class BusinessWebsitesTests
{
    private const string Link = "https://meera.example";
    private const string Note = "The link opens another shop.";
    private static readonly DateTimeOffset ReadAt = new(2026, 12, 29, 9, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("APPROVE", "OWN_WEBSITE")]
    [InlineData("APPROVE", "OWN_PAGE_ELSEWHERE")]
    [InlineData("REJECT", "OTHER_BUSINESS")]
    [InlineData("REJECT", "CHAT_OR_GROUP")]
    [InlineData("REJECT", "APP_DOWNLOAD")]
    [InlineData("REJECT", "UNSAFE_OR_ADULT")]
    [InlineData("REJECT", "DOES_NOT_OPEN")]
    [InlineData("REJECT", "OTHER")]
    public void Every_reason_is_taken_for_its_own_decision_alone(string decision, string reason)
    {
        var other = decision == BusinessWebsites.Approve ? BusinessWebsites.Reject : BusinessWebsites.Approve;

        Assert.Null(BusinessWebsites.ProblemOf(new WebsiteDecisionRequest(decision, reason, Note, Link, ReadAt)));
        Assert.NotNull(BusinessWebsites.ProblemOf(new WebsiteDecisionRequest(other, reason, Note, Link, ReadAt)));
        Assert.Equal(decision == BusinessWebsites.Approve,
            BusinessWebsites.ProblemOf(new WebsiteRemovalRequest(reason, Note, Link)) is not null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void The_link_that_was_read_is_named(string? link)
    {
        Assert.Contains("website", BusinessWebsites.ProblemOf(
            new WebsiteDecisionRequest("APPROVE", "OWN_WEBSITE", null, link, ReadAt))!.Message);
        Assert.Contains("website", BusinessWebsites.ProblemOf(
            new WebsiteRemovalRequest("DOES_NOT_OPEN", Note, link))!.Message);
    }

    [Fact]
    public void A_decision_names_the_time_that_was_read() =>
        Assert.Contains("requestedAt", BusinessWebsites.ProblemOf(
            new WebsiteDecisionRequest("APPROVE", "OWN_WEBSITE", null, Link, RequestedAt: null))!.Message);

    [Fact]
    public void A_refusal_and_a_removal_say_why()
    {
        Assert.NotNull(BusinessWebsites.ProblemOf(
            new WebsiteDecisionRequest("REJECT", "OTHER_BUSINESS", "Too short", Link, ReadAt)));
        Assert.NotNull(BusinessWebsites.ProblemOf(new WebsiteRemovalRequest("OTHER_BUSINESS", null, Link)));
    }
}
