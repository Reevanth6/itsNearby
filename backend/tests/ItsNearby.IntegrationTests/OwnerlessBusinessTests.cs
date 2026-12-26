using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-032 (design §2, §3): when the last owner of a verified business deletes their account, the business is
/// UNMANAGED, once, whatever else happens at the same moment; and it never loses an owner it still has.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OwnerlessBusinessTests(PostgresFixture database) : OwnerlessBusinessTestBase(database)
{
    private const string Managed = "VERIFIED MANAGED PUBLISHED ACTIVE";
    private const string Ownerless = "REVOKED UNMANAGED PUBLISHED ACTIVE";

    [Fact]
    public async Task A_sole_owners_deleted_account_leaves_the_shop_listed_as_unmanaged()
    {
        // ID-05.2, D036, DEC-089 item 1: still found, without the badge; its operational state is unchanged.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var before = await PublicProfileAsync(host, shop.BranchId);

        await LeaveAsync(shop.Owner.UserId);

        var after = await PublicProfileAsync(host, shop.BranchId);
        Assert.Equal((true, "MANAGED"), (before.GetProperty("isVerifiedProvider").GetBoolean(),
            before.GetProperty("managementStatus").GetString()));
        Assert.Equal((false, "UNMANAGED", "ACTIVE"), (after.GetProperty("isVerifiedProvider").GetBoolean(),
            after.GetProperty("managementStatus").GetString(), after.GetProperty("operationalStatus").GetString()));
        Assert.True(after.TryGetProperty("staleDataNotice", out _));
        // BUG-035: a guest isn't asked to sign in for a number that is gone.
        Assert.Equal((true, false), (before.GetProperty("hasPhone").GetBoolean(),
            after.GetProperty("hasPhone").GetBoolean()));
        Assert.Equal(Ownerless, await StateAsync(shop.BusinessId));
        // "Previously verified": the date it was verified on stays, and S-9's cut-off is the moment it lost its owner.
        Assert.True(await ScalarAsync<bool>("""
            SELECT verified_at < now() - interval '8 days' AND management_changed_at > now() - interval '5 minutes'
            FROM provider.businesses WHERE id = @id
            """, shop.BusinessId));
    }

    [Fact]
    public async Task It_is_recorded_once_with_the_statuses_and_counts_and_never_a_value()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var closed = await CloseAccountAsync(shop.Owner.UserId);

        await DeliverAsync(Consumer(), closed);
        await DeliverAsync(Consumer(), closed);

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(["MANAGEMENT MANAGED UNMANAGED ACCOUNT_DELETED", "VERIFICATION VERIFIED REVOKED ACCOUNT_DELETED"],
            await connection.QueryAsync<string>("""
                SELECT concat_ws(' ', dimension, from_status, to_status, reason_code)
                FROM provider.business_status_history
                WHERE business_id = @BusinessId AND reason_code = 'ACCOUNT_DELETED'
                ORDER BY dimension
                """, new { shop.BusinessId }));
        var audit = await connection.QuerySingleAsync<(string Category, string ActorType, Guid ActorId, string Reason,
            string Diff)>("""
            SELECT category, actor_type, actor_id, reason_code, diff::text FROM admin.audit_events
            WHERE target_id = @BusinessId AND action = 'BUSINESS_UNMANAGED'
            """, new { shop.BusinessId });
        Assert.Equal(("OWNERSHIP", "SERVICE", shop.Owner.UserId, "ACCOUNT_DELETED"),
            (audit.Category, audit.ActorType, audit.ActorId, audit.Reason));
        Assert.Contains("\"contactCount\": 1", audit.Diff);
        Assert.Contains("\"to\": \"UNMANAGED\"", audit.Diff);
        Assert.Contains("\"verificationTo\": \"REVOKED\"", audit.Diff);
        Assert.Equal(1, await UnmanagedEventsAsync(shop.BusinessId));
        var sent = await StoredEventAsync("BusinessManagementChanged", shop.BusinessId);
        Assert.Equal(("Business", closed.CorrelationId), (sent.AggregateType, sent.CorrelationId));
        Assert.Contains("\"to\": \"UNMANAGED\"", sent.PayloadJson);
        Assert.Contains("\"reasonCode\": \"ACCOUNT_DELETED\"", sent.PayloadJson);
        Assert.DoesNotContain(shop.Owner.UserId.ToString(), sent.PayloadJson);
    }

    [Fact]
    public async Task One_of_two_owners_leaving_changes_nothing_and_the_last_one_does()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var partner = await host.SignInAsUserAsync();
        await GrantAsync(partner.UserId, "OWNER", shop.BusinessId.ToString(), null);

        await LeaveAsync(shop.Owner.UserId);
        var withPartner = await StateAsync(shop.BusinessId);
        await LeaveAsync(partner.UserId);

        Assert.Equal((Managed, Ownerless), (withPartner, await StateAsync(shop.BusinessId)));
    }

    [Fact]
    public async Task Two_owners_leaving_at_once_unmanage_it_once()
    {
        // CS-48: the second waits for the first's locks, then finds the business UNMANAGED.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var partner = await host.SignInAsUserAsync();
        await GrantAsync(partner.UserId, "OWNER", shop.BusinessId.ToString(), null);
        var closings = new[] { await CloseAccountAsync(shop.Owner.UserId), await CloseAccountAsync(partner.UserId) };
        await using var gate = await Database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await ProviderLocks.LockBusinessAsync(gate, held, shop.BusinessId, CancellationToken.None);

        var deliveries = closings.Select(closed => DeliverAsync(Consumer(), closed)).ToArray();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, gate.ProcessID, waiting: 2));
        await held.CommitAsync();
        await Task.WhenAll(deliveries);

        Assert.Equal(Ownerless, await StateAsync(shop.BusinessId));
        Assert.Equal(1, await UnmanagedEventsAsync(shop.BusinessId));
    }

    [Fact]
    public async Task An_approval_whose_role_was_never_given_leaves_no_verified_business_without_an_owner()
    {
        // OwnerRoleGrant skips an account that is no longer ACTIVE, so no role row names the business.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var claimant = await host.SignInAsUserAsync();
        await ExecuteAsync("DELETE FROM identity.role_assignments WHERE business_id = @id", shop.BusinessId);
        await ClaimRowAsync(shop.BusinessId, claimant.UserId, "APPROVED");

        await LeaveAsync(claimant.UserId);

        Assert.Equal(Ownerless, await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task An_approval_that_commits_while_the_account_closes_is_seen()
    {
        // Design §3: the decision holds the business lock, and the consumer reads the claim again under it.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var claimant = await host.SignInAsUserAsync();
        await ExecuteAsync("""
            DELETE FROM identity.role_assignments WHERE business_id = @id;
            UPDATE provider.businesses SET verification_status = 'UNVERIFIED', management_status = 'UNMANAGED'
            WHERE id = @id;
            """, shop.BusinessId);
        var claimId = await ClaimRowAsync(shop.BusinessId, claimant.UserId, "IN_REVIEW");
        var closed = await CloseAccountAsync(claimant.UserId);
        await using var decision = await Database.DataSource.OpenConnectionAsync();
        await using var deciding = await decision.BeginTransactionAsync();
        await ProviderLocks.LockBusinessAsync(decision, deciding, shop.BusinessId, CancellationToken.None);

        var delivery = DeliverAsync(Consumer(), closed);
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, decision.ProcessID));
        await decision.ExecuteAsync("""
            UPDATE provider.claims SET status = 'APPROVED' WHERE id = @claimId;
            UPDATE provider.businesses SET verification_status = 'VERIFIED', management_status = 'MANAGED'
            WHERE id = @BusinessId;
            """, new { claimId, shop.BusinessId }, deciding);
        await deciding.CommitAsync();
        await delivery;

        Assert.Equal(Ownerless, await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_late_event_never_takes_the_shop_from_an_approved_claimant_whose_role_is_on_its_way()
    {
        // S-7, A-7: between a reclaim's approval and OwnerRoleGrant nobody holds the role yet.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var closed = await CloseAccountAsync(shop.Owner.UserId);
        var newOwner = await host.SignInAsUserAsync();
        await ClaimRowAsync(shop.BusinessId, newOwner.UserId, "APPROVED");

        await DeliverAsync(Consumer(), closed);

        Assert.Equal(Managed, await StateAsync(shop.BusinessId));
        Assert.Equal(0, await UnmanagedEventsAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_former_owner_who_handed_the_shop_on_doesnt_keep_it_managed()
    {
        // Their approved claim stays, and so does their ended role: no grant is on its way for them.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var former = await host.SignInAsUserAsync();
        await ClaimRowAsync(shop.BusinessId, former.UserId, "APPROVED");
        await GrantAsync(former.UserId, "OWNER", shop.BusinessId.ToString(), null);
        await ExecuteAsync("""
            UPDATE identity.role_assignments SET status = 'REVOKED', revoke_reason = 'TRANSFERRED' WHERE user_id = @id
            """, former.UserId);

        await LeaveAsync(shop.Owner.UserId);

        Assert.Equal(Ownerless, await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_closing_account_that_never_owned_the_shop_changes_nothing()
    {
        // A refused claim doesn't make a candidate, and an open one never makes its claimant an owner.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var claimant = await host.SignInAsUserAsync();
        await ClaimRowAsync(shop.BusinessId, claimant.UserId, "SUBMITTED");
        await ExecuteAsync("DELETE FROM identity.role_assignments WHERE business_id = @id", shop.BusinessId);

        await DeliverAsync(Consumer(), await CloseAccountAsync(claimant.UserId));

        Assert.Equal(Managed, await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_change_that_commits_while_it_waits_for_the_row_is_seen()
    {
        // The first read takes no row lock (A-6), so the row is read again once it is held.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var closed = await CloseAccountAsync(shop.Owner.UserId);
        await using var other = await Database.DataSource.OpenConnectionAsync();
        await using var archiving = await other.BeginTransactionAsync();
        await other.ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @BusinessId",
            new { shop.BusinessId }, archiving);

        var delivery = DeliverAsync(Consumer(), closed);
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, other.ProcessID));
        await archiving.CommitAsync();
        await delivery;

        Assert.Equal(Managed, await StateAsync(shop.BusinessId));
        Assert.Equal(0, await UnmanagedEventsAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_public_branch_without_a_publish_date_stays_public()
    {
        // A shop we seeded has none, so "never published" goes by the branch's status (SM-04).
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await ExecuteAsync("UPDATE provider.branches SET published_at = NULL WHERE id = @id", shop.BranchId);

        await LeaveAsync(shop.Owner.UserId);

        Assert.Equal("UNMANAGED", (await PublicProfileAsync(host, shop.BranchId)).GetProperty("managementStatus")
            .GetString());
        Assert.True(await ScalarAsync<bool>("SELECT public_point IS NOT NULL FROM provider.branches WHERE id = @id",
            shop.BranchId));
    }

    [Fact]
    public async Task A_suspended_shop_stays_suspended()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await ExecuteAsync("""
            UPDATE provider.businesses
            SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE', suspension_reason = 'FRAUD'
            WHERE id = @id
            """, shop.BusinessId);

        await LeaveAsync(shop.Owner.UserId);

        Assert.Equal("REVOKED UNMANAGED PUBLISHED SUSPENDED", await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_verified_business_that_was_never_published_is_archived()
    {
        // Nothing of it is public, so nobody could find it to claim it (design §2).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'MANAGED' WHERE id = @id",
            ready.BusinessId);

        await LeaveAsync(ready.Owner.UserId);

        Assert.Equal("REVOKED UNMANAGED ARCHIVED ACTIVE", await StateAsync(ready.BusinessId));
        Assert.Equal("ARCHIVED 0 0", await ScalarAsync<string>("""
            SELECT concat_ws(' ', status,
              (SELECT count(*) FROM provider.branch_contacts WHERE branch_id = branch.id),
              (SELECT count(*) FROM provider.branch_private_addresses WHERE branch_id = branch.id))
            FROM provider.branches branch WHERE id = @id
            """, ready.BranchId));
        Assert.Contains("BUSINESS_ARCHIVED OWNERSHIP SERVICE",
            await TestAudit.RowsAboutAsync(Database.DataSource, ready.BusinessId.ToString()));
        Assert.Contains("BRANCH_ARCHIVED OWNERSHIP SERVICE",
            await TestAudit.RowsAboutAsync(Database.DataSource, ready.BranchId.ToString()));
    }

    [Fact]
    public void The_worker_runs_both_consumers_and_only_for_their_own_event()
    {
        // Built as the worker builds them (Host.Worker's Program): its own services, then the modules'.
        var services = new ServiceCollection().AddSingleton<IIdGenerator, UuidV7Generator>()
            .AddSingleton<IClock, SystemClock>().AddSingleton<OutboxWriter>().AddSingleton<JobScheduler>()
            .AddSingleton(TestAudit.Log);
        ProviderModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        IdentityModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        using var worker = services.BuildServiceProvider();
        var consumers = worker.GetServices<IEventConsumer>().ToList();
        var businesses = Assert.Single(consumers.OfType<OwnerlessBusinesses>());
        var roles = Assert.Single(consumers.OfType<StaffRolesOfOwnerlessBusiness>());

        Assert.Equal((OwnerlessBusinesses.Name, Jobs.DefaultQueue), (businesses.ConsumerName, businesses.Queue));
        // At AccountDeletionRequested the roles may still stand, so it waits for AccountClosed.
        Assert.Equal([IdentityEvents.AccountClosed], businesses.EventTypes);
        Assert.Equal((StaffRolesOfOwnerlessBusiness.Name, Jobs.DefaultQueue), (roles.ConsumerName, roles.Queue));
        Assert.Equal([ProviderEvents.BusinessManagementChanged], roles.EventTypes);
    }

    [Fact]
    public async Task An_event_without_a_user_is_refused()
    {
        var empty = new IntegrationEvent(Guid.CreateVersion7(), IdentityEvents.AccountClosed, 1, "User",
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.CreateVersion7(), null, null, "null");

        await Assert.ThrowsAsync<InvalidOperationException>(() => DeliverAsync(Consumer(), empty));
    }
}
