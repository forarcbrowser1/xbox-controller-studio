using System.Text.Json;
using XboxControllerStudio.Core;
using Xunit;

namespace XboxControllerStudio.Core.Tests;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly string _tempDir;

    public ProfileStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "xcs-profiles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void InitialSetup_SeedsThreeProfilesAndPreservesGoogleMapsDefaults()
    {
        var store = new ProfileStore(_tempDir);
        store.LoadOrInitialize();

        var profiles = store.GetProfiles();
        Assert.Equal(3, profiles.Count);
        Assert.Contains(profiles, p => p.Id == "default-maps-earth");
        Assert.Contains(profiles, p => p.Id == "windows-desktop");
        Assert.Contains(profiles, p => p.Id == "media-presentation");

        var active = store.GetActiveProfile();
        Assert.Equal("default-maps-earth", active.Id);
        Assert.Equal("Google Maps & Street View", active.Name);
        Assert.Equal(22.0, active.CursorSpeed);
        Assert.Equal(9500, active.LeftDeadzone);
        Assert.Equal(7000, active.RightDeadzone);
        Assert.Equal("arrows", active.LeftStickMode);
        Assert.Equal("mouse", active.RightStickMode);
        Assert.Equal("left_click", active.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("ctrl_left_drag", active.Bindings[ControlIds.LB].ShortPress);
        Assert.Equal("toggle_pause", active.Bindings[ControlIds.Start].ShortPress);
        Assert.Single(active.Combos);
        Assert.Equal("shortcut:ALT+TAB", active.Combos[0].Action);

        Assert.True(File.Exists(store.StudioPath));
        Assert.True(File.Exists(store.ProfilesPath));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));
    }

    [Fact]
    public void ProfileCrudAndImportExport_PersistAtomicallyAcrossRestarts()
    {
        var store1 = new ProfileStore(_tempDir);
        store1.LoadOrInitialize();

        // Create, rename, duplicate, switch, set default
        var created = store1.CreateProfile("Flight Sim");
        var renamed = store1.RenameProfile(created.Id, "CAD & 3D View");
        Assert.Equal("CAD & 3D View", renamed.Name);

        renamed.CursorSpeed = 35.5;
        renamed.LeftDeadzone = 12000;
        renamed.Bindings[ControlIds.Back].ShortPress = "shortcut:WIN+D";
        var settings = store1.GetSettings();
        settings.AutoSwitchByWindow = true;
        settings.ActiveProfileId = renamed.Id;
        store1.SaveAll(settings, renamed);

        var dup = store1.DuplicateProfile(renamed.Id, "CAD Copy");
        store1.SetDefaultProfile(dup.Id);

        string exportedJson = store1.ExportProfileToJson(renamed.Id);
        string exportPath = Path.Combine(_tempDir, "exported.json");
        store1.ExportProfileToFile(renamed.Id, exportPath);
        Assert.True(File.Exists(exportPath));

        // Restart with fresh ProfileStore instance -> verify persistence
        var store2 = new ProfileStore(_tempDir);
        store2.LoadOrInitialize();
        Assert.True(store2.GetSettings().AutoSwitchByWindow);
        Assert.Equal(dup.Id, store2.GetSettings().DefaultProfileId);

        var loadedCad = store2.FindProfile(renamed.Id)!;
        Assert.Equal(35.5, loadedCad.CursorSpeed);
        Assert.Equal(12000, loadedCad.LeftDeadzone);
        Assert.Equal("shortcut:WIN+D", loadedCad.Bindings[ControlIds.Back].ShortPress);

        // Import exported JSON
        var imported = store2.ImportProfileFromJson(exportedJson);
        Assert.NotEqual(renamed.Id, imported.Id);
        Assert.Equal(35.5, imported.CursorSpeed);

        // Delete until only 1 remains, then deleting last throws
        foreach (var p in store2.GetProfiles().Skip(1).ToList())
        {
            store2.DeleteProfile(p.Id);
        }

        var last = store2.GetProfiles().Single();
        Assert.Throws<InvalidOperationException>(() => store2.DeleteProfile(last.Id));

        // Reject invalid JSON import
        Assert.ThrowsAny<Exception>(() => store2.ImportProfileFromJson("{ invalid json"));
    }

    [Fact]
    public void ResetControlAndResetAll_RestoreBaselineDefaults()
    {
        var store = new ProfileStore(_tempDir);
        store.LoadOrInitialize();

        var active = store.GetActiveProfile();
        active.Bindings[ControlIds.A].ShortPress = "shortcut:ALT+F4";
        active.Bindings[ControlIds.B].ShortPress = "none";
        active.CursorSpeed = 45.0;
        store.SaveAll(store.GetSettings(), active);

        var resetSingle = store.ResetActiveProfileControl(ControlIds.A);
        Assert.Equal("left_click", resetSingle.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("none", resetSingle.Bindings[ControlIds.B].ShortPress);

        var resetAll = store.ResetActiveProfileToDefaults();
        Assert.Equal("key:VK_ESCAPE", resetAll.Bindings[ControlIds.B].ShortPress);
        Assert.Equal(22.0, resetAll.CursorSpeed);
    }

    [Fact]
    public void CorruptJson_IsQuarantinedAndRecoveredCleanly()
    {
        File.WriteAllText(Path.Combine(_tempDir, "profiles.json"), "{ this is not valid json !!!");
        File.WriteAllText(Path.Combine(_tempDir, "studio.json"), "{\"schemaVersion\": 999}");

        var diag = new DiagnosticsTracker();
        var store = new ProfileStore(_tempDir, diag);
        store.LoadOrInitialize();

        var warnings = store.ConsumeRecoveryWarnings();
        Assert.Equal(2, warnings.Count);
        Assert.Contains(diag.Snapshot().Events, e => e.Category == "ConfigRecovered");

        Assert.NotEmpty(Directory.GetFiles(_tempDir, "profiles.json.corrupt-*"));
        Assert.NotEmpty(Directory.GetFiles(_tempDir, "studio.json.corrupt-*"));
        Assert.Equal(3, store.GetProfiles().Count);
        Assert.Equal("default-maps-earth", store.GetActiveProfile().Id);
    }

    [Fact]
    public void LegacyConfigJson_MigratesWithoutDeletingBackup()
    {
        var legacy = new
        {
            cursor_speed = 31.5,
            left_deadzone = 11000,
            right_deadzone = 6200,
            left_stick_mode = "wasd",
            right_stick_mode = "mouse",
            bindings = new Dictionary<string, string>
            {
                { "A", "right_click" },
                { "BACK", "key:VK_N" }
            }
        };
        string legacyPath = Path.Combine(_tempDir, "config.json");
        File.WriteAllText(legacyPath, JsonSerializer.Serialize(legacy));

        var diag = new DiagnosticsTracker();
        var store = new ProfileStore(_tempDir, diag);
        store.LoadOrInitialize();

        // config.json MUST remain intact as backup
        Assert.True(File.Exists(legacyPath));
        Assert.True(File.Exists(store.ProfilesPath));
        Assert.True(File.Exists(store.StudioPath));
        Assert.Contains(diag.Snapshot().Events, e => e.Category == "LegacyMigrated");

        var migrated = store.GetActiveProfile();
        Assert.Equal("default-maps-earth", migrated.Id);
        Assert.Equal(31.5, migrated.CursorSpeed);
        Assert.Equal(11000, migrated.LeftDeadzone);
        Assert.Equal(6200, migrated.RightDeadzone);
        Assert.Equal("wasd", migrated.LeftStickMode);
        Assert.Equal("right_click", migrated.Bindings[ControlIds.A].ShortPress);
        Assert.Equal("key:VK_N", migrated.Bindings[ControlIds.Back].ShortPress);
        // Unspecified default bindings preserved
        Assert.Equal("ctrl_left_drag", migrated.Bindings[ControlIds.LB].ShortPress);
    }
}
