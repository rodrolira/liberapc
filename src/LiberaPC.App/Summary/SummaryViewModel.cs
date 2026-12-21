using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using LiberaPC.App.Mvvm;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App.Summary;

public sealed class SummaryViewModel : ObservableObject
{
    private CancellationTokenSource? _cancel;
    private string _total = "", _used = "", _free = "", _recoverable = "—", _breakdown = "Pulsa Analizar para calcularlo";
    private string _status = "Analizar solo lee: no borra ni cambia nada.";
    private double _usedPercent, _progress;
    private bool _isScanning;

    public SummaryViewModel()
    {
        ScanCommand = new RelayCommand(async () => await ScanAsync(), () => !IsScanning);
        CancelCommand = new RelayCommand(() => _cancel?.Cancel(), () => IsScanning && _cancel is { IsCancellationRequested: false });
        ReadDrive();
    }

    public ICommand ScanCommand { get; }
    public ICommand CancelCommand { get; }
    public ObservableCollection<ResultRow> Rows { get; } = [];

    public string Total { get => _total; private set => Set(ref _total, value); }
    public string Used { get => _used; private set => Set(ref _used, value); }
    public string Free { get => _free; private set => Set(ref _free, value); }
    public string Recoverable { get => _recoverable; private set => Set(ref _recoverable, value); }
    public string Breakdown { get => _breakdown; private set => Set(ref _breakdown, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public double UsedPercent { get => _usedPercent; private set => Set(ref _usedPercent, value); }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public bool IsScanning { get => _isScanning; private set => Set(ref _isScanning, value); }

    private async Task ScanAsync()
    {
        IReadOnlyList<ScanTarget> targets = TargetCatalog.For(UserFolders.Current());
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        IsScanning = true;
        CommandManager.InvalidateRequerySuggested();
        Rows.Clear();
        Progress = 0;
        ShowRecoverable();
        ReadDrive();
        Status = "Analizando…";

        var progress = new Progress<ScanProgress>(p =>
        {
            if (p.Finished is { } result) AddInCatalogOrder(result, targets);
            Progress = 100.0 * Rows.Count / targets.Count;
            ShowRecoverable();
            if (IsScanning && !cancel.IsCancellationRequested && Rows.Count < targets.Count)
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
            _cancel = null;
            IsScanning = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void AddInCatalogOrder(ScanResult result, IReadOnlyList<ScanTarget> targets)
    {
        List<ScanTarget> order = targets.ToList();
        int position = Rows.Count(r => order.IndexOf(r.Result.Target) < order.IndexOf(result.Target));
        Rows.Insert(position, new ResultRow(result));
    }

    private void ShowRecoverable()
    {
        long Sum(RiskLevel risk) => Rows.Where(r => r.Risk == risk).Sum(r => r.Result.RecoverableBytes);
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
        catch (IOException e) { Status = $"No se pudo leer el disco: {e.Message}"; }
    }
}
