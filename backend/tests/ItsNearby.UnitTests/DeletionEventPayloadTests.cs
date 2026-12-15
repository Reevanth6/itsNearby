using System.Text.Json;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.UnitTests;

/// <summary>
/// EVT-04 (03 §5: userId, requestId). Provider's ClaimantDeletion reads AccountDeletionRequested and AccountClosed
/// alike, as AccountDeletionRequestedPayload, so the two payloads must keep the same fields.
/// </summary>
public sealed class DeletionEventPayloadTests
{
    private static readonly JsonSerializerOptions OutboxJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public void An_account_closed_payload_reads_as_a_deletion_requested_one()
    {
        var closed = new AccountClosedPayload(Guid.CreateVersion7(), Guid.CreateVersion7());

        var read = JsonSerializer.Deserialize<AccountDeletionRequestedPayload>(
            JsonSerializer.Serialize(closed, OutboxJson), OutboxJson);

        Assert.Equal(new AccountDeletionRequestedPayload(closed.UserId, closed.RequestId), read);
    }

    [Fact]
    public void Both_deletion_payloads_carry_the_same_fields()
    {
        static string[] FieldsOf(object payload) => JsonDocument.Parse(JsonSerializer.Serialize(payload, OutboxJson))
            .RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray();

        Assert.Equal(["requestId", "userId"],
            FieldsOf(new AccountDeletionRequestedPayload(Guid.Empty, Guid.Empty)));
        Assert.Equal(["requestId", "userId"], FieldsOf(new AccountClosedPayload(Guid.Empty, Guid.Empty)));
    }
}
