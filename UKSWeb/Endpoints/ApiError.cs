// The body of every error response from the web API.
using System.Text.Json.Serialization;

namespace UKSWeb;

/// <summary>An error the page can show as is.</summary>
/// <param name="Error">A message for the user.</param>
/// <param name="Code"><c>sandbox_unavailable</c> when the session's sandbox has expired or never existed; otherwise absent.</param>
/// <param name="Limit">The Thought limit, when a change was refused for reaching it; otherwise absent.</param>
public record ApiError(
    string Error,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Limit = null);
