using System.Text.Json;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// An offer endpoint's JSON body, read by the endpoint itself (security review ST-060 S-11): at most
/// <see cref="MaxBytes"/> bytes are read, counted as they arrive, whatever length the request declares (developer
/// lesson "a size limit holds on the bytes read"). Read after the permission check, so a stranger gets 404 before
/// any 413 or 400. A body made seekable for the Idempotency-Key hash is read from its start.
/// </summary>
public static class OfferBodies
{
    /// <summary>S-11: 64 KiB, against Kestrel's 30 MB, so <c>attributes</c> and <c>batches</c> stay small.</summary>
    public const int MaxBytes = 64 * 1024;

    public static readonly Error TooLarge = new(ErrorCodes.PayloadTooLarge,
        $"The body must be at most {MaxBytes / 1024} KiB.", StatusCodes.Status413PayloadTooLarge);

    public static readonly Error NotJson = new(ErrorCodes.ValidationFailed, "The body must be JSON.",
        StatusCodes.Status400BadRequest);

    public static async Task<Result<JsonElement>> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.Body.CanSeek) request.Body.Position = 0;
        var buffer = new byte[MaxBytes + 1];
        var length = 0;
        int read;
        while (length < buffer.Length
               && (read = await request.Body.ReadAsync(buffer.AsMemory(length, buffer.Length - length), ct)) > 0)
            length += read;
        if (length > MaxBytes) return Result<JsonElement>.Fail(TooLarge);
        try
        {
            using var document = JsonDocument.Parse(buffer.AsMemory(0, length));
            return IsReadable(document.RootElement)
                ? Result<JsonElement>.Ok(document.RootElement.Clone())
                : Result<JsonElement>.Fail(NotJson);
        }
        catch (JsonException)
        {
            // Refused as 400 without the text sent (S-11), as ProblemExceptionHandler does for a bad body.
            return Result<JsonElement>.Fail(NotJson);
        }
    }

    /// <summary>
    /// Every name and string of the body is text .NET can read: JSON lets an escaped lone surrogate through, which
    /// <c>GetString</c> then refuses with an exception, a 500 (security review ST-060 C-6). The body is at most
    /// 64 KiB, so the walk is bounded.
    /// </summary>
    private static bool IsReadable(JsonElement element)
    {
        try
        {
            return element.ValueKind switch
            {
                JsonValueKind.Object => element.EnumerateObject().All(property =>
                {
                    _ = property.Name; // throws for an unreadable name
                    return IsReadable(property.Value);
                }),
                JsonValueKind.Array => element.EnumerateArray().All(IsReadable),
                JsonValueKind.String => element.GetString() is not null,
                _ => true
            };
        }
        catch (InvalidOperationException)
        {
            // The unreadable text itself is never logged or echoed (S-11): the body is refused as not JSON.
            return false;
        }
    }
}
