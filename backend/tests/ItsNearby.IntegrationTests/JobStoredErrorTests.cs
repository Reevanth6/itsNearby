using ItsNearby.Worker;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ARC-09.1 (security scan 2026-12-26): what a failed job leaves in the jobs, attempts and dead-letter tables is its
/// message as a log record would carry it, and no longer than a row should be. That it is what the runner stores is
/// in <see cref="JobRunnerTests"/> (a failed job's last error).
/// </summary>
public sealed class JobStoredErrorTests
{
    [Fact]
    public void A_phone_an_email_and_a_point_in_the_message_are_masked()
    {
        var failure = new InvalidOperationException(
            "No route to +919845012345 for me@example.com at 12.971599, 77.594566");

        Assert.Equal("No route to +91XXXXXX2345 for ***@example.com at 12.972,77.595",
            JobRunner.StoredErrorOf(failure));
    }

    [Fact]
    public void A_database_failure_keeps_its_code_and_none_of_the_rows_values()
    {
        var failure = new PostgresException("duplicate key value violates unique constraint", "ERROR", "ERROR",
            PostgresErrorCodes.UniqueViolation, detail: "Key (phone_e164)=(+919845012345) already exists.");

        var stored = JobRunner.StoredErrorOf(failure);

        Assert.Contains(PostgresErrorCodes.UniqueViolation, stored);
        Assert.DoesNotContain("9845012345", stored);
    }

    [Theory]
    [InlineData(999, 999)]
    [InlineData(1000, 1000)]
    [InlineData(1001, 1000)]
    [InlineData(50_000, 1000)]
    public void A_message_is_cut_to_a_thousand_characters(int length, int storedLength)
    {
        var stored = JobRunner.StoredErrorOf(new InvalidOperationException(new string('x', length)));

        Assert.Equal(storedLength, stored.Length);
        Assert.Equal(JobRunner.MaxStoredErrorLength, 1000);
    }
}
