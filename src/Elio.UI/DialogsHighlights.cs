using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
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
        private readonly ComboBox _file = new() { HorizontalAlignment = HorizontalAlignment.Stretch, Tag = "frost-file" };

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

            Button open = MakeButton(L.T("Open folder"), primary: false);
            open.Tag = "frost-folder";
            open.IsVisible = !AppServices.MobileLayout;
            Button import = MakeButton(L.T("Import…"), primary: false);
            import.Tag = "frost-import";
            Button reload = MakeButton(L.T("Reload"), primary: false);
            reload.Tag = "frost-reload";
            var custom = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Field(L.T("Highlight scheme file (.json)"), _file),
                    new WrapPanel { ItemSpacing = 8, LineSpacing = 8, Children = { open, import, reload } },
                    Label(L.T("Import copies a file into the schemes folder. Edit the copy, then reload to preview it and save to apply it.")),
                }
            };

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
                    custom,
                    new Border { Background = Brush(theme.Background), Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(6), Child = preview },
                    categories,
                    new Expander
                    {
                        Header = L.T("Custom keywords"), Tag = "frost-keywords", HorizontalAlignment = HorizontalAlignment.Stretch,
                        Content = Field(L.T("Text to highlight (one per line: #ff5555 error)"), keywords),
                    },
                },
            };
            View = new StackPanel { Spacing = 8, Children = { _enabled, details, Error } };

            bool listing = false;
            FrostPalette palette = options.Custom;
            void RefreshPreview() => preview.Inlines = Preview(Selection() with { Custom = palette });

            void Refresh()
            {
                bool valid = TryRead(out FrostOptions current, out string problem);
                details.IsVisible = current.Enabled;
                custom.IsVisible = current.Scheme == FrostOptions.CustomScheme;
                Error.IsVisible = !valid;
                Error.Text = problem;
                preview.IsVisible = valid;
                if (!current.Enabled || !valid) return;
                palette = current.Custom;
                RefreshPreview();
            }

            void Reload(string? selected = null)
            {
                string? listingError = null;
                if (_enabled.IsChecked == true && Scheme == FrostOptions.CustomScheme)
                {
                    selected ??= FileName;
                    string[] names;
                    try { names = AppServices.Palettes.Names(); }
                    catch (Exception ex) when (FileProblem(ex))
                    {
                        names = [];
                        listingError = ex.Message;
                    }
                    // Keep a missing file selected so Save cannot silently switch to a different scheme.
                    if (!names.Contains(selected)) names = [selected, .. names];
                    listing = true;
                    _file.ItemsSource = names;
                    _file.SelectedItem = selected;
                    listing = false;
                }
                Refresh();
                if (listingError is not null && !Error.IsVisible) ShowProblem(listingError);
            }

            _enabled.IsCheckedChanged += (_, _) => Reload();
            _scheme.SelectionChanged += (_, _) => Reload();
            _file.SelectionChanged += (_, _) => { if (!listing) Refresh(); };
            foreach (CheckBox check in categories.Children) check.IsCheckedChanged += (_, _) => RefreshPreview();
            reload.Click += (_, _) => Reload();
            open.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(open) is not { } window) return;
                try
                {
                    string folder = AppServices.Palettes.Folder;
                    if (!await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder)))
                        ShowProblem(L.T("Could not open: {0}", folder));
                }
                catch (Exception ex) when (FileProblem(ex)) { ShowProblem(ex.Message); }
            };
            import.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(import)?.StorageProvider is not { CanOpen: true } storage)
                {
                    ShowProblem(L.T("The file picker is unavailable."));
                    return;
                }
                try
                {
                    IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = L.T("Import a highlight scheme"),
                        AllowMultiple = false,
                        FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"], MimeTypes = ["application/json"] }]
                    });
                    if (files.Count == 0) return;
                    using IStorageFile file = files[0];
                    await using Stream stream = await file.OpenReadAsync();
                    Reload(AppServices.Palettes.Import(file.Name, stream));
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) when (FileProblem(ex)) { ShowProblem(ex.Message); }
            };
            Reload();
        }

        private static bool FileProblem(Exception ex) => ex is IOException or InvalidDataException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException;

        private void ShowProblem(string text)
        {
            Error.Text = text;
            Error.IsVisible = true;
        }

        private string Scheme => _schemes[Math.Max(0, _scheme.SelectedIndex)];
        private string FileName => _file.SelectedItem as string ?? _original.FileName;

        private FrostOptions Selection() => _original with
        {
            Enabled = _enabled.IsChecked == true,
            Scheme = Scheme,
            FileName = FileName,
            Prompt = _prompt.IsChecked == true,
            Addresses = _addresses.IsChecked == true,
            Levels = _levels.IsChecked == true,
            Hardware = _hardware.IsChecked == true,
            Services = _services.IsChecked == true,
        };

        public bool TryRead(out FrostOptions options, out string problem)
        {
            options = Selection();
            problem = string.Empty;
            if (!options.Enabled || options.Scheme != FrostOptions.CustomScheme) return true;

            // Recheck the file on Save in case an external editor changed it after the preview.
            try { options = options with { Custom = AppServices.Palettes.Read(options.FileName) }; }
            catch (Exception ex) when (FileProblem(ex))
            {
                problem = L.T("Could not load {0}: {1}", options.FileName, ex.Message);
                return false;
            }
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
