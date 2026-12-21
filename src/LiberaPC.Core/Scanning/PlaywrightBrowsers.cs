using System.Text.Json;
using System.Text.RegularExpressions;

namespace LiberaPC.Core.Scanning;

/// <summary>
/// Playwright anota en .links qué instalaciones usan sus navegadores. Una versión es antigua si ninguna
/// instalación existente la pide. Playwright no ofrece un comando para borrar solo esas.
/// </summary>
internal static partial class PlaywrightBrowsers
{
    /// <summary>Solo navegadores descargados: otras carpetas (mcp-chrome…) son perfiles con sesiones.</summary>
    [GeneratedRegex(@"^(chromium|chromium_headless_shell|chromium_tip_of_tree|chromium_tip_of_tree_headless_shell|firefox|firefox_beta|webkit|ffmpeg|winldd|android)-\d+$")]
    private static partial Regex BrowserFolder();

    /// <exception cref="IOException">No se sabe con seguridad qué versiones se usan.</exception>
    public static IReadOnlyList<string> FindUnused(string root)
    {
        string links = Path.Join(root, ".links");
        if (!Directory.Exists(links)) throw new IOException("Playwright no indica qué versiones están en uso");

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string link in Directory.EnumerateFiles(links))
        {
            string install = File.ReadAllText(link).Trim();
            if (!Path.IsPathFullyQualified(install)) throw new IOException("Playwright tiene un registro de uso ilegible");
            // Proyecto borrado: ya no necesita sus navegadores. Si falta el disco entero, no se puede saber.
            if (!Directory.Exists(Path.GetPathRoot(install))) throw new IOException($"No está disponible {install}");
            if (Directory.Exists(install)) used.UnionWith(RequiredBy(Path.Join(install, "browsers.json")));
        }
        return Directory.EnumerateDirectories(root)
            .Where(dir => BrowserFolder().IsMatch(Path.GetFileName(dir)) && !used.Contains(Path.GetFileName(dir)))
            .ToList();
    }

    private static List<string> RequiredBy(string browsersJson)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(browsersJson));
            var folders = new List<string>();
            foreach (JsonElement browser in json.RootElement.GetProperty("browsers").EnumerateArray())
            {
                string name = browser.GetProperty("name").GetString()!.Replace('-', '_');
                folders.Add($"{name}-{browser.GetProperty("revision").GetString()}");
                if (browser.TryGetProperty("revisionOverrides", out JsonElement overrides))
                    folders.AddRange(overrides.EnumerateObject().Select(o => $"{name}-{o.Value.GetString()}"));
            }
            return folders;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new IOException($"No se entiende {browsersJson}", e);
        }
    }
}
