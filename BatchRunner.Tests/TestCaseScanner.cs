using BatchRunner.Services;
using NUnit.Framework;

namespace BatchRunner.Tests;

public class TestCaseScanner
{
    private string _root = null!;

    [SetUp]
    public void SetUp() => _root = Directory.CreateTempSubdirectory("batchrunner-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    private string Folder(string name, params (string File, string Text)[] files)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        foreach (var (file, text) in files) File.WriteAllText(Path.Combine(dir, file), text);
        return dir;
    }

    private static (string, string) Mrt => (CaseScanner.MrtScript, "E3D.exe mrt config.json");

    [Test]
    public void StudyRootExpandsToItsVariantsInNaturalOrder()
    {
        Folder("variant_10", Mrt);
        Folder("variant_2", Mrt);
        Folder("variant_1", Mrt);
        Folder("notes", ("readme.txt", "not a case"));

        var names = CaseScanner.FindCaseFolders(_root).Select(Path.GetFileName).ToArray();

        Assert.That(names, Is.EqualTo(new[] { "variant_1", "variant_2", "variant_10" }));
    }

    [Test]
    public void CaseFolderIsItselfAndItsScriptsFolderWins()
    {
        var mrt = Folder("canyon", Mrt);
        var wind = Folder("wind");
        Folder(Path.Combine("wind", "Scripts"), (CaseScanner.MeshScript, "mpiexec -np 8 snappyHexMesh"));

        Assert.That(CaseScanner.FindCaseFolders(mrt), Is.EqualTo(new[] { mrt }));
        Assert.That(CaseScanner.FindCaseFolders(wind), Is.EqualTo(new[] { Path.Combine(wind, "Scripts") }));
        // the root now holds two cases and is a study
        Assert.That(CaseScanner.FindCaseFolders(_root), Has.Count.EqualTo(2));
    }

    [Test]
    public void MrtScriptsRunAfterEachOtherMrtBeforeUtci()
    {
        var order = CaseScanner.Scripts.ToList();
        Assert.That(order.IndexOf(CaseScanner.MrtScript), Is.GreaterThanOrEqualTo(0));
        Assert.That(order.IndexOf("run_utci.bat"), Is.GreaterThan(order.IndexOf(CaseScanner.MrtScript)));
    }

    // "auto" and a missing config claim the machine, so variants queue behind each other; a number or
    // "off" lets several run side by side. 16 is the machine in every case; 4 and 64 show the clamp.
    [TestCase(null, 16)]
    [TestCase("{}", 16)]
    [TestCase("""{ "settings": { "parallelism": "auto" } }""", 16)]
    [TestCase("""{ "settings": { "parallelism": "off" } }""", 1)]
    [TestCase("""{ "settings": { "parallelism": 4 } }""", 4)]
    [TestCase("""{ "Settings": { "Parallelism": "4" } }""", 4)]
    [TestCase("""{ "settings": { "parallelism": 64 } }""", 16)]
    [TestCase("not json", 16)]
    public void MrtVariantCoresComeFromItsConfig(string? config, int expected)
    {
        var dir = config == null ? Folder("v", Mrt) : Folder("v", Mrt, (CaseScanner.MrtConfig, config));

        Assert.That(CaseScanner.ReferenceCores(dir, machineCores: 16), Is.EqualTo(expected));
    }

    [Test]
    public void WindCaseStillReadsItsMeshScript()
    {
        var dir = Folder("wind", (CaseScanner.MeshScript, "mpiexec -np 12 snappyHexMesh -parallel"),
            (CaseScanner.MrtConfig, """{ "settings": { "parallelism": 2 } }"""));

        Assert.That(CaseScanner.ReferenceCores(dir, machineCores: 16), Is.EqualTo(12));
    }
}
