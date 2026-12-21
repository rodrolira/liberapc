using LiberaPC.Core.Scanning;

namespace LiberaPC.Tests;

[TestClass]
public sealed class PlaywrightBrowsersTests
{
    private readonly TestFolder _folder = new();

    [TestCleanup]
    public void Cleanup() => _folder.Dispose();

    private void Link(string name, string install) => File.WriteAllText(_folder.File($@"pw\.links\{name}"), install);

    private void Install(string folder, string json) => File.WriteAllText(_folder.File($@"{folder}\browsers.json"), json);

    private List<string?> Unused() => PlaywrightBrowsers.FindUnused(_folder.At("pw")).Select(Path.GetFileName).ToList();

    [TestMethod]
    public void SoloSonAntiguasLasQueNadieUsaYNuncaLosPerfiles()
    {
        foreach (string dir in new[] { "chromium-1", "chromium-2", "chromium_headless_shell-2", "webkit-9", "mcp-chrome-5", "ffmpeg-1" })
            _folder.Dir($@"pw\{dir}");
        Install("proyecto", """
            {"browsers":[{"name":"chromium","revision":"2"},{"name":"chromium-headless-shell","revision":"2"},
            {"name":"webkit","revision":"10","revisionOverrides":{"win64":"9"}}]}
            """);
        Link("a", _folder.At("proyecto"));
        Link("b", _folder.At("proyecto-borrado"));

        CollectionAssert.AreEquivalent(new[] { "chromium-1", "ffmpeg-1" }, Unused());
    }

    [TestMethod]
    public void AnteLaDudaNoOfreceNada()
    {
        _folder.Dir(@"pw\chromium-1");
        Assert.ThrowsExactly<IOException>(() => Unused(), "sin .links");
        Install("roto", "{}");
        Link("a", _folder.At("roto"));
        Assert.ThrowsExactly<IOException>(() => Unused(), "browsers.json ilegible");
    }
}
