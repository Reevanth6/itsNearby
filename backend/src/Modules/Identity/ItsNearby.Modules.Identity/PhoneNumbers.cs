using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Identity;

/// <summary>Phone rules for V1 sign-in: Indian mobile numbers only (API-10.1: "+91 required V1").</summary>
public static partial class PhoneNumbers
{
    // \z, not $: in .NET $ also matches before a final line break, and the send limits (DB-01.1) then counted the same
    // phone with a line break as a second one (BUG-015).
    [GeneratedRegex(@"^\+91[6-9][0-9]{9}\z")]
    private static partial Regex IndianMobilePattern();

    public static bool IsIndianMobile([NotNullWhen(true)] string? phoneE164) =>
        phoneE164 is not null && IndianMobilePattern().IsMatch(phoneE164);

    /// <summary>Last 4 digits only, for responses and logs (ARC-09.1).</summary>
    public static string Mask(string phoneE164) => $"+91XXXXXX{phoneE164[^4..]}";
}
