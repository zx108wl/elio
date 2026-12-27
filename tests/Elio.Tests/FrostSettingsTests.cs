using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Elio.UI;
using Elio.UI.Terminal;

namespace Elio.Tests;

[Collection(WindowCollection.Name)]
public sealed class FrostSettingsTests(WindowFixture app)
{
    [Fact]
    public void OnlySavingChangesTheSchemeAndTurningItOffKeepsTheChoice() => app.Run(window =>
    {
        FrostOptions before = AppServices.Frost;
        CheckBox Enabled() => window.Find<CheckBox>("frost-enabled", window.Dialogs);
        ComboBox Scheme() => window.Find<ComboBox>("frost-scheme", window.Dialogs);
        void Open() => window.Click(window.Find<Button>("footer-settings"));
        void CheckSettings(FrostOptions expected)
        {
            Assert.False(window.Dialogs.IsVisible);
            Assert.Equal(expected with { Profile = null }, AppServices.Appearance.Frost with { Profile = null });
            Assert.Equal(expected with { Profile = null }, WindowDriver.Saved<FrostOptions>("FrostStore"));
            Assert.Equal(FrostPalette.Presets[expected.Scheme], AppServices.Appearance.Frost.Palette);
        }

        try
        {
            Open();
            if (Enabled().IsChecked != true) window.Click(Enabled(), fromLeft: 10);
            Scheme().SelectedItem = "Glacier";
            window.Press(PhysicalKey.Escape);
            CheckSettings(before);

            Open();
            if (Enabled().IsChecked != true) window.Click(Enabled(), fromLeft: 10);
            Scheme().SelectedItem = "Nord";
            window.Click(window.Find<CheckBox>("frost-hardware", window.Dialogs), fromLeft: 10);
            window.Click(window.Find<Button>("primary", window.Dialogs));
            FrostOptions nord = before with { Enabled = true, Scheme = "Nord", Hardware = !before.Hardware };
            CheckSettings(nord);

            Open();
            Assert.Equal("Nord", Scheme().SelectedItem);
            Assert.Equal(nord.Hardware, window.Find<CheckBox>("frost-hardware", window.Dialogs).IsChecked);
            window.Click(Enabled(), fromLeft: 10);
            window.Click(window.Find<Button>("primary", window.Dialogs));
            CheckSettings(nord with { Enabled = false });

            Open();
            Assert.False(Enabled().IsChecked);
            window.Click(Enabled(), fromLeft: 10);
            Assert.Equal("Nord", Scheme().SelectedItem);
            Scheme().SelectedItem = "Aurora";
            window.Click(window.Find<Button>("primary", window.Dialogs));
            CheckSettings(nord with { Scheme = "Aurora" });
        }
        finally
        {
            AppServices.SaveFrost(before);
            AppServices.SaveSettings();
        }
    });

