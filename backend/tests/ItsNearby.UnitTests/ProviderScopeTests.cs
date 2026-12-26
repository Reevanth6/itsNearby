using System.Data.Common;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>ST-051: the 03 §4.5 permission check (design §3, §13; security review ST-051 S-5).</summary>
public sealed class ProviderScopeTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid BranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid OtherBranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly ScopedBusiness Draft = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), Caller,
        "UNVERIFIED", "DRAFT", "NEVER_MANAGED", "ACTIVE", 1, null);

    private sealed class FakeRoles(IReadOnlyList<ProviderRole> roles, bool hasOwner) : IProviderRoles
    {
        public Task<IReadOnlyList<Guid>> OwnersOfAsync(DbConnection connection, Guid businessId,
            CancellationToken ct) => throw new NotSupportedException();

        // What an account's closure leaves (BUG-032) is an integration test.
        public Task<IReadOnlyList<Guid>> OwnershipsEndedByClosureAsync(DbConnection connection,
            DbTransaction? transaction, Guid userId, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> OwnedByOthersAsync(DbConnection connection, DbTransaction? transaction,
            Guid userId, IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> IsOwnerGrantPendingAsync(DbConnection connection, DbTransaction? transaction,
            Guid businessId, IReadOnlyCollection<Guid> claimantIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ProviderRole>> RolesOnAsync(DbConnection connection,
            DbTransaction? transaction, Guid userId, Guid businessId, CancellationToken ct) =>
            Task.FromResult(roles);

        public Task<bool> HasOwnerAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
            CancellationToken ct) => Task.FromResult(hasOwner);

        // MayLocateBranchesAsync reads drafts from the database, so its tests are integration tests.
        public Task<bool> HoldsLocationRoleAsync(DbConnection connection, Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> AnyWithoutOwnerAsync(DbConnection connection, DbTransaction? transaction,
            IReadOnlyCollection<Guid> businessIds, CancellationToken ct) => throw new NotSupportedException();

        // The staff lists' role read (ST-051 slice 5) is an integration test.
        public Task<IReadOnlyList<ProviderRoleHolding>> HoldingsAsync(DbConnection connection,
            IReadOnlyCollection<Guid> userIds, IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
            throw new NotSupportedException();

        // The dashboard's business list (API-40.1, ST-053 slice b0) is an integration test.
        public Task<IReadOnlyList<ProviderRoleHolding>> BusinessesWithRolesAsync(DbConnection connection,
            DbTransaction? transaction, Guid userId, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> OwnedAmongAsync(DbConnection connection,
            IReadOnlyCollection<Guid> businessIds, CancellationToken ct) => throw new NotSupportedException();
    }

    private static Task<bool> AllowsAsync(ProviderRole[] roles, ScopeCheck check, bool hasOwner = true) =>
        new ProviderScope(new FakeRoles(roles, hasOwner)).AllowsAsync(null!, null, check, CancellationToken.None);

    private static ScopeCheck Check(string permission, Guid? branchId = null, ScopedBusiness? business = null) =>
        new(Caller, business ?? Draft with { CreatedBy = null }, branchId, permission);

    [Theory]
    [InlineData(ProviderPermissions.BusinessProfileEdit)]
    [InlineData(ProviderPermissions.BranchProfileEdit)]
    public async Task An_owner_may_do_everything(string permission)
    {
        Assert.True(await AllowsAsync([new ProviderRole(ProviderRoleNames.Owner, null)], Check(permission, BranchId)));
    }

    [Fact]
    public async Task A_branch_manager_edits_only_their_own_branch()
    {
        ProviderRole[] manager = [new ProviderRole(ProviderRoleNames.BranchManager, BranchId)];

        Assert.True(await AllowsAsync(manager, Check(ProviderPermissions.BranchProfileEdit, BranchId)));
        Assert.False(await AllowsAsync(manager, Check(ProviderPermissions.BranchProfileEdit, OtherBranchId)));
        Assert.False(await AllowsAsync(manager, Check(ProviderPermissions.BranchProfileEdit)));
        Assert.False(await AllowsAsync(manager, Check(ProviderPermissions.BusinessProfileEdit, BranchId)));
        // 03 §2 ck_scope gives every BRANCH_MANAGER a branch; one without grants nothing.
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.BranchManager, null)],
            Check(ProviderPermissions.BranchProfileEdit, BranchId)));
    }

    [Theory]
    [InlineData(ProviderPermissions.BranchHoursEdit)]
    [InlineData(ProviderPermissions.BranchStatusSet)]
    public async Task Hours_and_live_status_go_to_owners_and_to_branch_managers_on_their_own_branch(
        string permission)
    {
        // ST-053 design §14, security review ST-053 S-1: each granted by name.
        ProviderRole[] manager = [new ProviderRole(ProviderRoleNames.BranchManager, BranchId)];

        Assert.True(await AllowsAsync([new ProviderRole(ProviderRoleNames.Owner, null)], Check(permission, BranchId)));
        Assert.True(await AllowsAsync(manager, Check(permission, BranchId)));
        Assert.False(await AllowsAsync(manager, Check(permission, OtherBranchId)));
        Assert.False(await AllowsAsync(manager, Check(permission)));
    }

    [Theory]
    [InlineData(ProviderPermissions.BranchHoursEdit)]
    [InlineData(ProviderPermissions.BranchStatusSet)]
    public async Task A_catalog_editor_gets_neither_hours_nor_live_status(string permission)
    {
        // S-1: not in R0; 01 §4.7's "if delegated" waits for API-40.16.
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.CatalogEditor, BranchId)],
            Check(permission, BranchId)));
    }

    [Theory]
    [InlineData("branch.staff.manage")]
    [InlineData("branch.hours")]
    [InlineData("branch.")]
    public async Task A_branch_manager_holds_no_branch_permission_it_isnt_named_for(string permission)
    {
        // S-1: never a prefix match on "branch."; only an OWNER holds what isn't named.
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.BranchManager, BranchId)],
            Check(permission, BranchId)));
    }

    private static Task<BranchVisibility> VisibleAsync(ProviderRole[] roles, bool hasOwner = true,
        ScopedBusiness? business = null) =>
        new ProviderScope(new FakeRoles(roles, hasOwner)).VisibleBranchesAsync(null!, Caller,
            business ?? Draft with { CreatedBy = null }, CancellationToken.None);

    [Fact]
    public async Task An_owner_lists_every_branch_and_a_branch_role_only_its_own()
    {
        // API-40.6b, security review ST-053 S-1.
        var owner = await VisibleAsync([new ProviderRole(ProviderRoleNames.Owner, null),
            new ProviderRole(ProviderRoleNames.BranchManager, BranchId)]);
        var staff = await VisibleAsync([new ProviderRole(ProviderRoleNames.BranchManager, BranchId),
            new ProviderRole(ProviderRoleNames.CatalogEditor, OtherBranchId),
            new ProviderRole(ProviderRoleNames.CatalogEditor, BranchId)]);

        Assert.Equal(BranchVisibility.All, owner);
        Assert.False(staff.IsAll);
        Assert.Equal([BranchId, OtherBranchId], staff.BranchIds);
        Assert.False(staff.IsNone);
    }

    [Fact]
    public async Task Anyone_without_a_branch_role_lists_nothing()
    {
        // 03 §2 ck_scope gives every branch role a branch; one without, or a role this check doesn't know, sees none.
        var unknownRole = await VisibleAsync([new ProviderRole("VIEWER", BranchId)]);
        var branchless = await VisibleAsync([new ProviderRole(ProviderRoleNames.BranchManager, null)]);
        var noRole = await VisibleAsync([]);

        Assert.All(new[] { unknownRole, branchless, noRole }, visibility => Assert.True(visibility.IsNone));
        Assert.False(BranchVisibility.All.IsNone);
    }

    [Fact]
    public async Task A_drafts_creator_lists_every_branch_until_someone_owns_it()
    {
        // S-1 and S-13: the creator rule of every other check.
        Assert.Equal(BranchVisibility.All, await VisibleAsync([], hasOwner: false, business: Draft));
        Assert.True((await VisibleAsync([], hasOwner: true, business: Draft)).IsNone);
        Assert.True((await VisibleAsync([], hasOwner: false,
            business: Draft with { VerificationStatus = "VERIFIED" })).IsNone);
        Assert.Equal([BranchId], (await VisibleAsync([new ProviderRole(ProviderRoleNames.BranchManager, BranchId)],
            hasOwner: true, business: Draft)).BranchIds);
    }

    [Fact]
    public async Task A_role_this_check_does_not_know_grants_nothing()
    {
        Assert.False(await AllowsAsync([new ProviderRole("VIEWER", BranchId)],
            Check(ProviderPermissions.CatalogOfferEdit, BranchId)));
    }

    [Fact]
    public async Task A_catalog_editor_cant_edit_a_branch()
    {
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.CatalogEditor, BranchId)],
            Check(ProviderPermissions.BranchProfileEdit, BranchId)));
    }

    [Fact]
    public async Task A_drafts_creator_may_edit_it_until_someone_owns_it_or_it_is_verified()
    {
        // API-40.6: once a claim is approved and an OWNER exists, the creator's access ends.
        var check = Check(ProviderPermissions.BusinessProfileEdit, business: Draft);

        Assert.True(await AllowsAsync([], check, hasOwner: false));
        Assert.False(await AllowsAsync([], check, hasOwner: true));
        Assert.False(await AllowsAsync([], check with { Business = Draft with { VerificationStatus = "VERIFIED" } },
            hasOwner: false));
        Assert.False(await AllowsAsync([], check with { Business = Draft with { CreatedBy = OtherBranchId } },
            hasOwner: false));
    }

    [Theory]
    [InlineData(ProviderPermissions.CatalogOfferEdit)]
    [InlineData(ProviderPermissions.CatalogStockConfirm)]
    public async Task Catalog_permissions_go_to_owners_and_to_branch_roles_on_their_own_branch(string permission)
    {
        // ST-060 design §10, security review S-2.
        Assert.True(await AllowsAsync([new ProviderRole(ProviderRoleNames.Owner, null)], Check(permission, BranchId)));
        foreach (var role in new[] { ProviderRoleNames.BranchManager, ProviderRoleNames.CatalogEditor })
        {
            ProviderRole[] held = [new ProviderRole(role, BranchId)];
            Assert.True(await AllowsAsync(held, Check(permission, BranchId)));
            Assert.False(await AllowsAsync(held, Check(permission, OtherBranchId)));
            Assert.False(await AllowsAsync(held, Check(permission)));
        }
    }

    [Fact]
    public async Task A_catalog_editor_holds_nothing_outside_the_catalog()
    {
        // S-2: no branch.* or business.*, so the branch and business endpoints stay 404 to them.
        ProviderRole[] editor = [new ProviderRole(ProviderRoleNames.CatalogEditor, BranchId)];

        Assert.False(await AllowsAsync(editor, Check(ProviderPermissions.BusinessProfileEdit, BranchId)));
        Assert.False(await AllowsAsync(editor, Check("catalog.import", BranchId)));
        Assert.False(await AllowsAsync([new ProviderRole(ProviderRoleNames.BranchManager, BranchId)],
            Check("catalog.import", BranchId)));
    }

    [Theory]
    [InlineData("VERIFIED", "DRAFT", "DRAFT")]
    [InlineData("REVOKED", "DRAFT", "DRAFT")]
    [InlineData("UNVERIFIED", "PUBLISHED", "DRAFT")]
    [InlineData("UNVERIFIED", "HIDDEN", "DRAFT")]
    [InlineData("UNVERIFIED", "DRAFT", "PUBLISHED")]
    public async Task A_creator_loses_every_permission_once_the_business_was_verified_or_public(
        string verification, string publication, string branchStatus)
    {
        // S-13 (HIGH): the creator rule holds only for a never-published draft that is neither VERIFIED nor
        // REVOKED, and never on a PUBLISHED branch (A-19), for branch and catalog permissions alike.
        var business = Draft with { VerificationStatus = verification, PublicationStatus = publication };
        foreach (var permission in new[]
                 {
                     ProviderPermissions.BusinessProfileEdit, ProviderPermissions.BranchProfileEdit,
                     ProviderPermissions.CatalogOfferEdit, ProviderPermissions.CatalogStockConfirm
                 })
            Assert.False(await AllowsAsync([],
                Check(permission, BranchId, business) with { BranchStatus = branchStatus }, hasOwner: false));
    }

    [Theory]
    [InlineData("UNVERIFIED")]
    [InlineData("PENDING")]
    [InlineData("REJECTED")]
    public async Task A_creator_of_an_open_draft_holds_the_catalog_permissions_as_its_creator(string verification)
    {
        var business = Draft with { VerificationStatus = verification };
        var scope = new ProviderScope(new FakeRoles([], hasOwner: false));

        var answer = await scope.CheckAsync(null!, null,
            Check(ProviderPermissions.CatalogOfferEdit, BranchId, business) with { BranchStatus = "DRAFT" },
            CancellationToken.None);
        var asOwner = await new ProviderScope(new FakeRoles([new ProviderRole(ProviderRoleNames.Owner, null)], true))
            .CheckAsync(null!, null, Check(ProviderPermissions.CatalogOfferEdit, BranchId, business),
                CancellationToken.None);

        Assert.Equal(new ScopeAnswer(true, true), answer);
        Assert.Equal(new ScopeAnswer(true, false), asOwner);
    }
}
