using System.Text;
using System.Text.RegularExpressions;
using Elio.UI.Terminal;

namespace Elio.Tests;

public sealed class FrostProfileTests : TempDataDirectoryTest
{
    private FrostPaletteFiles CreateFiles()
    {
        var files = new FrostPaletteFiles(Path.Combine(DataDirectory, "highlight-schemes"));
        files.Initialize(new FrostOptions());
        return files;
    }

    private static void Check(FrostOptions options, string text, uint? color)
    {
        uint[] ink = new uint[text.Length];
        FrostMatcher.Paint(text, ink, options, [(new Regex("LEGACY"), 0xABCDEEu)]);
        uint expected = color.HasValue ? 0x01000000u | color.Value : 0u;
        Assert.All(ink, pixel => Assert.Equal(expected, pixel));
    }

    [Fact]
    public void TheShippedExampleMatchesEnglishChineseAndSensorNames()
    {
        var files = CreateFiles();
        const string name = "BMC-Example.json";
        using var sample = File.OpenRead(Path.Combine(LanguageCheck.RepositoryRoot(), "docs", "highlight-schemes", name));
        files.Import(name, sample);
        var options = files.Resolve(new FrostOptions { Scheme = FrostOptions.CustomScheme, FileName = name });
        Check(options, "SOC_READY", options.Palette.Success);
        Check(options, "no data", options.Palette.Warning);
        Check(options, "传感器故障", options.Palette.Error);
        Check(options, "传 感 器 故 障", options.Palette.Error);
        Check(options, "FAN_12", options.Palette.Hardware);
        Check(options, "psu_3", null);
        Check(options, "0xABC", 0x71DAFF);
    }

    [Fact]
    public void ExistingGlobalKeywordsRemainAvailableUntilAFileSpecifiesItsOwnRules()
    {
        var files = new FrostPaletteFiles(Path.Combine(DataDirectory, "highlight-schemes"));
        var original = files.Initialize(new FrostOptions(), legacyKeywords: true);
        Check(original, "LEGACY", 0xABCDEE);
        var custom = files.Resolve(original with { Scheme = FrostOptions.CustomScheme });
        Check(custom, "LEGACY", 0xABCDEE);
        File.WriteAllText(Path.Combine(files.PresetFolder, "BMC Frost.json"), """{"rules":[]}""");
        var updated = files.Initialize(original, legacyKeywords: true);
        Check(updated, "LEGACY", null);
        Assert.Equal(5, Directory.GetFiles(files.PresetFolder, "*.json").Length);
        Assert.DoesNotContain("BMC Frost.json", files.Names());
    }

    [Fact]
    public void RuleLimitsApplyBeforeRendering()
    {
        var files = CreateFiles();
        const string entry = """{"keyword":"abc","color":"error"}""";
        foreach (string rules in new[] { string.Join(",", Enumerable.Repeat(entry, 129)), entry.Replace("abc", new string('a', 513)) })
        {
            using var json = new MemoryStream(Encoding.UTF8.GetBytes("{\"rules\":[" + rules + "]}"));
            Assert.Throws<InvalidDataException>(() => files.Import("oversize.json", json));
        }
    }

    [Fact]
    public void StartupResolvesRolesAndAppliesFileRulesInOrder()
    {
        var files = CreateFiles();
        const string json = """
            {
              "rules": [
                {"keyword":"BMC.+","color":"#000000"},
                {"regex":"FAN_\\d+","color":"hardware","caseSensitive":true},
                {"keyword":"FAN_17","color":"#AABBCC"}
              ],
              "hardware":"#9765FE"
            }
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        string name = files.Import("fans.json", stream);
        var settings = new FrostOptions { Scheme = FrostOptions.CustomScheme, FileName = name };
        var options = files.Initialize(settings);
        Check(options, "bmc.+", 0);
        Check(options, "bmcXYZ", null);
        Check(options, "FAN_42", 0x9765FE);
        Check(options, "fan_42", null);
        Check(options, "FAN_17", 0xAABBCC);
        Check(options, "LEGACY", null);
        Check(options with { Enabled = false }, "FAN_42", null);
        Check(options with { Prompt = false }, "dev@box:~$ echo FAN_42", null);
    }

    [Fact]
    public void SwitchingAndReloadingDoNotCarryOverAnotherFilesRules()
    {
        var files = CreateFiles();
        string path = Path.Combine(files.Folder, "one.json");
        File.WriteAllText(path, """{"rules":[{"keyword":"LAB","color":"#123456"}]}""");
        File.WriteAllText(Path.Combine(files.PresetFolder, "Nord.json"),
            """{"rules":[{"keyword":"LAB","color":"#6789AB"}]}""");
        var first = files.Resolve(new FrostOptions { Scheme = FrostOptions.CustomScheme, FileName = "one.json" });
        Check(first, "LAB", 0x123456);
        var nord = files.Resolve(first with { Scheme = "Nord" });
        Check(nord, "LAB", 0x6789AB);

        File.WriteAllText(path, """{"rules":[]}""");
        var empty = files.Resolve(nord with { Scheme = FrostOptions.CustomScheme });
        Check(empty, "LAB", null);
        Check(empty, "LEGACY", null);
        Check(first, "LAB", 0x123456);

        File.WriteAllText(path, """{"user":"#ABCDEF"}""");
        var oldFormat = files.Resolve(empty);
        Check(oldFormat, "LEGACY", 0xABCDEE);
        Check(oldFormat, "LAB", null);
    }

    [Theory]
    [InlineData("""{"regex":"[","color":"error"}""")]
    [InlineData("""{"regex":"(x)\\1","color":"error"}""")]
    [InlineData("""{"keyword":"x","regex":"x","color":"error"}""")]
    [InlineData("""{"keyword":"","color":"error"}""")]
    [InlineData("""{"keyword":"x","color":"unknown"}""")]
    [InlineData("""{"keyword":"x","color":"error","caseSensitive":"false"}""")]
    [InlineData("""{"keyword":"x","color":"error","unexpected":true}""")]
    public void ImportRejectsTheWholeFileAndIdentifiesTheBadRule(string badRule)
    {
        var files = CreateFiles();
        string json = """{"rules":[{"keyword":"LAB","color":"success"},""" + badRule + "]}";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var error = Assert.Throws<InvalidDataException>(() => files.Import("invalid.json", stream));
        Assert.Contains("2", error.Message);
        Assert.False(File.Exists(Path.Combine(files.Folder, "invalid.json")));
    }
}
