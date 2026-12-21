namespace LiberaPC.Core.Scanning;

public static class DockerGuide
{
    /// <summary>Órdenes para que el usuario las ejecute por su cuenta. LiberaPC nunca las lanza.</summary>
    public static string DiskpartScript(UserFolders folders) => string.Join(Environment.NewLine,
        $"select vdisk file=\"{DockerScanner.DiskPath(folders)}\"",
        "attach vdisk readonly",
        "compact vdisk",
        "detach vdisk",
        "exit");
}
