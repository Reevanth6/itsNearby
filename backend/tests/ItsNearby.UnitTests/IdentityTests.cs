using ItsNearby.Modules.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ItsNearby.UnitTests;

public sealed class IdentityTests
{
    private const string Pepper = "unit-test-otp-pepper-not-a-secret-0123456789abcdef";
    private const string SigningKey = "unit-test-jwt-signing-key-not-a-secret-0123456789ab";

    private static readonly SecretHasher Hasher = new(new SecurityOptions { OtpPepper = Pepper });

    [Theory]
    [InlineData("+919876543210", true)]
    [InlineData("+916000000000", true)]
    [InlineData("+915876543210", false)] // Indian mobiles start 6–9
    [InlineData("+14155550123", false)] // V1 is +91 only (API-10.1)
    [InlineData("9876543210", false)]
    [InlineData("+91987654321", false)]
    [InlineData(null, false)]
    public void Only_Indian_mobile_numbers_can_sign_in(string? phone, bool isAccepted)
    {
        Assert.Equal(isAccepted, PhoneNumbers.IsIndianMobile(phone));
    }

    [Fact]
    public void Phones_are_masked_to_the_last_four_digits()
    {
        // ARC-09.1
        Assert.Equal("+91XXXXXX3210", PhoneNumbers.Mask("+919876543210"));
    }

    [Fact]
    public void Otp_codes_are_six_digits()
    {
        // DB-01.1
        var codes = Enumerable.Range(0, 200).Select(_ => SecretHasher.NewOtpCode()).ToList();

        Assert.All(codes, code => Assert.Matches(@"^\d{6}$", code));
        Assert.True(codes.Distinct().Count() > 150, "codes should vary");
    }

    [Fact]
    public void Otp_code_hashes_are_keyed_and_bound_to_the_challenge()
    {
        // 03 §3.1: HMAC-SHA256 with a server pepper; the code itself is never stored.
        var challengeId = Guid.CreateVersion7();
        var hash = Hasher.HashOtpCode(challengeId, "123456");

        Assert.True(Hasher.OtpCodeMatches(hash, challengeId, "123456"));
        Assert.False(Hasher.OtpCodeMatches(hash, challengeId, "123457"));
        Assert.False(Hasher.OtpCodeMatches(hash, Guid.CreateVersion7(), "123456"));
        var otherPepper = new SecretHasher(new SecurityOptions { OtpPepper = Pepper + "-other" });
        Assert.False(otherPepper.OtpCodeMatches(hash, challengeId, "123456"));
    }

    [Fact]
    public void Ip_hashes_are_keyed_and_stable()
    {
        Assert.Equal(Hasher.HashIp("203.0.113.7"), Hasher.HashIp("203.0.113.7"));
        Assert.NotEqual(Hasher.HashIp("203.0.113.7"), Hasher.HashIp("203.0.113.8"));
    }

    [Fact]
    public void Refresh_tokens_are_256_bit_url_safe_and_stored_only_as_sha256()
    {
        var token = SecretHasher.NewOpaqueToken();

        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.NotEqual(token, SecretHasher.NewOpaqueToken());
        Assert.Equal(32, SecretHasher.HashToken(token).Length);
        Assert.Equal(SecretHasher.HashToken(token), SecretHasher.HashToken(token));
    }

