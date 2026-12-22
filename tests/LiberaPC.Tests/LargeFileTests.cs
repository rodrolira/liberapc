using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

[TestClass]
public sealed class LargeFileTests
{
    private readonly TestFolder _folder = new();

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private Task<IReadOnlyList<LargeFile>> Find(int count, CancellationToken cancel = default, params ScanTarget[] targets) =>
        LargeFileScanner.FindAsync([_folder.At("disco")], count, targets, null, cancel);

    [TestMethod]
    public async Task DevuelveLosMayoresUnaVezYSinSeguirEnlaces()
    {
        for (int i = 1; i <= 30; i++) _folder.File($@"disco\sub{i % 3}\{i}.bin", i * 100);
        _folder.HardLink(@"disco\copia.bin", _folder.At(@"disco\sub0\30.bin"));
        _folder.File(@"fuera\enorme.bin", 90_000);
        _folder.Junction(@"disco\enlace", _folder.At("fuera"));

        IReadOnlyList<LargeFile> files = await Find(3);

        CollectionAssert.AreEqual(new long[] { 3000, 2900, 2800 }, files.Select(f => f.Size).ToList());
    }

    [TestMethod]
    public async Task ExplicaCadaArchivo()
    {
        _folder.File(@"disco\cache\a.bin", 500);
        _folder.File(@"disco\repo\b.bin", 400);
        _folder.Dir(@"disco\repo\.git");
        _folder.File(@"disco\cancion.als", 300);
        _folder.File(@"disco\c.bin", 200);
        var cache = new ScanTarget("Desarrollo", "uv", _folder.At(@"disco\cache"), RiskLevel.Safe, "x");

        IReadOnlyList<LargeFile> files = await Find(9, default, cache);

        CollectionAssert.AreEqual(new[] { RiskLevel.Safe, RiskLevel.Protected, RiskLevel.Protected, RiskLevel.Review },
            files.Select(f => f.Risk).ToList());
        StringAssert.Contains(files[0].Explanation, "pestaña Desarrollo");
    }

    [TestMethod]
    public void ProtegeProyectosDeAbletonYNoPrometeLimpiarLoReciente()
    {
        string sample = _folder.File(@"disco\Tema\Samples\toma.bin", 10);
        _folder.Dir(@"disco\Tema\Ableton Project Info");
        string recent = _folder.File(@"disco\temp\hoy.bin", 10);
        var classifier = new LargeFileClassifier(
            [new ScanTarget("Temporales", "Temp", _folder.At(@"disco\temp"), RiskLevel.Safe, "x", MinAge: TimeSpan.FromDays(3))]);
        Assert.AreEqual(RiskLevel.Protected, classifier.Classify(sample).Item1);
        Assert.AreEqual(RiskLevel.Review, classifier.Classify(recent).Item1);
    }

    [TestMethod]
    [DataRow(@"C:\pagefile.sys", RiskLevel.Protected)]
    [DataRow(@"C:\Windows\x.dll", RiskLevel.Protected)]
    [DataRow(@"D:\Program Files\Juego\datos.rpf", RiskLevel.Protected)]
    [DataRow(@"D:\videos\boda.mp4", RiskLevel.Review)]
    [DataRow(@"D:\$Recycle.Bin\S-1\x.iso", RiskLevel.Review)]
    [DataRow(@"D:\musica\Splice\kit.wav", RiskLevel.Protected)]
    public void Clasifica(string path, RiskLevel expected) => Assert.AreEqual(expected, new LargeFileClassifier([]).Classify(path).Item1);

    [TestMethod]
    public void ExplicaComoRecuperarLaHibernacion()
    {
        (RiskLevel risk, string text) = new LargeFileClassifier([]).Classify(@"C:\hiberfil.sys");
        Assert.AreEqual(RiskLevel.Protected, risk);
        StringAssert.Contains(text, "powercfg /h off");
        Assert.DoesNotContain("powercfg", new LargeFileClassifier([]).Classify(@"C:\pagefile.sys").Item2);
    }

    [TestMethod]
    public async Task SePuedeCancelar()
    {
        for (int i = 0; i < 1100; i++) _folder.File($@"disco\{i}.tmp", 1);
        await Assert.ThrowsAsync<OperationCanceledException>(() => Find(5, new CancellationToken(canceled: true)));
    }
}
