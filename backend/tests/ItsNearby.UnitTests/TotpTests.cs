using System.Text;
using ItsNearby.Modules.Identity;

namespace ItsNearby.UnitTests;

/// <summary>ST-091 §2: RFC 6238 Appendix B (SHA-1, its 20-byte key) cut to 6 digits, and the replay rule.</summary>
public sealed class TotpTests
{
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    [InlineData(20000000000, "353130")]
    public void The_rfc_6238_vectors_give_their_codes(long unixSeconds, string code) =>
        Assert.Equal(code, Totp.CodeAt(RfcSecret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds))));

    [Fact]
    public void A_code_matches_its_step_and_one_either_side_but_not_two()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now);

        Assert.Equal(step, Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step), now, null));
        Assert.Equal(step - 1, Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step - 1), now, null));
        Assert.Equal(step + 1, Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step + 1), now, null));
        Assert.Null(Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step - 2), now, null));
        Assert.Null(Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step + 2), now, null));
    }

    [Fact]
    public void Only_a_step_later_than_the_last_used_one_is_accepted()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.StepAt(now);

        Assert.Null(Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step), now, lastUsedStep: step));
        Assert.Null(Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step - 1), now, lastUsedStep: step));
        Assert.Equal(step + 1, Totp.MatchingStep(RfcSecret, Totp.CodeAt(RfcSecret, step + 1), now, step));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    [InlineData("１２３４５６")]
    [InlineData("12345\n")]
    public void Anything_but_six_ascii_digits_never_matches(string code) =>
        Assert.Null(Totp.MatchingStep(RfcSecret, code, DateTimeOffset.UnixEpoch, null));

    [Fact]
    public void The_key_is_rfc_4648_base32_and_the_uri_names_no_phone()
    {
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Totp.Base32(RfcSecret));
        Assert.Equal("MY", Totp.Base32("f"u8.ToArray()));
        var uri = Totp.KeyUri(RfcSecret, "staff");
        Assert.Equal("otpauth://totp/itsNearby%3Astaff?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ&issuer=itsNearby"
            + "&algorithm=SHA1&digits=6&period=30", uri);
        Assert.Equal(Totp.SecretBytes, Totp.NewSecret().Length);
    }
}
