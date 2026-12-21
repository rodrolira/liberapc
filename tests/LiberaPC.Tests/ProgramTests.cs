using System.ComponentModel;
using LiberaPC.Core.Programs;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

/// <summary>Con datos inventados: ni se lee el registro ni se abre ningún desinstalador.</summary>
[TestClass]
public sealed class ProgramTests
{
    private const string Guid1 = "{56937007-9797-46B0-831B-F6C84E239DAE}";

    private static RawProgram Raw(string name = "App", string publisher = "", long kb = 10, string date = "", string folder = "",
        string icon = "", string uninstall = @"""C:\App\u.exe""", bool fixedApp = false) =>
        new(name, publisher, kb, date, folder, icon, uninstall, fixedApp);

    private static InstalledProgram Build(RawProgram raw, params (string, DateTime)[] starts) =>
        ProgramCatalog.Build([raw], starts, _ => true, _ => 5000).Single();

    [TestMethod]
    [DataRow("MsiExec.exe /I" + Guid1, @"\msiexec.exe", "/X" + Guid1)]
    [DataRow(@"""C:\Archivos App\u.exe"" /S /a=""b c""", @"C:\Archivos App\u.exe", @"/S /a=""b c""")]
    [DataRow(@"C:\Archivos App\u.exe -uninstall", @"C:\Archivos App\u.exe", "-uninstall")]
    [DataRow(@"C:\App\u.exe", @"C:\App\u.exe", "")]
    public void EntiendeLosDesinstaladoresHabituales(string text, string executable, string arguments)
    {
        UninstallCommand command = ProgramRules.ParseCommand(text, f => f is @"C:\Archivos App\u.exe" or @"C:\App\u.exe")!;
        StringAssert.EndsWith(command.Executable, executable);
        Assert.AreEqual(arguments, command.Arguments);
    }

