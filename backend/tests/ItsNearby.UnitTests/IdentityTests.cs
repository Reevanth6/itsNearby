using System.Text;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.IdentityModel.JsonWebTokens;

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
    [InlineData("+919876543210\n", false)] // BUG-015: one phone, one spelling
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

        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token, accessTokens.ValidationParameters);
        Assert.True(validation.IsValid);
        Assert.Equal(userId.ToString(), validation.Claims[JwtRegisteredClaimNames.Sub]);
        Assert.Equal(sessionId.ToString(), validation.Claims[IdentityClaims.SessionId]);
    }

    [Fact]
    public void The_me_dto_is_an_explicit_allowlist_with_no_phone_field()
    {
        // ARC-02.5 / API-10.7: only these fields leave the API; never phone_e164.
        var me = new MeDto(Guid.CreateVersion7(), PhoneNumbers.Mask("+919876543210"), "Asha", "kn",
            [new RoleDto("OWNER", Guid.CreateVersion7(), BranchId: null, ["catalog.edit"])], HasProviderAccess: true,
            HasProviderOnboarding: false);

        var json = System.Text.Json.JsonSerializer.SerializeToElement(me,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        Assert.Equal(["id", "phoneMasked", "displayName", "preferredLocale", "roles", "hasProviderAccess",
                "hasProviderOnboarding"],
            json.EnumerateObject().Select(property => property.Name));
        Assert.Equal(["role", "businessId", "branchId", "permissions"],
            json.GetProperty("roles")[0].EnumerateObject().Select(property => property.Name));
        Assert.DoesNotContain("9876543210", json.GetRawText());
    }

    [Fact]
    public void Rate_limited_outcomes_always_ask_for_at_least_one_second()
    {
        // 03 §4.3: Retry-After is set on every 429.
        Assert.Equal(1, Outcome<int>.RateLimited(0).RetryAfterSeconds);
        Assert.Equal(30, Outcome<int>.RateLimited(30).RetryAfterSeconds);
        Assert.Equal(429, Outcome<int>.RateLimited(30).Error!.Status);
        Assert.Equal(1, Outcome<int>.Unavailable(0).RetryAfterSeconds); // DEC-005 pause: 503 + Retry-After
        Assert.Equal(503, Outcome<int>.Unavailable(900).Error!.Status);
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
        Assert.Equal((5, 10, 20, 10), (otp.SendsPerPhonePerHour, otp.SendsPerPhonePerDay,
            otp.SendsPerIpPerHour, otp.SendsPerDevicePerHour));
        Assert.Equal((3, 60, 10, 5), (otp.LockedChallengesBeforeBlock, otp.PhoneBlockMinutes,
            otp.VerifyRequestsPerIpPerMinute, otp.SendTimeoutSeconds));
        Assert.Equal((2, 15), (otp.SendFailuresBeforePause, otp.SendFailurePauseMinutes)); // DEC-005
        Assert.Equal((2_000, "WHATSAPP"), (otp.SendsPerDay, otp.Channel)); // ADR-07, DEC-061
        Assert.Equal((5, 30), (otp.FailuresToOpenCircuit, otp.CircuitOpenSeconds)); // ARC-06.1
        Assert.Equal((15, 30, 90),
            (sessions.AccessTokenMinutes, sessions.RefreshSlidingDays, sessions.RefreshAbsoluteDays));
    }

    [Theory]
    [InlineData(nameof(OtpOptions.CodeTtlSeconds))]
    [InlineData(nameof(OtpOptions.MaxVerifyAttempts))]
    [InlineData(nameof(OtpOptions.MaxResends))]
    [InlineData(nameof(OtpOptions.ResendIntervalSeconds))]
    [InlineData(nameof(OtpOptions.SendsPerPhonePerHour))]
    [InlineData(nameof(OtpOptions.SendsPerPhonePerDay))]
    [InlineData(nameof(OtpOptions.SendsPerIpPerHour))]
    [InlineData(nameof(OtpOptions.SendsPerDevicePerHour))]
    [InlineData(nameof(OtpOptions.LockedChallengesBeforeBlock))]
    [InlineData(nameof(OtpOptions.PhoneBlockMinutes))]
    [InlineData(nameof(OtpOptions.VerifyRequestsPerIpPerMinute))]
    [InlineData(nameof(OtpOptions.SendTimeoutSeconds))]
    [InlineData(nameof(OtpOptions.SendFailuresBeforePause))]
    [InlineData(nameof(OtpOptions.SendFailurePauseMinutes))]
    [InlineData(nameof(OtpOptions.SendsPerDay))]
    [InlineData(nameof(OtpOptions.FailuresToOpenCircuit))]
    [InlineData(nameof(OtpOptions.CircuitOpenSeconds))]
    public void A_zero_otp_limit_stops_startup(string optionName)
    {
        var options = new OtpOptions();
        typeof(OtpOptions).GetProperty(optionName)!.SetValue(options, 0);

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Contains($"Identity:Otp:{optionName}", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("whatsapp")]
    [InlineData("EMAIL")]
    public void An_unknown_otp_channel_stops_startup(string channel)
    {
        var error = Assert.Throws<InvalidOperationException>(new OtpOptions { Channel = channel }.EnsureValid);

        Assert.Contains("Identity:Otp:Channel must be one of SMS, WHATSAPP", error.Message);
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
    public void The_env_example_placeholder_is_never_accepted_as_a_secret()
    {
        // ARC-08.2
        var error = Assert.Throws<InvalidOperationException>(new SecurityOptions
        {
            OtpPepper = "change-me-to-at-least-32-random-bytes"
        }.EnsureValid);
        Assert.Contains("placeholder", error.Message);
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Staging", true)]
    [InlineData("Production", true)]
    public void Local_development_secrets_only_run_in_development(string environmentName, bool isRefused)
    {
        // ARC-08.2: appsettings.Development.json values must never reach staging or production.
        var environment = new TestHostEnvironment(environmentName);
        const string localDevelopmentKey = "local-dev-signing-key-0123456789abcd";
        var check = () => SecretRules.EnsureNotLocalDevelopment(environment, Pepper, localDevelopmentKey);

        if (isRefused) Assert.Throws<InvalidOperationException>(check);
        else check();
        SecretRules.EnsureNotLocalDevelopment(environment, Pepper, SigningKey); // real-looking values pass anywhere
    }

    [Fact]
    public void A_failure_keeps_its_error_and_retry_after_when_passed_on()
    {
        var passedOn = Outcome<int>.RateLimited(42).As<string>();

        Assert.False(passedOn.IsSuccess);
        Assert.Equal(42, passedOn.RetryAfterSeconds);
        Assert.Equal("rate_limited", passedOn.Error.Code);
    }

    [Fact]
    public void Step_up_grants_last_5_minutes_by_default_and_must_last_some_time()
    {
        // 01 §1.3 (provisional 5 min)
        new StepUpOptions().EnsureValid();
        Assert.Equal(5, new StepUpOptions().GrantMinutes);
        var error = Assert.Throws<InvalidOperationException>(new StepUpOptions { GrantMinutes = 0 }.EnsureValid);
        Assert.Contains("Identity:StepUp:GrantMinutes", error.Message);
        Assert.Equal(6, StepUpPurposes.All.Distinct().Count()); // V1 only
        // API-10.10: each request kind has its own purpose, so one confirmation can't be reused for the other.
        Assert.All(DeletionKinds.StepUpPurposeByKind.Values, purpose => Assert.Contains(purpose, StepUpPurposes.All));
        Assert.Equal(2, DeletionKinds.StepUpPurposeByKind.Values.Distinct().Count());
    }

    [Theory]
    [InlineData(0x0041, true)] // A
    [InlineData(0x0C95, true)] // ಕ Kannada KA
    [InlineData(0x200C, true)] // zero-width non-joiner (Kannada spelling)
    [InlineData(0x200D, true)] // zero-width joiner (Kannada spelling)
    [InlineData(0x1F600, true)] // an emoji above U+FFFF is visible text
    [InlineData(0x0007, false)] // control
    [InlineData(0x000A, false)] // line feed: a name is one line (VisibleText's line breaks are for descriptions)
    [InlineData(0x000D, false)] // carriage return
    [InlineData(0x061C, false)] // Arabic letter mark
    [InlineData(0x2028, false)] // line separator
    [InlineData(0x2029, false)] // paragraph separator
    [InlineData(0x202E, false)] // right-to-left override
    [InlineData(0x200B, false)] // zero-width space
    [InlineData(0xE0041, false)] // tag character above U+FFFF ("ASCII smuggling")
    [InlineData(0x034F, false)] // combining grapheme joiner
    [InlineData(0x115F, false)] // Hangul choseong filler
    [InlineData(0x2800, false)] // braille pattern blank
    [InlineData(0x3164, false)] // Hangul filler: looks empty, survives Trim()
    [InlineData(0xFE00, false)] // variation selector 1
    [InlineData(0xFE0F, true)] // variation selector 16: emoji presentation
    [InlineData(0xFFA0, false)] // halfwidth Hangul filler
    [InlineData(0xE0100, false)] // variation selectors supplement
    [InlineData(0xE0080, false)] // unassigned, default ignorable: renders as nothing
    [InlineData(0x17B4, false)] // Khmer inherent vowel
    public void Display_names_refuse_characters_that_hide_or_reshape_text(int codePoint, bool isAllowed)
    {
        // Security review S-3; D013 for the joiners.
        Assert.Equal(isAllowed, MeService.IsAllowedInName(new Rune(codePoint)));
    }

    [Fact]
    public void A_data_export_stays_downloadable_for_7_days_by_default()
    {
        // DEC-008
        var options = new DataExportOptions();

        options.EnsureValid();

        Assert.Equal(7, options.ExportDownloadDays);
    }

    [Fact]
    public void An_export_download_window_of_zero_days_stops_startup()
    {
        var options = new DataExportOptions { ExportDownloadDays = 0 };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.Equal("Identity:Privacy:ExportDownloadDays must be greater than 0.", error.Message);
    }

    [Fact]
    public void Terms_and_18_plus_follow_the_terms_version_and_every_other_consent_the_privacy_notice()
    {
        // LEG-02, LEG-04: a new Terms version asks for 18+ again; a new Privacy Notice asks for every purpose.
        var privacy = new PrivacyOptions { TermsVersion = "terms-2", PrivacyVersion = "privacy-7" };

        Assert.Equal("terms-2", privacy.CurrentVersionOf(ConsentTypes.Terms));
        Assert.Equal("terms-2", privacy.CurrentVersionOf(ConsentTypes.Age18Plus));
        Assert.Equal("privacy-7", privacy.CurrentVersionOf(ConsentTypes.Privacy));
        Assert.Equal("privacy-7", privacy.CurrentVersionOf("ALERTS_WHATSAPP"));
        Assert.Equal(30, privacy.RequestDueDays); // ID-05.1, OD-11 provisional
        privacy.EnsureValid();
    }

    [Theory]
    [InlineData("", "v1", 30, 15)]
    [InlineData(" v1", "v1", 30, 15)]
    [InlineData("v1", "a-policy-version-name-over-32-chars", 30, 15)]
    [InlineData("v1", "v1", 0, 15)]
    [InlineData("v1", "v1", 30, -1)] // ST-115: 0 asks for a code each time
    public void Unusable_privacy_settings_stop_startup(string termsVersion, string privacyVersion, int dueDays,
        int downloadWithoutCodeMinutes)
    {
        var options = new PrivacyOptions
        {
            TermsVersion = termsVersion, PrivacyVersion = privacyVersion, RequestDueDays = dueDays,
            DownloadWithoutCodeMinutes = downloadWithoutCodeMinutes
        };

        var error = Assert.Throws<InvalidOperationException>(options.EnsureValid);

        Assert.StartsWith("Identity:Privacy:", error.Message);
    }

    [Fact]
    public void A_short_or_missing_otp_pepper_stops_startup()
    {
        new SecurityOptions { OtpPepper = Pepper }.EnsureValid();
        var error = Assert.Throws<InvalidOperationException>(new SecurityOptions().EnsureValid);
        Assert.Contains("Security:OtpPepper", error.Message);
    }
}
