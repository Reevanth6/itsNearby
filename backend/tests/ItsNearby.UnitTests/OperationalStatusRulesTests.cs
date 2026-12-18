using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-053 slice a2: API-40.15's request checks (SM-03; design §14; DEC-054 item 3; security review ST-053 S-7): the
/// statuses an owner may choose, each with its own reason codes, and a reopening date only for a temporary closure.
/// </summary>
public sealed class OperationalStatusRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    private static Result<OperationalStatusChange> Check(string? status, string? reasonCode,
        string? reopensOn = null) =>
        OperationalStatusRules.Check(new SetOperationalStatusRequest(status, reasonCode, reopensOn), Today);

    [Theory]
    [InlineData("ACTIVE", "REOPENED", null)]
    [InlineData("TEMPORARILY_CLOSED", "RENOVATION", "2026-12-19")]
    [InlineData("TEMPORARILY_CLOSED", "SEASONAL", null)]
    [InlineData("PERMANENTLY_CLOSED", "CLOSED_BY_OWNER", null)]
    [InlineData("PERMANENTLY_CLOSED", "OTHER", null)]
    public void Each_status_takes_a_reason_from_its_list(string status, string reasonCode, string? reopensOn)
    {
        var change = Check(status, reasonCode, reopensOn).Value!;

        Assert.Equal((status, reasonCode, reopensOn is null ? (DateOnly?)null : Today),
            (change.Status, change.ReasonCode, change.ReopensOn));
    }

    [Theory]
    [InlineData(null, "OTHER", null, "status")]
    [InlineData("SUSPENDED", "OTHER", null, "status")]
    [InlineData("ACTIVE", null, null, "reasonCode")]
    [InlineData("ACTIVE", "HOLIDAY", null, "reasonCode")]
    [InlineData("TEMPORARILY_CLOSED", "MOVED", null, "reasonCode")]
    [InlineData("ACTIVE", "REOPENED", "2027-01-01", "reopensOn")]
    [InlineData("PERMANENTLY_CLOSED", "MOVED", "2027-01-01", "reopensOn")]
    [InlineData("TEMPORARILY_CLOSED", "HOLIDAY", "2026-12-18", "reopensOn")]
    [InlineData("TEMPORARILY_CLOSED", "HOLIDAY", "2026-02-30", "reopensOn")]
    [InlineData("TEMPORARILY_CLOSED", "HOLIDAY", "next week", "reopensOn")]
    public void Anything_else_is_refused_naming_its_field(string? status, string? reasonCode, string? reopensOn,
        string field)
    {
        var result = Check(status, reasonCode, reopensOn);

        Assert.Equal((ErrorCodes.ValidationFailed, field), (result.Error!.Code, result.Error.Errors!.Single().Field));
    }

    [Fact]
    public void Every_reason_code_is_one_the_database_accepts()
    {
        // Migration 0057's ck_business_operational_reason.
        string[] accepted =
            ["REOPENED", "RENOVATION", "HOLIDAY", "SEASONAL", "PERSONAL", "CLOSED_BY_OWNER", "MOVED", "OTHER"];

        Assert.All(OperationalStatusRules.ReasonCodesByStatus.Values.SelectMany(codes => codes),
            code => Assert.Contains(code, accepted));
    }
}
