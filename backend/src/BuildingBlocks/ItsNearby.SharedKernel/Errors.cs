using System.Diagnostics.CodeAnalysis;

namespace ItsNearby.SharedKernel;

/// <summary>Stable error codes from 03 §4.2 (problem+json "code").</summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string InvalidCursor = "invalid_cursor";
    public const string Unauthenticated = "unauthenticated";
    /// <summary>A guest action that needs sign-in: contacts (ADR-12), search beyond 200 results (SRCH-X4).</summary>
    public const string SignInRequired = "sign_in_required";
    public const string Forbidden = "forbidden";
    public const string StepUpRequired = "step_up_required";
    /// <summary>DEC-006: signed in, but TERMS, PRIVACY or AGE_18_PLUS is missing for the current version.</summary>
    public const string ConsentRequired = "consent_required";
    public const string OwnershipNotVerified = "ownership_not_verified";
    public const string NotFound = "not_found";
    public const string FeatureDisabled = "feature_disabled";
    public const string Conflict = "conflict";
    public const string IdempotencyKeyReused = "idempotency_key_reused";
    public const string IdempotencyInProgress = "idempotency_in_progress";
    public const string VersionConflict = "version_conflict";
    public const string PreconditionRequired = "precondition_required";
    public const string InvalidStateTransition = "invalid_state_transition";
    public const string PayloadTooLarge = "payload_too_large";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string RateLimited = "rate_limited";
    public const string DependencyUnavailable = "dependency_unavailable";
    public const string InternalError = "internal_error";
}

public sealed record Error(string Code, string Message, int Status);

public sealed class Result<T>
{
    private Result(T? value, Error? error) { Value = value; Error = error; }
    public T? Value { get; }
    public Error? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;
    public static Result<T> Ok(T value) => new(value, null);
    public static Result<T> Fail(Error error) => new(default, error);
}

/// <summary>Cursor page envelope (API-01.4).</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);
