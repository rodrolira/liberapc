using System.ComponentModel;
using LiberaPC.Core.Safety;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Core.Cleaning;

/// <param name="Detail">Frase para el usuario sobre lo que ocurrió.</param>
/// <param name="ToolOutput">Respuesta de la herramienta cuando falla; solo va al registro.</param>
public sealed record CleanupOutcome(ScanTarget Target, bool Simulated, bool Succeeded, long FreedBytes, string Detail,
    IReadOnlyList<SkippedItem> Skipped, string? ToolOutput = null);

public sealed record CleanupReport(bool Simulated, bool Cancelled, IReadOnlyList<CleanupOutcome> Outcomes,
    string LogPath, bool LogHasGaps)
{
    public long FreedBytes => Outcomes.Sum(o => o.FreedBytes);
}

public sealed class CleanupService(string logFolder, IToolRunner tools, Func<long> recycleBinSize, Action emptyRecycleBin)
{
    private static readonly IReadOnlyList<SkippedItem> NoSkipped = [];
    /// <summary>Así lo dicen uv, npm y Windows, en inglés y en español.</summary>
    private static readonly string[] InUseTexts =
        ["in-use", "in use", "EBUSY", "being used by another process", "siendo utilizado por otro proceso", "está siendo usado"];

    public static string DefaultLogFolder { get; } =
        Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiberaPC", "registros");

    public string LogFolder => logFolder;

    public CleanupHistory ReadHistory() => CleanupLog.ReadHistory(logFolder);

    public static CleanupService ForThisPc() => new(DefaultLogFolder,
        new ToolRunner(), RecycleBin.GetSize, RecycleBin.Empty);

    /// <summary>
    /// Limpia lo seleccionado. Por defecto solo simula; la limpieza real exige además la confirmación del usuario.
    /// </summary>
    public Task<CleanupReport> CleanAsync(IReadOnlyList<ScanResult> selected, bool simulate = true,
        bool confirmed = false, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        if (!simulate && !confirmed)
            throw new InvalidOperationException("La limpieza real necesita la confirmación del usuario.");
        if (selected.Any(r => r.Target.Risk == RiskLevel.Protected))
            throw new InvalidOperationException("Hay un elemento protegido en la selección.");

        return Task.Run(async () =>
        {
            using var log = new CleanupLog(logFolder, simulate);
            var outcomes = new List<CleanupOutcome>();
            bool cancelled = false;
            foreach (ScanResult result in selected)
            {
                if (cancelled = cancel.IsCancellationRequested) break;
                progress?.Report(result.Target.Name);
                log.Start(result.Target.Name);
                (CleanupOutcome outcome, IReadOnlyList<CleanItem> processed, cancelled) =
                    await CleanOneAsync(result, simulate, confirmed, cancel);
                log.Add(outcome, processed);
                outcomes.Add(outcome);
                if (cancelled) break;
            }
            if (cancelled) log.Write("\nCancelado por el usuario.");
            return new CleanupReport(simulate, cancelled, outcomes, log.FilePath, log.HasGaps);
        }, CancellationToken.None);
    }

    private async Task<(CleanupOutcome, IReadOnlyList<CleanItem>, bool Cancelled)> CleanOneAsync(ScanResult result,
        bool simulate, bool confirmed, CancellationToken cancel)
    {
        CleanupOutcome Outcome(bool ok, long bytes, string detail) =>
            new(result.Target, simulate, ok, bytes, detail, NoSkipped);
        try
        {
            switch (result.Target.Method)
            {
                case CleanMethod.RecycleBin:
                    if (recycleBinSize() != result.RecoverableBytes)
                        return (Outcome(false, 0, "Saltado: la Papelera cambió después del análisis. Analiza de nuevo."), [], false);
                    if (!simulate) emptyRecycleBin();
                    return (Outcome(true, result.RecoverableBytes,
                        simulate ? "Se vaciaría la Papelera." : "Papelera vaciada."), [], false);
                case CleanMethod.None:
                    throw new InvalidOperationException("LiberaPC no borra este elemento.");
                case CleanMethod.DockerBuildCache:
                    return (await PruneDockerAsync(result, simulate, Outcome, cancel), [], false);
                case CleanMethod.OfficialCommand:
                    return (await RunToolAsync(result, simulate, Outcome, cancel), [], false);
                default:
                    return CleanFiles(result, simulate, confirmed, cancel);
            }
        }
        catch (OperationCanceledException)
        {
            return (Outcome(false, 0, "Cancelado a mitad: puede haberse borrado una parte. Analiza de nuevo."), [], true);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException || DiskScanner.IsReadError(e))
        {
            return (Outcome(false, 0, $"No se pudo limpiar: {e.GetBaseException().Message}"), [], false);
        }
    }

