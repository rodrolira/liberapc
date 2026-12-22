using System.Collections.Concurrent;
using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

[TestClass]
public sealed class DiskScannerTests
{
    private readonly TestFolder _folder = new();

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    /// <summary>Progress de .NET avisa en otro hilo; aquí interesa recibirlo al momento.</summary>
    private sealed class Collector(Action<ScanProgress>? onReport = null) : IProgress<ScanProgress>
    {
        public ConcurrentQueue<ScanProgress> Reports { get; } = new();
        public List<ScanResult> Results => Reports.Select(r => r.Finished).OfType<ScanResult>().ToList();

        public void Report(ScanProgress value)
        {
            Reports.Enqueue(value);
            onReport?.Invoke(value);
        }
    }

    private static ScanTarget Target(string path, CleanMethod method = CleanMethod.SafeCleaner, TimeSpan minAge = default) =>
        new("Prueba", Path.GetFileName(path), path, RiskLevel.Safe, "Nada.", method, minAge);

    private static async Task<List<ScanResult>> Scan(params ScanTarget[] targets)
    {
        var collector = new Collector();
        await DiskScanner.ScanAsync(targets, collector, CancellationToken.None);
        return collector.Results;
    }

    [TestMethod]
    [DataRow(CleanMethod.SafeCleaner)]
    [DataRow(CleanMethod.OfficialCommand)]
    public async Task MideSinSeguirEnlacesNiModificar(CleanMethod method)
    {
        string file = _folder.File(@"cache\sub\a.bin", 1000);
        _folder.File(@"cache\b.bin", 500);
        _folder.File(@"fuera\enorme.bin", 90_000);
        _folder.Junction(@"cache\enlace", _folder.At("fuera"));
        DateTime before = File.GetLastWriteTimeUtc(file);

        ScanResult result = (await Scan(Target(_folder.At("cache"), method))).Single();

        Assert.AreEqual(1500, result.RecoverableBytes);
        Assert.IsNull(result.Note);
        Assert.AreEqual(before, File.GetLastWriteTimeUtc(file));
        Assert.HasCount(3, Directory.GetFileSystemEntries(_folder.At("cache")));
    }

    [TestMethod]
    public async Task MideCarpetasConNombresQueWindowsCambiaria()
    {
        _folder.File(@"cache\a\b\c\hondo.bin", 700);
        string odd = @"\\?\" + _folder.At(@"cache\acaba en punto.");
        Directory.CreateDirectory(odd);
        try
        {
            File.WriteAllBytes(odd + @"\a.bin", new byte[300]);
            Assert.AreEqual(1000, (await Scan(Target(_folder.At("cache"), CleanMethod.OfficialCommand))).Single().RecoverableBytes);
        }
        finally { Directory.Delete(odd, recursive: true); }
    }

    [TestMethod]
    public async Task LosDiscosDeLinuxSonSoloInformativos()
    {
        string modern = _folder.File(@"local\wsl\{guid}\ext4.vhdx", 700);
        string store = _folder.File(@"local\Packages\Ubuntu_x\LocalState\ext4.vhdx", 300);
        _folder.Dir(@"local\Packages\Otra\LocalState");
        var folders = new UserFolders(_folder.At("temp"), _folder.At("local"), _folder.At("roaming"), _folder.At("perfil"));

        ScanTarget[] disks = TargetCatalog.For(folders).Where(t => t.Path.EndsWith("ext4.vhdx", StringComparison.Ordinal)).ToArray();

        CollectionAssert.AreEquivalent(new[] { modern, store }, disks.Select(d => d.Path).ToArray());
        Assert.IsTrue(disks.All(d => d is { Risk: RiskLevel.Protected, Method: CleanMethod.None }));
        CollectionAssert.AreEquivalent(new long[] { 700, 300 }, (await Scan(disks)).Select(r => r.RecoverableBytes).ToArray());
        Assert.AreEqual(RiskLevel.Protected, new LargeFileClassifier(disks).Classify(store).Item1);
    }

    [TestMethod]
    public async Task ElComandoOficialTampocoPrometeLoCompartido()
    {
        string used = _folder.File(@"cache\usado.bin", 1000);
        _folder.HardLink("entorno.bin", used);
        string both = _folder.File(@"cache\doble.bin", 300);
        _folder.HardLink(@"cache\doble2.bin", both);

        Assert.AreEqual(300, (await Scan(Target(_folder.At("cache"), CleanMethod.OfficialCommand))).Single().RecoverableBytes);
    }

    [TestMethod]
    public async Task LoRecienteNoCuentaSiHayAntiguedadMinima()
    {
        _folder.File(@"cache\nuevo.tmp", 1000);
        Assert.AreEqual(0, (await Scan(Target(_folder.At("cache"), minAge: TimeSpan.FromDays(3)))).Single().RecoverableBytes);
    }

    [TestMethod]
    public async Task UnElementoConProblemasNoDetieneElResto()
    {
        _folder.File(@"cache\a.bin", 10);
        _folder.Dir(@"repo\.git");
        string repoCache = _folder.Dir(@"repo\cache");
        string link = _folder.Junction("enlace", _folder.At("cache"));

        List<ScanResult> results = await Scan(
            Target(_folder.At("no-existe")), Target(repoCache, CleanMethod.OfficialCommand),
            Target(link, CleanMethod.OfficialCommand), Target(_folder.At("cache")));

        Assert.HasCount(4, results);
        ScanResult healthy = results.Single(r => r.Note is null);
        Assert.AreEqual(10, healthy.RecoverableBytes);
        Assert.AreEqual(10, results.Sum(r => r.RecoverableBytes));
    }

