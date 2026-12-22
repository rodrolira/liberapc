using LiberaPC.Core.Cleaning;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

/// <summary>Ni las herramientas ni la Papelera reales intervienen: se sustituyen por imitaciones.</summary>
[TestClass]
public sealed class CleanupServiceTests
{
    private sealed class FakeTools : IToolRunner
    {
        public bool Installed { get; init; } = true;
        public Func<ToolResult> OnRun { get; init; } = () => new ToolResult(0, "");
        public int Runs { get; private set; }

        public string? Find(string tool) => Installed ? tool : null;

        public Task<ToolResult> RunAsync(string executable, ToolCommand command, CancellationToken cancel)
        {
            Runs++;
            return Task.FromResult(OnRun());
        }
    }

    private readonly TestFolder _folder = new();
    private int _binEmptied;
    private long _binSize = 50;

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private CleanupService Service(IToolRunner? tools = null) =>
        new(_folder.At("registros"), tools ?? new FakeTools(), () => _binSize, () => _binEmptied++);

    private ScanTarget Target(CleanMethod method, string folder = "cache", RiskLevel risk = RiskLevel.Safe) =>
        new("Prueba", folder, _folder.At(folder), risk, "Nada.", method, Command: new ToolCommand("herramienta", ["limpiar"]));

    private static async Task<ScanResult> Scan(ScanTarget target)
    {
        ScanResult? result = null;
        await DiskScanner.ScanAsync([target], new Immediate(p => result = p.Finished ?? result), CancellationToken.None);
        return result!;
    }

