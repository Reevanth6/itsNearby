using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>What the suspension tests share (ST-081, J04): staff's change by SQL, and the one refusal.</summary>
internal static class Suspensions
{
    public const string OfBusiness =
        """
        UPDATE provider.businesses SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE'
        WHERE id = @id
        """;

    public const string OfBranch = "UPDATE provider.branches SET status = 'SUSPENDED' WHERE id = @id";

    /// <summary>Each answer, by the name of its write, is the refusal in design §4.1's words.</summary>
    public static async Task AssertRefusedAsync(Dictionary<string, HttpResponseMessage> answers)
    {
        foreach (var (write, answer) in answers)
        {
            var problem = await ProviderApiTestHost.JsonAsync(answer);
            Assert.Equal((write, HttpStatusCode.UnprocessableEntity, "invalid_state_transition",
                    "This business is suspended. Contact support."),
                (write, answer.StatusCode, problem.GetProperty("code").GetString(),
                    problem.GetProperty("detail").GetString()));
        }
    }
}