    [Fact]
    public void ACustomFileCanBeDiscoveredPreviewedAndReloadedWithoutLosingTheLastGoodColors() => app.Run(window =>
    {
        FrostOptions before = AppServices.Frost;
        string name = $"test-{Guid.NewGuid():N}.json";
        string path = Path.Combine(AppServices.Palettes.Folder, name);
        void Open()
        {
            window.Click(window.Find<Button>("footer-settings"));
            window.Settle();
        }
        void Save() => window.Click(window.Find<Button>("primary", window.Dialogs));
        void Reload() => window.Click(window.Find<Button>("frost-reload", window.Dialogs));
        ComboBox Scheme() => window.Find<ComboBox>("frost-scheme", window.Dialogs);
        ComboBox Files() => window.Find<ComboBox>("frost-file", window.Dialogs);

        try
        {
            Open();
            var enabled = window.Find<CheckBox>("frost-enabled", window.Dialogs);
            if (enabled.IsChecked != true) window.Click(enabled, fromLeft: 10);
            Scheme().SelectedIndex = Scheme().ItemCount - 1;
            window.Settle();

            File.WriteAllText(path, """{"error":"#83B9FF"}""");
            Reload();
            Files().SelectedItem = name;
            Assert.Equal(name, Files().SelectedItem);
            Save();
            Assert.False(window.Dialogs.IsVisible);
            FrostOptions saved = WindowDriver.Saved<FrostOptions>("FrostStore");
            Assert.Equal(FrostOptions.CustomScheme, saved.Scheme);
            Assert.Equal(name, saved.FileName);
            Assert.Equal(0x83B9FFu, AppServices.Appearance.Frost.Palette.Error);

            Open();
            Assert.Equal(name, Files().SelectedItem);
            File.WriteAllText(path, """{"error":"#AB90EF","rules":[{"keyword":"SOC_READY","color":"error"},{"regex":"FAN_[0-9]+","color":"#77DDCC"}]}""");
            Reload();
            var preview = window.Find<TextBlock>("frost-preview", window.Dialogs);
            Run error = Assert.Single(preview.Inlines!.OfType<Run>(), run => run.Text == "ERROR");
            Assert.Equal(Color.Parse("#AB90EF"), Assert.IsAssignableFrom<ISolidColorBrush>(error.Foreground).Color);
            Assert.Contains("2", window.Find<TextBlock>("frost-rule-count", window.Dialogs).Text!);
            Run keyword = Assert.Single(preview.Inlines!.OfType<Run>(), run => run.Text == "SOC_READY");
            Assert.Equal(Color.Parse("#AB90EF"), Assert.IsAssignableFrom<ISolidColorBrush>(keyword.Foreground).Color);
            Run fan = Assert.Single(preview.Inlines!.OfType<Run>(), run => run.Text == "FAN_12");
            Assert.Equal(Color.Parse("#77DDCC"), Assert.IsAssignableFrom<ISolidColorBrush>(fan.Foreground).Color);
            Assert.Equal(0x83B9FFu, AppServices.Appearance.Frost.Palette.Error);
            Save();
            Assert.Equal(0xAB90EFu, AppServices.Appearance.Frost.Palette.Error);
            Assert.Equal(2, AppServices.Appearance.Frost.Profile!.Rules!.Count);

            // A file can become invalid between preview and Save.
            Open();
            File.WriteAllText(path, """{"rules":[{"regex":"[","color":"warning"}]}""");
            Save();
            Assert.True(window.Dialogs.IsVisible);
            Assert.NotEmpty(window.Find<TextBlock>("frost-validation", window.Dialogs).Text!);
            window.Press(PhysicalKey.Escape);
            Assert.False(window.Dialogs.IsVisible);
            Assert.Equal(0xAB90EFu, AppServices.Appearance.Frost.Palette.Error);
            Assert.Equal(saved, WindowDriver.Saved<FrostOptions>("FrostStore"));

            Open();
            Scheme().SelectedItem = "Glacier";
            Save();
            Assert.False(window.Dialogs.IsVisible);
            Assert.Equal("Glacier", AppServices.Frost.Scheme);
            Assert.Empty(AppServices.Frost.Profile!.Rules!);
        }
        finally
        {
            File.Delete(path);
            AppServices.SaveFrost(before);
            AppServices.SaveSettings();
        }
    });

    [EngineFact]
    public void AnOpenTerminalPicksUpTheNewSchemeOnTheSameConnection() => app.Run(window =>
    {
        FrostOptions before = AppServices.Frost;
        using var server = new GreetingServer();
        _ = window.View.Workspace.OpenAsync(server.Entry);
        window.Until(() => window.View.Workspace.LiveConnections == 1 && server.Connections == 1, "the connection");
        var pane = Assert.IsType<TerminalPane>(Assert.Single(Assert.Single(window.View.Workspace.Tabs).AllPanes));
        var session = pane.View.Session;
        Assert.NotNull(session);
        try
        {
            string scheme = before.Scheme == "Glacier" ? "Nord" : "Glacier";
            window.Click(window.Find<Button>("footer-settings"));
            var enabled = window.Find<CheckBox>("frost-enabled", window.Dialogs);
            if (enabled.IsChecked != true) window.Click(enabled, fromLeft: 10);
            window.Find<ComboBox>("frost-scheme", window.Dialogs).SelectedItem = scheme;
            window.Click(window.Find<Button>("primary", window.Dialogs));

            Assert.Equal(before with { Enabled = true, Scheme = scheme, Profile = null }, pane.View.Appearance.Frost with { Profile = null });
            Assert.Equal(FrostPalette.Presets[scheme], pane.View.Appearance.Frost.Palette);
            Assert.Same(session, pane.View.Session);
            Assert.Equal(1, server.Connections);
        }
        finally
        {
            AppServices.SaveFrost(before);
            AppServices.SaveSettings();
        }
    });
}
