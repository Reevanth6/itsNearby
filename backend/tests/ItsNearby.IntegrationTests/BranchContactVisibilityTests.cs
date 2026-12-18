using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2, security review ST-053 S-3 (ST-041 S-5): a branch's email reaches the public profile (API-21.1)
/// only when the owner sent it as public; the numbers are always public (PROV-05).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchContactVisibilityTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    private const string Email = "meera@example.com";

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task An_email_is_on_the_public_profile_only_when_sent_as_public(bool? isPublic, bool isShown)
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var reader = await host.SignInAsync();

        await PutOkAsync(host, ready.Owner.Token, ready.Branch, "contacts", new
        {
            contacts = new object[]
            {
                new { kind = "PHONE", value = Mobile, isPrimary = true },
                new { kind = "EMAIL", value = Email, isPrimary = true, isPublic }
            }
        });
        var profile = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, $"/v1/branches/{ready.BranchId}", reader));
        var saved = await ReadAsync(host, ready.Owner.Token, ready.BranchId);

        var shown = profile.GetProperty("contacts").EnumerateArray()
            .Select(contact => contact.GetProperty("value").GetString()).ToList();
        Assert.Equal(isShown ? [Mobile, Email] : [Mobile], shown.Order(StringComparer.Ordinal));
        Assert.Equal(isShown, saved.GetProperty("contacts").EnumerateArray()
            .Single(contact => contact.GetProperty("kind").GetString() == "EMAIL").GetProperty("isPublic")
            .GetBoolean());
    }

    [Fact]
    public async Task A_phone_sent_as_private_is_refused_and_the_contacts_stay()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);

        var response = await PutAsync(host, ready.Owner.Token, ready.Branch, "contacts", new
        {
            contacts = new[] { new { kind = "PHONE", value = "+919876543299", isPrimary = true, isPublic = false } }
        });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        var contacts = (await ReadAsync(host, ready.Owner.Token, ready.BranchId)).GetProperty("contacts");
        Assert.Equal(Mobile, Assert.Single(contacts.EnumerateArray()).GetProperty("value").GetString());
        Assert.Equal(JsonValueKind.True, contacts[0].GetProperty("isPublic").ValueKind);
    }
}
