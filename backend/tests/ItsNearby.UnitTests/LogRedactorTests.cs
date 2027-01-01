using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-082 slice 1 (design §11, security review S-2, S-3): every pattern of the log redactor, in every spelling the
/// detector refuses, and ordinary text it must leave alone (lessons: try other spellings; a mask changes only what it
/// matches).
/// </summary>
public sealed class LogRedactorTests
{
    [Theory]
    [InlineData("call +91 98450 12345 now", "call +91XXXXXX2345 now")]
    [InlineData("+919845012345", "+91XXXXXX2345")]
    [InlineData("098450 12345", "+91XXXXXX2345")]
    [InlineData("9845012345", "+91XXXXXX2345")]
    [InlineData("91-98450-12345", "+91XXXXXX2345")]
    [InlineData("0091 98450 12345", "+91XXXXXX2345")]
    [InlineData("೯೮೪೫೦೧೨೩೪೫", "+91XXXXXX2345")]
    [InlineData("९८४५०१२३४५", "+91XXXXXX2345")]
    [InlineData("９８４５０１２３４５", "+91XXXXXX2345")]
    [InlineData("＋９１ ９８４５０ １２３４５", "+91XXXXXX2345")]
    [InlineData("\t9845012345\n", "\t+91XXXXXX2345\n")]
    [InlineData("landline 080 2345 6789", "landline +91XXXXXX6789")]
    [InlineData("ref 1234 9845012345", "ref 1234 +91XXXXXX2345")]
    [InlineData("two 9845012345 9845012346", "two +91XXXXXX2345 +91XXXXXX2346")]
    public void A_phone_number_in_any_spelling_keeps_only_its_last_four_digits(string text, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(text));

    [Theory]
    [InlineData("at 2026-12-17 10:30:45")]
    [InlineData("12/12/2026 10:30")]
    [InlineData("epoch 1734567890")]
    [InlineData("id 123456789012")]
    [InlineData("order 12345 of 67890")]
    [InlineData("5845012345")]
    [InlineData("already +91XXXXXX2345")]
    [InlineData("a@b")]
    [InlineData("version 1.2345")]
    [InlineData("")]
    public void Ordinary_text_is_left_as_it_is(string text) => Assert.Equal(text, LogRedactor.Redact(text));

    [Theory]
    [InlineData("Outbox event 01a2c117-5875-7440-8e24-67a083434d4e is no longer stored.")]
    [InlineData("01A2C117-5875-7440-8E24-67A083434D4E")]
    [InlineData("scanned/01984501-2345-4598-8501-234598450123.jpg")]
    [InlineData("try 7 01984501-2345-4598-8501-234598450123 2")]
    [InlineData("job-01a2c117-5875-7440-8e24-67a083434d4e_1")]
    public void An_id_is_left_whole(string text) => Assert.Equal(text, LogRedactor.Redact(text)); // BUG-077

    [Fact]
    public void No_random_id_is_taken_for_a_phone_number()
    {
        // BUG-077: about 1 in 30 was. The same ids at every run.
        var random = new Random(77);
        var bytes = new byte[16];
        var broken = 0;
        for (var i = 0; i < 20_000; i++)
        {
            random.NextBytes(bytes);
            var text = $"event {new Guid(bytes)} failed";
            if (LogRedactor.Redact(text) != text) broken++;
        }
        Assert.Equal(0, broken);
    }

    [Fact]
    public void No_commit_is_taken_for_a_phone_number()
    {
        // ST-088 M-14: 1 in 23 was, so a fault's release led nowhere. The same commits at every run.
        var random = new Random(88);
        var bytes = new byte[20];
        var broken = 0;
        for (var i = 0; i < 20_000; i++)
        {
            random.NextBytes(bytes);
            var text = $$"""{"release":"{{Convert.ToHexStringLower(bytes)}}","androidVersion":34}""";
            if (LogRedactor.Redact(text) != text) broken++;
        }
        Assert.Equal(0, broken);
    }

