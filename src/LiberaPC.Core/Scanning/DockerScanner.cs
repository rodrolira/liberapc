using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Safety;

namespace LiberaPC.Core.Scanning;

/// <summary>Consulta a Docker sin iniciarlo. Nunca ofrece borrar volúmenes, imágenes ni el disco virtual.</summary>
internal static partial class DockerScanner
{
    private const string Context = "desktop-linux";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>Contexto y constructor explícitos: la configuración podría apuntar a un servidor remoto.</summary>
    private static readonly ToolCommand UsageCommand = new("docker", ["--context", Context, "system", "df", "--format", "json"]);
    private static readonly ToolCommand PruneCommand = new("docker",
        ["--context", Context, "builder", "prune", "--builder", Context, "--all", "--force"]);

    public static string DiskPath(UserFolders folders) =>
        Path.Join(folders.LocalAppData, @"Docker\wsl\disk\docker_data.vhdx");

    public static IReadOnlyList<ScanTarget> Targets(UserFolders folders)
    {
        ScanTarget Info(string name, RiskLevel risk, string consequence) =>
            new(TargetCatalog.Docker, name, DiskPath(folders), risk, consequence, CleanMethod.None);
        return
        [
            new(TargetCatalog.Docker, "Caché de compilación", DiskPath(folders), RiskLevel.Safe,
                "La próxima compilación de imágenes tardará más. Windows no recupera el espacio hasta que compactes el disco.",
                CleanMethod.DockerBuildCache, Command: PruneCommand),
            Info("Espacio vacío (aproximado)", RiskLevel.Review,
                "El disco virtual lo ocupa sin usarlo. Se recupera compactándolo con la guía; aquí no se puede borrar."),
            Info("Imágenes", RiskLevel.Protected, "Tus contenedores no arrancarían sin ellas; adminístralas desde Docker Desktop."),
            Info("Contenedores", RiskLevel.Protected, "Perderías lo que guarden dentro; adminístralos desde Docker Desktop."),
            Info("Volúmenes", RiskLevel.Protected, "Perderías los datos de tus bases de datos y servicios. LiberaPC nunca los borra."),
            Info("Disco virtual (docker_data.vhdx)", RiskLevel.Protected,
                "Contiene tus imágenes, contenedores y volúmenes: borrarlo destruiría tus datos de Docker. LiberaPC nunca lo borra."),
        ];
    }

    /// <summary>Un resultado por cada elemento de <see cref="Targets"/>, en el mismo orden.</summary>
    public static async Task<IReadOnlyList<ScanResult>> ScanAsync(IReadOnlyList<ScanTarget> targets, IToolRunner tools,
        CancellationToken cancel)
    {
        (Usage? usage, string? problem) = await ReadUsageAsync(tools, cancel);
        long? disk = DiskSize(targets[0].Path);
        long? empty = usage is null || disk is null ? null : Math.Max(0, disk.Value - usage.Total);
        long?[] sizes = [usage?.ReclaimableCache, empty, usage?.Images, usage?.Containers, usage?.Volumes, disk];

        return targets.Select((target, i) => sizes[i] is { } size
            ? new ScanResult(target, size)
            : new ScanResult(target, 0, i == sizes.Length - 1 || (problem is null && disk is null) ? "No existe en este equipo" : problem)).ToList();
    }

    internal sealed record Usage(long Images, long Containers, long Volumes, long Cache, long ReclaimableCache)
    {
        public long Total => Images + Containers + Volumes + Cache;
    }

    private static async Task<(Usage?, string? Problem)> ReadUsageAsync(IToolRunner tools, CancellationToken cancel)
    {
        if (tools.Find("docker") is not { } docker) return (null, "Docker no está instalado");
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limited.CancelAfter(Timeout);
        try
        {
            ToolResult result = await tools.RunAsync(docker, UsageCommand, limited.Token);
            if (result.ExitCode != 0) return (null, "Abre Docker Desktop y analiza de nuevo para verlo");
            return Parse(result.Output) is { } usage ? (usage, null) : (null, "No se entiende la respuesta de Docker");
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { return (null, "Docker no respondió a tiempo"); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return (null, "No se pudo consultar a Docker"); }
    }

    /// <summary>Una línea JSON por tipo. Devuelve null si falta alguno: mejor sin dato que con uno falso.</summary>
    internal static Usage? Parse(string output)
    {
        var size = new Dictionary<string, long>();
        var reclaimable = new Dictionary<string, long>();
        try
        {
            foreach (string line in output.Split('\n', StringSplitOptions.TrimEntries).Where(l => l.StartsWith('{')))
            {
                using JsonDocument json = JsonDocument.Parse(line);
                string type = json.RootElement.GetProperty("Type").GetString()!;
                size[type] = ParseSize(json.RootElement.GetProperty("Size").GetString()!);
                reclaimable[type] = ParseSize(json.RootElement.GetProperty("Reclaimable").GetString()!);
            }
            return new Usage(size["Images"], size["Containers"], size["Local Volumes"], size["Build Cache"], reclaimable["Build Cache"]);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Docker usa unidades decimales: «1.234GB (50%)».</summary>
    private static long ParseSize(string text)
    {
        Match match = SizePattern().Match(text);
        if (!match.Success) throw new FormatException(text);
        double unit = Math.Pow(1000, "BKMGT".IndexOf(char.ToUpperInvariant(match.Groups[2].Value[0])));
        return (long)(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * unit);
    }

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)\s*(B|kB|MB|GB|TB)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SizePattern();

    private static long? DiskSize(string path)
    {
        try
        {
            using FileHandle file = FileHandle.OpenToInspect(path);
            return file.DiskSize;
        }
        catch (Win32Exception) { return null; }
    }
}
