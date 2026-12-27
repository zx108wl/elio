using System.Globalization;
using System.Text;
using System.Text.Json;
using Elio.Core;

namespace Elio.UI.Terminal;

/// <summary>Local colors and ordered output rules. Only the selected file is parsed and compiled.</summary>
internal sealed class FrostPaletteFiles(string folder)
{
    private const int MaxBytes = 32 * 1024;
    public string Folder { get; } = folder;
    public string PresetFolder { get; } = Path.Combine(folder, "presets");

    public FrostOptions Initialize(FrostOptions options, bool legacyKeywords = false)
    {
        // Only seed a new folder. An existing file may have been edited outside Elio.
        try
        {
            if (!Directory.Exists(Folder) || options.LegacyCustom is not null)
            {
                PrivateFiles.CreateDirectory(Folder);
                string path = FilePath("Custom.json");
                if (!File.Exists(path)) AddFile(path, Template(options.LegacyCustom ?? FrostPalette.Default, legacyKeywords));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Keep the old settings intact if the upgrade could not write its template.
            if (options.Scheme == FrostOptions.CustomScheme && options.LegacyCustom is { } old)
                return options with { Profile = new FrostProfile(old, null) };
        }

        // Presets live separately so importing a similarly named file cannot change a built-in scheme.
        try
        {
            PrivateFiles.CreateDirectory(PresetFolder);
            foreach (var (name, colors) in FrostPalette.Presets)
            {
                string path = Path.Combine(PresetFolder, name + ".json");
                if (!File.Exists(path)) AddFile(path, Template(colors, legacyKeywords));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Read-only installations can use built-in colors or read existing files.
        }

        options = options with { SchemaVersion = FrostOptions.Version, LegacyCustom = null, Profile = null };
        try { return Resolve(options); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            // Startup keeps the selection for repair in Settings, without reusing another file's rules.
            return options;
        }
    }

    public FrostOptions Resolve(FrostOptions options)
    {
        if (!options.Enabled) return options with { Profile = null };
        if (options.Scheme == FrostOptions.CustomScheme)
            return options with { Profile = ReadProfile(FilePath(options.FileName), FrostPalette.Default) };

        if (!FrostPalette.Presets.TryGetValue(options.Scheme, out FrostPalette? colors))
            return options with { Profile = null };
        string path = FilePath(options.Scheme + ".json", PresetFolder);
        return options with { Profile = File.Exists(path) ? ReadProfile(path, colors) : null };
    }

    public string[] Names()
    {
        if (!Directory.Exists(Folder)) return [];
        return new DirectoryInfo(Folder).EnumerateFiles()
            .Where(file => ValidName(file.Name) && !file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Select(file => file.Name).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static bool ValidName(string name) =>
        name is { Length: > 5 } && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.AsSpan().IndexOfAny('/', '\\', ':') < 0;

    private string FilePath(string name, string? directory = null)
    {
        if (!ValidName(name)) throw new ArgumentException(L.T("Choose a JSON file in the highlight folder."));
        string path = Path.Combine(directory ?? Folder, name);
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException(L.T("Choose a JSON file in the highlight folder."));
        return path;
    }

    public FrostPalette Read(string fileName) => ReadProfile(FilePath(fileName), FrostPalette.Default).Palette;

    private static FrostProfile ReadProfile(string path, FrostPalette fallback)
    {
        using var stream = File.OpenRead(path);
        return Parse(Contents(stream), fallback);
    }

    public string Import(string fileName, Stream source)
    {
        string path = FilePath(fileName);
        if (File.Exists(path)) throw new IOException(L.T("A highlight file named {0} already exists. Rename the file before importing it.", fileName));
        ReadOnlyMemory<byte> contents = Contents(source);
        Parse(contents, FrostPalette.Default);
        PrivateFiles.CreateDirectory(Folder);
        AddFile(path, contents.Span);
        return fileName;
    }

    private static void AddFile(string path, ReadOnlySpan<byte> contents)
    {
        // A concurrent import or editor must never lose an existing file.
        using var file = PrivateFiles.Open(path, FileMode.CreateNew);
        file.Write(contents);
    }

    private static ReadOnlyMemory<byte> Contents(Stream source)
    {
        byte[] bytes = new byte[MaxBytes + 1];
        int count = source.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        if (count > MaxBytes) throw new InvalidDataException(L.T("Highlight files can be at most 32 KB."));
        return bytes.AsMemory(0, count);
    }

    private static FrostProfile Parse(ReadOnlyMemory<byte> bytes, FrostPalette fallback)
    {
        if (bytes.Span.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[Encoding.UTF8.Preamble.Length..];
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false, AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip
            });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.GetPropertyCount() == 0) throw new JsonException();
            FrostPalette palette = fallback;
            foreach (JsonProperty field in root.EnumerateObject())
            {
                if (field.NameEquals("rules")) continue;
                if (field.Value.ValueKind != JsonValueKind.String || field.Value.GetString() is not { Length: 7 } value
                    || value[0] != '#' || !uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
                    throw new InvalidDataException(L.T("Enter a color in #RRGGBB format for {0}.", field.Name));

                palette = field.Name switch
                {
                    "user" => palette with { User = rgb },
                    "host" => palette with { Host = rgb },
                    "path" => palette with { Path = rgb },
                    "sign" => palette with { Sign = rgb },
                    "error" => palette with { Error = rgb },
                    "warning" => palette with { Warning = rgb },
                    "success" => palette with { Success = rgb },
                    "address" => palette with { Address = rgb },
                    "hardware" => palette with { Hardware = rgb },
                    "service" => palette with { Service = rgb },
                    _ => throw new InvalidDataException(L.T("Unknown highlight color: {0}", field.Name))
                };
            }
            // Resolve named colors after reading the entire palette, independent of JSON property order.
            return new FrostProfile(palette,
                root.TryGetProperty("rules", out JsonElement rules) ? FrostRuleParser.Parse(rules, palette) : null);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException(L.T("Use a UTF-8 JSON object with colors or rules and no duplicate keys."), ex);
        }
    }

    private static byte[] Template(FrostPalette palette, bool legacyKeywords) => Encoding.UTF8.GetBytes($$"""
        {
          "user": "#{{palette.User:X6}}",
          "host": "#{{palette.Host:X6}}",
          "path": "#{{palette.Path:X6}}",
          "sign": "#{{palette.Sign:X6}}",
          "error": "#{{palette.Error:X6}}",
          "warning": "#{{palette.Warning:X6}}",
          "success": "#{{palette.Success:X6}}",
          "address": "#{{palette.Address:X6}}",
          "hardware": "#{{palette.Hardware:X6}}",
          "service": "#{{palette.Service:X6}}"{{(legacyKeywords ? "" : ",\n  \"rules\": []")}}
        }
        """);
}
