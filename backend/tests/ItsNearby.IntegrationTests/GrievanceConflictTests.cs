using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// OPS-01, J10, security S-9 (ST-080 slice 2): staff never handle a grievance about themselves or about a business,
/// branch or file of a business they hold a role on; a grievance about a staff member's account or privacy is for a
/// platform admin.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class GrievanceConflictTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Theory]
    [InlineData("BUSINESS")]
    [InlineData("BRANCH")]
    [InlineData("MEDIA")]
    public async Task A_staff_member_with_a_role_on_the_business_cannot_handle_it(string targetType)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var owner = await steps.Staff.StaffAsync();
        var colleague = await steps.Staff.StaffAsync();
        await steps.Staff.GrantBusinessRoleAsync(owner.UserId, Guid.Parse(MainBusiness));
        var grievance = await steps.RaiseAsync(targetType: targetType, targetId: await TargetOfAsync(steps,
            targetType));

        var read = await host.Auth.SendSignedInAsync(HttpMethod.Get, GrievanceStaffSteps.PathOf(grievance),
            owner.Token);
        var assignToOwner = await steps.ActAsync(colleague.Token, grievance, "assign",
            new { assigneeId = owner.UserId });
        var byColleague = await steps.ActAsync(colleague.Token, grievance, "acknowledge");

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, assignToOwner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byColleague.StatusCode);
    }

    [Fact]
    public async Task A_grievance_about_a_staff_member_is_not_theirs_and_about_their_account_is_for_an_admin()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var named = await steps.Staff.StaffAsync();
        var moderator = await steps.Staff.StaffAsync();
        var admin = await steps.Staff.AdminAsync();
        var customer = await steps.Staff.NewUserIdAsync();
        var aboutAccount = await steps.RaiseAsync("ACCOUNT", "USER", named.UserId);
        var aboutCustomer = await steps.RaiseAsync("PRIVACY", "USER", customer);
        var aboutContent = await steps.RaiseAsync("CONTENT", "USER", named.UserId);

        var byNamed = await steps.ActAsync(named.Token, aboutContent, "acknowledge", version: 1);
        var byModerator = await steps.ActAsync(moderator.Token, aboutAccount, "acknowledge", version: 1);
        var byAdmin = await steps.ActAsync(admin.Token, aboutAccount, "acknowledge");
        var customerCase = await steps.ActAsync(moderator.Token, aboutCustomer, "acknowledge");
        var contentCase = await steps.ActAsync(moderator.Token, aboutContent, "acknowledge");

        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byNamed));
        Assert.Equal(HttpStatusCode.Forbidden, byModerator.StatusCode);
        Assert.Equal("forbidden", await AuthTestHost.ErrorCodeOf(byModerator));
        Assert.Equal(HttpStatusCode.OK, byAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, customerCase.StatusCode);
        Assert.Equal(HttpStatusCode.OK, contentCase.StatusCode);
    }

    [Fact]
    public async Task A_staff_members_own_account_grievance_with_no_target_is_for_an_admin()
    {
        // C-7: raised by a moderator while signed in, about their own account, with no target.
        await using var host = new ProviderApiTestHost(database);
        var steps = new GrievanceStaffSteps(host, database);
        var raiser = await steps.Staff.StaffAsync();
        var peer = await steps.Staff.StaffAsync();
        var admin = await steps.Staff.AdminAsync();
        var ownAccount = await steps.RaiseAsync("ACCOUNT", accessToken: raiser.Token);
        var ownContent = await steps.RaiseAsync("CONTENT", accessToken: raiser.Token);

        var byPeer = await steps.ActAsync(peer.Token, ownAccount, "acknowledge", version: 1);
        var byAdmin = await steps.ActAsync(admin.Token, ownAccount, "acknowledge");
        var contentByPeer = await steps.ActAsync(peer.Token, ownContent, "acknowledge");

        Assert.Equal(HttpStatusCode.Forbidden, byPeer.StatusCode);
        Assert.Equal("forbidden", await AuthTestHost.ErrorCodeOf(byPeer));
        Assert.Equal(HttpStatusCode.OK, byAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, contentByPeer.StatusCode);
    }

    private static async Task<Guid> TargetOfAsync(GrievanceStaffSteps steps, string targetType)
    {
        if (targetType == "BUSINESS") return Guid.Parse(MainBusiness);
        if (targetType == "BRANCH") return Guid.Parse(Storefront);
        var mediaId = Guid.CreateVersion7();
        await steps.ScalarAsync<int>("""
            INSERT INTO media.media_assets (id, owner_type, owner_business_id, purpose, original_object_key, bucket,
                mime_type, size_bytes, rights)
            VALUES (@mediaId, 'BUSINESS', @business::uuid, 'BRANCH_IMAGE', 'test/key', 'PRIVATE', 'image/jpeg', 1,
                'OWNER_ATTESTED')
            RETURNING 1
            """, new { mediaId, business = MainBusiness });
        return mediaId;
    }
}
