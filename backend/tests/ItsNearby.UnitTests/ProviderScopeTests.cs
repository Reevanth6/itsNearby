using System.Data.Common;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-051: the 03 §4.5 permission check (design §3, §13; security review ST-051 S-5).</summary>
public sealed class ProviderScopeTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid BranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid OtherBranchId = Guid.Parse("00000000-0000-0000-0000-0000000000c2");
    private static readonly ScopedBusiness Draft = new(Guid.Parse("00000000-0000-0000-0000-0000000000b1"), Caller,
        "UNVERIFIED");

    private sealed class FakeRoles(IReadOnlyList<ProviderRole> roles, bool hasOwner) : IProviderRoles
    {
        public Task<IReadOnlyList<ProviderRole>> RolesOnAsync(DbConnection connection,
            DbTransaction? transaction, Guid userId, Guid businessId, CancellationToken ct) =>
            Task.FromResult(roles);

        public Task<bool> HasOwnerAsync(DbConnection connection, DbTransaction? transaction, Guid businessId,
            CancellationToken ct) => Task.FromResult(hasOwner);

        // MayLocateBranchesAsync reads drafts from the database, so its tests are integration tests.
        public Task<bool> HoldsLocationRoleAsync(DbConnection connection, Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> AnyWithoutOwnerAsync(DbConnection connection, IReadOnlyCollection<Guid> businessIds,
            CancellationToken ct) => throw new NotSupportedException();

        // The staff lists' role read (ST-051 slice 5) is an integration test.
        public Task<IReadOnlyList<ProviderRoleHolding>> HoldingsAsync(DbConnection connection,
            IReadOnlyCollection<Guid> userIds, IReadOnlyCollection<Guid> businessIds, CancellationToken ct) =>
            throw new NotSupportedException();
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
}
