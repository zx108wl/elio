using System.Text;
using System.Text.Json;
using Elio.UI.Terminal;

namespace Elio.Tests;

public sealed class FrostPaletteFilesTests : TempDataDirectoryTest
{
    private FrostPaletteFiles Files() => new(Path.Combine(DataDirectory, "highlight-schemes"));

    [Fact]
    public void LegacyColorsMoveToAnEditableFileAndLaterEditsWin()
    {
        const string oldJson = """
            {
              "SchemaVersion": 1, "Scheme": "Custom", "Hardware": false,
              "Custom": { "User": 1, "Host": 2, "Path": 3, "Sign": 4, "Error": 5,
                          "Warning": 6, "Success": 7, "Address": 8, "Hardware": 9, "Service": 10 }
            }
            """;
        var type = FrostJson.Default.FrostOptions;
        FrostOptions legacy = JsonSerializer.Deserialize(oldJson, type)!;
        Assert.True(legacy.Enabled);
        Assert.True(legacy.Prompt);
        Assert.Equal("Custom.json", legacy.FileName);
        var files = Files();
        FrostOptions migrated = files.Initialize(legacy);
        var expected = new FrostPalette(1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
        Assert.Equal(expected, files.Read("Custom.json"));
        Assert.Equal(expected, migrated.Palette);
        Assert.Equal(2, migrated.SchemaVersion);
        Assert.False(migrated.Hardware);
        Assert.Null(migrated.LegacyCustom);

        JsonElement saved = JsonSerializer.SerializeToElement(migrated, type);
        Assert.Equal("Custom.json", saved.GetProperty("FileName").GetString());
        Assert.False(saved.TryGetProperty("Custom", out _));
        Assert.False(saved.TryGetProperty("Palette", out _));

        string path = Path.Combine(files.Folder, "Custom.json");
        const string edited = """{"host":"#123abc"}""";
        File.WriteAllText(path, edited);
        FrostOptions reopened = Files().Initialize(saved.Deserialize(type)!);
        Assert.Equal(0x123ABCu, reopened.Palette.Host);
        Assert.Equal(edited, File.ReadAllText(path));
    }

    [Fact]
    public void ImportAcceptsUtf8BomAndPartialColorsWithoutReplacingAnExistingFile()
    {
        var files = Files();
        files.Initialize(new FrostOptions());
        Assert.Equal(FrostPalette.Default, files.Read("Custom.json"));
        const string name = "冰蓝.json";
        using var source = new MemoryStream(Encoding.UTF8.GetBytes("\uFEFF{\"error\":\"#000000\",\"user\":\"#abcdef\"}"));
        Assert.Equal(name, files.Import(name, source));
        Assert.Contains(name, files.Names());
        var expected = FrostPalette.Default with { Error = 0, User = 0xABCDEF };
        Assert.Equal(expected, files.Read(name));
        using var replacement = new MemoryStream("""{"error":"#ffffff"}"""u8.ToArray());
        Assert.ThrowsAny<IOException>(() => files.Import(name, replacement));
        Assert.Equal(expected, files.Read(name));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{")]
    [InlineData("""{"error":"#00qq00"}""")]
    [InlineData("""{"error":"#abc"}""")]
    [InlineData("""{"error":42}""")]
    [InlineData("""{"error":"#123456","error":"#654321"}""")]
    [InlineData("""{"error":"#123456","background":"#000000"}""")]
    public void InvalidFilesAreRejectedBeforeImport(string json)
    {
        var files = Files();
        files.Initialize(new FrostOptions());
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.Throws<InvalidDataException>(() => files.Import("broken.json", source));
        Assert.False(File.Exists(Path.Combine(files.Folder, "broken.json")));
    }

    [Fact]
    public void OversizedOrMissingFilesKeepTheSelectionAndFallBackToTheDefault()
    {
        var files = Files();
        var selected = new FrostOptions { Scheme = FrostOptions.CustomScheme, FileName = "lab.json" };
        Assert.Equal(FrostPalette.Default, files.Initialize(selected).Palette);
        string path = Path.Combine(files.Folder, selected.FileName);
        File.WriteAllText(path, """{"error":"#abcdef"}""".PadRight(32 * 1024 + 1));
        Assert.Throws<InvalidDataException>(() => files.Read(selected.FileName));
        FrostOptions result = files.Initialize(selected);
        Assert.Equal(selected.FileName, result.FileName);
        Assert.Equal(FrostPalette.Default, result.Palette);
    }

    [Fact]
    public void FileNamesCannotReachOutsideThePaletteFolder()
    {
        var files = Files();
        files.Initialize(new FrostOptions());
        const string name = "../outside.json";
        using var source = new MemoryStream("""{"error":"#abcdef"}"""u8.ToArray());
        Assert.ThrowsAny<ArgumentException>(() => files.Import(name, source));
        Assert.ThrowsAny<ArgumentException>(() => files.Read(name));
        Assert.False(File.Exists(Path.Combine(DataDirectory, "outside.json")));
    }
}
