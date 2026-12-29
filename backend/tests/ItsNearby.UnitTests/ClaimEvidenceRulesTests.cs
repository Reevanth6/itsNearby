using System.Security.Cryptography;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>ST-050 slice 2b: the evidence rule, the GSTIN pattern, the review SLA and column encryption.</summary>
public sealed class ClaimEvidenceRulesTests
{
    private static readonly string KeyOne = Convert.ToBase64String(new byte[32]);
    private static readonly string KeyTwo = Convert.ToBase64String(Enumerable.Repeat((byte)7, 32).ToArray());

    [Theory]
    [InlineData("29ABCDE1234F1Z5", true)]
    [InlineData("29ABCDE1234F0Z5", false)]
    [InlineData("29abcde1234f1z5", false)]
    [InlineData("29ABCDE1234F1Y5", false)]
    [InlineData("29ABCDE1234F1Z", false)]
    public void A_gstin_follows_the_pattern_of_api_40_19(string value, bool expected) =>
        Assert.Equal(expected, Gstin.IsValid(value));

    [Theory]
    [InlineData(new[] { "GST_CERTIFICATE", "STOREFRONT_PHOTO" }, true)]
    [InlineData(new[] { "UDYAM_REGISTRATION", "STOREFRONT_PHOTO", "UTILITY_BILL" }, true)]
    [InlineData(new[] { "GST_CERTIFICATE", "UTILITY_BILL" }, false)]
    [InlineData(new[] { "STOREFRONT_PHOTO" }, false)]
    [InlineData(new string[0], false)]
    public void A_submission_needs_a_document_and_a_storefront_photo(string[] attached, bool expected)
    {
        Assert.Equal(expected, EvidenceRules.AreMetBy(attached, needsShopPhoto: true));
        Assert.Equal(expected, EvidenceRules.AreMetBy(attached, needsShopPhoto: false));
    }

    [Theory]
    [InlineData(new[] { "UDYAM_REGISTRATION", "WORK_PHOTO" }, false, true)]
    [InlineData(new[] { "UDYAM_REGISTRATION", "WORK_PHOTO" }, true, false)]
    [InlineData(new[] { "WORK_PHOTO" }, false, false)]
    public void A_work_photo_stands_in_only_where_there_is_no_shop(string[] attached, bool needsShopPhoto,
        bool expected) =>
        Assert.Equal(expected, EvidenceRules.AreMetBy(attached, needsShopPhoto)); // DEC-106, DEC-108

    [Theory]
    [InlineData("STOREFRONT_PHOTO", "image/jpeg", true)]
    [InlineData("STOREFRONT_PHOTO", "application/pdf", false)]
    [InlineData("WORK_PHOTO", "image/png", true)]
    [InlineData("WORK_PHOTO", "application/pdf", false)]
    [InlineData("UTILITY_BILL", "application/pdf", true)]
    public void A_photo_is_an_image(string evidenceType, string mimeType, bool expected) =>
        Assert.Equal(expected, EvidenceTypes.AcceptsMimeType(evidenceType, mimeType));

    [Theory]
    [InlineData("2026-12-14T10:00:00Z", "2026-12-17T10:00:00Z")] // Monday → Thursday
    [InlineData("2026-12-17T10:00:00Z", "2026-12-22T10:00:00Z")] // Thursday → Tuesday, over the weekend
    [InlineData("2026-12-19T10:00:00Z", "2026-12-23T10:00:00Z")] // Saturday → Wednesday
    public void A_first_decision_is_due_three_business_days_later(string submitted, string due) =>
        Assert.Equal(DateTimeOffset.Parse(due),
            ClaimEvidenceService.AddBusinessDays(DateTimeOffset.Parse(submitted), 3)); // PROV-03.5

    [Fact]
    public void An_encrypted_value_decrypts_only_with_its_associated_data()
    {
        var encryptor = new FieldEncryptor(OptionsOf(("1", KeyOne)));

        var value = encryptor.Encrypt("29ABCDE1234F1Z5", "row-1");

        Assert.Equal(1, value.KeyVersion);
        Assert.Equal("29ABCDE1234F1Z5", encryptor.Decrypt(value, "row-1"));
        Assert.ThrowsAny<CryptographicException>(() => encryptor.Decrypt(value, "row-2"));
        Assert.NotEqual(value.Ciphertext, encryptor.Encrypt("29ABCDE1234F1Z5", "row-1").Ciphertext); // fresh nonce
    }

