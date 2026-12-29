using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §4; security review S-5, S-6, S-10; DEC-092): what a person's file holds of them, beside their
/// businesses, and what it never holds: our staff's notes and marks, who decided, and anyone else.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DataFileContentTests(PostgresFixture database) : DataFileTestBase(database)
{
    private static readonly Guid SomeStaff = Guid.CreateVersion7();

    [Fact]
    public async Task A_claim_is_as_its_page_shows_it_with_what_the_person_gave_us()
    {
        await using var host = Host();
        await WriteAsync(Database.DataSource);
        SubmittedClaim claim;
        StaffMember staff;
        string text;
        try
        {
            var steps = new VerificationSteps(host, Database);
            claim = await steps.SubmittedClaimAsync();
            staff = await steps.StaffAsync();
            await steps.AddResponseAndAppealAsync(claim);
            await ExecuteAsync("""
                UPDATE provider.claims
                SET note = 'I run it with my brother', status = 'REJECTED',
                    decision_reason_code = 'INSUFFICIENT_EVIDENCE', decision_note = 'The licence has expired',
                    decided_by = @staffId, decided_at = now(), risk_score = 87
                WHERE id = @ClaimId;
                INSERT INTO provider.claim_status_history
                  (id, claim_id, from_status, to_status, reason_code, actor_user_id)
                VALUES (gen_random_uuid(), @ClaimId, 'IN_REVIEW', 'REJECTED', 'SUSPECTED_FRAUD', @staffId);
                INSERT INTO provider.verification_case_notes (id, case_id, author_user_id, note)
                VALUES (gen_random_uuid(), @CaseId, @staffId, 'Looks like the same person as last week');
                UPDATE provider.claim_evidence SET status = 'INSUFFICIENT', retention_until = '2027-12-25T00:00:00Z'
                WHERE claim_id = @ClaimId;
                INSERT INTO provider.claim_listing_drafts (claim_id, display_name, description, website_url)
                VALUES (@ClaimId, 'Closed Plumbing & Sons', 'Taps and pipes', 'https://closed-plumbing.example.in');
                """, new { claim.ClaimId, claim.CaseId, staffId = staff.UserId });

            text = await FileTextAsync(host, claim.ClaimantId);
        }
        finally
        {
            await DeleteAsync(Database.DataSource);
            await EvidenceFiles.DeleteAllAsync(Database);
        }

        var inFile = Only(JsonDocument.Parse(text).RootElement.GetProperty("claims"));
        Assert.Equal(("Closed Plumbing", "REJECTED", "I run it with my brother", "The licence has expired"),
            (Text(inFile, "business"), Text(inFile, "status"), Text(inFile, "note"), Text(inFile, "decisionNote")));
        Assert.Equal("Here is the licence you asked for.", Text(Only(inFile.GetProperty("replies")), "note"));
        Assert.Equal("The shop has been ours since 2015, see the licence.",
            Text(Only(inFile.GetProperty("appeals")), "reason"));
        var papers = inFile.GetProperty("papers").EnumerateArray().ToList();
        Assert.Equal(claim.EvidenceIds.Count, papers.Count);
        Assert.All(papers, paper => Assert.Equal("2027-12-25T00:00:00Z", Text(paper, "keepUntil")));
        Assert.Contains(papers, paper => Text(paper, "type") == "GST_CERTIFICATE"
                                         && Text(paper, "reference") == VerificationSteps.Gstin);
        // DEC-099: the words are kept as long as the papers, a year after this rejection of today.
        Assert.InRange(inFile.GetProperty("wordsKeptUntil").GetDateTime(), DateTime.UtcNow.AddDays(364),
            DateTime.UtcNow.AddDays(366));
        Assert.Equal(JsonValueKind.Null, inFile.GetProperty("wordsDeletedAt").ValueKind);
        // ST-119 design §4.6: what they prepared for the listing, though a rejected claim's page doesn't show it.
        var listingDraft = inFile.GetProperty("listingDraft");
        Assert.Equal(("Closed Plumbing & Sons", "Taps and pipes", "https://closed-plumbing.example.in"),
            (Text(listingDraft, "name"), Text(listingDraft, "description"), Text(listingDraft, "website")));
        // DEC-068: nothing says which paper wasn't believed, as on the claim's page.
        Assert.All(papers, paper => Assert.Equal("SUBMITTED", Text(paper, "status")));
        // DEC-092 item 2, S-6: not the staff's note, the risk mark, the queue, the fraud reason or who decided.
        Assert.All(["same person as last week", "risk", "87,", "HIGH_RISK", "SUSPECTED_FRAUD", staff.UserId.ToString()],
            hidden => Assert.DoesNotContain(hidden, text));
        // What they uploaded, by kind and date.
        Assert.Equal(claim.EvidenceIds.Count,
            JsonDocument.Parse(text).RootElement.GetProperty("uploads").GetArrayLength());
    }

    [Fact]
    public async Task A_claim_whose_words_are_deleted_says_since_when_and_an_open_one_gives_no_date()
    {
        // DEC-099 (ST-116 design §7): the reply and the appeal stay in the list, without their words.
        await using var host = Host();
        await WriteAsync(Database.DataSource);
        string deletedText, openText;
        try
        {
            var steps = new VerificationSteps(host, Database);
            var deleted = await steps.SubmittedClaimAsync();
            await ExecuteAsync("""
                UPDATE provider.claims SET status = 'REJECTED' WHERE id = @ClaimId;
                UPDATE provider.claims SET words_deleted_at = '2027-12-25T00:00:00Z' WHERE id = @ClaimId;
                INSERT INTO provider.claim_responses (id, claim_id, responder_user_id)
                VALUES (gen_random_uuid(), @ClaimId, @ClaimantId);
                INSERT INTO provider.claim_appeals (id, claim_id, appellant_user_id, status)
                VALUES (gen_random_uuid(), @ClaimId, @ClaimantId, 'DENIED');
                """, deleted);
            var person = await host.SignInAsUserAsync();
            Assert.Equal(HttpStatusCode.Created,
                (await host.ClaimAsync(person.Token, ClosedBusiness, "RECLAIM_UNMANAGED")).StatusCode);

            deletedText = await FileTextAsync(host, deleted.ClaimantId);
            openText = await FileTextAsync(host, person.UserId);
        }
        finally
        {
            await DeleteAsync(Database.DataSource);
            await EvidenceFiles.DeleteAllAsync(Database);
        }

        var inFile = Only(JsonDocument.Parse(deletedText).RootElement.GetProperty("claims"));
        Assert.Equal("2027-12-25T00:00:00Z", Text(inFile, "wordsDeletedAt"));
        Assert.All([inFile.GetProperty("note"), Only(inFile.GetProperty("replies")).GetProperty("note"),
            Only(inFile.GetProperty("appeals")).GetProperty("reason")],
            words => Assert.Equal(JsonValueKind.Null, words.ValueKind));
        var openInFile = Only(JsonDocument.Parse(openText).RootElement.GetProperty("claims"));
        Assert.Equal(JsonValueKind.Null, openInFile.GetProperty("wordsKeptUntil").ValueKind);
        // C-3: a draft's last day, as its page says it.
        Assert.Equal(openInFile.GetProperty("startedAt").GetDateTimeOffset().AddDays(90),
            openInFile.GetProperty("submitBy").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, inFile.GetProperty("submitBy").ValueKind);
    }

    [Fact]
    public async Task The_account_its_devices_searches_and_grievances_are_there()
    {
        await using var host = Host();
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.Auth.SignInWithConsentsAsync(phone);
        var userId = signedIn.GetProperty("user").GetProperty("id").GetGuid();
        await ResolvedGrievanceAsync(host, AuthTestHost.AccessTokenOf(signedIn), "The number on my page is wrong");
        await ResolvedGrievanceAsync(host, await host.SignInAsync(), $"This person {userId} cheated me");
        Assert.Equal(HttpStatusCode.OK,
            (await host.Auth.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn))).StatusCode); // the same device
        await host.Auth.SignInAsync(phone); // another
        await ExecuteAsync("""
            INSERT INTO engagement.search_history (id, user_id, query_text, locale, locality_id, filters)
            VALUES (gen_random_uuid(), @userId, 'ಟೈಲರ್ near me', 'kn', @Koramangala::uuid, '{"openNow": true}'),
                   (gen_random_uuid(), @userId, 'plumber', NULL, NULL, NULL);
            """, new { userId, Koramangala });

        var text = await FileTextAsync(host, userId);
        var file = JsonDocument.Parse(text).RootElement;

        Assert.Equal((DataFileBuilder.CurrentFormat, phone, "ACTIVE"), (file.GetProperty("format").GetInt32(),
            Text(file.GetProperty("account").GetProperty("profile"), "phone"),
            Text(file.GetProperty("account").GetProperty("profile"), "status")));
        Assert.Equal(2, file.GetProperty("account").GetProperty("devices").GetArrayLength());
        var searches = file.GetProperty("searches");
        Assert.True(searches.GetProperty("isRecordingEnabled").GetBoolean());
        var inKannada = Assert.Single(searches.GetProperty("recent").EnumerateArray(),
            search => Text(search, "query") == "ಟೈಲರ್ near me");
        Assert.Equal(("Koramangala", true), (Text(inKannada, "area"),
            inKannada.GetProperty("filters").GetProperty("openNow").GetBoolean()));
        // As a person reads them, with no escapes for a plus, an apostrophe or Kannada.
        Assert.All(["ಟೈಲರ್ near me", phone, "Our staff's private notes"], readable => Assert.Contains(readable, text));
        var grievance = Only(file.GetProperty("grievances"));
        Assert.Equal(("The number on my page is wrong", "asha@example.com", "We have corrected the number."),
            (Text(grievance, "description"), Text(grievance, "contactEmail"), Text(grievance, "answer")));
        Assert.DoesNotContain(SomeStaff.ToString(), text);
        Assert.DoesNotContain("cheated me", text);
        // It starts with what it leaves out, in both languages.
        Assert.Equal(["format", "exportedAt", "about", "shortened", "account"],
            file.EnumerateObject().Take(5).Select(section => section.Name));
        Assert.Equal(file.GetProperty("about").GetProperty("en").GetArrayLength(),
            file.GetProperty("about").GetProperty("kn").GetArrayLength());
    }

    [Fact]
    public async Task Turning_the_search_history_off_is_in_the_file()
    {
        await using var host = Host();
        var person = await host.SignInAsUserAsync();
        await ExecuteAsync("""
            INSERT INTO engagement.search_history_settings (user_id, is_recording_enabled) VALUES (@UserId, false)
            """, new { person.UserId });

        var file = await FileAsync(host, person.UserId);

        Assert.False(file.GetProperty("searches").GetProperty("isRecordingEnabled").GetBoolean());
    }

    [Fact]
    public async Task A_staff_member_s_actions_don_t_name_whom_they_were_about()
    {
        await using var host = Host();
        var staff = await host.SignInAsUserAsync();
        var target = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO admin.audit_events (id, actor_type, actor_id, action, target_type, target_id, reason_text,
              correlation_id)
            VALUES (gen_random_uuid(), 'USER', @UserId, 'USER_LOCKED', 'USER', @target, 'Asked for money at the door',
              gen_random_uuid())
            """, new { staff.UserId, target });

        var text = await FileTextAsync(host, staff.UserId);

        Assert.Contains("USER_LOCKED", text);
        Assert.DoesNotContain(target.ToString(), text);
        Assert.DoesNotContain("money at the door", text);
    }

    [Theory]
    [InlineData(PersonalDataReader.MaxRows, 0)]
    [InlineData(PersonalDataReader.MaxRows + 1, 1)]
    public async Task A_list_past_its_limit_keeps_the_newest_and_the_file_names_it(int rows, int shortened)
    {
        // Architect review A-8: the job holds the person's row while it reads.
        await using var host = Host();
        var userId = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO identity.users (id, phone_e164) VALUES (@userId, @phone);
            INSERT INTO engagement.search_history (id, user_id, query_text, searched_at)
            SELECT gen_random_uuid(), @userId, 'search ' || number, now() - make_interval(secs => number)
            FROM generate_series(1, @rows) number;
            """, new { userId, rows, phone = AuthTestHost.NewPhone() });

        try
        {
            var file = await FileAsync(host, userId);

            var recent = file.GetProperty("searches").GetProperty("recent");
            Assert.Equal((PersonalDataReader.MaxRows, "search 1", $"search {PersonalDataReader.MaxRows}"),
                (recent.GetArrayLength(), Text(recent[0], "query"), Text(recent.EnumerateArray().Last(), "query")));
            Assert.Equal(Enumerable.Repeat("searches.recent", shortened),
                file.GetProperty("shortened").EnumerateArray().Select(name => name.GetString()));
        }
        finally
        {
            await ExecuteAsync("DELETE FROM engagement.search_history WHERE user_id = @userId", new { userId });
        }
    }

    [Fact]
    public async Task A_part_that_fails_fails_the_file_and_the_error_carries_no_value()
    {
        // S-10: the job stores the message and logs the exception, and a parse error quotes what it couldn't read.
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var reader = new PersonalDataReader(connection, transaction, Guid.CreateVersion7());

        var failure = await Assert.ThrowsAsync<PersonalDataPartException>(() =>
            new DataFileBuilder([new BrokenPart()]).BuildAsync(reader, DateTimeOffset.UtcNow, CancellationToken.None));

        Assert.Contains("'broken'", failure.Message);
        Assert.Contains(nameof(FormatException), failure.Message);
        Assert.DoesNotContain("9812345601", failure.ToString());
    }

    [Fact]
    public async Task A_stop_of_the_worker_is_no_failed_part()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();
        var reader = new PersonalDataReader(connection, transaction, Guid.CreateVersion7());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DataFileBuilder([new BrokenPart()]).BuildAsync(reader, DateTimeOffset.UtcNow, stopping.Token));
    }

    /// <summary>A grievance raised through the API, resolved with an answer from staff.</summary>
    private async Task ResolvedGrievanceAsync(ProviderApiTestHost host, string accessToken, string description)
    {
        var ticket = await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host.Auth,
            Grievances.Body("asha@example.com", description: description), accessToken: accessToken));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var id = await connection.QuerySingleAsync<Guid>(
            "SELECT id FROM support.grievances WHERE ticket_number = @ticket", new { ticket });
        var answer = WorkerSettings.Encryptor.Encrypt("We have corrected the number.",
            $"support.grievances:{id}:outcome_note");
        await connection.ExecuteAsync("""
            UPDATE support.grievances
            SET status = 'RESOLVED', decided_at = now(), reason_code = 'CORRECTED', assigned_to = @staff,
                outcome_note_enc = @Ciphertext, outcome_note_key_version = @KeyVersion
            WHERE id = @id
            """, new { id, answer.Ciphertext, answer.KeyVersion, staff = SomeStaff });
    }

    private sealed class BrokenPart : IPersonalDataPart
    {
        public string Section => "broken";

        public Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<object>(int.Parse("+91 9812345601 x"));
        }
    }
}
