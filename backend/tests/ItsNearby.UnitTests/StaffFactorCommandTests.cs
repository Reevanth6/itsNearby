using ItsNearby.Modules.Identity;

namespace ItsNearby.UnitTests;

/// <summary>ST-091 §10: the worker's <c>staff-factor</c> command line, read strictly so a slip does nothing.</summary>
public sealed class StaffFactorCommandTests
{
    private const string UserId = "0193a1b2-0000-7000-8000-000000000001";

    [Theory]
    [InlineData("issue", false)]
    [InlineData("revoke", false)]
    [InlineData("reset", true)]
    public void A_well_formed_command_is_read(string verb, bool isForced)
    {
        string[] args = isForced
            ? ["staff-factor", verb, UserId, "LOST_DEVICE", "--force"]
            : ["staff-factor", verb, UserId, "LOST_DEVICE"];

        var command = StaffFactorCommand.Parse(args);

        Assert.Equal(new StaffFactorCommand(verb, Guid.Parse(UserId), "LOST_DEVICE", isForced), command);
        Assert.True(StaffFactorCli.IsCommand(args));
    }

    [Theory]
    [InlineData("staff-factor issue")]
    [InlineData("staff-factor delete " + UserId + " LOST_DEVICE")]
    [InlineData("staff-factor issue not-a-guid LOST_DEVICE")]
    [InlineData("staff-factor issue " + UserId + " LOST_DEVICE --forced")]
    [InlineData("staff-factor issue " + UserId + " LOST_DEVICE --force extra")]
    [InlineData("other issue " + UserId + " LOST_DEVICE")]
    public void Anything_else_is_not_a_command(string line)
    {
        Assert.Null(StaffFactorCommand.Parse(line.Split(' ')));
    }

    [Fact]
    public void Only_the_staff_factor_verb_is_a_command_for_the_worker()
    {
        Assert.False(StaffFactorCli.IsCommand([]));
        Assert.False(StaffFactorCli.IsCommand(["--environment", "Development"]));
    }

    [Theory]
    [InlineData("LOST_DEVICE", true)]
    [InlineData("A1", true)]
    [InlineData("lost device", false)]
    [InlineData("", false)]
    public void A_reason_must_be_a_code(string reason, bool isCode)
    {
        Assert.Equal(isCode, StaffFactorCommand.IsReasonCode(reason));
    }
}
