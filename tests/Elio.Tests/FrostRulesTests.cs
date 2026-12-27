using System.Text.RegularExpressions;
using Elio.Terminal;
using Elio.UI.Terminal;

namespace Elio.Tests;

public sealed class FrostRulesTests
{
    private static readonly FrostOptions Default = new();

    [Theory]
    [InlineData("superuser@bmc-lab:~# ls", ":~", 0xB7BEFF)]
    [InlineData("dev@host:/opt/a b$ make", "$", 0x88F6DE)]
    [InlineData("[root@bmc test]# ls", "@bmc", 0x8ABFFF)]
    [InlineData("Dec 27 08:08:00 dropbear[3016]: fail", "dropbear[3016]", 0x8FB6CD)]
    [InlineData("dropbear: ::ffff:192.0.2.25:55256", "192.0.2.25", 0x84BAFF)]
    [InlineData("BMC [fe80::2]:22", "fe80::2", 0x84BAFF)]
    [InlineData("cpu0_caterr asserted", "cpu0_caterr", 0xC095FF)]
    [InlineData("风 扇 故 障 ", "风 扇 故 障", 0xC095FF)]
    [InlineData("认证失败", "失败", 0xDFABFF)]
    [InlineData("kernel: watchdog: watchdog1: watchdog did not stop!", "watchdog1", 0xC095FF)]
    [InlineData("WARN: Link degraded", "WARN", 0xB9AEFF)]
    [InlineData("Login succeeded", "succeeded", 0x62E5CC)]
    [InlineData("08:08:59 999.8.5.2", "08:08:59", 0)]
    [InlineData("08:08:59 999.8.5.2", "999.8.5.2", 0)]
    [InlineData("a0:b1:c2:d3:e4:f5", "a0:b1:c2:d3:e4:f5", 0)]
    [InlineData("root@host:~# echo ERROR", "ERROR", 0)]
    public void Match(string text, string word, int expected)
    {
        uint[] ink = new uint[text.Length];
        FrostMatcher.Paint(text, ink, Default);
        Check(text, ink, word, expected == 0 ? null : (uint)expected);
    }

    private static void Check(string text, uint[] ink, string word, uint? color)
    {
        int start = text.IndexOf(word, StringComparison.Ordinal);
        Assert.True(start >= 0);
        uint expected = color is uint rgb ? 0x01000000u | rgb : 0u;
        for (int i = 0; i < word.Length; i++) Assert.Equal(expected, ink[start + i]);
    }

    [Fact]
    public void SwitchingSchemesChangesPromptAndLogColors()
    {
        const string prompt = "operator@lab:~/src$ make";
        const string log = "daemon[7]: ERROR warning online 192.0.2.1 CPU_CATERR";
        uint[] ink = new uint[log.Length];
        foreach (var (scheme, palette) in FrostPalette.Presets)
        {
            var options = new FrostOptions { Scheme = scheme };
            FrostMatcher.Paint(prompt, ink, options);
            Check(prompt, ink, "operator", palette.User);
            Check(prompt, ink, "@lab", palette.Host);
            Check(prompt, ink, ":~/src", palette.Path);
            Check(prompt, ink, "$", palette.Sign);
            Check(prompt, ink, "make", null);

            FrostMatcher.Paint(log, ink, options);
            Check(log, ink, "daemon[7]", palette.Service);
            Check(log, ink, "ERROR", palette.Error);
            Check(log, ink, "warning", palette.Warning);
            Check(log, ink, "online", palette.Success);
            Check(log, ink, "192.0.2.1", palette.Address);
            Check(log, ink, "CPU_CATERR", palette.Hardware);
        }
    }

    [Fact]
    public void PromptAndCommandStayUntouchedWhenPromptColoringIsOff()
    {
        const string line = "operator@lab:~# echo ERROR 192.0.2.1";
        uint[] ink = new uint[line.Length];
        FrostMatcher.Paint(line, ink, Default with { Prompt = false }, [(new Regex("ERROR"), 0x55AAFFu)]);
        Assert.All(ink, color => Assert.Equal(0u, color));
    }

    [Fact]
    public void CategoriesCanBeTurnedOffIndependently()
    {
        const string line = "daemon[7]: ERROR 192.0.2.1 fe80::2 CPU_CATERR";
        uint[] ink = new uint[line.Length];
        FrostMatcher.Paint(line, ink, Default with { Levels = false, Services = false });
        Check(line, ink, "daemon[7]", null);
        Check(line, ink, "ERROR", null);
        Check(line, ink, "192.0.2.1", Default.Palette.Address);
        Check(line, ink, "fe80::2", Default.Palette.Address);
        Check(line, ink, "CPU_CATERR", Default.Palette.Hardware);

        FrostMatcher.Paint(line, ink, Default with { Addresses = false, Hardware = false });
        Check(line, ink, "daemon[7]", Default.Palette.Service);
        Check(line, ink, "ERROR", Default.Palette.Error);
        Check(line, ink, "192.0.2.1", null);
        Check(line, ink, "fe80::2", null);
        Check(line, ink, "CPU_CATERR", null);
    }

    [Fact]
    public void ExplicitBlackAndCustomRulesSurviveUntilDisabled()
    {
        var options = new FrostOptions
        {
            Scheme = FrostOptions.CustomScheme,
            Profile = new FrostProfile(FrostPalette.Default with { Error = 0 }, null)
        };
        var cells = "ERROR".Select(c => new TerminalCell { Codepoint = c, Foreground = 0xEEEEEE }).ToArray();
        FrostRow map = new();
        map.Prepare(cells, [], true, options);
        Assert.Equal(0u, map.Foreground(0, cells[0]));
        var rule = (new Regex("ERROR"), 0x224466u);
        map.Prepare(cells, [rule], true, options);
        Assert.Equal(0x224466u, map.Foreground(0, cells[0]));
        map.Prepare(cells, [rule], true, options with { Enabled = false });
        Assert.Equal(cells[0].Foreground, map.Foreground(0, cells[0]));
    }

    [Fact]
    public void RowReuseAndAlternateScreen()
    {
        const uint original = 0xF0F0F0;
        var cells = "x  ERROR".Select(c => new TerminalCell { Codepoint = c, Foreground = original }).ToArray();
        cells[0].Codepoint = 0x1F310;
        cells[1].Codepoint = 0;
        cells[4].Flags = CellFlags.HasBackground;
        cells[5].Flags = CellFlags.Faint;
        FrostRow map = new();
        map.Prepare(cells, [], true, Default);
        Assert.Equal(0xDFABFFu, map.Foreground(3, cells[3]));
        Assert.Equal(original, map.Foreground(4, cells[4]));
        Assert.Equal(original, map.Foreground(5, cells[5]));
        Assert.Equal(original, cells[3].Foreground);
        map.Prepare(cells, [(new Regex("ERROR"), 0u)], true, Default);
        Assert.Equal(0u, map.Foreground(3, cells[3]));
        map.Prepare(cells, [], false, Default);
        Assert.Equal(original, map.Foreground(3, cells[3]));
        cells[3].Codepoint = 'X';
        map.Prepare(cells, [], true, Default);
        Assert.Equal(original, map.Foreground(3, cells[3]));
    }
}
