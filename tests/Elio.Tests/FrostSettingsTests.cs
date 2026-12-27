using Avalonia.Controls;
using Avalonia.Input;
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
            Assert.Equal(expected, AppServices.Appearance.Frost);
            Assert.Equal(expected, WindowDriver.Saved<FrostOptions>("FrostStore"));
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
    public void ACustomColorMustBeValidBeforeItCanBeSaved() => app.Run(window =>
    {
        FrostOptions before = AppServices.Frost;
        try
        {
            window.Click(window.Find<Button>("footer-settings"));
            var enabled = window.Find<CheckBox>("frost-enabled", window.Dialogs);
            if (enabled.IsChecked != true) window.Click(enabled, fromLeft: 10);
            var scheme = window.Find<ComboBox>("frost-scheme", window.Dialogs);
            scheme.SelectedIndex = scheme.ItemCount - 1;
            window.Settle(); // Lay out the newly visible custom fields before scrolling to one.
            TextBox error = window.Find<TextBox>("frost-color-error", window.Dialogs);
            Button save = window.Find<Button>("primary", window.Dialogs);
            window.Type(error, "#12");
            window.Click(save);
            Assert.True(window.Dialogs.IsVisible);
            Assert.NotEmpty(window.Find<TextBlock>("frost-validation", window.Dialogs).Text!);
            Assert.Equal(before, AppServices.Frost);

            window.Type(error, "#83b9ff");
            window.Click(save);
            Assert.False(window.Dialogs.IsVisible);
            FrostOptions saved = WindowDriver.Saved<FrostOptions>("FrostStore");
            Assert.Equal(FrostOptions.CustomScheme, saved.Scheme);
            Assert.Equal(0x83B9FFu, saved.Custom.Error);
            Assert.Equal(saved.Custom, AppServices.Appearance.Frost.Palette);
        }
        finally
        {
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

            Assert.Equal(before with { Enabled = true, Scheme = scheme }, pane.View.Appearance.Frost);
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
