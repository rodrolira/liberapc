using LiberaPC.Core.Safety;

namespace LiberaPC.Tests;

[TestClass]
public sealed class PathGuardTests
{
    private readonly TestFolder _folder = new();
    private string _allowed = "";
    private PathGuard _guard = null!;

    [TestInitialize]
    public void Setup()
    {
        _allowed = _folder.Dir("permitida");
        _guard = new PathGuard([new AllowedRoot(_allowed)]);
    }

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    [TestMethod]
    public void PermiteContenidoDeLaRaiz() =>
        Assert.IsNull(_guard.GetBlockReason(_folder.File(@"permitida\sub\a.tmp")));

    [TestMethod]
    public void BloqueaLaPropiaRaizYLoDeFuera()
    {
        Assert.IsNotNull(_guard.GetBlockReason(_allowed));
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File("fuera.tmp")));
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida-no\a.tmp")), "prefijo parecido");
    }

    [TestMethod]
    [DataRow(@"\..\fuera.tmp")]
    [DataRow(@"\.\a.tmp")]
    [DataRow(@"\a.tmp.")]
    [DataRow(@"\a.tmp ")]
    [DataRow(@"\a.tmp:oculto")]
    [DataRow(@"\\a.tmp")]
    [DataRow("/a.tmp")]
    public void BloqueaRutasAmbiguas(string suffix) => Assert.IsNotNull(_guard.GetBlockReason(_allowed + suffix));

    [TestMethod]
    [DataRow("relativa.tmp")]
    [DataRow(@"\\servidor\recurso\a.tmp")]
    [DataRow(@"\\?\C:\a.tmp")]
    [DataRow("")]
    public void BloqueaRutasNoLocales(string path) => Assert.IsNotNull(_guard.GetBlockReason(path));

    [TestMethod]
    [DataRow(".env")]
    [DataRow(".env.local")]
    [DataRow("prod.env")]
    [DataRow("ID_RSA")]
    [DataRow("servidor.pem")]
    [DataRow(".credentials.json")]
    [DataRow("Cookies")]
    [DataRow("Login Data")]
    [DataRow("tema.als")]
    [DataRow("Piano.nki")]
    [DataRow("docker_data.vhdx")]
    [DataRow(@"VST3\sinte.dll")]
    [DataRow(@"Ableton Live 12\cache.tmp")]
    [DataRow(@"Splice\bombo.wav")]
    public void BloqueaNombresProtegidos(string name) =>
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida\" + name)));

    [TestMethod]
    public void BloqueaTodoDentroDeUnRepositorioGit()
    {
        _folder.Dir(@"permitida\repo\.git");
        Assert.IsNotNull(_guard.GetBlockReason(_folder.At(@"permitida\repo")));
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida\repo\src\a.cs")));
        Assert.IsNull(_guard.GetBlockReason(_folder.File(@"permitida\otro\a.cs")));
    }

    [TestMethod]
    public void BloqueaWorktreeDondeGitEsUnArchivo()
    {
        _folder.File(@"permitida\worktree\.git");
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida\worktree\a.cs")));
    }

    [TestMethod]
    public void BloqueaElAudioDeUnProyectoDeAbleton()
    {
        _folder.File(@"permitida\cancion\cancion.als");
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida\cancion\Samples\voz.wav")));
        _folder.Dir(@"permitida\otra\Ableton Project Info");
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida\otra\voz.wav")));
    }

    [TestMethod]
    public void NoAceptaRaicesPeligrosas()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (string root in new[] { @"C:\", windows, Path.Join(windows, "Temp"), documents, profile, @"\\servidor\x" })
            Assert.ThrowsExactly<ArgumentException>(() => new PathGuard([new AllowedRoot(root)]), root);
    }

    [TestMethod]
    [DataRow(".claude")]
    [DataRow(@".claude\projects")]
    [DataRow(".claude-mem")]
    [DataRow(@"AppData\Local\Claude-Data\claude_x\Cache")]
    public void NoAceptaLosDatosDeClaude(string relative)
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.ThrowsExactly<ArgumentException>(() => new PathGuard([new AllowedRoot(Path.Join(profile, relative))]));
    }

    [TestMethod]
    [DataRow(@"repo\.git", @"repo\cache")]
    [DataRow(@"cancion\Ableton Project Info", @"cancion\cache")]
    [DataRow("nada", @"VstPlugins\cache")]
    public void NoAceptaUnaRaizDentroDeUnProyecto(string marker, string root)
    {
        _folder.Dir(marker);
        string path = _folder.Dir(root);
        Assert.ThrowsExactly<ArgumentException>(() => new PathGuard([new AllowedRoot(path)]));
    }

    [TestMethod]
    public void BloqueaElAudioSiLaRaizTieneUnProyectoDeAbleton()
    {
        _folder.File(@"permitida\tema.als");
        Assert.IsNotNull(_guard.GetBlockReason(_folder.File(@"permitida\Samples\voz.wav")));
    }

    [TestMethod]
    public void LaProteccionGanaALoPermitido() =>
        Assert.ThrowsExactly<ArgumentException>(
            () => new PathGuard([new AllowedRoot(_allowed)], [_folder.Dir(@"permitida\protegida")]));
}
