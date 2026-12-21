using LiberaPC.Core.Safety;

namespace LiberaPC.Tests;

[TestClass]
public sealed class SafeCleanerTests
{
    private readonly TestFolder _folder = new();
    private string _allowed = "";
    private SafeCleaner _cleaner = null!;

    [TestInitialize]
    public void Setup()
    {
        _allowed = _folder.Dir("permitida");
        _cleaner = new SafeCleaner(new PathGuard([new AllowedRoot(_allowed)]));
    }

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private CleanReport Delete(CleanPlan plan) => _cleaner.Execute(plan, simulate: false, confirmed: true);

    [TestMethod]
    public void AnalizarYSimularNoModificanNada()
    {
        string file = _folder.File(@"permitida\sub\a.tmp", 100);
        DateTime before = File.GetLastWriteTimeUtc(file);

        CleanPlan plan = _cleaner.Analyze([_allowed]);
        CleanReport report = _cleaner.Execute(plan);

        Assert.IsTrue(report.Simulated, "la simulación debe ser el valor por defecto");
        Assert.AreEqual(100, plan.EstimatedBytes);
        Assert.AreEqual(100, report.FreedBytes);
        Assert.IsTrue(File.Exists(file));
        Assert.AreEqual(before, File.GetLastWriteTimeUtc(file));
    }

