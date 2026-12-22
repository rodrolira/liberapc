using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using LiberaPC.App.Entries;
using LiberaPC.App.Modules;
using LiberaPC.App.Mvvm;
using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Programs;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App;

public sealed class MainViewModel : ObservableObject
{
    private readonly CleanupService _cleanup;
    private readonly Func<IReadOnlyList<ResultRow>, bool> _confirm;
    private string? _logPath;
    private bool _isSimulation = true;
    private Action? _closeWindow;
    private CancellationTokenSource? _cancel;
    private string _total = "", _used = "", _free = "", _recoverable = "—", _breakdown = "Pulsa Analizar para calcularlo";
    private string _status = "Analizar solo lee: no borra ni cambia nada.";
    private string _otherDrives = "", _history = "";
    private double _usedPercent, _progress;
    private bool _isBusy, _isIndeterminate;

    public MainViewModel(CleanupService cleanup, Func<IReadOnlyList<ResultRow>, bool> confirm,
        Uninstaller uninstaller, Func<InstalledProgram, bool> confirmUninstall)
    {
        _cleanup = cleanup;
        _confirm = confirm;
        Summary = new ModuleViewModel("Resumen", this, showsAll: true);
        Temporary = new ModuleViewModel(TargetCatalog.Temporary, this);
        Development = new ModuleViewModel(TargetCatalog.Development, this);
        Docker = new ModuleViewModel(TargetCatalog.Docker, this);
        Claude = new ModuleViewModel(TargetCatalog.Claude, this);
        Programs = new ProgramsViewModel(this, uninstaller, confirmUninstall);
        LargeFiles = new LargeFilesViewModel(this);
        CopyGuideCommand = new RelayCommand(CopyGuide, () => true);
        OpenLogCommand = new RelayCommand(OpenLog, () => _logPath is not null);
        OpenLogFolderCommand = new RelayCommand(OpenLogFolder, () => true);
        OpenStorageCommand = new RelayCommand(OpenStorage, () => true);
        ScanCommand = new RelayCommand(async () => await ScanAsync(), () => !IsBusy);
        CancelCommand = new RelayCommand(() => _cancel?.Cancel(), () => IsBusy && _cancel is { IsCancellationRequested: false });
        ReadDrive();
    }

    public ICommand ScanCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand OpenLogCommand { get; }
    public ICommand OpenLogFolderCommand { get; }
    public ICommand OpenStorageCommand { get; }
    public ObservableCollection<ResultRow> Rows { get; } = [];
    public ModuleViewModel Summary { get; }
    public ModuleViewModel Temporary { get; }
    public ModuleViewModel Development { get; }
    public ModuleViewModel Docker { get; }
    public ModuleViewModel Claude { get; }
    public ProgramsViewModel Programs { get; }
    public LargeFilesViewModel LargeFiles { get; }
    public ICommand CopyGuideCommand { get; }
    public string CompactScript { get; } = DockerGuide.DiskpartScript(UserFolders.Current());

    public bool IsCleaning { get; private set; }

    /// <summary>Activado por defecto, y se vuelve a activar tras cada borrado real.</summary>
    public bool IsSimulation { get => _isSimulation; set => Set(ref _isSimulation, value); }

