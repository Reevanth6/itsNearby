using System.Diagnostics;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The worker's ops commands run as deployed: the real worker program, its own service registrations and
/// configuration, against the test database. The command tests build their own services, so only this shows the
/// worker can make them (architect review of ST-052 slice 2b, 2026-12-15).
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
            start.Environment["DOTNET_ENVIRONMENT"] = "Development";
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output + await errors);
        }
        finally
        {
            contentRoot.Delete(recursive: true);
        }
    }
}
