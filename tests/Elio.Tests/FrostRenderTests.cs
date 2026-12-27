using System.Text;
using System.Text.RegularExpressions;
using Elio.Terminal;
using Elio.UI.Terminal;
using SkiaSharp;

namespace Elio.Tests;

/// <summary>Exercises the real VT engine and offscreen Skia renderer with synthetic SSH output.</summary>
public sealed class FrostRenderTests
{
    private const int Pad = 24;
    private const uint Dark = 0x0F1216;
    private static readonly TerminalTheme Theme = TerminalTheme.Default with
    {
        Name = "BMC Frost", Foreground = 0xCCDCEC, Background = Dark, Cursor = 0x87E3FA
    };

    [EngineFact]
    public async Task HighlightsOnlyGlyphsAndPreservesSearchAndSelection()
    {
        string[] lines =
        [
            "superuser@bmc-lab:~# journalctl -f",
            "Dec 27 08:08:00 bmc-lab dropbear[3016]: Login from 192.0.2.25:55256 succeeded",
            "Dec 27 08:08:02 bmc-lab bmcweb[1410]:   Redfish service online",
            "Dec 27 08:08:12 bmc-lab ncsid[254]:     WARNING  Link degraded, retry in 5s",
            "Dec 27 08:08:13 bmc-lab fru-sync[589]:  ERROR    D-Bus request failed",
            "Dec 27 08:08:19 bmc-lab kernel:         watchdog1: watchdog did not stop!",
            "Dec 27 08:08:21 bmc-lab ipmid[108]:     CPU0_CATERR asserted",
            "Dec 27 08:08:24 bmc-lab ipmid[108]:     Sensor check passed",
            "^C",
            "superuser@bmc-lab:~# "
        ];
        const int columns = 88;
        await using var terminal = new TerminalSession(new ScriptedTransport(), columns, lines.Length, Theme);
        terminal.Feed(Encoding.UTF8.GetBytes(string.Join("\r\n", lines)));
        TerminalFonts fonts = TerminalFonts.For(1, 22);
        using var renderer = new TerminalRenderer(fonts, true, [], Theme.SelectionBackground);
        int cw = (int)fonts.CellWidth, ch = (int)fonts.CellHeight;
        using var bitmap = new SKBitmap(columns * cw + 2 * Pad, lines.Length * ch + 2 * Pad);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(0xFF000000u | Dark));
        canvas.Translate(Pad, Pad);
        void Draw()
        {
            Assert.NotNull(renderer.Draw(canvas, terminal, columns * cw, lines.Length * ch,
                focused: true, cursorOn: true, ghost: null));
            canvas.Flush();
        }

        Draw();
        CheckInk(bitmap, fonts, 0, lines[0], "superuser", 0x62E5F6);
        CheckInk(bitmap, fonts, 0, lines[0], "bmc-lab", 0x8ABFFF);
        CheckInk(bitmap, fonts, 0, lines[0], "journalctl", Theme.Foreground);
        CheckInk(bitmap, fonts, 1, lines[1], "192.0.2.25", 0x84BAFF);
        CheckInk(bitmap, fonts, 1, lines[1], "succeeded", 0x62E5CC);
        CheckInk(bitmap, fonts, 3, lines[3], "WARNING", 0xB9AEFF);
        CheckInk(bitmap, fonts, 4, lines[4], "ERROR", 0xDFABFF);
        CheckInk(bitmap, fonts, 5, lines[5], "watchdog did not stop", 0xC095FF);
        CheckInk(bitmap, fonts, 6, lines[6], "CPU0_CATERR", 0xC095FF);

        if (Environment.GetEnvironmentVariable("ELIO_FROST_PREVIEW") is { Length: > 0 } file)
        {
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(file);
            png.SaveTo(stream);
        }