    [Fact]
    public void A_value_from_an_older_key_still_decrypts_after_rotation()
    {
        var before = new FieldEncryptor(OptionsOf(("1", KeyOne)));
        var after = new FieldEncryptor(OptionsOf(("1", KeyOne), ("2", KeyTwo), ("CurrentKeyVersion", "2")));
        var old = before.Encrypt("secret", "row");

        Assert.Equal("secret", after.Decrypt(old, "row"));
        Assert.Equal(2, after.Encrypt("secret", "row").KeyVersion);
    }

    [Theory]
    [InlineData("0", "AAAA")]
    [InlineData("x", "AAAA")]
    [InlineData("1", "not base64!")]
    [InlineData("1", "AAAA")]
    [InlineData("1", null)]
    public void A_key_must_be_a_versioned_256_bit_key(string version, string? key) =>
        Assert.Throws<InvalidOperationException>(() => FieldEncryptionOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"Security:FieldEncryption:Keys:{version}"] = key,
                ["Security:FieldEncryption:CurrentKeyVersion"] = "1"
            }).Build()));

    [Fact]
    public void A_value_too_short_or_from_an_unknown_key_is_a_cryptographic_error()
    {
        var encryptor = new FieldEncryptor(OptionsOf(("1", KeyOne)));
        var value = encryptor.Encrypt("secret", "row");

        Assert.Throws<CryptographicException>(() => encryptor.Decrypt(new EncryptedValue([1, 2, 3], 1), "row"));
        Assert.Throws<CryptographicException>(() => encryptor.Decrypt(value with { KeyVersion = 9 }, "row"));
    }

    [Fact]
    public void The_review_deadline_is_three_business_days_unless_configured()
    {
        Assert.Equal(3, ClaimReviewOptions.From(new ConfigurationBuilder().Build()).DecisionBusinessDays);
        Assert.Throws<InvalidOperationException>(() => ClaimReviewOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Provider:Claims:DecisionBusinessDays"] = "0" })
            .Build()));
    }

    [Fact]
    public void The_current_key_must_be_one_of_the_keys() =>
        Assert.Throws<InvalidOperationException>(() =>
            OptionsOf(("1", KeyOne), ("CurrentKeyVersion", "2")));

    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public void A_local_development_key_of_any_version_is_refused_outside_development(string environment)
    {
        // ARC-08.2 (security scan 2026-12-26): an old version still opens old rows, so it counts too.
        var developmentKey = Convert.ToBase64String("local-dev-field-key-not-a-secret"u8);
        var asCurrent = OptionsOf(("1", developmentKey));
        var asOldVersion = OptionsOf(("1", KeyOne), ("2", developmentKey));

        var current = Assert.Throws<InvalidOperationException>(() =>
            asCurrent.EnsureNotLocalDevelopment(new TestHostEnvironment(environment)));
        var old = Assert.Throws<InvalidOperationException>(() =>
            asOldVersion.EnsureNotLocalDevelopment(new TestHostEnvironment(environment)));

        Assert.Contains($"not allowed in {environment}", current.Message);
        Assert.Contains($"not allowed in {environment}", old.Message);
    }

    [Fact]
    public void A_local_development_key_runs_in_development_and_other_keys_anywhere()
    {
        var developmentKey = Convert.ToBase64String("local-dev-field-key-not-a-secret"u8);
        // The marker counts only at the start of the key, as it does for the text secrets.
        var markerInside = Convert.ToBase64String("0123456789local-dev-field-key-xx"u8);

        OptionsOf(("1", developmentKey)).EnsureNotLocalDevelopment(new TestHostEnvironment("Development"));
        OptionsOf(("1", KeyOne)).EnsureNotLocalDevelopment(new TestHostEnvironment("Production"));
        OptionsOf(("1", markerInside)).EnsureNotLocalDevelopment(new TestHostEnvironment("Production"));
    }

    private static FieldEncryptionOptions OptionsOf(params (string Name, string Value)[] settings)
    {
        var values = new Dictionary<string, string?> { ["Security:FieldEncryption:CurrentKeyVersion"] = "1" };
        foreach (var (name, value) in settings)
            values[name == "CurrentKeyVersion" ? $"Security:FieldEncryption:{name}"
                : $"Security:FieldEncryption:Keys:{name}"] = value;
        return FieldEncryptionOptions.From(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
    }
}
