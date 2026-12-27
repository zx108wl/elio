using System.Text.RegularExpressions;
using Elio.Terminal;

namespace Elio.UI.Terminal;

/// <summary>Reusable foreground map for one dirty row. Never writes back to TerminalCell.</summary>
internal sealed class FrostRow
{
    private uint[] _ink = [];
    private char[] _text = [];
    private bool _painted;

    internal void Prepare(ReadOnlySpan<TerminalCell> cells, IReadOnlyList<(Regex Pattern, uint Color)> custom,
        bool enabled, FrostOptions options)
    {
        _painted = false;
        if (!enabled || !options.Enabled || cells.IsEmpty) return;
        if (_text.Length < cells.Length)
        {
            _text = new char[cells.Length];
            _ink = new uint[cells.Length];
        }

        // Use one UTF-16 code unit per grid column. A wide glyph's
        // continuation occupies a space. A surrogate pair cannot shift later matches.
        int end = 0;
        for (int x = 0; x < cells.Length; x++)
        {
            ref readonly TerminalCell cell = ref cells[x];
            uint cp = cell.Codepoint;
            char c = cp == 0 || (cell.Flags & CellFlags.Invisible) != 0 ? ' '
                : cp > char.MaxValue ? '\uFFFD' : (char)cp;
            _text[x] = c;
            if (c != ' ') end = x + 1;
        }
        if (end == 0) return;
        FrostMatcher.Paint(_text.AsSpan(0, end), _ink.AsSpan(0, cells.Length), options, custom);
        _painted = true;
    }

    internal uint Foreground(int x, in TerminalCell cell)
    {
        const CellFlags preserve = CellFlags.Faint | CellFlags.Invisible | CellFlags.HasBackground;
        if (!_painted || (cell.Flags & preserve) != 0 || _ink[x] == 0) return cell.Foreground;
        return _ink[x] & 0xFFFFFFu;
    }
}
