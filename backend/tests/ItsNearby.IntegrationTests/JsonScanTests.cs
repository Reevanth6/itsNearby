using static ItsNearby.IntegrationTests.JsonScan;

namespace ItsNearby.IntegrationTests;

/// <summary>The privacy scanner's phone check (security review ST-040 S-1, S-5).</summary>
public sealed class JsonScanTests
{
    [Theory]
    [InlineData("+919876543210")]
    [InlineData("9876543210")]
    [InlineData("08041234567")]
    [InlineData("Call 9876543210 after 6")]
    public void A_value_holding_a_phone_is_caught(string value) => Assert.True(HoldsAPhone(value));

    [Theory]
    [InlineData("01a26dfb-4515-7cfc-bfb3-674227146296")] // the id that failed CI on 351b225
    [InlineData("Bathroom tap repair")]
    public void An_id_or_plain_text_holds_no_phone(string value) => Assert.False(HoldsAPhone(value));
}
