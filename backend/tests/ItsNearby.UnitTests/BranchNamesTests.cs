using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 4b (design §21; UX §19, search-relevance §18): a branch named with its business, for its search
/// document's title and its result card. One name holding the other as whole words says both.
/// </summary>
public sealed class BranchNamesTests
{
    [Theory]
    [InlineData("Sharma Plumbing", "Sharma Plumbing", "Sharma Plumbing")]
    [InlineData("Sharma Plumbing", "Sharma Plumbing Koramangala", "Sharma Plumbing Koramangala")]
    [InlineData("Sri Lakshmi Electricals and Sons", "Lakshmi Electricals", "Sri Lakshmi Electricals and Sons")]
    [InlineData("Sharma Plumbing", "SHARMA  plumbing – HSR", "SHARMA  plumbing – HSR")]
    [InlineData("Sharma Plumbing", "Koramangala", "Sharma Plumbing – Koramangala")]
    [InlineData("Ram Stores", "Ramesh Stores", "Ram Stores – Ramesh Stores")]
    [InlineData("Ram", "Ramesh Stores", "Ram – Ramesh Stores")]
    [InlineData("Plumbing Sharma", "Sharma Plumbing HSR", "Plumbing Sharma – Sharma Plumbing HSR")]
    public void A_name_holding_the_other_as_whole_words_says_both_and_other_names_are_joined(string businessName,
        string branchName, string cardName)
    {
        // "Ram" is in "Ramesh" but isn't a word of it; the words must also run in the same order.
        Assert.Equal(cardName, BranchNames.Combine(businessName, branchName, BranchNames.CardJoiner));
    }

    [Theory]
    [InlineData("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ", NameParts.Branch)]
    [InlineData("ಶರ್ಮಾ", "ಶರ್ ಮಾ ಪ್ಲಂಬಿಂಗ್", NameParts.Both)]
    [InlineData("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "ಶರ್‌ಮಾ ಪ್ಲಂಬಿಂಗ್", NameParts.Business)]
    [InlineData("Ｓｈａｒｍａ Plumbing", "Sharma Plumbing HSR", NameParts.Branch)]
    public void Kannada_marks_stay_inside_their_word_and_joiners_and_widths_are_ignored(string businessName,
        string branchName, NameParts parts)
    {
        // A vowel sign or virama is part of its word, so "ಶರ್" alone isn't the word "ಶರ್ಮಾ"; a ZWNJ is ignored as
        // search ignores it; full-width letters fold to plain ones (NFKC).
        Assert.Equal(parts, BranchNames.PartsToShow(businessName, branchName));
    }

    [Theory]
    [InlineData("Sharma Plumbing", "–", "Sharma Plumbing")]
    [InlineData("!!", "Koramangala", "Koramangala")]
    public void A_name_with_no_words_is_left_out(string businessName, string branchName, string cardName)
    {
        Assert.Equal(cardName, BranchNames.Combine(businessName, branchName, BranchNames.CardJoiner));
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", null, "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್")]
    [InlineData(null, "ಕೋರಮಂಗಲ", "ಕೋರಮಂಗಲ")]
    [InlineData("ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "ಕೋರಮಂಗಲ", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ")]
    public void Names_that_may_be_missing_give_the_one_there_or_none(string? businessName, string? branchName,
        string? title)
    {
        // The document's Kannada title (search-relevance §18): either Kannada name may be missing.
        Assert.Equal(title, BranchNames.CombineAny(businessName, branchName, BranchNames.TitleJoiner));
    }

    [Theory]
    [InlineData("en", "Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Koramangala", "ಕೋರಮಂಗಲ", "Sharma Plumbing – Koramangala")]
    [InlineData("kn", "Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Koramangala", "ಕೋರಮಂಗಲ", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ – ಕೋರಮಂಗಲ")]
    [InlineData("kn", "Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Sharma Plumbing HSR", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಎಚ್ಎಸ್ಆರ್",
        "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಎಚ್ಎಸ್ಆರ್")]
    [InlineData("kn", "Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Sharma Plumbing Home Visits", "ಮನೆ ಭೇಟಿ ಸೇವೆ",
        "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ – ಮನೆ ಭೇಟಿ ಸೇವೆ")]
    [InlineData("kn", "Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Sharma Plumbing Home Visits", null,
        "Sharma Plumbing Home Visits")]
    [InlineData("kn", "Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Koramangala", null, "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ – Koramangala")]
    [InlineData("kn", "Sharma Plumbing", null, "Sharma Plumbing Koramangala", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ",
        "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ")]
    [InlineData("kn", "Sharma Plumbing", null, "Koramangala", "ಕೋರಮಂಗಲ", "Sharma Plumbing – ಕೋರಮಂಗಲ")]
    public void A_card_names_the_business_with_the_branch_in_its_language_judged_in_one_script(string locale,
        string businessName, string? businessNameKn, string branchName, string? branchNameKn, string cardName)
    {
        // UX §19, design §21: in Kannada each part falls back to English; when a part has no Kannada name, the
        // English names decide, so "Sharma Plumbing Home Visits" isn't shown after "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್".
        var branch = new BranchStatusRow
        {
            Name = branchName,
            NameKn = branchNameKn,
            BusinessName = businessName,
            BusinessNameKn = businessNameKn,
            OperationalStatus = "ACTIVE",
            ManagementStatus = "MANAGED",
            LocationType = "STOREFRONT",
            Slug = "sharma-plumbing"
        };

        Assert.Equal(cardName, BranchCardReader.CardNameOf(branch, locale));
    }
}