        int x = Pad + cw * lines[4].IndexOf("ERROR", StringComparison.Ordinal), y = Pad + 4 * ch;
        SKColor background = bitmap.GetPixel(x, y);
        Assert.Equal(1, terminal.Find("ERROR").Total);
        Draw();
        Assert.Equal("ERROR", terminal.SelectedText());
        Assert.NotEqual(background, bitmap.GetPixel(x, y));
        terminal.Find(string.Empty);
        Draw();
        Assert.Equal(background, bitmap.GetPixel(x, y));
        CheckInk(bitmap, fonts, 4, lines[4], "ERROR", 0xDFABFF);
    }

    [EngineFact]
    public async Task CustomKeywordUsesForegroundOnly()
    {
        const string line = "BMC  SOC_READY  sequence complete";
        await using var terminal = new TerminalSession(new ScriptedTransport(), 40, 2, Theme);
        terminal.Feed(Encoding.UTF8.GetBytes(line));
        TerminalFonts fonts = TerminalFonts.For(1, 22);
        var keyword = new Regex(@"SOC_[A-Z]+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        using var renderer = new TerminalRenderer(fonts, true, [(keyword, 0x72E5FFu)], Theme.SelectionBackground);
        int width = 40 * (int)fonts.CellWidth, height = 2 * (int)fonts.CellHeight;
        using var bitmap = new SKBitmap(width + 2 * Pad, height + 2 * Pad);
        using var canvas = new SKCanvas(bitmap);
        canvas.Translate(Pad, Pad);
        Assert.NotNull(renderer.Draw(canvas, terminal, width, height, focused: true, cursorOn: true, ghost: null));
        canvas.Flush();
        CheckInk(bitmap, fonts, 0, line, "SOC_READY", 0x72E5FF);
        CheckInk(bitmap, fonts, 0, line, "sequence", Theme.Foreground);
    }

    [EngineFact]
    public async Task SchemeAndMasterSwitchApplyToTheSameTerminalAndLeaveFullScreenProgramsAlone()
    {
        const string line = "ERROR SOC_READY";
        await using var terminal = new TerminalSession(new ScriptedTransport(), 40, 2, Theme);
        terminal.Feed(Encoding.UTF8.GetBytes(line));
        TerminalFonts fonts = TerminalFonts.For(1, 22);
        int width = 40 * (int)fonts.CellWidth, height = 2 * (int)fonts.CellHeight;
        using var bitmap = new SKBitmap(width + 2 * Pad, height + 2 * Pad);
        using var canvas = new SKCanvas(bitmap);
        canvas.Translate(Pad, Pad);
        var scheme = new FrostOptions { Scheme = "Glacier" };
        var rule = (new Regex("SOC_READY"), 0x72E5FFu);
        using var disabled = new TerminalRenderer(fonts, true, [rule], Theme.SelectionBackground)
            { Frost = scheme with { Enabled = false } };
        using var active = new TerminalRenderer(fonts, true, [rule], Theme.SelectionBackground) { Frost = scheme };

        void Check(TerminalRenderer renderer, uint error, uint keyword)
        {
            Assert.NotNull(renderer.Draw(canvas, terminal, width, height, true, true, null));
            canvas.Flush();
            CheckInk(bitmap, fonts, 0, line, "ERROR", error);
            CheckInk(bitmap, fonts, 0, line, "SOC_READY", keyword);
        }

        Check(disabled, Theme.Foreground, Theme.Foreground);
        Check(active, scheme.Palette.Error, rule.Item2);
        terminal.Feed(Encoding.UTF8.GetBytes("\u001b[?1049h\u001b[H" + line));
        Check(active, Theme.Foreground, Theme.Foreground);
        terminal.Feed("\u001b[?1049l"u8);
        Check(active, scheme.Palette.Error, rule.Item2);
    }

    private static void CheckInk(SKBitmap bitmap, TerminalFonts fonts, int row, string line, string token, uint rgb)
    {
        var target = new SKColor(0xFF000000u | rgb);
        var background = new SKColor(0xFF000000u | Dark);
        int column = line.IndexOf(token, StringComparison.Ordinal);
        Assert.True(column >= 0, $"Missing fixture token {token}");
        int left = Pad + column * (int)fonts.CellWidth, top = Pad + row * (int)fonts.CellHeight;
        int width = token.Length * (int)fonts.CellWidth, height = (int)fonts.CellHeight;
        int blank = 0, ink = 0;
        for (int y = top; y < top + height; y++)
        for (int x = left; x < left + width; x++)
        {
            SKColor c = bitmap.GetPixel(x, y);
            if (c == background) blank++;
            if (Math.Abs(c.Red - target.Red) <= 4 && Math.Abs(c.Green - target.Green) <= 4
                && Math.Abs(c.Blue - target.Blue) <= 4) ink++;
        }
        Assert.True(blank > width * height / 2, $"Unexpected background behind {token}");
        Assert.True(ink >= 2, $"Expected foreground #{rgb:X6} for {token}, got {ink} solid pixels");
    }
}
