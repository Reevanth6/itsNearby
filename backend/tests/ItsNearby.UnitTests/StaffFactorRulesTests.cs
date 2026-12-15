using ItsNearby.Modules.Identity;

namespace ItsNearby.UnitTests;

/// <summary>ST-091: the staff factor's settings and the one-time enrolment codes (security review S-1).</summary>
public sealed class StaffFactorRulesTests
{
    [Fact]
    public void The_defaults_are_valid_and_a_setting_that_is_not_positive_stops_the_start()
    {
        new StaffFactorOptions().EnsureValid();

        var error = Assert.Throws<InvalidOperationException>(() =>
            new StaffFactorOptions { IdleMinutes = 0 }.EnsureValid());

        Assert.Contains(StaffFactorOptions.Section, error.Message);
    }

    [Fact]
    public void An_enrolment_code_is_read_back_however_it_is_typed()
    {
        var code = StaffEnrolmentCodes.New();
        var typed = "  " + string.Join('-', code.ToLowerInvariant().Chunk(4).Select(group => new string(group)));

        Assert.Equal(26, code.Length);
        Assert.Equal(code, StaffEnrolmentCodes.Normalise(typed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXY")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ2")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXY1")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXY8")]
    public void Anything_that_cannot_be_a_code_is_not_one(string? typed)
    {
        Assert.Null(StaffEnrolmentCodes.Normalise(typed));
    }
}
