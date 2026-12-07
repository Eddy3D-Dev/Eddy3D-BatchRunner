using System.IO;
using System.Text.Json;

namespace BatchRunner.Services;

/// <summary>
/// Which folders are cases, which scripts a case runs and in what order, and how many cores it claims.
/// No WPF and no WMI in here, so the test project can link this file on any OS.
/// </summary>
public static class CaseScanner
{
    public const string MeshScript = "run_mesh.bat";
    public const string MrtScript = "run_mrt.bat";

    /// <summary>The MRT config Eddy3D writes beside <see cref="MrtScript"/> (the file `E3D mrt` reads).</summary>
    public const string MrtConfig = "config.json";

    /// <summary>Every script a case folder may hold, in the order they run.</summary>
    public static readonly string[] Scripts =
    {
        // Wind (OpenFOAM) case
        MeshScript,
        "symbolic_link_creator.bat",
        "run_sim_all.bat",
        "run_postprocess_U_all.bat",
        "save_results_to_dataset.bat",
        "delete_processor_folders.bat",
        // MRT variant: view factors, surface temperatures and MRT in one script, then UTCI from its result
        MrtScript,
        "run_utci.bat",
    };

    /// <summary>The folder the scripts live in: <c>Scripts</c> inside a case, else the folder itself.</summary>
    public static string ScriptsFolder(string folder)
    {
        var scripts = Path.Combine(folder, "Scripts");
        return Directory.Exists(scripts) ? scripts : folder;
    }

    public static bool IsCase(string folder) =>
        Scripts.Any(s => File.Exists(Path.Combine(ScriptsFolder(folder), s)));

    /// <summary>
    /// The script folders behind one dropped path: the folder itself when it is a case, otherwise every
    /// case one level below it — a study root holding one folder per variant — in natural name order,
    /// so variant_2 runs before variant_10.
    /// </summary>
    public static IReadOnlyList<string> FindCaseFolders(string folder)
    {
        if (!Directory.Exists(folder)) return Array.Empty<string>();
        if (IsCase(folder)) return new[] { ScriptsFolder(folder) };

        try
        {
            return Directory.GetDirectories(folder)
                .Where(IsCase)
                .OrderBy(Path.GetFileName, NaturalComparer.Instance)
                .Select(ScriptsFolder)
                .ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Cores every script of a case claims. A wind case: what run_mesh.bat asks for. An MRT variant has no
    /// -np to read, and its engines fan out on their own, so it is the config's <c>settings.parallelism</c>:
    /// a number is that many cores, "off" is one, and "auto" or nothing is the whole machine — which is what
    /// makes the variants run one after the other instead of all at once.
    /// </summary>
    public static int ReferenceCores(string scriptsFolder, int machineCores)
    {
        try
        {
            var mesh = Path.Combine(scriptsFolder, MeshScript);
            if (File.Exists(mesh)) return BatchFileParser.GetRequiredCores(mesh);
            if (File.Exists(Path.Combine(scriptsFolder, MrtScript)))
                return MrtCores(Path.Combine(scriptsFolder, MrtConfig), machineCores);
        }
        catch
        {
            // unreadable folder: fall through to one core, as before
        }
        return 1;
    }

    private static int MrtCores(string configPath, int machineCores)
    {
        var all = Math.Max(1, machineCores);
        if (!File.Exists(configPath)) return all;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configPath),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (!TryGet(doc.RootElement, "settings", out var settings) || !TryGet(settings, "parallelism", out var p))
                return all;

            if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) && n >= 1) return Math.Min(n, all);
            if (p.ValueKind == JsonValueKind.String)
            {
                var text = p.GetString()?.Trim();
                if (string.Equals(text, "off", StringComparison.OrdinalIgnoreCase)) return 1;
                if (int.TryParse(text, out var parsed) && parsed >= 1) return Math.Min(parsed, all);
            }
        }
        catch (JsonException)
        {
            // a config E3D will refuse anyway; the run's own log says why
        }
        return all;
    }

    // Eddy3D reads its configs case-insensitively, so "Settings" and "settings" are the same key.
    private static bool TryGet(JsonElement obj, string name, out JsonElement value)
    {
        value = default;
        if (obj.ValueKind != JsonValueKind.Object) return false;
        foreach (var property in obj.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            value = property.Value;
            return true;
        }
        return false;
    }

    private sealed class NaturalComparer : IComparer<string?>
    {
        public static readonly NaturalComparer Instance = new();

        public int Compare(string? a, string? b)
        {
            a ??= string.Empty;
            b ??= string.Empty;
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    var na = a[si..i].TrimStart('0');
                    var nb = b[sj..j].TrimStart('0');
                    var byNumber = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                    if (byNumber != 0) return byNumber;
                }
                else
                {
                    var byChar = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (byChar != 0) return byChar;
                    i++;
                    j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }
    }
}