    [Theory]
    [InlineData("9845012345 9845012345 9845012345 9845012345")] // spaced
    [InlineData("a92e8187248590834cf38a92e8187248590834cf38a92")] // longer than a commit
    [InlineData("a92e8187248590834c")] // shorter
    public void Only_a_whole_commit_is_left_as_it_is(string text) =>
        Assert.Contains(LogRedactor.MaskedPhonePrefix, LogRedactor.Redact(text));

    [Fact]
    public void Ten_digits_inside_a_word_shaped_as_a_commit_stay()
    {
        // The price of leaving commits whole (ST-088 M-14): known, and no wider than this exact shape.
        const string commitShaped = "a92e81872485983c9845012345ab7e81872485fa";

        Assert.Equal(commitShaped, LogRedactor.Redact(commitShaped));
        Assert.DoesNotContain("9845012345", LogRedactor.Redact(commitShaped.ToUpperInvariant()));
    }

    [Theory]
    [InlineData("01a2c117-5875-7440-8e24-67a083434d4e 9845012345",
        "01a2c117-5875-7440-8e24-67a083434d4e +91XXXXXX2345")]
    [InlineData("+919845012345-01a2c117-5875-7440-8e24-67a083434d4e-098450 12345",
        "+91XXXXXX2345-01a2c117-5875-7440-8e24-67a083434d4e-+91XXXXXX2345")]
    [InlineData("01a2c117-5875-7440-8e24-67a083434d4e,98450 12345,01a2c117-5875-7440-8e24-67a083434d4e",
        "01a2c117-5875-7440-8e24-67a083434d4e,+91XXXXXX2345,01a2c117-5875-7440-8e24-67a083434d4e")]
    public void A_phone_beside_an_id_is_masked(string text, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(text));

    [Theory]
    [InlineData("019845012-3456-4598-8501-234598450123")] // nine digits first
    [InlineData("01984501-2345-4598-8501-2345984501230")] // thirteen last
    [InlineData("01984501-2345-4598-8501")] // no last part
    [InlineData("01984501 2345 4598 8501 234598450123")] // no hyphens
    public void What_only_looks_like_an_id_is_masked_as_before(string text) =>
        Assert.Contains(LogRedactor.MaskedPhonePrefix, LogRedactor.Redact(text));

    [Theory]
    [InlineData("mail ravi.kumar@example.com.", "mail ***@example.com.")]
    [InlineData("<ravi+x@mail.example.in>", "<***@mail.example.in>")]
    [InlineData("ravi＠example.com", "***@example.com")]
    public void An_email_keeps_only_its_domain(string text, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(text));

    [Theory]
    [InlineData("at 12.971234,77.594567", "at 12.971,77.595")]
    [InlineData("at -12.9712345, 77.59456", "at -12.971,77.595")]
    [InlineData("?lat=12.971234&lon=77.594567", "?lat=12.971&lon=77.595")]
    [InlineData("{\"latitude\": 12.9712345, \"Longitude\":77.59456}", "{\"latitude\": 12.971, \"Longitude\":77.595}")]
    public void A_coordinate_is_rounded_to_three_decimals(string text, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(text));

    [Theory]
    [InlineData("addressLine1")]
    [InlineData("address_line1")]
    [InlineData("privateAddress")]
    [InlineData("address-private")]
    [InlineData("evidenceFiles")]
    [InlineData("Description")]
    [InlineData("contactValue")]
    [InlineData("q")]
    [InlineData("Query")]
    [InlineData("code")]
    [InlineData("Authorization")]
    [InlineData("refreshToken")]
    [InlineData("otpCode")]
    [InlineData("Password")]
    [InlineData("clientSecret")]
    public void A_forbidden_field_is_dropped_by_its_name(string name) => Assert.True(LogRedactor.IsDroppedField(name));

    [Theory]
    [InlineData("userId")]
    [InlineData("correlationId")]
    [InlineData("LocalityId")]
    [InlineData("Status")]
    [InlineData("Failure")]
    public void An_ordinary_field_is_kept(string name) => Assert.False(LogRedactor.IsDroppedField(name));

