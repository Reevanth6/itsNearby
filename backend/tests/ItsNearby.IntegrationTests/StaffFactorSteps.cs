using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-091 steps for tests: a staff member's factor, enrolled for real or set up directly.</summary>
internal static class StaffFactorSteps
{
    public const string Enrol = "/v1/admin/auth/totp/enrolment";
    public const string Confirm = "/v1/admin/auth/totp/enrolment/confirm";
    public const string Verify = "/v1/admin/auth/totp/verify";

    /// <summary>
    /// For tests about something else: an ACTIVE factor and every live session of the user verified now, as if the
    /// staff member had enrolled and typed a code. The secret is never read on this path.
    /// </summary>
    public static async Task VerifiedAsync(NpgsqlDataSource dataSource, Guid userId, DateTimeOffset now)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO identity.staff_factors (id, user_id, kind, status, secret_ciphertext, key_version, confirmed_at)
            VALUES (@id, @userId, 'TOTP', 'ACTIVE', '\x00'::bytea, 1, @now)
            ON CONFLICT DO NOTHING;
            UPDATE identity.sessions SET staff_verified_at = @now, staff_seen_at = @now
            WHERE user_id = @userId AND revoked_at IS NULL;
            """, new { id = Guid.CreateVersion7(), userId, now = now.UtcDateTime });
    }

    /// <summary>The ops command, run against the API host's database as the worker would run it.</summary>
    public static Task<StaffFactorCommandResult> RunCommandAsync(AuthTestHost host, string verb, Guid userId,
        bool isForced = false)
    {
        var services = host.Services;
        var commands = new StaffFactorCommands(services.GetRequiredService<IDbConnectionFactory>(),
            services.GetRequiredService<SecretHasher>(), TestAudit.Log,
            new StaffFactorCommandDependencies(host.Clock, new UuidV7Generator(),
                services.GetRequiredService<StaffFactorOptions>()));
        return commands.RunAsync(new StaffFactorCommand(verb, userId, "INTEGRATION_TEST", isForced),
            CancellationToken.None);
    }

    /// <summary>The whole enrolment (API-90.22 and 90.23): issue a code, enrol with step-up, confirm a code.</summary>
    public static async Task<string> EnrolAsync(AuthTestHost host, string phone, string accessToken, Guid userId)
    {
        var issued = await RunCommandAsync(host, StaffFactorVerbs.Issue, userId);
        var secret = await StartEnrolmentAsync(host, phone, accessToken, issued.EnrolmentCode!);
        var confirmed = await host.SendSignedInAsync(HttpMethod.Post, Confirm, accessToken,
            new { code = CodeNow(host, secret) });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        return secret;
    }

    /// <summary>API-90.22: returns the secret shown once.</summary>
    public static async Task<string> StartEnrolmentAsync(AuthTestHost host, string phone, string accessToken,
        string enrolmentCode)
    {
        var response = await StartEnrolmentResponseAsync(host, phone, accessToken, enrolmentCode);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("secret").GetString()!;
    }

    public static async Task<HttpResponseMessage> StartEnrolmentResponseAsync(AuthTestHost host, string phone,
        string accessToken, string enrolmentCode)
    {
        var stepUp = await host.GrantStepUpAsync(phone, accessToken, "ADMIN_ACTION");
        return await host.SendSignedInAsync(HttpMethod.Post, Enrol, accessToken, new { enrolmentCode },
            new Dictionary<string, string> { [MeEndpoints.StepUpTokenHeader] = stepUp });
    }

    public static Task<HttpResponseMessage> VerifyAsync(AuthTestHost host, string accessToken, string code) =>
        host.SendSignedInAsync(HttpMethod.Post, Verify, accessToken, new { code });

    public static string CodeNow(AuthTestHost host, string secret) =>
        Totp.CodeAt(FromBase32(secret), Totp.StepAt(host.Clock.UtcNow));

    /// <summary>What an authenticator app does with the key it is shown (RFC 4648 base32, no padding).</summary>
    public static byte[] FromBase32(string text)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0, bitCount = 0;
        foreach (var letter in text)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(letter);
            bitCount += 5;
            if (bitCount < 8) continue;
            bytes.Add((byte)(buffer >> (bitCount - 8)));
            bitCount -= 8;
        }
        return [.. bytes];
    }

    public static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();
}
