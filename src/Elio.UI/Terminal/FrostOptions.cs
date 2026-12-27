using System.Text.Json.Serialization;
using Elio.Core;

namespace Elio.UI.Terminal;

/// <summary>Local output styling. One immutable set of options is shared by all panes until Settings is saved.</summary>
internal sealed record FrostOptions : IVersionedFile
{
    public const string CustomScheme = "Custom";
    public int SchemaVersion { get; init; } = 1;
    int IVersionedFile.SupportedVersion => 1;

    public bool Enabled { get; init; } = true;
    public string Scheme { get; init; } = FrostPalette.DefaultName;
    public FrostPalette Custom { get; init; } = FrostPalette.Default;
    public bool Prompt { get; init; } = true;
    public bool Addresses { get; init; } = true;
    public bool Levels { get; init; } = true;
    public bool Hardware { get; init; } = true;
    public bool Services { get; init; } = true;

    [JsonIgnore]
    public FrostPalette Palette => Scheme == CustomScheme ? Custom
        : FrostPalette.Presets.GetValueOrDefault(Scheme, FrostPalette.Default);
}

[JsonSourceGenerationOptions(WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(FrostOptions))]
internal sealed partial class FrostJson : JsonSerializerContext;
