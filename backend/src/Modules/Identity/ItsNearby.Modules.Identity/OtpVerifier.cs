using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.3: checks the code and signs the user in (ID-02, 01 §1.2, DB-01.1), with the shared OtpCodeChecker
/// (one use, lockout, expiry, one message for every failure). Verify requests are also limited per IP (03 §4.3,
/// the "otp-verify" rate-limit policy).
/// </summary>
public sealed class OtpVerifier(IDbConnectionFactory database, OtpCodeChecker codes, SecretHasher hasher,
    UserAccounts users, SessionService sessions)
{
    public const int MaxDeviceIdLength = 128;

    public async Task<Outcome<SignedIn>> VerifyAsync(VerifyRequest request, RequestOrigin origin, CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<SignedIn>();
        var valid = validation.Value;

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var checkedCode = await codes.CheckAsync(scope,
            new CodeCheck(valid.ChallengeId, valid.Code, OtpPurpose.Login), ct);
        var verifiedPhone = checkedCode.Outcome;
        if (!verifiedPhone.IsSuccess)
        {
            await transaction.CommitAsync(ct); // keep the counted attempt or the new EXPIRED/LOCKED status
            codes.RecordCommitted(checkedCode);
            return verifiedPhone.As<SignedIn>();
        }

        var (user, isNewUser) = await users.SignInAsync(scope, verifiedPhone.Value, origin.CorrelationId, ct);
        if (user.Status != UserStatus.Active)
        {
            await transaction.RollbackAsync(ct);
            return Outcome<SignedIn>.Fail(IdentityErrors.AccountUnavailable);
        }

        var client = new SessionClient(valid.ClientType, valid.DeviceId ?? origin.DeviceId,
            origin.IpAddress is null ? null : hasher.HashIp(origin.IpAddress), origin.UserAgent);
        var signedIn = await sessions.StartAsync(scope, user, client, isNewUser, ct);
        await transaction.CommitAsync(ct);
        codes.RecordCommitted(checkedCode);
        return Outcome<SignedIn>.Ok(signedIn);
    }

    private static Outcome<ValidVerifyRequest> Validate(VerifyRequest request)
    {
        if (request.ChallengeId is not { } challengeId)
            return Outcome<ValidVerifyRequest>.Fail(IdentityErrors.Validation("challengeId is required."));
        if (request.Code is not { } code || !OtpCodeChecker.IsWellFormed(code))
            return Outcome<ValidVerifyRequest>.Fail(IdentityErrors.Validation("code must be 6 digits."));
        if (request.ClientType is not { } clientType || !ClientTypes.All.Contains(clientType))
            return Outcome<ValidVerifyRequest>.Fail(
                IdentityErrors.Validation("clientType must be WEB, ANDROID or IOS."));
        if (request.DeviceId is { Length: > MaxDeviceIdLength })
            return Outcome<ValidVerifyRequest>.Fail(
                IdentityErrors.Validation($"deviceId must be at most {MaxDeviceIdLength} characters."));
        return Outcome<ValidVerifyRequest>.Ok(new ValidVerifyRequest(challengeId, code, clientType, request.DeviceId));
    }

    private sealed record ValidVerifyRequest(Guid ChallengeId, string Code, string ClientType, string? DeviceId);
}
