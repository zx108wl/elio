using System.Net;
using System.Text.RegularExpressions;

namespace Elio.UI.Terminal;

/// <summary>Finds prompt and log tokens in a single row. Offsets count terminal columns.</summary>
internal static partial class FrostMatcher
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const int TimeoutMs = 25;

    // Reserve zero for the cell's original color, including when a rule explicitly asks for black.
    private static uint Ink(uint rgb) => 0x01000000u | (rgb & 0xFFFFFFu);

    internal static void Paint(ReadOnlySpan<char> text, Span<uint> colors, FrostOptions options) =>
        Paint(text, colors, options, []);

    internal static void Paint(ReadOnlySpan<char> text, Span<uint> colors, FrostOptions options,
        IReadOnlyList<(Regex Pattern, uint Color)> custom)
    {
        colors.Clear();
        if (!options.Enabled || text.IsEmpty || text.Length > colors.Length) return;
        ReadOnlySpan<char> line = text.TrimEnd();
        if (line.IsEmpty) return;

        try
        {
            // Keep typed commands available to Elio's input highlighter even when prompt coloring is off.
            Match? prompt = line.Contains('@') && line.IndexOfAny('#', '$') >= 0 ? Prompt().Match(line.ToString()) : null;
            if (prompt is { Success: true })
            {
                line = line[..prompt.Length];
                if (options.Prompt)
                {
                    FrostPalette palette = options.Palette;
                    Fill(colors, prompt.Groups[1], palette.User);
                    Fill(colors, prompt.Groups[2], palette.Host);
                    Fill(colors, prompt.Groups[3], palette.Path);
                    Fill(colors, prompt.Groups[4], palette.Sign);
                }
            }
            else
            {
                PaintLog(line, colors, options);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            colors.Clear();
            return;
        }

        // An explicit list belongs to this file alone. The last matching rule wins.
        custom = options.Profile?.Rules ?? custom;
        for (int i = 0; i < custom.Count; i++)
        {
            var (pattern, color) = custom[i];
            try { Apply(line, colors, pattern, color); }
            catch (RegexMatchTimeoutException) { }
        }
    }

    private static void PaintLog(ReadOnlySpan<char> line, Span<uint> colors, FrostOptions options)
    {
        FrostPalette palette = options.Palette;
        if (options.Levels)
        {
            Apply(line, colors, Good(), palette.Success);
            Apply(line, colors, Caution(), palette.Warning);
            Apply(line, colors, Fault(), palette.Error);
        }
        if (options.Hardware) Apply(line, colors, Sensor(), palette.Hardware);
        if (options.Services && line.Contains('[')) Apply(line, colors, ProcessName(), palette.Service);
        if (!options.Addresses) return;
        if (line.Contains('.')) Apply(line, colors, IPv4(), palette.Address);
        if (!line.Contains(':')) return;

        foreach (ValueMatch m in IPv6Candidate().EnumerateMatches(line))
        {
            ReadOnlySpan<char> candidate = line.Slice(m.Index, m.Length);
            // Exclude timestamps, MACs and C++ names before parsing IPv6.
            if ((candidate.Contains("::".AsSpan(), StringComparison.Ordinal) || candidate.Count(':') == 7)
                && IPAddress.TryParse(candidate, out _))
                colors.Slice(m.Index, m.Length).Fill(Ink(palette.Address));
        }
    }

    private static void Fill(Span<uint> colors, Group group, uint rgb) =>
        colors.Slice(group.Index, group.Length).Fill(Ink(rgb));

    private static void Apply(ReadOnlySpan<char> line, Span<uint> colors, Regex regex, uint rgb)
    {
        // EnumerateMatches avoids allocating a Match for each log token.
        foreach (ValueMatch match in regex.EnumerateMatches(line))
            colors.Slice(match.Index, match.Length).Fill(Ink(rgb));
    }

    // user@host:~/dir$ and [root@host dir]# including spaces in directory names.
    [GeneratedRegex(@"^[ \t]{0,16}\[?([a-z_][a-z0-9_.-]{0,63})(@(?:[a-z0-9_][a-z0-9_.-]{0,252}|\[[0-9a-f:]{2,45}\]))((?::[~/][^#$\r\n]*| [^\]#$\r\n]*\]|\])?)([#$])", Options, TimeoutMs)]
    private static partial Regex Prompt();

    // Single padding spaces allow for terminal rows where a wide character takes two cells.
    [GeneratedRegex(@"\b(?:ok|pass(?:ed)?|success(?:ful(?:ly)?)?|succeeded|healthy|connected|online)\b|成 ?功|通 ?过|已 ?连 ?接", Options, TimeoutMs)]
    private static partial Regex Good();

    [GeneratedRegex(@"\b(?:warn(?:ing)?|alert|retry(?:ing)?|retries|degraded|unstable|dropped|throttl(?:ed|ing)|missed [0-9]{1,10} messages)\b|警 ?告|告 ?警|重 ?试|降 ?级", Options, TimeoutMs)]
    private static partial Regex Caution();

    [GeneratedRegex(@"\b(?:err(?:or)?|fail(?:ed|ure|ing)?|fatal|crit(?:ical)?|panic|exception|segfault|aborted|timeout|timed[ -]out|denied|refused|unreachable|disconnected|offline|oom|no such file or directory|unknownobject)\b|错 ?误|失 ?败|超 ?时|拒 ?绝|异 ?常", Options, TimeoutMs)]
    private static partial Regex Fault();

    [GeneratedRegex(@"\b(?:(?:(?:cpu|pch|dimm|vr)[0-9]{0,3}[_ -])?(?:caterr|mcerr|ierr|mce|thermtrip|prochot|vr[_ -]?hot|frb2|pwrgd[_ -]loss)(?:_n)?|ecc[_ -](?:ue|ce|uncorrectable|correctable|error)|(?:un)?correctable[_ -]ecc|(?:watchdog[0-9]{0,3}[ :_-]{1,4}){1,3}(?:expired|timeout|did not stop)|(?:psu|fan|vrm|dimm|cpu)[_ -]?[0-9a-z]{0,3}[_ -](?:fault|fail(?:ure|ed)?|lost|trip|stall(?:ed)?|overheat)|over[_ -]?(?:temp(?:erature)?|voltage|current)|under[_ -]?voltage)\b#?|过 ?温|过 ?压|欠 ?压|过 ?流|风 ?扇 ?故 ?障|电 ?源 ?故 ?障", Options, TimeoutMs)]
    private static partial Regex Sensor();

    [GeneratedRegex(@"\b[a-z][a-z0-9_.@-]{0,70}\[[0-9]{1,10}\](?=:)", Options, TimeoutMs)]
    private static partial Regex ProcessName();

    private const string Octet = @"(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])";
    [GeneratedRegex(@"(?<![\w.])(?:::ffff:)?(?:" + Octet + @"\.){3}" + Octet + @"(?!\w|\.[0-9])", Options, TimeoutMs)]
    private static partial Regex IPv4();

    [GeneratedRegex(@"(?<![\w:])(?:[0-9a-f]{0,4}:){2}[0-9a-f:]{0,37}(?![\w:]|\.[0-9])", Options, TimeoutMs)]
    private static partial Regex IPv6Candidate();
}
