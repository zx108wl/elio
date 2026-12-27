namespace Elio.UI.Terminal;

/// <summary>RGB foreground colors for the parts of a shell prompt and common log tokens.</summary>
internal sealed record FrostPalette(
    uint User, uint Host, uint Path, uint Sign,
    uint Error, uint Warning, uint Success, uint Address, uint Hardware, uint Service)
{
    internal const string DefaultName = "BMC Frost";
    internal static FrostPalette Default => Presets[DefaultName];

    internal static IReadOnlyDictionary<string, FrostPalette> Presets { get; } = new Dictionary<string, FrostPalette>
    {
        [DefaultName] = new(
            0x62E5F6, 0x8ABFFF, 0xB7BEFF, 0x88F6DE,
            0xDFABFF, 0xB9AEFF, 0x62E5CC, 0x84BAFF, 0xC095FF, 0x8FB6CD),
        ["Glacier"] = new(
            0xB8F7FF, 0x83D8FF, 0xDAE4FF, 0x97F5E7,
            0xEBCAFF, 0xB2BFFF, 0x8DF4CD, 0x72CBFF, 0xCFB4FF, 0xA8C6D9),
        ["Aurora"] = new(
            0x6AF5CC, 0x8EDAFF, 0xC9AEFF, 0xADFFEB,
            0xF4A6FF, 0xADB1FF, 0x51F1B0, 0x6BDEFF, 0xC08AFF, 0x8BCAC0),
        ["Nord"] = new(
            0x8FBCBB, 0x88C0D0, 0xB8C9E0, 0xECEFF4,
            0xDCAED8, 0xB5B6DA, 0xA3BE8C, 0x81A1C1, 0xB48EAD, 0x96ACBD),
        ["Deep Ocean"] = new(
            0x49D6CE, 0x62ABFF, 0xA7BCF4, 0x71E7FF,
            0xD598FF, 0x96A6FF, 0x40DBBC, 0x51CAFF, 0xA384FF, 0x77A4B9)
    };
}
