using System.Net.Http.Json;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>A raised grievance: its id, number and the contact given.</summary>
internal sealed record RaisedGrievance(Guid Id, string TicketNumber);

/// <summary>ST-080 slice 2: the steps the staff grievance tests share.</summary>
internal sealed class GrievanceStaffSteps(ProviderApiTestHost host, PostgresFixture database)
{
    public const string Queue = "/v1/admin/grievances";

    public VerificationSteps Staff { get; } = new(host, database);

    public static string PathOf(RaisedGrievance grievance, string action = "") =>
        $"{Queue}/{grievance.Id}{(action.Length == 0 ? "" : "/" + action)}";

    /// <summary>A guest's grievance with an email and a phone, about a target when given.</summary>
    public async Task<RaisedGrievance> RaiseAsync(string category = "CONTENT", string? targetType = null,
        Guid? targetId = null, string? accessToken = null)
    {
        var created = await Grievances.RaiseAsync(host.Auth, new
        {
            category, targetType, targetId = targetId?.ToString(), description = Grievances.Description,
            contactEmail = "me@example.com", contactPhone = "9845012345"
        }, Guid.NewGuid().ToString(), accessToken: accessToken);
        var ticket = await Grievances.TicketOfAsync(created);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var id = await connection.QuerySingleAsync<Guid>(
            "SELECT id FROM support.grievances WHERE ticket_number = @ticket", new { ticket });
        return new RaisedGrievance(id, ticket);
    }

    /// <summary>The ticket as staff read it, and its version.</summary>
    public async Task<(JsonElement Ticket, int Version)> ReadAsync(string token, RaisedGrievance grievance)
    {
        var response = await host.Auth.SendSignedInAsync(HttpMethod.Get, PathOf(grievance), token);
        var ticket = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (ticket, ticket.GetProperty("summary").GetProperty("version").GetInt32());
    }

    /// <summary>An action with If-Match the version read, unless one is given, and an Idempotency-Key.</summary>
    public async Task<HttpResponseMessage> ActAsync(string token, RaisedGrievance grievance, string action,
        object? body = null, int? version = null)
    {
        var ifMatch = version ?? (await ReadAsync(token, grievance)).Version;
        return await host.Auth.SendSignedInAsync(HttpMethod.Post, PathOf(grievance, action), token, body ?? new { },
            new Dictionary<string, string>
            {
                ["If-Match"] = $"\"{ifMatch}\"", ["Idempotency-Key"] = Guid.NewGuid().ToString()
            });
    }

    public async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<T>(sql, parameters);
    }
}
