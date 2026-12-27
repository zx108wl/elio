using System.Globalization;
using System.Text;
using System.Text.Json;
using Elio.Core;

namespace Elio.UI.Terminal;

/// <summary>Small, editable foreground palettes. No paths, commands or patterns come from the JSON.</summary>
internal sealed class FrostPaletteFiles(string folder)
{
    private const int MaxBytes = 32 * 1024;
    public string Folder { get; } = folder;

    public FrostOptions Initialize(FrostOptions options)
    {
        // Only seed a new folder. An existing file may have been edited outside Elio.
        try
        {
            if (!Directory.Exists(Folder) || options.LegacyCustom is not null)
            {
                PrivateFiles.CreateDirectory(Folder);
                string path = FilePath("Custom.json");
                if (!File.Exists(path)) AddFile(path, Template(options.LegacyCustom ?? FrostPalette.Default));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Keep the old settings intact if the upgrade could not write its template.
            return options with { Custom = options.LegacyCustom ?? FrostPalette.Default };
        }

        FrostPalette palette = FrostPalette.Default;
        if (options.Scheme == FrostOptions.CustomScheme)
        {
            try { palette = Read(options.FileName); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                // Keep the filename for repair in Settings. A bad palette must not stop a connection.
            }
        }
        return options with { SchemaVersion = FrostOptions.Version, LegacyCustom = null, Custom = palette };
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

    private string FilePath(string name)
    {
        if (!ValidName(name)) throw new ArgumentException(L.T("Choose a JSON file in the highlight folder."));
        string path = Path.Combine(Folder, name);
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException(L.T("Choose a JSON file in the highlight folder."));
        return path;
    }

    public FrostPalette Read(string fileName)
    {
        using var stream = File.OpenRead(FilePath(fileName));
        return Parse(Contents(stream));
    }

    public string Import(string fileName, Stream source)
    {
        string path = FilePath(fileName);
        if (File.Exists(path)) throw new IOException(L.T("A highlight file named {0} already exists. Rename the file before importing it.", fileName));
        ReadOnlyMemory<byte> contents = Contents(source);
        Parse(contents);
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

    private static FrostPalette Parse(ReadOnlyMemory<byte> bytes)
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
            FrostPalette palette = FrostPalette.Default;
            foreach (JsonProperty field in root.EnumerateObject())
            {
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
            return palette;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new InvalidDataException(L.T("Use a UTF-8 JSON object with at least one color and no duplicate keys."), ex);
        }
    }

    private static byte[] Template(FrostPalette palette) => Encoding.UTF8.GetBytes($$"""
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
          "service": "#{{palette.Service:X6}}"
        }
        """);
}
