// The XML demos a sandbox can start from.
namespace UKSWeb;

/// <summary>An XML demo a sandbox can start from.</summary>
/// <param name="Id">What to pass as <c>?demo=</c> when creating a sandbox.</param>
/// <param name="Label">The name shown in the demo list.</param>
/// <param name="File">The XML file name.</param>
public record DemoEntry(string Id, string Label, string File);

/// <summary>
/// The *.xml files in the demo directory (<c>DemoDirectory</c> in configuration, default
/// <c>Demos</c> next to the app). A demo can be named by its ID (the file name without a
/// leading "Demo", lowercase), its file name without extension, or its file name.
/// </summary>
public sealed class DemoCatalog
{
    private readonly Dictionary<string, (string Path, string Id)> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DemoEntry> entries = new();

    /// <summary>What the browser's demo list shows.</summary>
    public IReadOnlyList<DemoEntry> Entries => entries;

    public bool TryFind(string name, out (string Path, string Id) demo) => files.TryGetValue(name, out demo);

    public static DemoCatalog Load(IConfiguration configuration, string contentRoot)
    {
        var directory = configuration["DemoDirectory"];
        directory = string.IsNullOrWhiteSpace(directory) ? Path.Combine(AppContext.BaseDirectory, "Demos")
            : Path.GetFullPath(directory, contentRoot);
        var catalog = new DemoCatalog();
        if (!Directory.Exists(directory)) return catalog;
        foreach (var path in Directory.EnumerateFiles(directory, "*.xml").OrderBy(Path.GetFileName))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var id = (name.StartsWith("Demo", StringComparison.OrdinalIgnoreCase) && name.Length > 4
                ? name[4..] : name).ToLowerInvariant();
            catalog.files.Add(id, (path, id));
            catalog.files.TryAdd(name, (path, id));
            catalog.files.TryAdd(Path.GetFileName(path), (path, id));
            catalog.entries.Add(new DemoEntry(id, name, Path.GetFileName(path)));
        }
        return catalog;
    }
}
