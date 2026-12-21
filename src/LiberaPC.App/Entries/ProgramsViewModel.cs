using System.ComponentModel;
using System.Diagnostics;
using LiberaPC.App.Mvvm;
using LiberaPC.Core.Programs;
using LiberaPC.Core.Scanning;

namespace LiberaPC.App.Entries;

public sealed class ProgramsViewModel(MainViewModel main, Uninstaller uninstaller, Func<InstalledProgram, bool> confirm)
    : EntriesViewModel(main)
{
    private const string Unknown = "desconocido";

    public override string Name => "Programas";
    public override string LoadText => "_Buscar programas";
    public override bool ShowsSimulation => true;
    public override string Hint =>
        "El último inicio es el que Windows registró desde el menú o el Explorador; el programa pudo usarse después de otra forma. " +
        "Las apps de la Microsoft Store se administran en Configuración.";

    protected override async Task<string> LoadAsync(CancellationToken cancel)
    {
        Main.Report("Buscando programas y midiendo los que no declaran su tamaño…");
        IReadOnlyList<InstalledProgram> programs = await Task.Run(() => ProgramCatalog.Load(cancel), cancel);
        Show(programs.Select(ToRow));
        return $"{programs.Count} programas encontrados. No se ha modificado nada.";
    }

    private EntryRow ToRow(InstalledProgram program)
    {
        string details = string.Join(" · ", new[]
        {
            program.Publisher,
            $"Instalado: {program.Installed?.ToString("dd/MM/yyyy") ?? Unknown}",
            $"Último inicio registrado: {program.LastStart?.ToString("dd/MM/yyyy") ?? Unknown}",
        }.Where(t => t.Length > 0));
        (string text, RelayCommand? action) = program switch
        {
            { Risk: RiskLevel.Protected } => ("", null),
            { Command: null } => ("Configuración", new RelayCommand(OpenSettings, () => true)),
            _ => ("Desinstalar…", new RelayCommand(() => Uninstall(program), () => !Main.IsBusy)),
        };
        return new EntryRow(program.Name, details, program.Consequence, program.Risk,
            program.Size is { } size ? SizeText.Format(size) : Unknown, text, action);
    }

    private void Uninstall(InstalledProgram program)
    {
        bool simulate = Main.IsSimulation;
        if (!simulate && !confirm(program))
        {
            Main.Report("Desinstalación cancelada. No se ha modificado nada.");
            return;
        }
        Main.Report(uninstaller.Uninstall(program, simulate, confirmed: !simulate));
        Main.IsSimulation = true;
    }

    private void OpenSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose();
            Main.Report("Este programa se desinstala desde Configuración de Windows.");
        }
        catch (Win32Exception e) { Main.Report($"No se pudo abrir Configuración: {e.Message}"); }
    }
}