    [TestMethod]
    [DataRow(CleanMethod.SafeCleaner)]
    [DataRow(CleanMethod.OfficialCommand)]
    public async Task CancelarDetieneElAnalisisAMitadDeUnaCarpeta(CleanMethod method)
    {
        for (int i = 0; i < 1500; i++) _folder.File($@"cache\{i}.tmp", 1);
        using var cancel = new CancellationTokenSource();
        var collector = new Collector(_ => cancel.Cancel());

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => DiskScanner.ScanAsync([Target(_folder.At("cache"), method)], collector, cancel.Token));

        Assert.IsEmpty(collector.Results);
        Assert.IsNotEmpty(collector.Reports);
    }

    [TestMethod]
    [DataRow(CleanMethod.SafeCleaner)]
    [DataRow(CleanMethod.OfficialCommand)]
    public async Task NoMideATravesDeUnEnlaceSuperior(CleanMethod method)
    {
        _folder.File(@"fueracachea.bin", 1000);
        string link = _folder.Junction("enlace", _folder.At("fuera"));
        ScanResult result = (await Scan(Target(Path.Join(link, "cache"), method))).Single();
        Assert.AreEqual(0, result.RecoverableBytes);
        Assert.IsNotNull(result.Note);
    }

    [TestMethod]
    public void SoloTrataComoErrorDeLecturaLoQueLoEs()
    {
        Assert.IsTrue(DiskScanner.IsReadError(new AggregateException(new IOException(), new UnauthorizedAccessException())));
        Assert.IsFalse(DiskScanner.IsReadError(new AggregateException(new IOException(), new InvalidOperationException())));
    }

    [TestMethod]
    public void ElCatalogoSoloContieneRutasDelUsuarioYExplicaCadaUna()
    {
        var folders = new UserFolders(_folder.At("Temp"), _folder.At("Local"), _folder.At("Roaming"), _folder.At("Perfil"));
        foreach (ScanTarget target in TargetCatalog.For(folders))
        {
            Assert.IsGreaterThan(20, target.Consequence.Length, target.Name);
            if (target.Method != CleanMethod.RecycleBin) StringAssert.StartsWith(target.Path, _folder.Root);
        }
    }

    [TestMethod]
    [DataRow(@"Local\NVIDIA\DXCache", @"Local\NVIDIA\ajustes.bin", RiskLevel.Safe)]
    [DataRow(@"Local\NVIDIA\GLCache", @"Local\NVIDIA\ajustes.bin", RiskLevel.Safe)]
    [DataRow(@"Perfil\AppData\LocalLow\NVIDIA\DXCache", @"Perfil\AppData\LocalLow\Juego\partida.sav", RiskLevel.Safe)]
    [DataRow(@"Local\D3DSCache", @"Local\otra\a.bin", RiskLevel.Safe)]
    [DataRow(@"Roaming\discord\Cache", @"Roaming\discord\Local Storage\sesion.ldb", RiskLevel.Safe)]
    [DataRow(@"Roaming\Code\CachedExtensionVSIXs", @"Roaming\Code\User\settings.json", RiskLevel.Safe)]
    [DataRow(@"Roaming\Code\CachedData", @"Roaming\Code\Backups\sin-guardar.txt", RiskLevel.Safe)]
    [DataRow(@"Roaming\Code\Cache", @"Roaming\Code\WebStorage\datos.bin", RiskLevel.Safe)]
    [DataRow(@"Local\electron\Cache", @"Local\electron\otro.bin", RiskLevel.Safe)]
    [DataRow(@"Local\electron-builder\Cache", @"Local\electron-builder\otro.bin", RiskLevel.Safe)]
    [DataRow(@"Local\node-gyp\Cache", @"Local\node-gyp\otro.bin", RiskLevel.Safe)]
    [DataRow(@"Perfil\.cache\puppeteer", @"Perfil\.cache\otro\a.bin", RiskLevel.Review)]
    [DataRow(@"Perfil\.cache\huggingface\hub", @"Perfil\.cache\huggingface\token", RiskLevel.Review)]
    public async Task ElCatalogoOfreceLaCacheYNoLoQueTieneAlLado(string cache, string neighbor, RiskLevel risk)
    {
        string inside = _folder.File($@"{cache}\sub\a.bin", 1000);
        _folder.File(neighbor, 500);
        var folders = new UserFolders(_folder.At("Temp"), _folder.At("Local"), _folder.At("Roaming"), _folder.At("Perfil"));

        List<ScanResult> found = (await Scan([.. TargetCatalog.For(folders).Where(t => t.Method == CleanMethod.SafeCleaner)]))
            .Where(r => r.CanClean).ToList();

        Assert.HasCount(1, found);
        Assert.AreEqual(risk, found[0].Target.Risk);
        Assert.AreEqual(1000, found[0].RecoverableBytes);
        Assert.AreEqual(inside, found[0].Plan!.Items.Single(i => !i.IsDirectory).Path);
    }
}
