using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

[TestClass]
public sealed class ClaudeCatalogTests
{
    private readonly TestFolder _folder = new();

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private List<ScanTarget> Targets() => ClaudeCatalog.For(
        new UserFolders("", _folder.At("Local"), _folder.At("Roaming"), _folder.At("Perfil"))).ToList();

    [TestMethod]
    public void SoloOfreceCachesYRegistros()
    {
        string[] keep =
        [
            @"Perfil\.claude\projects\p\sesion.jsonl", @"Perfil\.claude\.credentials.json", @"Perfil\.claude\settings.json",
            @"Perfil\.claude\skills\s\SKILL.md", @"Perfil\.claude\plugins\x", @"Perfil\.claude\jobs\j\state.json",
            @"Perfil\.claude\history.jsonl", @"Perfil\.claude\carpeta-nueva\x", @"Perfil\.claude-mem\claude-mem.db",
            @"Perfil\.claude-mem\chroma\x", @"Roaming\Claude\claude_desktop_config.json", @"Roaming\Claude\Local Storage\x",
            @"Local\Packages\Claude_abc\LocalCache\Roaming\Claude\IndexedDB\x",
            @"Local\Claude-Data\claude_abc\vm_bundles\x", @"Local\Claude-Data\claude_abc\Cache\x", @"Local\Claude-Data\claude_abc\config.json",
        ];
        string[] offer =
        [
            @"Perfil\.claude\cache", @"Perfil\.claude\debug", @"Perfil\.claude\telemetry", @"Perfil\.claude-mem\logs",
            @"Local\claude-cli-nodejs\Cache", @"Local\Claude\Logs", @"Roaming\Claude\Code Cache", @"Local\Packages\Claude_abc\LocalCache\Roaming\Claude\Cache",
        ];
        foreach (string file in keep) _folder.File(file);
        foreach (string dir in offer) _folder.File(dir + @"\x");

        List<ScanTarget> targets = Targets();

        CollectionAssert.AreEquivalent(offer.Select(_folder.At).ToList(),
            targets.Where(t => t.Risk != RiskLevel.Protected).Select(t => t.Path).ToList());
        Assert.IsTrue(targets.Where(t => t.Risk == RiskLevel.Protected).All(t => t.Method == CleanMethod.None));
        foreach (string file in keep.Select(_folder.At))
            Assert.IsTrue(targets.Any(t => t.Parts?.Any(p => file.StartsWith(p, StringComparison.OrdinalIgnoreCase)) == true), file);
    }

    [TestMethod]
    public void UnArchivoConNombreDeCacheNoSeOfrece()
    {
        _folder.File(@"Perfil\.claude\cache");
        Assert.AreEqual(RiskLevel.Protected, Targets().Single().Risk);
    }

    [TestMethod]
    public void UnaCarpetaIlegibleNoDetieneElCatalogo()
    {
        // Un enlace a un destino que ya no existe: Windows da error al listarlo.
        _folder.Dir("destino");
        _folder.Dir("Perfil");
        _folder.Junction(@"Perfil\.claude", _folder.At("destino"));
        Directory.Delete(_folder.At("destino"));
        _folder.File(@"Perfil\.claude-mem\logs\a.log");
        Assert.AreEqual(1, Targets().Count(t => t.Risk == RiskLevel.Safe));
    }

    [TestMethod]
    public async Task MideLoProtegidoSinOfrecerlo()
    {
        _folder.File(@"Perfil\.claude\projects\a.jsonl", 700);
        _folder.File(@"Perfil\.claude\settings.json", 30);
        var results = new List<ScanResult>();
        await DiskScanner.ScanAsync(Targets(), new Immediate(p => { lock (results) if (p.Finished is { } r) results.Add(r); }), CancellationToken.None);
        CollectionAssert.AreEquivalent(new long[] { 700, 30 }, results.Select(r => r.RecoverableBytes).ToList());
        Assert.IsFalse(results.Any(r => r.CanClean));
    }

    private sealed class Immediate(Action<ScanProgress> action) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => action(value);
    }
}
