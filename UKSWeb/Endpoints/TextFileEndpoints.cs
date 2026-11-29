// Saving part of a sandbox as a UKS text file, and merging a text file into it.
namespace UKSWeb;

/// <summary>A text file to import: its whole content.</summary>
public record TextImportInput(string? Content);

public static class TextFileEndpoints
{
    /// <summary>The text file for <paramref name="root"/> and what it contains, with a safe file name.</summary>
    internal static IResult Export(string? root, Sandbox sandbox)
    {
        if (string.IsNullOrWhiteSpace(root)) return Results.BadRequest(new { error = "Select a root Thought to save." });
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
    /// Merges a text file into the sandbox. The file is checked first (<see cref="TextFileCheck"/>).
    /// A file that fails partway is undone (<see cref="UKS.UKS.TryChange"/>). The request may be twice
    /// the file limit, since JSON escaping can lengthen the text.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.RequestSizeLimit(2 * TextFileCheck.MaxBytes)]
    internal static async Task<IResult> Import(TextImportInput input, Sandbox sandbox, SandboxSettings settings)
    {
        if (input.Content is null) return Results.BadRequest(new { error = "Choose a UKS text file." });
        var content = input.Content.TrimStart('\uFEFF');
        if (TextFileCheck.Problem(content) is string problem) return Results.BadRequest(new { error = problem });
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, content);
            var uks = sandbox.Store;
            lock (sandbox.Sync)
            {
                if (Quota.Reached(sandbox, settings) is IResult full) return full;
                int before = Quota.Size(uks);
                try { uks.TryChange("import text file", () => { uks.ImportTextFile(path); return true; }); }
                catch (Exception error) when (error is FormatException or ArgumentException or InvalidOperationException or IndexOutOfRangeException)
                { return Results.BadRequest(new { error = "The text file could not be imported: " + error.Message }); }
                sandbox.MarkChanged();
                return Results.Ok(new { added = Quota.Size(uks) - before });
            }
        }
        finally { File.Delete(path); }
    }
}
