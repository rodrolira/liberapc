using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using LiberaPC.App.Mvvm;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App.Entries;

public sealed class LargeFilesViewModel(MainViewModel main) : EntriesViewModel(main)
{
    private const int MaxFiles = 50;

    public override string Name => "Archivos grandes";
    public override string LoadText => "_Buscar archivos grandes";
    public override string Hint => $"Los {MaxFiles} archivos que más ocupan en tus discos. LiberaPC solo abre su ubicación: no los borra.";

    protected override async Task<string> LoadAsync(CancellationToken cancel)
    {
        Main.Report("Recorriendo los discos…");
        var progress = new Progress<long>(seen =>
        {
            if (Main.IsBusy && !cancel.IsCancellationRequested) Main.Report($"Recorriendo los discos… {seen:N0} archivos revisados");
        });
        IReadOnlyList<LargeFile> files = await LargeFileScanner.FindAsync(LargeFileScanner.FixedDrives(), MaxFiles,
            TargetCatalog.For(UserFolders.Current()), progress, cancel);
        Show(files.Select(ToRow));
        return $"{files.Count} archivos: ocupan {SizeText.Format(files.Sum(f => f.Size))} en total. No se ha modificado nada.";
    }

    private EntryRow ToRow(LargeFile file) => new(Path.GetFileName(file.Path),
        $"{Path.GetDirectoryName(file.Path)} · Modificado: {file.ModifiedUtc.ToLocalTime():dd/MM/yyyy}",
        file.Explanation, file.Risk, SizeText.Format(file.Size), "Abrir ubicación",
        new RelayCommand(() => OpenLocation(file.Path), () => true));

    private void OpenLocation(string path)
    {
        if (!File.Exists(path))
        {
            Main.Report($"Ya no existe: {path}");
            return;
        }
        try
        {
            string explorer = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorer) { Arguments = $"/select,\"{path}\"" })?.Dispose();
        }
        catch (Win32Exception e) { Main.Report($"No se pudo abrir la ubicación: {e.Message}"); }
    }
}
