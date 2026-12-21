using System.ComponentModel;
using System.Diagnostics;

namespace LiberaPC.Core.Cleaning;

/// <summary>Comando oficial de limpieza. La carpeta va siempre indicada en los argumentos o en el entorno.</summary>
public sealed record ToolCommand(string Tool, IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string>? Environment = null)
{
    public override string ToString() => string.Join(' ',
        (Environment ?? new Dictionary<string, string>()).Select(v => $"{v.Key}={v.Value}")
        .Append(Tool)
        .Concat(Arguments.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)));
}

public sealed record ToolResult(int ExitCode, string Output);

public interface IToolRunner
{
    /// <summary>Ruta completa de la herramienta, o null si no está instalada.</summary>
    string? Find(string tool);
    Task<ToolResult> RunAsync(string executable, ToolCommand command, CancellationToken cancel);
}

public sealed class ToolRunner(string? searchPath = null) : IToolRunner
{
    // En un .cmd, cmd.exe interpretaría estos caracteres como parte de otro comando.
    private const string UnsafeForCmd = "&|<>^%!\"\r\n";
    private const int OutputLimit = 4000;

    public string? Find(string tool) =>
        (searchPath ?? Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => folder.Trim('"'))
            .Where(Path.IsPathFullyQualified)
            .SelectMany(folder => new[] { ".exe", ".cmd" }.Select(ext => Path.Join(folder, tool + ext)))
            .FirstOrDefault(File.Exists);

    public async Task<ToolResult> RunAsync(string executable, ToolCommand command, CancellationToken cancel)
    {
        bool isScript = executable.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
        if (isScript && command.Arguments.Append(executable).Any(a => a.AsSpan().IndexOfAny(UnsafeForCmd) >= 0))
            throw new InvalidOperationException("La ruta contiene caracteres que no se pueden pasar al comando de forma segura.");

        var start = new ProcessStartInfo(executable, command.Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // Carpeta neutra: así no se aplica la configuración de ningún proyecto.
            WorkingDirectory = Environment.SystemDirectory,
        };
        foreach ((string name, string value) in command.Environment ?? new Dictionary<string, string>())
            start.Environment[name] = value;

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("No se pudo iniciar.");
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        Task<string> error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        string text;
        try
        {
            await process.WaitForExitAsync(cancel);
            // Un proceso hijo puede seguir vivo con la salida abierta: cancelar también debe funcionar aquí.
            text = $"{await output.WaitAsync(cancel)}\n{await error.WaitAsync(cancel)}".Trim();
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException) { /* Ya terminó. */ }
            throw;
        }
        return new ToolResult(process.ExitCode, text.Length > OutputLimit ? text[^OutputLimit..] : text);
    }
}
