using System.Diagnostics;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The worker's ops commands run as deployed: the real worker program, its own service registrations and
/// configuration, against the test database. The command tests build their own services, so only this shows the
/// worker can make them (architect review of ST-052 slice 2b, 2026-12-15). In Development the host validates every
/// registration as it builds, so a job handler the worker can't make (the scan's storefront points, ST-052 slice 4)
/// fails these tests too.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class WorkerOpsCommandTests(PostgresFixture database)
{
    [Fact]
    public async Task The_worker_grants_a_staff_role_and_issues_a_staff_factor_code()
    {
        await using var host = new AuthTestHost(database);
        var userId = StaffFactorSteps.UserIdOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        var granted = await RunWorkerAsync("staff-role", "grant", userId.ToString(), "MODERATOR", "NEW_MODERATOR");
        var issued = await RunWorkerAsync("staff-factor", "issue", userId.ToString(), "NEW_STAFF");

        Assert.True(granted.ExitCode == 0, granted.Output);
        Assert.True(issued.ExitCode == 0, issued.Output);
        Assert.Contains("Enrolment code (valid once): ", issued.Output);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("""
            SELECT count(*) FROM identity.role_assignments
            WHERE user_id = @userId AND role = 'MODERATOR' AND status = 'ACTIVE'
              AND business_id IS NULL AND branch_id IS NULL
            """, new { userId }));
        Assert.Equal("{\"role\": \"MODERATOR\"}", await connection.ExecuteScalarAsync<string>(
            "SELECT diff::text FROM admin.audit_events WHERE action = 'ROLE_GRANTED' AND target_id = @userId",
            new { userId }));
    }

    [Fact]
    public async Task The_worker_reads_a_map_file_and_says_what_it_would_change()
    {
        // ST-083: with Taxonomy's catalog, which the worker has for this command alone. It stores nothing.
        var folder = Directory.CreateTempSubdirectory("worker-map-");
        try
        {
            var path = Path.Combine(folder.FullName, "places.json");
            await File.WriteAllTextAsync(path, """
                {"osm3s":{"timestamp_osm_base":"2027-01-01T05:31:37Z"},"elements":[
                 {"type":"node","id":1,"lat":12.9352,"lon":77.6245,"timestamp":"2026-05-01T10:00:00Z",
                  "tags":{"shop":"bakery","name":"Tulsi Vana Bakes"}}]}
                """);

            var read = await RunWorkerAsync("starter-listings", "read", path);

            Assert.True(read.ExitCode == 0, read.Output);
            Assert.Contains("New: 1. Changed: 0.", read.Output);
            Assert.Contains("Nothing is stored.", read.Output);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private async Task<(int ExitCode, string Output)> RunWorkerAsync(params string[] args)
    {
        var contentRoot = Directory.CreateTempSubdirectory("worker-ops-");
        try
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, "worker-appsettings.json"),
                Path.Combine(contentRoot.FullName, "appsettings.json"));
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = contentRoot.FullName, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ItsNearby.Worker.dll"));
            foreach (var arg in args) start.ArgumentList.Add(arg);
            start.Environment["ConnectionStrings__Postgres"] = database.ConnectionString;
            start.Environment["Security__OtpPepper"] = DatabaseApiFactory.TestOtpPepper;
            start.Environment["Security__FieldEncryption__CurrentKeyVersion"] = "1";
            start.Environment["Security__FieldEncryption__Keys__1"] = DatabaseApiFactory.TestFieldKey;
            start.Environment["DOTNET_ENVIRONMENT"] = "Development";
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                // Don't leave a worker connected to the shared test database, or holding the folder open.
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                Assert.Fail($"The worker didn't finish in a minute: {await output}{await errors}");
            }
            return (process.ExitCode, await output + await errors);
        }
        finally
        {
            contentRoot.Delete(recursive: true);
        }
    }
}