    [TestMethod]
    [DataRow("winget uninstall --product-code X")]
    [DataRow(@"powershell -c ""& 'C:\x\uninstall.ps1'""")]
    [DataRow(@"""C:\Windows\System32\cmd.exe"" /c rmdir /s /q ""D:\X""")]
    [DataRow(@"C:\Windows\SysWOW64\RunDll32.EXE x.dll,Uninstall")]
    [DataRow(@"C:\Windows\System32\msiexec.exe /I" + Guid1 + " /qn")]
    [DataRow(@"""C:\Program Files\PowerShell\7\pwsh.exe"" -c x")]
    [DataRow(@"""C:\App\..\Windows\System32\cmd.exe"" /c x")]
    [DataRow(@"""C:\no-existe\u.exe""")]
    [DataRow(@"\\servidor\u.exe")]
    [DataRow(@"""u.exe""")]
    [DataRow(@"""C:\App\u.exe")]
    [DataRow(@"""C:\App\u.bat""")]
    [DataRow("MsiExec.exe /I" + Guid1 + " & otro.exe")]
    [DataRow("")]
    public void RechazaLoQueNoEntiende(string text) =>
        Assert.IsNull(ProgramRules.ParseCommand(text, f => f is not (@"C:\no-existe\u.exe")));

    [TestMethod]
    [DataRow("Ableton Live 11 Suite", "Ableton")]
    [DataRow("Pigments 7.0.1", "Arturia")]
    [DataRow("NVIDIA Controlador de gráficos 621.14", "NVIDIA Corporation")]
    [DataRow("Realtek High Definition Audio Driver", "Realtek")]
    [DataRow("AMD Chipset Software", "AMD")]
    [DataRow("ASIO4ALL", "Michael Tippach")]
    [DataRow("VB-CABLE, The Virtual Audio Cable", "VB-Audio Software")]
    [DataRow("Intel(R) Wireless Bluetooth(R)", "Intel")]
    [DataRow("AmpliTube 5", "IK Multimedia")]
    [DataRow("PACE License Support Win64", "PACE Anti-Piracy, Inc.")]
    public void NoOfreceDesinstalarMusicaNiControladores(string name, string publisher)
    {
        InstalledProgram program = Build(Raw(name, publisher));
        Assert.AreEqual(RiskLevel.Protected, program.Risk);
        Assert.IsNull(program.Command);
        Assert.ThrowsExactly<InvalidOperationException>(() => new Uninstaller("", _ => Assert.Fail()).Uninstall(program, false, true));
    }

    [TestMethod]
    public void ReconoceUnPluginSinAutorPorSuCarpeta() =>
        Assert.AreEqual(RiskLevel.Protected, Build(Raw("Vocal Splitter", folder: @"C:\Program Files\WAProductions\Vocal Splitter")).Risk);

    [TestMethod]
    public void NoProtegePorParecidosEnElNombre()
    {
        Assert.AreEqual(RiskLevel.Review, Build(Raw("DriversCloud.com", "Cybelsoft")).Risk);
        Assert.AreEqual(RiskLevel.Review, Build(Raw("Outputs Viewer", "X")).Risk);
    }

    [TestMethod]
    [DataRow("20264108")]
    [DataRow("")]
    [DataRow("19000101")]
    [DataRow("29990101")]
    public void UnaFechaImposibleEsDesconocida(string date) => Assert.IsNull(Build(Raw(date: date)).Installed);

    [TestMethod]
    public void ElUltimoInicioEsDelProgramaMasConcretoYNoDelDesinstalador()
    {
        DateTime first = new(2026, 1, 1), second = new(2026, 2, 2), third = new(2026, 3, 3);
        IReadOnlyList<InstalledProgram> programs = ProgramCatalog.Build(
            [Raw("Tienda", folder: @"D:\Tienda\"), Raw("Juego", folder: @"D:\Tienda\juegos\uno"), Raw("Otro", icon: @"D:\Otro\o.exe,0"), Raw("Sin dato")],
            [(@"D:\Tienda\t.exe", first), (@"D:\Tienda\juegos\uno\j.exe", second), (@"D:\Otro\unins000.exe", third), (@"D:\TiendaFalsa\x.exe", third)],
            _ => true, _ => 0);
        InstalledProgram Named(string name) => programs.Single(p => p.Name == name);
        Assert.AreEqual(first, Named("Tienda").LastStart);
        Assert.AreEqual(second, Named("Juego").LastStart);
        Assert.IsNull(Named("Otro").LastStart);
        Assert.IsNull(Named("Sin dato").LastStart);
    }

    [TestMethod]
    public void UnaCarpetaCompartidaNoDaTamanoNiUso()
    {
        IReadOnlyList<InstalledProgram> programs = ProgramCatalog.Build(
            [Raw("Programa", kb: 0, folder: @"D:\App"), Raw("Complemento", kb: 0, icon: @"D:\App\a.exe")],
            [(@"D:\App\a.exe", new DateTime(2026, 1, 1))], _ => true, _ => 5000);
        Assert.IsTrue(programs.All(p => p.Size is null && p.LastStart is null));
    }

    [TestMethod]
    public void MideSoloCarpetasPropias()
    {
        Assert.AreEqual(5000, Build(Raw(kb: 0, folder: @"D:\App")).Size);
        Assert.IsNull(Build(Raw(kb: 0, folder: @"C:\Program Files")).Size);
        Assert.IsNull(Build(Raw(kb: 0, folder: @"C:\Windows\System32")).Size);
        Assert.IsNull(Build(Raw(kb: 0, folder: Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"))).Size);
        Assert.IsNull(Build(Raw(kb: 0)).Size);
    }

    [TestMethod]
    public void DesinstalarSimulaPorDefectoYExigeConfirmacion()
    {
        using var folder = new TestFolder();
        int opened = 0;
        var uninstaller = new Uninstaller(folder.At("registros"), _ => opened++);
        InstalledProgram program = Build(Raw());

        StringAssert.Contains(uninstaller.Uninstall(program), "Simulación");
        Assert.ThrowsExactly<InvalidOperationException>(() => uninstaller.Uninstall(program, simulate: false));
        Assert.AreEqual(0, opened);
        Assert.IsFalse(Directory.Exists(folder.At("registros")));

        uninstaller.Uninstall(program, simulate: false, confirmed: true);
        Assert.AreEqual(1, opened);
        StringAssert.Contains(File.ReadAllText(folder.At(@"registros\desinstalaciones.txt")), "App");
    }

    [TestMethod]
    public void RechazarLaElevacionNoEsUnError()
    {
        using var folder = new TestFolder();
        var uninstaller = new Uninstaller(folder.Root, _ => throw new Win32Exception(1223));
        StringAssert.Contains(uninstaller.Uninstall(Build(Raw()), false, true), "no se ha desinstalado nada");
    }

    [TestMethod]
    public void Rot13() => Assert.AreEqual(@"C:\Steam\Steam.exe", ProgramRules.Rot13(@"P:\Fgrnz\Fgrnz.rkr"));
}