    private static (CleanupOutcome, IReadOnlyList<CleanItem>, bool) CleanFiles(ScanResult result, bool simulate,
        bool confirmed, CancellationToken cancel)
    {
        ScanTarget target = result.Target;
        CleanPlan plan = result.Plan ?? throw new InvalidOperationException("Falta el análisis previo.");
        if (target.Method == CleanMethod.UnusedPlaywright && IsBackInUse(target, plan))
            throw new InvalidOperationException("un proyecto volvió a usar una de estas versiones. Analiza de nuevo.");
        CleanReport report = new SafeCleaner(DiskScanner.GuardFor(target)).Execute(plan, simulate, confirmed, cancel);
        int files = report.Processed.Count(i => !i.IsDirectory);
        string detail = $"{files:N0} archivos {(simulate ? "se borrarían" : "borrados")}, {report.Skipped.Count:N0} saltados y {plan.Skipped.Count:N0} conservados por ser recientes o estar protegidos.";
        return (new CleanupOutcome(target, simulate, true, report.FreedBytes, detail,
                [.. plan.Skipped, .. report.Skipped]),
            report.Processed, report.Cancelled);
    }

    /// <summary>Solo la caché de compilación. Informa 0 bytes porque Windows no los recupera hasta compactar.</summary>
    private async Task<CleanupOutcome> PruneDockerAsync(ScanResult result, bool simulate,
        Func<bool, long, string, CleanupOutcome> outcome, CancellationToken cancel)
    {
        ToolCommand command = result.Target.Command ?? throw new InvalidOperationException("Falta el comando oficial.");
        if (tools.Find(command.Tool) is not { } executable) return outcome(false, 0, "Saltado: Docker no está instalado.");
        if (simulate) return outcome(true, 0, $"Se vaciaría la caché dentro de Docker. Se ejecutaría: {command}");

        ToolResult run = await tools.RunAsync(executable, command, cancel);
        return run.ExitCode == 0
            ? outcome(true, 0, "Caché vaciada dentro de Docker. Para recuperar el espacio en Windows, sigue la guía de compactación.")
            : outcome(false, 0, $"Docker terminó con el error {run.ExitCode}. El detalle está en el registro.") with { ToolOutput = run.Output };
    }

    /// <summary>Entre el análisis y el borrado se pudo instalar un proyecto que necesita ese navegador.</summary>
    private static bool IsBackInUse(ScanTarget target, CleanPlan plan)
    {
        List<string> unused = PlaywrightBrowsers.FindUnused(target.Path).Select(p => FileHandle.ToLongPath(p) + '\\').ToList();
        return plan.Items.Any(item =>
            !unused.Exists(folder => (item.Path + '\\').StartsWith(folder, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task<CleanupOutcome> RunToolAsync(ScanResult result, bool simulate,
        Func<bool, long, string, CleanupOutcome> outcome, CancellationToken cancel)
    {
        ScanTarget target = result.Target;
        ToolCommand command = target.Command ?? throw new InvalidOperationException("Falta el comando oficial.");

        // El comando borra por su cuenta: la carpeta se valida justo antes.
        DiskScanner.GuardFor(target);
        if (DiskScanner.PassesThroughLink(target.Path)) return outcome(false, 0, "Saltado: la carpeta es ahora un enlace.");
        if (tools.Find(command.Tool) is not { } executable)
            return outcome(false, 0, $"Saltado: no se encontró «{command.Tool}» en este equipo.");
        if (simulate) return outcome(true, result.RecoverableBytes, $"Se ejecutaría: {command}");

        ToolResult run = await tools.RunAsync(executable, command, cancel);
        string detail = run.ExitCode == 0
            ? $"Ejecutado: {command}"
            : ExplainFailure(command.Tool, run);
        long freed = 0;
        try
        {
            long left = Directory.Exists(target.Path) ? DiskMeasurer.MeasureRecoverable(target.Path, cancel) : 0;
            freed = Math.Max(0, result.RecoverableBytes - left);
        }
        catch (Exception e) when (e is OperationCanceledException || DiskScanner.IsReadError(e))
        {
            // El comando ya terminó: su resultado vale aunque no se pueda medir.
            detail += " No se pudo medir cuánto liberó.";
        }
        return outcome(run.ExitCode == 0, freed, detail) with
        {
            ToolOutput = run.ExitCode == 0 ? null : $"{command}{Environment.NewLine}{run.Output}",
        };
    }

    private static string ExplainFailure(string tool, ToolResult run) =>
        InUseTexts.Any(text => run.Output.Contains(text, StringComparison.OrdinalIgnoreCase))
            ? $"Otro programa está usando «{tool}». Cierra los que lo usen, como editores o servidores MCP, e inténtalo de nuevo."
            : $"«{tool}» terminó con el error {run.ExitCode}. El detalle está en el registro.";
}