    [Theory]
    [InlineData("Phone", true)]
    [InlineData("phoneE164", true)]
    [InlineData("Email", true)]
    [InlineData("MobileNumber", true)]
    [InlineData("Query", true)]
    [InlineData("AddressLine", true)]
    [InlineData("MaskedPhone", false)]
    [InlineData("LocalityId", false)]
    public void A_template_may_not_name_personal_data_unless_masked(string name, bool isForbidden) =>
        Assert.Equal(isForbidden, LogRedactor.IsForbiddenTemplateName(name));

    [Theory]
    [InlineData("lat", true)]
    [InlineData("Longitude", true)]
    [InlineData("lng", true)]
    [InlineData("latency", false)]
    public void A_coordinate_field_is_known_by_its_name(string name, bool isCoordinate) =>
        Assert.Equal(isCoordinate, LogRedactor.IsCoordinateField(name));

    [Theory]
    [InlineData("userId", true)]
    [InlineData("StaffUserId", true)]
    [InlineData("staff_user_id", true)]
    [InlineData("users", false)]
    public void A_user_id_field_is_known_by_its_name(string name, bool isUserId) =>
        Assert.Equal(isUserId, LogRedactor.IsUserIdField(name));

    public static TheoryData<object, object> Coordinates => new()
    {
        { 12.9712345, 12.971 },
        { 77.5946f, 77.595 },
        { 12.9716m, 12.972m },
        { "12.971234", 12.971 },
        { "near MG Road", LogRedactor.Redacted },
        { 12, LogRedactor.Redacted }
    };

    [Theory]
    [MemberData(nameof(Coordinates))]
    public void A_coordinate_value_is_rounded_and_anything_else_dropped(object value, object expected)
    {
        var rounded = LogRedactor.RoundCoordinate(value);

        if (expected is double number) Assert.Equal(number, (double)rounded, 6);
        else Assert.Equal(expected, rounded);
    }

    [Fact]
    public void An_exception_leaves_as_redacted_messages_and_stack_frames()
    {
        var exception = Thrown(() => throw new InvalidOperationException("send to 9845012345 failed",
            new TimeoutException("vendor said ravi@example.com")));

        var text = LogRedactor.RedactException(exception);

        Assert.StartsWith("System.InvalidOperationException: send to +91XXXXXX2345 failed ---> "
                          + "System.TimeoutException: vendor said ***@example.com\n", text);
        Assert.Contains(nameof(An_exception_leaves_as_redacted_messages_and_stack_frames), text);
        Assert.DoesNotContain("9845012345", text);
    }

    [Fact]
    public void An_exception_never_thrown_has_no_frames()
    {
        Assert.Equal("System.Exception: plain", LogRedactor.RedactException(new Exception("plain")));
    }

    [Fact]
    public void A_postgres_exception_keeps_its_state_and_constraint_and_never_its_detail()
    {
        // S-3: Detail quotes the row ("Key (phone_e164)=(+919845012345) already exists").
        var unique = new PostgresException("duplicate key value violates unique constraint", "ERROR", "ERROR",
            "23505", detail: "Key (phone_e164)=(+919845012345) already exists.", constraintName: "ux_users_phone",
            where: "row 9845012345");
        var withoutConstraint = new PostgresException("value out of range", "ERROR", "ERROR", "22003");

        Assert.Equal("Npgsql.PostgresException: 23505: duplicate key value violates unique constraint "
                     + "(SQLSTATE 23505, constraint ux_users_phone)", LogRedactor.RedactException(unique));
        Assert.Equal("23505: duplicate key value violates unique constraint", LogRedactor.RedactMessage(unique));
        Assert.EndsWith("(SQLSTATE 22003, constraint none)", LogRedactor.RedactException(withoutConstraint));
    }

    private static Exception Thrown(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }
        throw new InvalidOperationException("The action did not throw.");
    }
}
