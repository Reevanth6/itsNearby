using Microsoft.Extensions.Configuration;

namespace ItsNearby.Infrastructure;

/// <summary>
/// Feature flags (ARC-08.5, 04 §13). Every flag defaults to OFF. Today the source is configuration
/// ("FeatureFlags:{key}"); entitle.feature_flags becomes the runtime source later.
/// </summary>
public interface IFeatureFlags { bool IsEnabled(string key); }

public sealed class ConfigFeatureFlags(IConfiguration configuration) : IFeatureFlags
{
    public bool IsEnabled(string key) => configuration.GetValue($"FeatureFlags:{key}", false);
}

public static class Flags
{
    public const string ThirdPartyPlaces = "third_party_places";
    public const string AiImageProcessing = "ai_image_processing";
    public const string WhatsAppChannel = "whatsapp_channel";
    public const string SmsChannel = "sms_channel";
    public const string SponsoredCards = "sponsored_cards";
    public const string V2Billing = "v2_billing";
    public const string V2Postpaid = "v2_postpaid";
    public const string V2SupportExceptions = "v2_support_exceptions";
    public const string V2OwnershipTransfer = "v2_ownership_transfer";
    public const string V2WalletShadowMode = "v2_wallet_shadow_mode";
}
