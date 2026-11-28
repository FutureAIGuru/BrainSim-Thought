// Saving part of a sandbox as a UKS text file, and merging a text file into it.
namespace UKSWeb;

public static class TextFileEndpoints
{
    /// <summary>The text file for <paramref name="root"/> and what it contains, with a safe file name.</summary>
    internal static IResult Export(string? root, HttpContext context, SandboxRegistry sandboxes)
    {
        if (string.IsNullOrWhiteSpace(root)) return Results.BadRequest(new { error = "Select a root Thought to save." });
        var sandbox = sandboxes[(string)context.Items["session"]!];
        var path = Path.GetTempFileName();
        try
        {
            lock (sandbox.Sync)
            {
                if (sandbox.Store.Labeled(root) is null) return Results.NotFound(new { error = "That root Thought does not exist." });
                sandbox.Store.ExportTextFile(root, path);
            }
            var content = File.ReadAllText(path);
            var filename = string.Concat(root.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));
            return Results.Ok(new { filename = filename + ".txt", content });
        }
        finally { File.Delete(path); }
    }

    /// <summary>
    /// Merges <c>{"content": "..."}</c> into the sandbox. The file is checked first
    /// (<see cref="TextFileCheck"/>), then imported into a copy to check the Thought limit.
    /// </summary>
    internal static async Task<IResult> Import(HttpContext context, SandboxRegistry sandboxes, SandboxSettings settings)
    {
        var size = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (size is not null && !size.IsReadOnly) size.MaxRequestBodySize = 2 * TextFileCheck.MaxBytes;
        JsonElement input;
        try { input = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.Body); }
        catch (JsonException) { return Results.BadRequest(new { error = "Choose a UKS text file." }); }
        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty("content", out var contentJson) || contentJson.ValueKind != JsonValueKind.String)
            return Results.BadRequest(new { error = "Choose a UKS text file." });
        var content = contentJson.GetString()!.TrimStart('﻿');
        if (TextFileCheck.Problem(content) is string problem) return Results.BadRequest(new { error = problem });
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, content);
            var sandbox = sandboxes[(string)context.Items["session"]!]; var uks = sandbox.Store;
            lock (sandbox.Sync)
            {
                int before = Quota.Size(uks);
                try
                {
                    var preview = uks.Copy(); int previewBefore = Quota.Size(preview);
                    preview.ImportTextFile(path);
                    if (Quota.AddedSoFar(sandbox) + Quota.Size(preview) - previewBefore > settings.ThoughtLimit)
                        return Results.Json(new { error = $"This import would exceed the limit of {settings.ThoughtLimit} added Thoughts, including relationships." }, statusCode: 409);
                    uks.ImportTextFile(path);
                }
                catch (Exception error) when (error is FormatException or ArgumentException or InvalidOperationException or IndexOutOfRangeException)
                { return Results.BadRequest(new { error = "The text file could not be imported: " + error.Message }); }
                sandbox.MarkChanged();
                return Results.Ok(new { added = Quota.Size(uks) - before });
            }
        }
        finally { File.Delete(path); }
    }
}
