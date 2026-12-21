using LiberaPC.Core.Scanning;

namespace LiberaPC.Core.Programs;

public sealed record UninstallCommand(string Executable, string Arguments)
{
    public override string ToString() => $"\"{Executable}\" {Arguments}".TrimEnd();
}

/// <param name="Size">null si el programa no lo declara y no se puede medir.</param>
/// <param name="LastStart">Último inicio que Windows registró desde el menú o el Explorador; null si no hay dato.</param>
/// <param name="Command">null si el desinstalador no se puede abrir de forma segura desde aquí.</param>
public sealed record InstalledProgram(string Name, string Publisher, long? Size, DateOnly? Installed, DateTime? LastStart,
    RiskLevel Risk, string Consequence, UninstallCommand? Command);

/// <summary>Datos tal como están en el registro de Windows.</summary>
internal sealed record RawProgram(string Name, string Publisher, long SizeKb, string InstallDate, string Folder,
    string Icon, string UninstallString, bool CannotRemove);
