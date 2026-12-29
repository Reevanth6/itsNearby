using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-053 slice b0 (design §21.2, DEC-055): an API-40.4 PATCH planned. A draft stores what is asked; a verified
/// business keeps its public names, and a new pair waits for staff review, replaces one waiting, or withdraws it.
/// </summary>
public sealed class BusinessProfilePlannerTests
{
    private static readonly Guid Plumbing = Guid.Parse("01900000-0000-7000-8000-000000000001");
    private static readonly Guid Electrical = Guid.Parse("01900000-0000-7000-8000-000000000002");

    private static readonly BusinessFields Current = new("Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "Sharma Pvt Ltd",
        Plumbing, [Plumbing, Electrical], "Pipes and taps", "https://example.org");

    [Fact]
    public void A_draft_stores_every_field_as_asked_and_nothing_waits()
    {
        var target = Current with { DisplayName = "Sharma Pipes", Description = "Pipes" };

        var plan = BusinessProfilePlanner.Plan(Current, null, target, namesNeedReview: false);

        Assert.Equal(target, plan.Stored);
        Assert.Null(plan.Pending);
        Assert.Equal(RenameStep.None, plan.Rename);
        Assert.Empty(plan.RenamedFields);
        Assert.Equal([BusinessFieldCodes.Description], plan.ChangedFields);
    }

    [Fact]
    public void A_verified_business_keeps_its_public_names_and_a_new_pair_waits()
    {
        var target = Current with { DisplayName = "Sharma Pipes", DisplayNameKn = "ಶರ್ಮಾ ಪೈಪ್ಸ್" };

        var plan = BusinessProfilePlanner.Plan(Current, null, target, namesNeedReview: true);

        Assert.Equal(Current, plan.Stored);
        Assert.Equal(new BusinessNames("Sharma Pipes", "ಶರ್ಮಾ ಪೈಪ್ಸ್"), plan.Pending);
        Assert.Equal(RenameStep.Request, plan.Rename);
        Assert.Equal([BusinessFieldCodes.DisplayName, BusinessFieldCodes.DisplayNameKn], plan.RenamedFields);
        Assert.Empty(plan.ChangedFields);
        Assert.False(plan.IsPublicChange);
    }

    [Fact]
    public void A_new_pair_replaces_the_one_waiting_and_names_only_what_differs_from_the_public_names()
    {
        var waiting = new BusinessNames("Sharma Pipes", null);
        var target = Current with { DisplayNameKn = "ಶರ್ಮಾ ನಲ್ಲಿ" };

        var plan = BusinessProfilePlanner.Plan(Current, waiting, target, namesNeedReview: true);

        Assert.Equal(new BusinessNames(Current.DisplayName, "ಶರ್ಮಾ ನಲ್ಲಿ"), plan.Pending);
        Assert.Equal(RenameStep.Request, plan.Rename);
        Assert.Equal([BusinessFieldCodes.DisplayNameKn], plan.RenamedFields);
    }

    [Fact]
    public void Asking_for_the_public_names_withdraws_the_waiting_pair()
    {
        var waiting = new BusinessNames("Sharma Pipes", "ಶರ್ಮಾ ಪೈಪ್ಸ್");

        var plan = BusinessProfilePlanner.Plan(Current, waiting, Current, namesNeedReview: true);

        Assert.Null(plan.Pending);
        Assert.Equal(RenameStep.Withdraw, plan.Rename);
        Assert.Equal([BusinessFieldCodes.DisplayName, BusinessFieldCodes.DisplayNameKn], plan.RenamedFields);
        Assert.Empty(plan.ChangedFields);
    }

    [Fact]
    public void Asking_for_the_waiting_pair_again_keeps_it_waiting_without_a_new_request()
    {
        var waiting = new BusinessNames("Sharma Pipes", null);
        var target = Current with { DisplayName = "Sharma Pipes", DisplayNameKn = null, Website = null };

        var plan = BusinessProfilePlanner.Plan(Current, waiting, target, namesNeedReview: true);

        Assert.Equal(waiting, plan.Pending);
        Assert.Equal(RenameStep.None, plan.Rename);
        Assert.Empty(plan.RenamedFields);
        Assert.Equal([BusinessFieldCodes.Website], plan.ChangedFields);
        Assert.Equal(Current.DisplayNameKn, plan.Stored.DisplayNameKn);
    }

    [Fact]
    public void The_public_names_with_nothing_waiting_change_nothing_about_names()
    {
        var plan = BusinessProfilePlanner.Plan(Current, null, Current, namesNeedReview: true);

        Assert.Null(plan.Pending);
        Assert.Equal(RenameStep.None, plan.Rename);
        Assert.Empty(plan.ChangedFields);
    }

    [Fact]
    public void Categories_compare_as_a_set_and_a_new_primary_is_a_change()
    {
        var reordered = Current with { CategoryIds = [Electrical, Plumbing] };
        var newPrimary = Current with { PrimaryCategoryId = Electrical };
        var newSet = Current with { CategoryIds = [Plumbing] };

        Assert.Empty(BusinessProfilePlanner.Plan(Current, null, reordered, namesNeedReview: true).ChangedFields);
        Assert.Equal([BusinessFieldCodes.Categories],
            BusinessProfilePlanner.Plan(Current, null, newPrimary, namesNeedReview: true).ChangedFields);
        Assert.Equal([BusinessFieldCodes.Categories],
            BusinessProfilePlanner.Plan(Current, null, newSet, namesNeedReview: true).ChangedFields);
    }

    [Fact]
    public void Only_a_legal_name_and_a_website_nobody_approved_yet_are_not_public()
    {
        // ST-121 (DEC-107): customers see a link once staff approved it, so asking for one changes nothing for them.
        var legalOnly = BusinessProfilePlanner.Plan(Current, null, Current with { LegalName = "Sharma LLP" }, true);
        var website = BusinessProfilePlanner.Plan(Current, null, Current with { Website = "https://b.example" }, true);
        var described = BusinessProfilePlanner.Plan(Current, null,
            Current with { LegalName = "Sharma LLP", Description = "Taps" }, true);

        Assert.Equal([BusinessFieldCodes.LegalName], legalOnly.ChangedFields);
        Assert.False(legalOnly.IsPublicChange);
        Assert.Equal([BusinessFieldCodes.Website], website.ChangedFields);
        Assert.False(website.IsPublicChange);
        Assert.Equal([BusinessFieldCodes.LegalName, BusinessFieldCodes.Description], described.ChangedFields);
        Assert.True(described.IsPublicChange);
    }
}