    public string Total { get => _total; private set => Set(ref _total, value); }
    public string Used { get => _used; private set => Set(ref _used, value); }
    public string Free { get => _free; private set => Set(ref _free, value); }
    public string Recoverable { get => _recoverable; private set => Set(ref _recoverable, value); }
    public string Breakdown { get => _breakdown; private set => Set(ref _breakdown, value); }
    /// <summary>Espacio de los discos que no son el de Windows, o vacío si no hay más.</summary>
    public string OtherDrives { get => _otherDrives; private set => Set(ref _otherDrives, value); }
    public string History { get => _history; private set => Set(ref _history, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public double UsedPercent { get => _usedPercent; private set => Set(ref _usedPercent, value); }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    /// <summary>La duración no se puede prever.</summary>
    public bool IsIndeterminate { get => _isIndeterminate; private set => Set(ref _isIndeterminate, value); }

    public void Report(string status) => Status = status;

    /// <summary>Ejecuta una búsqueda de solo lectura, con el botón Cancelar activo.</summary>
    public async Task RunAsync(Func<CancellationToken, Task<string>> search)
    {
        using var cancel = new CancellationTokenSource();
        Begin(cancel);
        IsIndeterminate = true;
        try { Status = await search(cancel.Token); }
        catch (OperationCanceledException) { Status = "Búsqueda cancelada. No se ha modificado nada."; }
        catch (Exception e) { Status = $"La búsqueda se detuvo por un error: {e.Message}"; }
        finally
        {
            IsIndeterminate = false;
            End();
        }
    }

    private async Task ScanAsync()
    {
        IReadOnlyList<ScanTarget> targets = TargetCatalog.For(UserFolders.Current());
        using var cancel = new CancellationTokenSource();
        Begin(cancel);
        Rows.Clear();
        RefreshModules();
        ShowRecoverable();
        ReadDrive();
        Status = "Analizando…";

        var progress = new Progress<ScanProgress>(p =>
        {
            if (p.Finished is { } result) Rows.Add(new ResultRow(result, RefreshModules));
            Progress = 100.0 * Rows.Count / targets.Count;
            ShowRecoverable();
            if (IsBusy && !cancel.IsCancellationRequested && Rows.Count < targets.Count)
                Status = $"Analizando… {Rows.Count} de {targets.Count} elementos listos, {p.FilesSeen:N0} archivos revisados";
        });
        try
        {
            await DiskScanner.ScanAsync(targets, progress, cancel.Token);
            Status = "Análisis terminado. No se ha modificado nada.";
        }
        catch (OperationCanceledException)
        {
            Status = "Análisis cancelado: los datos son parciales. No se ha modificado nada.";
        }
        catch (Exception e)
        {
            Status = $"El análisis se detuvo por un error: {e.Message}";
        }
        finally
        {
            End();
        }
    }

    /// <summary>Simula o, si el modo simulación está apagado, pide confirmación y borra.</summary>
    public async Task CleanAsync(IReadOnlyList<ResultRow> rows)
    {
        bool simulate = IsSimulation;
        if (!simulate && !_confirm(rows))
        {
            Status = "Borrado cancelado. No se ha modificado nada.";
            return;
        }

        using var cancel = new CancellationTokenSource();
        Begin(cancel);
        IsCleaning = true;
        int started = 0;
        var progress = new Progress<string>(name =>
        {
            Progress = 100.0 * started++ / rows.Count;
            if (IsBusy) Status = $"{(simulate ? "Simulando" : "Limpiando")}: {name}…";
        });
        try
        {
            CleanupReport report = await _cleanup.CleanAsync(rows.Select(r => r.Result).ToList(), simulate,
                confirmed: !simulate, progress, cancel.Token);
            _logPath = report.LogPath;
            Progress = 100;
            Status = Describe(report);
            if (!simulate)
            {
                MarkCleaned(report);
                await LoadHistoryAsync();
            }
        }
        catch (Exception e)
        {
            Status = $"La limpieza se detuvo por un error: {e.Message}";
        }
        finally
        {
            if (!simulate) IsSimulation = true;
            ReadDrive();
            IsCleaning = false;
            End();
        }
        _closeWindow?.Invoke();
    }

    /// <summary>Detiene la limpieza de forma ordenada y después cierra la ventana.</summary>
    public void CloseAfterCleaning(Action close)
    {
        _closeWindow = close;
        _cancel?.Cancel();
        Status = "Deteniendo la limpieza para cerrar…";
    }

    private static string Describe(CleanupReport report)
    {
        string size = SizeText.Format(report.FreedBytes);
        bool onlyDocker = report.Outcomes.All(o => o.Target.Method == CleanMethod.DockerBuildCache);
        string text = report.Simulated ? "Simulación terminada, no se ha borrado nada." : "Limpieza terminada.";
        if (!onlyDocker) text += report.Simulated ? $" Se liberarían hasta {size}." : $" Liberados unos {size}.";
        if (report.Cancelled) text = "Cancelado antes de terminar. " + text;
        int skipped = report.Outcomes.Sum(o => o.Skipped.Count);
        if (skipped > 0) text += $" {skipped:N0} elementos se conservan por ser recientes, estar protegidos o en uso.";
        foreach (CleanupOutcome item in report.Outcomes.Where(o => !o.Succeeded || o.Target.Method == CleanMethod.DockerBuildCache))
            text += $"\n{item.Target.Name}: {item.Detail}";
        if (report.LogHasGaps) text += "\nEl registro está incompleto porque no se pudo escribir en el disco.";
        return text;
    }

    /// <summary>El análisis anterior ya no vale para lo que se acaba de limpiar.</summary>
    private void MarkCleaned(CleanupReport report)
    {
        foreach (CleanupOutcome outcome in report.Outcomes)
        {
            int index = Rows.ToList().FindIndex(r => r.Result.Target == outcome.Target);
            if (outcome.Target.Method == CleanMethod.DockerBuildCache)
            {
                Rows[index] = new ResultRow(new ScanResult(outcome.Target, 0, outcome.Detail), RefreshModules);
                continue;
            }
            string note = $"{(outcome.Succeeded ? "Limpiado" : "Sin terminar")}: {SizeText.Format(outcome.FreedBytes)} liberados. Analiza de nuevo para actualizar.";
            Rows[index] = new ResultRow(new ScanResult(outcome.Target, 0, note), RefreshModules);
        }
        RefreshModules();
        ShowRecoverable();
    }

    private void Begin(CancellationTokenSource cancel)
    {
        _cancel = cancel;
        IsBusy = true;
        Progress = 0;
        CommandManager.InvalidateRequerySuggested();
    }

    private void End()
    {
        _cancel = null;
        IsBusy = false;
        CommandManager.InvalidateRequerySuggested();
    }

    private void RefreshModules()
    {
        Summary.Refresh();
        Temporary.Refresh();
        Development.Refresh();
        Docker.Refresh();
        Claude.Refresh();
        CommandManager.InvalidateRequerySuggested();
    }

    private void CopyGuide()
    {
        try
        {
            System.Windows.Clipboard.SetText(CompactScript);
            Status = "Comandos copiados. LiberaPC no los ejecuta: pégalos tú en diskpart.";
        }
        catch (System.Runtime.InteropServices.ExternalException) { Status = "Otro programa está usando el portapapeles. Inténtalo de nuevo."; }
    }

    private void OpenLog()
    {
        try { Process.Start(new ProcessStartInfo(_logPath!) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            Status = $"No se pudo abrir el registro: {_logPath}";
        }
    }

    private void OpenLogFolder()
    {
        if (!Directory.Exists(_cleanup.LogFolder))
        {
            Status = "Aún no hay registros: se crean con la primera limpieza o simulación.";
            return;
        }
        try { Process.Start(new ProcessStartInfo(_cleanup.LogFolder) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { Status = $"No se pudo abrir la carpeta: {_cleanup.LogFolder}"; }
    }

    private void OpenStorage()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true })?.Dispose();
            Status = "Lo que borres desde Configuración lo decide Windows: no pasa por las protecciones de LiberaPC.";
        }
        catch (System.ComponentModel.Win32Exception e) { Status = $"No se pudo abrir Configuración: {e.Message}"; }
    }

    public async Task LoadHistoryAsync()
    {
        try
        {
            CleanupHistory history = await Task.Run(_cleanup.ReadHistory);
            History = history.Count == 0
                ? "Todavía no has hecho ninguna limpieza real."
                : $"Has liberado unos {SizeText.Format(history.FreedBytes)} en {history.Count} {(history.Count == 1 ? "limpieza" : "limpiezas")}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { History = "No se pudo leer el historial."; }
    }

    private void ShowRecoverable()
    {
        long Sum(RiskLevel risk) => Rows.Where(r => r.Risk == risk && r.Result.FreesWindowsSpace).Sum(r => r.Result.RecoverableBytes);
        long safe = Sum(RiskLevel.Safe), review = Sum(RiskLevel.Review);
        Recoverable = SizeText.Format(safe + review);
        Breakdown = $"{SizeText.Format(safe)} seguro · {SizeText.Format(review)} por revisar";
    }

    private void ReadDrive()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            long used = drive.TotalSize - drive.TotalFreeSpace;
            Total = SizeText.Format(drive.TotalSize);
            Used = SizeText.Format(used);
            Free = SizeText.Format(drive.AvailableFreeSpace);
            UsedPercent = 100.0 * used / drive.TotalSize;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Status = $"No se pudo leer el disco: {e.Message}"; }

        // Aparte y sin tocar Status: un disco externo que falla no debe tapar el resultado de una limpieza.
        try
        {
            string windows = Path.GetPathRoot(Environment.SystemDirectory)!;
            OtherDrives = string.Join(" · ", LargeFileScanner.FixedDrives().Where(d => d != windows).Select(d => new DriveInfo(d))
                .Select(d => $"Disco {d.Name} {SizeText.Format(d.AvailableFreeSpace)} libres de {SizeText.Format(d.TotalSize)}"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { OtherDrives = "No se pudieron leer los demás discos."; }
    }
}
