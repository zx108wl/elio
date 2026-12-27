using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Elio.Core;

namespace Elio.UI.Terminal;

/// <summary>Null rules allow legacy keywords. An empty list explicitly opts out of them.</summary>
internal sealed record FrostProfile(FrostPalette Palette, IReadOnlyList<(Regex Pattern, uint Color)>? Rules);

/// <summary>Local output styling. One immutable set of options is shared by all panes until Settings is saved.</summary>
[method: JsonConstructor]
internal sealed record FrostOptions(
    int SchemaVersion = FrostOptions.Version,
    bool Enabled = true,
    string Scheme = FrostPalette.DefaultName,
    string FileName = "Custom.json",
    bool Prompt = true,
    bool Addresses = true,
    bool Levels = true,
    bool Hardware = true,
    bool Services = true,
    [property: JsonPropertyName("Custom"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    FrostPalette? LegacyCustom = null) : IVersionedFile
{
    public const string CustomScheme = "Custom";
    public const int Version = 2;
    int IVersionedFile.SupportedVersion => Version;

    // JsonFileStore needs a parameterless constructor. JSON uses the defaults above for older files.
    public FrostOptions() : this(Version) { }

    // Resolve the file once, outside the render thread. Only its name belongs in the settings.
    [JsonIgnore]
    public FrostProfile? Profile { get; init; }

    [JsonIgnore]
    public FrostPalette Palette => Profile?.Palette ?? FrostPalette.Presets.GetValueOrDefault(Scheme, FrostPalette.Default);
}

[JsonSourceGenerationOptions(WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(FrostOptions))]
internal sealed partial class FrostJson : JsonSerializerContext;