    [Fact]
    public async Task Access_tokens_are_signed_jwts_carrying_the_user_and_session()
    {
        // ADR-08: 15-minute JWT access token.
        var options = new SessionOptions { SigningKey = SigningKey };
        var accessTokens = new AccessTokens(options);
        var userId = Guid.CreateVersion7();
        var sessionId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        var token = accessTokens.Create(userId, sessionId, now, now.AddMinutes(options.AccessTokenMinutes));

        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKey = accessTokens.SigningKey
        });
        Assert.True(validation.IsValid);
        Assert.Equal(userId.ToString(), validation.Claims[JwtRegisteredClaimNames.Sub]);
        Assert.Equal(sessionId.ToString(), validation.Claims[IdentityClaims.SessionId]);
    }

    [Fact]
    public void Rate_limited_outcomes_always_ask_for_at_least_one_second()
    {
        // 03 §4.3: Retry-After is set on every 429.
        Assert.Equal(1, Outcome<int>.RateLimited(0).RetryAfterSeconds);
        Assert.Equal(30, Outcome<int>.RateLimited(30).RetryAfterSeconds);
        Assert.Equal(429, Outcome<int>.RateLimited(30).Error!.Status);
    }

    [Fact]
    public void Every_otp_failure_shows_the_same_message()
    {
        // ID-02: no enumeration of phones or codes through the message text.
        var messages = new[] { IdentityErrors.InvalidOtp, IdentityErrors.ExpiredOtp, IdentityErrors.UsedOtp }
            .Select(error => error.Message).Distinct();

        Assert.Single(messages);
    }

    [Fact]
    public void Default_otp_and_session_options_are_the_spec_build_defaults()
    {
        // DB-01.1, ID-X1, ADR-08 (provisional values)
        var otp = new OtpOptions();
        var sessions = new SessionOptions();

        otp.EnsureValid();
        Assert.Equal((300, 5, 3, 30),
            (otp.CodeTtlSeconds, otp.MaxVerifyAttempts, otp.MaxResends, otp.ResendIntervalSeconds));
        Assert.Equal((5, 10, 20, 10), (otp.ChallengesPerPhonePerHour, otp.ChallengesPerPhonePerDay,
            otp.ChallengesPerIpPerHour, otp.ChallengesPerDevicePerHour));
        Assert.Equal((15, 30, 90),
            (sessions.AccessTokenMinutes, sessions.RefreshSlidingDays, sessions.RefreshAbsoluteDays));
    }

    [Theory]
    [InlineData(nameof(OtpOptions.CodeTtlSeconds))]
    [InlineData(nameof(OtpOptions.MaxVerifyAttempts))]
    [InlineData(nameof(OtpOptions.MaxResends))]
    [InlineData(nameof(OtpOptions.ResendIntervalSeconds))]
    [InlineData(nameof(OtpOptions.ChallengesPerPhonePerHour))]
    [InlineData(nameof(OtpOptions.ChallengesPerPhonePerDay))]
    [InlineData(nameof(OtpOptions.ChallengesPerIpPerHour))]
    [InlineData(nameof(OtpOptions.ChallengesPerDevicePerHour))]
    public void A_zero_otp_limit_stops_startup(string optionName)
    {
        var options = new OtpOptions();
        typeof(OtpOptions).GetProperty(optionName)!.SetValue(options, 0);

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Contains($"Identity:Otp:{optionName}", error.Message);
    }

    [Theory]
    [InlineData(0, 30, 90)]
    [InlineData(15, 0, 90)]
    [InlineData(15, 30, 29)]
    public void Unusable_session_lifetimes_stop_startup(int accessMinutes, int slidingDays, int absoluteDays)
    {
        var options = new SessionOptions
        {
            AccessTokenMinutes = accessMinutes,
            RefreshSlidingDays = slidingDays,
            RefreshAbsoluteDays = absoluteDays,
            SigningKey = SigningKey
        };

        Assert.Throws<InvalidOperationException>(options.EnsureValid);
    }

    [Fact]
    public void A_short_or_missing_signing_key_stops_startup()
    {
        // ARC-08.2: the key comes from the secret store and must be strong enough for HMAC-SHA256.
        new SessionOptions { SigningKey = SigningKey }.EnsureValid();
        var error = Assert.Throws<InvalidOperationException>(new SessionOptions { SigningKey = "short" }.EnsureValid);
        Assert.Contains("Identity:Sessions:SigningKey", error.Message);
    }

    [Fact]
    public void A_short_or_missing_otp_pepper_stops_startup()
    {
        new SecurityOptions { OtpPepper = Pepper }.EnsureValid();
        var error = Assert.Throws<InvalidOperationException>(new SecurityOptions().EnsureValid);
        Assert.Contains("Security:OtpPepper", error.Message);
    }
}
