using System.Diagnostics;

namespace LiberaPC.Tests;

/// <summary>Carpeta temporal propia de cada prueba. Nada fuera de ella se toca.</summary>
internal sealed class TestFolder : IDisposable
{
    public string Root { get; } =
        Directory.CreateDirectory(Path.Join(Path.GetTempPath(), $"LiberaPC.Tests.{Guid.NewGuid():N}")).FullName;

    private readonly List<string> _junctions = [];

    public string At(string relative) => Path.Join(Root, relative);

    public string Dir(string relative) => Directory.CreateDirectory(At(relative)).FullName;

    public string File(string relative, int size = 10)
    {
        string path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    public string Junction(string relative, string target)
    {
        string link = At(relative);
        Run("mklink", "/J", link, target);
        _junctions.Add(link);
        return link;
    }

    public string HardLink(string relative, string existing)
    {
        string link = At(relative);
        Run("mklink", "/H", link, existing);
        return link;
    }

    /// <summary>Quita primero los junctions, sin seguirlos: el borrado recursivo de .NET falla con ellos.</summary>
    public void Dispose()
    {
        foreach (string link in _junctions) Directory.Delete(link, recursive: false);
        foreach (string file in Directory.EnumerateFiles(Root, "*",
                     new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            System.IO.File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(Root, recursive: true);
    }

    private static void Run(params string[] args)
    {
        var start = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("/c");
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using Process process = Process.Start(start)!;
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode, "No se pudo crear el enlace de prueba");
    }
}