    private sealed class Immediate(Action<ScanProgress> action) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => action(value);
    }

    [TestMethod]
    public async Task PorDefectoSimulaTodosLosMetodos()
    {
        string file = _folder.File(@"cache\a.tmp", 100);
        var tools = new FakeTools();
        ScanResult[] selected =
        [
            await Scan(Target(CleanMethod.SafeCleaner)),
            await Scan(Target(CleanMethod.OfficialCommand)),
            new(Target(CleanMethod.RecycleBin), 50),
        ];

        CleanupReport report = await Service(tools).CleanAsync(selected);

        Assert.IsTrue(report.Simulated);
        Assert.AreEqual(250, report.FreedBytes);
        Assert.IsTrue(report.Outcomes.All(o => o.Succeeded));
        Assert.IsTrue(File.Exists(file));
        Assert.AreEqual(0, tools.Runs);
        Assert.AreEqual(0, _binEmptied);
        StringAssert.Contains(File.ReadAllText(report.LogPath), "SIMULACIÓN");
    }

    [TestMethod]
    public async Task ElHistorialSumaSoloLasLimpiezasReales()
    {
        Assert.AreEqual(new CleanupHistory(0, 0), Service().ReadHistory(), "sin carpeta de registros");
        _folder.File(@"cache\a.tmp", 1_234_567);
        _folder.File(@"otra\b.tmp", 1000);
        ScanResult[] selected = [await Scan(Target(CleanMethod.SafeCleaner)), await Scan(Target(CleanMethod.SafeCleaner, "otra"))];

        await Service().CleanAsync(selected);
        Assert.AreEqual(new CleanupHistory(0, 0), Service().ReadHistory(), "solo se simuló");

        long freed = (await Service().CleanAsync(selected, simulate: false, confirmed: true)).FreedBytes;
        Assert.IsGreaterThan(1_000_000, freed);
        Assert.AreEqual(new CleanupHistory(1, freed), Service().ReadHistory());
    }

    [TestMethod]
    [DataRow("Cache is currently in-use, waiting for other uv processes to finish", "Otro programa está usando")]
    [DataRow("npm error code EBUSY", "Otro programa está usando")]
    [DataRow("fallo raro", "terminó con el error 2")]
    public async Task ExplicaElFalloDeLaHerramientaYGuardaSuRespuesta(string output, string expected)
    {
        _folder.File(@"cache\a.tmp", 100);
        var tools = new FakeTools { OnRun = () => new ToolResult(2, output) };

        CleanupReport report = await Service(tools).CleanAsync([await Scan(Target(CleanMethod.OfficialCommand))], simulate: false, confirmed: true);

        CleanupOutcome outcome = report.Outcomes.Single();
        Assert.IsFalse(outcome.Succeeded);
        StringAssert.Contains(outcome.Detail, expected);
        Assert.DoesNotContain(output, outcome.Detail);
        StringAssert.Contains(File.ReadAllText(report.LogPath), output);
    }

    [TestMethod]
    public async Task LaLimpiezaRealExigeConfirmacion()
    {
        string file = _folder.File(@"cache\a.tmp");
        ScanResult result = await Scan(Target(CleanMethod.SafeCleaner));
        Assert.ThrowsExactly<InvalidOperationException>(() => { _ = Service().CleanAsync([result], simulate: false); });
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    public void NoAceptaElementosProtegidos() => Assert.ThrowsExactly<InvalidOperationException>(() =>
    {
        _ = Service().CleanAsync([new(Target(CleanMethod.RecycleBin, risk: RiskLevel.Protected), 1)], false, true);
    });

    [TestMethod]
    public async Task BorraYRegistraLoBorradoYLoSaltado()
    {
        string free = _folder.File(@"cache\libre.tmp", 100);
        string busy = _folder.File(@"cache\ocupado.tmp", 30);
        ScanResult result = await Scan(Target(CleanMethod.SafeCleaner));
        using FileStream inUse = File.Open(busy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        CleanupReport report = await Service().CleanAsync([result], simulate: false, confirmed: true);

        Assert.AreEqual(100, report.FreedBytes);
        Assert.IsFalse(File.Exists(free));
        Assert.IsTrue(File.Exists(busy));
        string log = File.ReadAllText(report.LogPath);
        StringAssert.Contains(log, $"Borrado: {free}");
        StringAssert.Contains(log, $"Saltado (Está en uso por otro programa): {busy}");
    }

    [TestMethod]
    public async Task SoloBorraLoQueEstabaEnElResumen()
    {
        _folder.File(@"cache\a.tmp");
        ScanResult result = await Scan(Target(CleanMethod.SafeCleaner));
        string later = _folder.File(@"cache\posterior.tmp");
        await Service().CleanAsync([result], simulate: false, confirmed: true);
        Assert.IsTrue(File.Exists(later));
    }

    [TestMethod]
    public async Task ElComandoOficialInformaDeLoLiberadoDeVerdad()
    {
        string gone = _folder.File(@"cache\a.bin", 1000);
        _folder.File(@"cache\b.bin", 300);
        ScanResult result = await Scan(Target(CleanMethod.OfficialCommand));
        var tools = new FakeTools { OnRun = () => { File.Delete(gone); return new ToolResult(1, "archivo ocupado"); } };

        CleanupOutcome outcome = (await Service(tools).CleanAsync([result], false, true)).Outcomes.Single();

        Assert.AreEqual(1000, outcome.FreedBytes);
        Assert.IsFalse(outcome.Succeeded);
        StringAssert.Contains(outcome.ToolOutput, "archivo ocupado");
    }

    [TestMethod]
    public async Task NoEjecutaElComandoSiLaCarpetaEsAhoraUnEnlace()
    {
        _folder.File(@"cache\a.bin");
        ScanResult result = await Scan(Target(CleanMethod.OfficialCommand));
        Directory.Move(_folder.At("cache"), _folder.At("otra"));
        _folder.Junction("cache", _folder.At("otra"));
        var tools = new FakeTools();

        CleanupReport report = await Service(tools).CleanAsync([result], false, true);

        Assert.AreEqual(0, tools.Runs);
        Assert.IsFalse(report.Outcomes.Single().Succeeded);
    }

    [TestMethod]
    public async Task UnaHerramientaAusenteNoDetieneElResto()
    {
        _folder.File(@"cache\a.bin");
        ScanResult official = await Scan(Target(CleanMethod.OfficialCommand));
        CleanupReport report = await Service(new FakeTools { Installed = false })
            .CleanAsync([official, new(Target(CleanMethod.RecycleBin), 50)], false, true);
        Assert.IsFalse(report.Outcomes[0].Succeeded);
        Assert.AreEqual(1, _binEmptied);
    }

    [TestMethod]
    public async Task CancelarNoSigueConElSiguiente()
    {
        _folder.File(@"cache\a.bin");
        ScanResult official = await Scan(Target(CleanMethod.OfficialCommand));
        var tools = new FakeTools { OnRun = () => throw new OperationCanceledException() };
        CleanupReport report = await Service(tools).CleanAsync([official, new(Target(CleanMethod.RecycleBin), 50)], false, true);
        Assert.IsTrue(report.Cancelled);
        Assert.HasCount(1, report.Outcomes);
        Assert.AreEqual(0, _binEmptied);
    }

    [TestMethod]
    public async Task NoVaciaLaPapeleraSiCambioTrasElAnalisis()
    {
        _binSize = 9000;
        CleanupReport report = await Service().CleanAsync([new(Target(CleanMethod.RecycleBin), 50)], false, true);
        Assert.IsFalse(report.Outcomes.Single().Succeeded);
        Assert.AreEqual(0, _binEmptied);
    }

    [TestMethod]
    public async Task NoBorraUnPlaywrightQueVolvioAUsarse()
    {
        string browser = _folder.File(@"pw\chromium-1\chrome.exe");
        File.WriteAllText(_folder.File(@"proyecto\browsers.json"), """{"browsers":[{"name":"chromium","revision":"1"}]}""");
        _folder.Dir(@"pw\.links");
        ScanResult result = await Scan(Target(CleanMethod.UnusedPlaywright, "pw"));
        Assert.IsGreaterThan(0, result.RecoverableBytes);

        string link = _folder.File(@"pw\.links\a");
        File.WriteAllText(link, _folder.At("proyecto"));
        CleanupReport inUse = await Service().CleanAsync([result], false, true);
        Assert.IsFalse(inUse.Outcomes.Single().Succeeded);
        Assert.IsTrue(File.Exists(browser));

        File.Delete(link);
        Assert.IsTrue((await Service().CleanAsync([result], false, true)).Outcomes.Single().Succeeded);
        Assert.IsFalse(File.Exists(browser));
        Assert.IsTrue(Directory.Exists(_folder.At(@"pw\.links")));
    }

    [TestMethod]
    public async Task RegistraTambienLoConservadoEnElAnalisis()
    {
        _folder.File(@"cache\a.tmp");
        string secret = _folder.File(@"cache\.env");
        ScanResult result = await Scan(Target(CleanMethod.SafeCleaner));
        CleanupReport report = await Service().CleanAsync([result]);
        StringAssert.Contains(File.ReadAllText(report.LogPath), $"Saltado (Nombre protegido: .env): {secret}");
    }

    [TestMethod]
    public async Task EjecutaScriptsCmdConEspaciosEnLaRuta()
    {
        string script = _folder.File(@"con espacios\eco.cmd");
        File.WriteAllText(script, "@echo off\r\necho [%~1] [%VARIABLE%]\r\nexit /b 3\r\n");
        var runner = new ToolRunner($"relativa;{_folder.At("con espacios")}");
        var command = new ToolCommand("eco", [@"C:\una ruta\x"], new Dictionary<string, string> { ["VARIABLE"] = "valor" });

        ToolResult result = await runner.RunAsync(runner.Find("eco")!, command, CancellationToken.None);

        Assert.AreEqual(new ToolResult(3, @"[C:\una ruta\x] [valor]"), result);
        Assert.IsNull(runner.Find("no-existe"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => runner.RunAsync(script, new ToolCommand("eco", ["a&b"]), CancellationToken.None));
    }

    [TestMethod]
    public async Task CancelarCierraLaHerramienta()
    {
        string script = _folder.File("lento.cmd");
        File.WriteAllText(script, "@ping -n 30 127.0.0.1 >nul\r\n");
        using var cancel = new CancellationTokenSource(300);
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => new ToolRunner().RunAsync(script, new ToolCommand("lento", []), cancel.Token));
    }

    [TestMethod]
    public void TodoComandoOficialIndicaSuCarpeta()
    {
        var folders = new UserFolders(_folder.At("Temp"), _folder.At("Local"), _folder.At("Roaming"), _folder.At("Perfil"));
        foreach (ScanTarget target in TargetCatalog.For(folders).Where(t => t.Method == CleanMethod.OfficialCommand))
            StringAssert.Contains(target.Command!.ToString(), _folder.Root, target.Name);
    }
}