    [TestMethod]
    public void ElBorradoRealExigeConfirmacion()
    {
        string file = _folder.File(@"permitida\a.tmp");
        CleanPlan plan = _cleaner.Analyze([_allowed]);
        Assert.ThrowsExactly<InvalidOperationException>(() => _cleaner.Execute(plan, simulate: false));
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    public void BorraElContenidoPeroConservaLaRaiz()
    {
        _folder.File(@"permitida\a\b\c.tmp", 5);
        _folder.File(@"permitida\d.tmp", 7);

        CleanReport report = Delete(_cleaner.Analyze([_allowed]));

        Assert.AreEqual(12, report.FreedBytes);
        Assert.IsEmpty(report.Skipped);
        Assert.IsTrue(Directory.Exists(_allowed));
        Assert.IsEmpty(Directory.GetFileSystemEntries(_allowed));
    }

    [TestMethod]
    public void BorraCarpetasQueYaEstabanVacias()
    {
        _folder.Dir(@"permitida\vacia\hija");
        CleanReport report = Delete(_cleaner.Analyze([_allowed]));
        Assert.IsEmpty(report.Skipped);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_allowed));
    }

    [TestMethod]
    public void NoBorraFueraDeLoPermitido()
    {
        string outside = _folder.File("fuera.tmp");
        CleanPlan plan = _cleaner.Analyze([outside]);
        Assert.IsEmpty(plan.Items);
        Assert.HasCount(1, plan.Skipped);
        Delete(plan);
        Assert.IsTrue(File.Exists(outside));
    }

    [TestMethod]
    public void NoSigueJunctions()
    {
        string outside = _folder.File(@"fuera\importante.txt");
        string link = _folder.Junction(@"permitida\enlace", _folder.At("fuera"));

        // Entrando por el enlace y también con la ruta que lo atraviesa.
        CleanPlan plan = _cleaner.Analyze([_allowed, Path.Join(link, "importante.txt")]);
        Delete(plan);

        Assert.IsEmpty(plan.Items);
        Assert.HasCount(2, plan.Skipped);
        Assert.IsTrue(File.Exists(outside));
        Assert.IsTrue(Directory.Exists(link));
    }

    [TestMethod]
    public void NoSigueUnJunctionAunqueApunteDentroDeLoPermitido()
    {
        _folder.File(@"permitida\real\a.tmp");
        string link = _folder.Junction(@"permitida\enlace", _folder.At(@"permitida\real"));
        Assert.IsEmpty(_cleaner.Analyze([Path.Join(link, "a.tmp")]).Items);
    }

    [TestMethod]
    public void NoSigueEnlacesSimbolicos()
    {
        string outside = _folder.File("fuera.txt");
        string link = _folder.At(@"permitida\enlace.txt");
        try { File.CreateSymbolicLink(link, outside); }
        catch (IOException) { Assert.Inconclusive("Windows no permite crear enlaces simbólicos sin administrador"); }

        CleanPlan plan = _cleaner.Analyze([_allowed]);
        Assert.IsEmpty(plan.Items);
        Delete(plan);
        Assert.IsTrue(File.Exists(outside));
    }

    [TestMethod]
    public void DetectaUnaCarpetaCambiadaPorUnJunctionTrasElResumen()
    {
        _folder.File(@"permitida\sub\a.tmp");
        string outside = _folder.File(@"fuera\a.tmp");
        CleanPlan plan = _cleaner.Analyze([_allowed]);

        Directory.Move(_folder.At(@"permitida\sub"), _folder.At("apartada"));
        _folder.Junction(@"permitida\sub", _folder.At("fuera"));
        CleanReport report = Delete(plan);

        Assert.IsEmpty(report.Processed);
        Assert.IsTrue(File.Exists(outside));
    }

    [TestMethod]
    public void DetectaUnArchivoModificadoTrasElResumen()
    {
        string file = _folder.File(@"permitida\a.tmp");
        CleanPlan plan = _cleaner.Analyze([_allowed]);
        File.AppendAllText(file, "nuevo");
        Assert.HasCount(1, Delete(plan).Skipped);
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    public void RevalidaSiApareceUnRepositorioTrasElResumen()
    {
        string file = _folder.File(@"permitida\sub\a.tmp");
        CleanPlan plan = _cleaner.Analyze([_allowed]);
        _folder.Dir(@"permitida\sub\.git");
        Delete(plan);
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    [DataRow(FileShare.None)]
    [DataRow(FileShare.ReadWrite | FileShare.Delete)]
    public void SaltaArchivosEnUsoYSigue(FileShare share)
    {
        string busy = _folder.File(@"permitida\sub\ocupado.tmp");
        string free = _folder.File(@"permitida\libre.tmp");
        using (File.Open(busy, FileMode.Open, FileAccess.Read, share))
        {
            CleanReport report = Delete(_cleaner.Analyze([_allowed]));
            StringAssert.Contains(report.Skipped.Single(s => s.Path == busy).Reason, "en uso");
        }
        Assert.IsTrue(File.Exists(busy));
        Assert.IsFalse(File.Exists(free));
    }

    [TestMethod]
    public void SaltaArchivosDeSoloLectura()
    {
        string file = _folder.File(@"permitida\a.tmp");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        CleanPlan plan = _cleaner.Analyze([_allowed]);
        Assert.AreEqual(0, plan.EstimatedBytes);
        Assert.HasCount(1, plan.Skipped);

        // Pasa a solo lectura después del resumen.
        File.SetAttributes(file, FileAttributes.Normal);
        plan = _cleaner.Analyze([_allowed]);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        Assert.HasCount(1, Delete(plan).Skipped);
        Assert.IsTrue(File.Exists(file));
    }

    [TestMethod]
    public void ConservaLoProtegidoYLasCarpetasQueLoContienen()
    {
        string secret = _folder.File(@"permitida\app\.env");
        string code = _folder.File(@"permitida\repo\a.cs");
        _folder.File(@"permitida\repo\.git\HEAD");
        string junk = _folder.File(@"permitida\app\basura.tmp");

        CleanPlan plan = _cleaner.Analyze([_allowed]);
        Assert.AreEqual(junk, plan.Items.Single().Path, "el resumen no debe prometer carpetas que se conservan");
        Delete(plan);

        Assert.IsTrue(File.Exists(secret));
        Assert.IsTrue(File.Exists(code));
        Assert.IsTrue(File.Exists(_folder.At(@"permitida\repo\.git\HEAD")));
        Assert.IsFalse(File.Exists(junk));
    }

    [TestMethod]
    public void RespetaLaAntiguedadMinimaTambienPorFechaDeCreacion()
    {
        var cleaner = new SafeCleaner(new PathGuard([new AllowedRoot(_allowed, TimeSpan.FromDays(3))]));
        DateTime old = DateTime.UtcNow.AddDays(-4);
        string oldFile = _folder.File(@"permitida\viejo.tmp");
        File.SetCreationTimeUtc(oldFile, old);
        File.SetLastWriteTimeUtc(oldFile, old);
        string unzipped = _folder.File(@"permitida\descomprimido.tmp");
        File.SetLastWriteTimeUtc(unzipped, old);

        CleanPlan plan = cleaner.Analyze([_allowed]);

        Assert.AreEqual(oldFile, plan.Items.Single().Path);
        Assert.AreEqual(unzipped, plan.Skipped.Single().Path);
    }

    [TestMethod]
    public void UnaFechaCorruptaNoDetieneElAnalisis()
    {
        string file = _folder.File(@"permitida\raro.tmp");
        using (var handle = File.OpenHandle(file, FileMode.Open, FileAccess.Write))
        {
            long invalid = 0x7FFF_0000_0000_0000;
            Assert.IsTrue(SetFileTime(handle, 0, 0, in invalid));
        }
        var cleaner = new SafeCleaner(new PathGuard([new AllowedRoot(_allowed, TimeSpan.FromDays(3))]));
        Assert.AreEqual(file, cleaner.Analyze([_allowed]).Skipped.Single().Path);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileTime(Microsoft.Win32.SafeHandles.SafeFileHandle file, nint created, nint accessed, in long written);

    [TestMethod]
    public void NoCuentaComoLiberadoLoCompartidoPorEnlacesDuros()
    {
        string cached = _folder.File(@"permitida\a.bin", 1000);
        string used = _folder.HardLink("en-uso.bin", cached);

        CleanPlan plan = _cleaner.Analyze([_allowed]);
        CleanReport report = Delete(plan);

        Assert.AreEqual(0, plan.EstimatedBytes);
        Assert.AreEqual(0, report.FreedBytes);
        Assert.IsFalse(File.Exists(cached));
        Assert.IsTrue(File.Exists(used));
    }

    [TestMethod]
    public void CuentaUnaVezLosEnlacesDurosCuandoSeBorranTodos()
    {
        string first = _folder.File(@"permitida\a.bin", 1000);
        _folder.HardLink(@"permitida\b.bin", first);
        CleanPlan plan = _cleaner.Analyze([_allowed, first]);
        Assert.HasCount(2, plan.Items);
        Assert.AreEqual(1000, plan.EstimatedBytes);
    }

    [TestMethod]
    public void CancelarDetieneSinBorrarMas()
    {
        string file = _folder.File(@"permitida\a.tmp");
        CleanPlan plan = _cleaner.Analyze([_allowed]);
        var cancelled = new CancellationToken(canceled: true);

        CleanReport report = _cleaner.Execute(plan, simulate: false, confirmed: true, cancelled);

        Assert.IsTrue(report.Cancelled);
        Assert.IsTrue(File.Exists(file));
        Assert.ThrowsExactly<OperationCanceledException>(() => _cleaner.Analyze([_allowed], cancelled));
    }
}
