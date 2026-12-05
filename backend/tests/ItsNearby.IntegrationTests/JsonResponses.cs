using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>Reads the JSON the public API answers with.</summary>
internal static class JsonResponses
{
    /// <summary>The <c>items</c> of a successful list response.</summary>
    public static async Task<List<JsonElement>> ItemsOfAsync(HttpResponseMessage response) =>
        (await JsonOfAsync(response)).GetProperty("items").EnumerateArray().ToList();

    /// <summary>The body of a successful response.</summary>
    public static async Task<JsonElement> JsonOfAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>The <c>code</c> of a problem+json error (03 §4.2).</summary>
    public static async Task<string?> CodeOfAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    /// <summary>The strings of a JSON array, in order.</summary>
    public static List<string?> StringsOf(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString()).ToList();
}
