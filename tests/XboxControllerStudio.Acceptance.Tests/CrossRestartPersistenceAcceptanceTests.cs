using XboxControllerStudio.App;
using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Acceptance.Tests;

public sealed class CrossRestartPersistenceAcceptanceTests
{
    [Fact]
    public void ProfileCrudSettingsCombosAndStartupPreference_SurviveFreshAppControllerRestart()
    {
        using var harness = new AcceptanceHarness();
        harness.SendCommand("uiReady", new { });

        // Verify initial default profile ("default-maps-earth") preserves Google Maps & Earth bindings
        var initialInit = Assert.Single(harness.GetEvents("initState"));
        Assert.Equal("default-maps-earth", initialInit.GetProperty("defaultProfileId").GetString());
        Assert.Equal("default-maps-earth", initialInit.GetProperty("activeProfileId").GetString());

        var initialDefault = harness.Store.FindProfile(ProfileStore.DefaultProfileId);
        Assert.NotNull(initialDefault);
        Assert.Equal("Google Maps & Street View", initialDefault!.Name);
        Assert.Equal("left_click", initialDefault.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("key:VK_ESCAPE", initialDefault.Bindings[ControlIds.B].ShortPress);
        Assert.Equal("right_click", initialDefault.Bindings[ControlIds.X].ShortPress);
        Assert.Equal("key:VK_F11", initialDefault.Bindings[ControlIds.Y].ShortPress);
        Assert.Equal("ctrl_left_drag", initialDefault.Bindings[ControlIds.LB].ShortPress);
        Assert.Equal("left_click", initialDefault.Bindings[ControlIds.RB].ShortPress);
        Assert.Equal("wheel_down", initialDefault.Bindings[ControlIds.LT].ShortPress);
        Assert.Equal("wheel_up", initialDefault.Bindings[ControlIds.RT].ShortPress);
        Assert.Equal("middle_click", initialDefault.Bindings[ControlIds.RS].ShortPress);
        Assert.Equal("toggle_pause", initialDefault.Bindings[ControlIds.Start].ShortPress);
        Assert.Equal(22.0, initialDefault.CursorSpeed, precision: 3);

        // 1. Create, Rename, Duplicate, Switch, SetDefault
        harness.SendCommand("profileAction", new
        {
            action = "create",
            name = "CAD Workspace",
            copyFromId = ProfileStore.DefaultProfileId
        });
        var created = harness.Store.GetProfiles().Single(p => p.Name == "CAD Workspace");

        harness.SendCommand("profileAction", new
        {
            action = "rename",
            profileId = created.Id,
            name = "CAD & Maps Pro"
        });

        harness.SendCommand("profileAction", new
        {
            action = "duplicate",
            profileId = created.Id,
            name = "CAD Backup"
        });
        var duplicated = harness.Store.GetProfiles().Single(p => p.Name == "CAD Backup");

        // Export duplicated profile to temp file and import it back via IPC
        string exportPath = Path.Combine(harness.DataDirectory, "cad-export.json");
        harness.SendCommand("profileExport", new { profileId = duplicated.Id, targetPath = exportPath });
        Assert.True(File.Exists(exportPath));
        string exportedJson = File.ReadAllText(exportPath);

        harness.SendCommand("profileImport", new { jsonContent = exportedJson });
        var imported = harness.Store.GetProfiles().Single(p => p.Name == "CAD Backup" && p.Id != duplicated.Id);

        // Switch back to renamed profile, set it as default
        harness.SendCommand("profileAction", new { action = "switch", profileId = created.Id });
        harness.SendCommand("profileAction", new { action = "setDefault", profileId = created.Id });

        // 2. Customize dead-zones, cursorSpeed (4.0..49.0), stick modes, bindings, and combos + settings
        var editedProfile = harness.Store.GetActiveProfile();
        editedProfile.CursorSpeed = 37.5; // valid within 4.0..49.0
        editedProfile.LeftDeadzone = 12500;
        editedProfile.RightDeadzone = 4200;
        editedProfile.LeftStickMode = "wasd";
        editedProfile.RightStickMode = "mouse";
        editedProfile.Bindings[ControlIds.A] = new ButtonBinding
        {
            ShortPress = "left_click",
            LongPress = "left_double_click",
            DoublePress = "right_click"
        };
        editedProfile.Combos.Add(new ComboBinding
        {
            Id = "combo-accept-1",
            Name = "Quick Close Tab",
            Buttons = new[] { ControlIds.LB, ControlIds.X },
            Action = "shortcut:CTRL+W",
            Enabled = true
        });

        var editedSettings = harness.Store.GetSettings();
        editedSettings.ChordArmingMs = 60;
        editedSettings.LongPressMs = 520;
        editedSettings.DoublePressMs = 310;
        editedSettings.TriggerThreshold = 55;
        editedSettings.AutoSelectPressedInput = false;

        harness.SendCommand("applyChanges", new { profile = editedProfile, settings = editedSettings });

        // 3. Toggle IStartupManager preference (in-memory CI-safe test seam)
        harness.SendCommand("setStartupWithWindows", new { enabled = true });
        Assert.True(harness.StartupManager.IsEnabled());

        // 4. Simulate full application restart: construct brand-new ProfileStore + AppController from same directory
        harness.RestartSession(preserveStartupFlag: true);
        harness.SendCommand("uiReady", new { });

        var reloadedInit = Assert.Single(harness.GetEvents("initState"));
        Assert.True(reloadedInit.GetProperty("startupEnabled").GetBoolean());
        Assert.Equal(created.Id, reloadedInit.GetProperty("activeProfileId").GetString());
        Assert.Equal(created.Id, reloadedInit.GetProperty("defaultProfileId").GetString());

        var reloadedSettings = harness.Store.GetSettings();
        Assert.Equal(created.Id, reloadedSettings.ActiveProfileId);
        Assert.Equal(created.Id, reloadedSettings.DefaultProfileId);
        Assert.Equal(60, reloadedSettings.ChordArmingMs);
        Assert.Equal(520, reloadedSettings.LongPressMs);
        Assert.Equal(310, reloadedSettings.DoublePressMs);
        Assert.Equal(55, reloadedSettings.TriggerThreshold);
        Assert.False(reloadedSettings.AutoSelectPressedInput);

        var reloadedProfiles = harness.Store.GetProfiles();
        Assert.Contains(reloadedProfiles, p => p.Id == ProfileStore.DefaultProfileId && p.Name == "Google Maps & Street View");
        Assert.Contains(reloadedProfiles, p => p.Id == created.Id && p.Name == "CAD & Maps Pro");
        Assert.Contains(reloadedProfiles, p => p.Id == duplicated.Id && p.Name == "CAD Backup");
        Assert.Contains(reloadedProfiles, p => p.Id == imported.Id && p.Name == "CAD Backup");

        var reloadedActive = harness.Store.GetActiveProfile();
        Assert.Equal(37.5, reloadedActive.CursorSpeed, precision: 3);
        Assert.Equal(12500, reloadedActive.LeftDeadzone);
        Assert.Equal(4200, reloadedActive.RightDeadzone);
        Assert.Equal("wasd", reloadedActive.LeftStickMode);
        Assert.Equal("mouse", reloadedActive.RightStickMode);
        Assert.Equal("left_click", reloadedActive.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("left_double_click", reloadedActive.Bindings[ControlIds.A].LongPress);
        Assert.Equal("right_click", reloadedActive.Bindings[ControlIds.A].DoublePress);
        Assert.Contains(reloadedActive.Combos, c =>
            c.Id == "combo-accept-1" &&
            c.Name == "Quick Close Tab" &&
            c.Action == "shortcut:CTRL+W" &&
            c.Enabled &&
            c.Buttons.SequenceEqual(new[] { ControlIds.LB, ControlIds.X }));

        // Verify default-maps-earth profile itself remains intact across restarts
        var reloadedDefaultMaps = harness.Store.FindProfile(ProfileStore.DefaultProfileId);
        Assert.NotNull(reloadedDefaultMaps);
        Assert.Equal("left_click", reloadedDefaultMaps!.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("ctrl_left_drag", reloadedDefaultMaps.Bindings[ControlIds.LB].ShortPress);
        Assert.Equal(22.0, reloadedDefaultMaps.CursorSpeed, precision: 3);
    }

    [Fact]
    public void CursorSpeedClampingAndSliderRoundTrip_PersistAcrossRestarts()
    {
        using var harness = new AcceptanceHarness();
        harness.SendCommand("uiReady", new { });

        // Verify slider -> speed -> slider across 4.0..49.0 bounds
        Assert.Equal(22.0, CursorSpeedConverter.SliderToSpeed(40), precision: 3);
        Assert.Equal(40, CursorSpeedConverter.SpeedToSlider(22.0));
        Assert.Equal(49.0, CursorSpeedConverter.SliderToSpeed(100), precision: 3);

        var profile = harness.Store.GetActiveProfile();
        profile.CursorSpeed = 120.0; // out of upper bound -> must clamp to 49.0
        harness.SendCommand("applyChanges", new { profile, settings = harness.Store.GetSettings() });

        harness.RestartSession();
        Assert.Equal(49.0, harness.Store.GetActiveProfile().CursorSpeed, precision: 3);

        var minProfile = harness.Store.GetActiveProfile();
        minProfile.CursorSpeed = 0.5; // out of lower bound -> must clamp to 4.0
        harness.SendCommand("applyChanges", new { profile = minProfile, settings = harness.Store.GetSettings() });

        harness.RestartSession();
        Assert.Equal(4.0, harness.Store.GetActiveProfile().CursorSpeed, precision: 3);
    }
}
