using System.Security;
using LiberaPC.Core.Scanning;
using Microsoft.Win32;

namespace LiberaPC.Core.Programs;

/// <summary>Programas instalados. Solo lee el registro; nunca escribe en él.</summary>
public static class ProgramCatalog
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string StartsKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";
    private const int StartRecordSize = 72, StartTimeOffset = 60;

    public static IReadOnlyList<InstalledProgram> Load(CancellationToken cancel) => Build(ReadPrograms(), ReadStarts(), File.Exists,
        folder => DiskMeasurer.MeasureAll([folder], cancel));

    internal static IReadOnlyList<InstalledProgram> Build(IEnumerable<RawProgram> raw, IEnumerable<(string, DateTime)> starts,
        Func<string, bool> fileExists, Func<string, long> measure)
    {
        var programs = raw.DistinctBy(p => (p.Name, p.UninstallString))
            .Select(p => (Raw: p, Folder: ProgramRules.OwnFolder(p))).ToList();
        // Un complemento puede apuntar a la carpeta de su programa: no se sabe de quién son el tamaño ni el uso.
        HashSet<string> ambiguous = programs.Where(p => p.Folder is not null)
            .GroupBy(p => p.Folder!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> folders = programs.Select(p => p.Folder).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Dictionary<string, DateTime> lastStart = ProgramRules.LastStartByFolder(folders, starts);

        return programs.Select(p =>
        {
            (RiskLevel risk, string consequence) = ProgramRules.Classify(p.Raw.Name, p.Raw.Publisher, p.Folder ?? "");
            // Una carpeta que contiene la de otro programa daría un tamaño engañoso.
            bool owned = p.Folder is not null && !ambiguous.Contains(p.Folder);
            bool measurable = owned && p.Folder is { } own && !folders.Exists(f => f.Length > own.Length && ProgramRules.IsInside(f, own));
            long? size = p.Raw.SizeKb > 0 ? p.Raw.SizeKb * 1024 : measurable ? measure(p.Folder!) : null;
            return new InstalledProgram(p.Raw.Name, p.Raw.Publisher, size is 0 ? null : size,
                ProgramRules.ParseDate(p.Raw.InstallDate),
                owned && lastStart.TryGetValue(p.Folder!, out DateTime time) ? time : null,
                risk, consequence,
                risk == RiskLevel.Protected || p.Raw.CannotRemove ? null : ProgramRules.ParseCommand(p.Raw.UninstallString, fileExists));
        }).OrderByDescending(p => p.Size ?? -1).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static List<RawProgram> ReadPrograms()
    {
        var result = new List<RawProgram>();
        foreach ((RegistryHive hive, RegistryView view) in new[]
                 {
                     (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32),
                     (RegistryHive.CurrentUser, RegistryView.Default),
                 })
        {
            using RegistryKey root = RegistryKey.OpenBaseKey(hive, view);
            using RegistryKey? list = root.OpenSubKey(UninstallKey);
            foreach (string name in list?.GetSubKeyNames() ?? [])
            {
                try
                {
                    using RegistryKey? key = list!.OpenSubKey(name);
                    if (key is not null && Read(key) is { } program) result.Add(program);
                }
                catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
                {
                    // Una entrada ilegible no impide mostrar las demás.
                }
            }
        }
        return result;
    }

    /// <summary>Omite lo mismo que Configuración: actualizaciones y componentes internos.</summary>
    private static RawProgram? Read(RegistryKey key)
    {
        string Text(string name) => key.GetValue(name)?.ToString() ?? "";
        long Number(string name) => key.GetValue(name) is int value ? (uint)value : 0;

        if (Text("DisplayName").Trim() is not { Length: > 0 } name) return null;
        if (Number("SystemComponent") == 1 || Text("ParentKeyName").Length > 0) return null;
        return new RawProgram(name, Text("Publisher").Trim(), Number("EstimatedSize"), Text("InstallDate"),
            Text("InstallLocation"), Text("DisplayIcon"), Text("UninstallString"), Number("NoRemove") == 1);
    }

    private static List<(string, DateTime)> ReadStarts()
    {
        var result = new List<(string, DateTime)>();
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartsKey);
        foreach (string encoded in key?.GetValueNames() ?? [])
        {
            if (key!.GetValue(encoded) is not byte[] { Length: StartRecordSize } data) continue;
            long time = BitConverter.ToInt64(data, StartTimeOffset);
            string path = ProgramRules.Rot13(encoded);
            if (time <= 0 || time > DateTime.Now.AddDays(1).ToFileTime() || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            // «{GUID}\Steam\Steam.exe»: el GUID es una carpeta conocida.
            if (path.StartsWith('{') && path.IndexOf('}') is > 0 and var end && Guid.TryParse(path[..(end + 1)], out Guid folder))
                path = KnownFolders.Get(folder) + path[(end + 1)..];
            result.Add((path, DateTime.FromFileTime(time)));
        }
        return result;
    }
}
