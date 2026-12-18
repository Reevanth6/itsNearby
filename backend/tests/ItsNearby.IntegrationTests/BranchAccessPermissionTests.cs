using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a1 (design §14, architect F7, security review ST-053 S-1): <see cref="BranchAccess"/> checks the
/// permission its endpoint names, on the unlocked read and again under the locks, so the two can't disagree. The
/// hours and live-status endpoints (slice a2) will pass <c>branch.hours.edit</c> and <c>branch.status.set</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchAccessPermissionTests(PostgresFixture database) : ProviderDashboardTestBase(database)
{
    [Fact]
    public async Task The_read_and_the_lock_check_the_permission_they_are_given()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);
        var access = host.Auth.Services.GetRequiredService<BranchAccess>();

        foreach (var permission in new[] { ProviderPermissions.BranchHoursEdit, ProviderPermissions.BranchStatusSet })
        {
            Assert.True(await MayReadAsync(access, manager.UserId, ready.BranchId, permission));
            Assert.True(await MayLockAsync(access, manager.UserId, ready, permission));
            Assert.False(await MayReadAsync(access, editor.UserId, ready.BranchId, permission));
            Assert.False(await MayLockAsync(access, editor.UserId, ready, permission));
        }
        // A permission the editor holds and branch.profile.edit doesn't imply: the endpoint's own is the one checked.
        Assert.True(await MayReadAsync(access, editor.UserId, ready.BranchId, ProviderPermissions.CatalogOfferEdit));
        Assert.True(await MayLockAsync(access, editor.UserId, ready, ProviderPermissions.CatalogOfferEdit));
        Assert.False(await MayReadAsync(access, editor.UserId, ready.BranchId, ProviderPermissions.BranchProfileEdit));
        Assert.False(await MayReadAsync(access, manager.UserId, ready.BranchId,
            ProviderPermissions.BusinessProfileEdit));
        Assert.False(await MayLockAsync(access, manager.UserId, ready, ProviderPermissions.BusinessProfileEdit));
    }

    private async Task<bool> MayReadAsync(BranchAccess access, Guid caller, Guid branchId, string permission)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await access.ReadAllowedAsync(connection, caller, branchId, permission, CancellationToken.None)
            is not null;
    }

    private async Task<bool> MayLockAsync(BranchAccess access, Guid caller, ReadyBranch ready, string permission)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var write = new BranchVersionedWrite(caller, ready.BranchId, ready.Branch.GetProperty("version").GetInt32());
        var locked = await access.LockAsync(connection, transaction,
            BranchLockRequest.Shared(write, ready.BusinessId, permission), CancellationToken.None);
        await transaction.RollbackAsync();
        return locked.IsSuccess;
    }
}
