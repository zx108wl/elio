using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Elio.Core;
using Elio.UI.Terminal;

namespace Elio.UI;

public sealed partial class DialogHost
{
    /// <summary>Output colors are edited here without changing any open terminal until Settings is saved.</summary>
    private sealed class HighlightFields
    {
        private readonly FrostOptions _original;
        private readonly CheckBox _enabled, _prompt, _addresses, _levels, _hardware, _services;
        private readonly ComboBox _scheme;
        private readonly string[] _schemes = [.. FrostPalette.Presets.Keys, FrostOptions.CustomScheme];
        private readonly List<(string Label, TextBox Box)> _colors = [];

        public StackPanel View { get; }
        public TextBlock Error { get; } = new() { Foreground = ElioColors.Danger, TextWrapping = TextWrapping.Wrap, Tag = "frost-validation" };

        public HighlightFields(FrostOptions options, TextBox keywords)
        {
            _original = options;
            _enabled = Check(L.T("Highlight terminal output"), options.Enabled, "frost-enabled");
            _scheme = new ComboBox
            {
                ItemsSource = _schemes.Select(name => name == FrostOptions.CustomScheme ? L.T("Custom") : name).ToArray(),
                SelectedIndex = Math.Max(0, Array.IndexOf(_schemes, options.Scheme)),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Tag = "frost-scheme",
            };
            _prompt = Check(L.T("Shell prompt"), options.Prompt, "frost-prompt");
            _addresses = Check(L.T("IP addresses"), options.Addresses, "frost-addresses");
            _levels = Check(L.T("Log levels"), options.Levels, "frost-levels");
            _hardware = Check(L.T("Hardware alerts"), options.Hardware, "frost-hardware");
            _services = Check(L.T("Service names"), options.Services, "frost-services");
            var categories = new WrapPanel { ItemSpacing = 12, Children = { _prompt, _addresses, _levels, _hardware, _services } };

            var custom = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
            void AddColor(string label, string tag, uint rgb)
            {
                TextBox box = Input($"#{rgb:X6}", tag: "frost-color-" + tag);
                box.FontFamily = ElioStyle.CodeFont;
                box.Width = 110;
                custom.Children.Add(Field(label, box));
                _colors.Add((label, box));
            }

            FrostPalette palette = options.Custom;
            AddColor(L.T("User name"), "user", palette.User);
            AddColor(L.T("Host name"), "host", palette.Host);
            AddColor(L.T("Path"), "path", palette.Path);
            AddColor(L.T("Prompt symbol"), "sign", palette.Sign);
            AddColor(L.T("Error"), "error", palette.Error);
            AddColor(L.T("Warning"), "warning", palette.Warning);
            AddColor(L.T("Success"), "success", palette.Success);
            AddColor(L.T("IP addresses"), "address", palette.Address);
            AddColor(L.T("Hardware alerts"), "hardware", palette.Hardware);
            AddColor(L.T("Service names"), "service", palette.Service);

            var theme = AppServices.Appearance.Theme;
            var preview = new TextBlock
            {
                FontFamily = ElioStyle.CodeFont, FontSize = 12, LineHeight = 18, TextWrapping = TextWrapping.Wrap,
                FlowDirection = FlowDirection.LeftToRight, Foreground = Brush(theme.Foreground), Tag = "frost-preview",
            };
            var details = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Field(L.T("Highlight scheme"), _scheme),
                    new Border { Background = Brush(theme.Background), Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(6), Child = preview },
                    categories,
                    custom,
                    new Expander
                    {
                        Header = L.T("Custom keywords"), Tag = "frost-keywords", HorizontalAlignment = HorizontalAlignment.Stretch,
                        Content = Field(L.T("Text to highlight (one per line: #ff5555 error)"), keywords),
                    },
                },
            };
            View = new StackPanel { Spacing = 8, Children = { _enabled, details, Error } };

            void Refresh()
            {
                bool valid = TryRead(out FrostOptions current, out string problem);
                details.IsVisible = current.Enabled;
                custom.IsVisible = current.Scheme == FrostOptions.CustomScheme;
                Error.IsVisible = !valid;
                Error.Text = problem;
                if (current.Enabled && valid) preview.Inlines = Preview(current);
            }

            _enabled.IsCheckedChanged += (_, _) => Refresh();
            _scheme.SelectionChanged += (_, _) => Refresh();
            foreach (CheckBox check in categories.Children) check.IsCheckedChanged += (_, _) => Refresh();
            foreach (var color in _colors) color.Box.TextChanged += (_, _) => Refresh();
            Refresh();
        }

        public bool TryRead(out FrostOptions options, out string problem)
        {
            options = _original with
            {
                Enabled = _enabled.IsChecked == true,
                Scheme = _schemes[Math.Max(0, _scheme.SelectedIndex)],
                Prompt = _prompt.IsChecked == true,
                Addresses = _addresses.IsChecked == true,
                Levels = _levels.IsChecked == true,
                Hardware = _hardware.IsChecked == true,
                Services = _services.IsChecked == true,
            };
            problem = string.Empty;
            Span<uint> rgb = stackalloc uint[_colors.Count];
            for (int i = 0; i < _colors.Count; i++)
            {
                var (label, box) = _colors[i];
                string value = box.Text?.Trim() ?? string.Empty;
                if (value.Length == 7 && value[0] == '#' &&
                    uint.TryParse(value.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb[i])) continue;

                // An unfinished edit to a hidden palette must not prevent saving another scheme.
                if (!options.Enabled || options.Scheme != FrostOptions.CustomScheme) return true;
                problem = L.T("Enter a color in #RRGGBB format for {0}.", label);
                return false;
            }
            options = options with { Custom = new FrostPalette(rgb[0], rgb[1], rgb[2], rgb[3], rgb[4], rgb[5], rgb[6], rgb[7], rgb[8], rgb[9]) };
            return true;
        }

        private static SolidColorBrush Brush(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

        // The sample uses the same matcher as the terminal, including the switches for each kind of text.
        private static InlineCollection Preview(FrostOptions options)
        {
            var runs = new InlineCollection();
            void Line(string line)
            {
                Span<uint> ink = stackalloc uint[line.Length];
                FrostMatcher.Paint(line, ink, options);
                for (int start = 0, end; start < line.Length; start = end)
                {
                    end = start + 1;
                    while (end < line.Length && ink[end] == ink[start]) end++;
                    var run = new Run(line[start..end]);
                    if (ink[start] != 0) run.Foreground = Brush(ink[start]);
                    runs.Add(run);
                }
            }
            Line("dev@bmc:~/logs$ journalctl -f");
            runs.Add(new Run("\n"));
            Line("bmc[42]: ERROR WARN OK 192.0.2.1 CPU0_CATERR");
            return runs;
        }
    }
}
