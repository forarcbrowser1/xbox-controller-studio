using System.Globalization;
using System.Text;
using System.Text.Json;

namespace XboxControllerStudio.Core;

public sealed class ProfileStore
{
    public const string DefaultProfileId = "default-maps-earth";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _dataDirectory;
    private readonly DiagnosticsTracker _diagnostics;
    private readonly ITimeProvider _time;
    private readonly object _sync = new();

    private StudioSettings _settings = new();
    private List<Profile> _profiles = new();
    private readonly List<string> _recoveryWarnings = new();

    public ProfileStore(string? dataDirectory = null, DiagnosticsTracker? diagnostics = null, ITimeProvider? time = null)
    {
        _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XboxControllerStudio")
            : dataDirectory;
        _diagnostics = diagnostics ?? new DiagnosticsTracker();
        _time = time ?? SystemTimeProvider.Instance;
    }

    public string DataDirectory => _dataDirectory;
    public string StudioPath => Path.Combine(_dataDirectory, "studio.json");
    public string ProfilesPath => Path.Combine(_dataDirectory, "profiles.json");
    public string LegacyConfigPath => Path.Combine(_dataDirectory, "config.json");

    public IReadOnlyList<string> ConsumeRecoveryWarnings()
    {
        lock (_sync)
        {
            var copy = _recoveryWarnings.ToArray();
            _recoveryWarnings.Clear();
            return copy;
        }
    }

    public StudioSettings GetSettings()
    {
        lock (_sync)
        {
            return _settings.Clone();
        }
    }

    public IReadOnlyList<Profile> GetProfiles()
    {
        lock (_sync)
        {
            return _profiles.Select(p => p.Clone()).ToList();
        }
    }

    public Profile GetActiveProfile()
    {
        lock (_sync)
        {
            var active = _profiles.FirstOrDefault(p => string.Equals(p.Id, _settings.ActiveProfileId, StringComparison.Ordinal))
                ?? _profiles.FirstOrDefault(p => string.Equals(p.Id, _settings.DefaultProfileId, StringComparison.Ordinal))
                ?? _profiles.First();
            return active.Clone();
        }
    }

    public Profile? FindProfile(string profileId)
    {
        lock (_sync)
        {
            return _profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal))?.Clone();
        }
    }

    public void LoadOrInitialize()
    {
        lock (_sync)
        {
            Directory.CreateDirectory(_dataDirectory);

            bool profilesExists = File.Exists(ProfilesPath);
            bool studioExists = File.Exists(StudioPath);
            bool legacyExists = File.Exists(LegacyConfigPath);

            if (!profilesExists && legacyExists)
            {
                LoadFromLegacyConfig(studioExists);
                return;
            }

            StudioSettings? loadedSettings = null;
            if (studioExists)
            {
                loadedSettings = TryLoadAndValidateStudioSettings(StudioPath);
            }

            List<Profile>? loadedProfiles = null;
            if (profilesExists)
            {
                loadedProfiles = TryLoadAndValidateProfiles(ProfilesPath);
            }

            _profiles = loadedProfiles ?? CreateSeededProfiles();
            _settings = loadedSettings ?? new StudioSettings();

            EnsureValidProfileReferences();

            if (!studioExists || loadedSettings == null)
            {
                SaveStudioLocked();
            }

            if (!profilesExists || loadedProfiles == null)
            {
                SaveProfilesLocked();
            }
        }
    }

    public void SaveAll(StudioSettings settings, Profile updatedActiveProfile)
    {
        lock (_sync)
        {
            var validatedProfile = ValidateAndNormalizeProfile(updatedActiveProfile);
            int idx = _profiles.FindIndex(p => string.Equals(p.Id, validatedProfile.Id, StringComparison.Ordinal));
            if (idx >= 0)
            {
                _profiles[idx] = validatedProfile;
            }
            else
            {
                _profiles.Add(validatedProfile);
            }

            _settings = ValidateAndNormalizeSettings(settings);
            EnsureValidProfileReferences();

            SaveStudioLocked();
            SaveProfilesLocked();
        }
    }

    public void SaveSettings(StudioSettings settings)
    {
        lock (_sync)
        {
            _settings = ValidateAndNormalizeSettings(settings);
            EnsureValidProfileReferences();
            SaveStudioLocked();
        }
    }

    public Profile CreateProfile(string name, string? copyFromId = null)
    {
        lock (_sync)
        {
            string trimmed = string.IsNullOrWhiteSpace(name) ? "Custom Profile" : name.Trim();
            Profile template = !string.IsNullOrWhiteSpace(copyFromId)
                ? (_profiles.FirstOrDefault(p => string.Equals(p.Id, copyFromId, StringComparison.Ordinal))?.Clone() ?? CreateDefaultMapsEarthProfile())
                : CreateDefaultMapsEarthProfile();

            template.Id = GenerateUniqueProfileId(trimmed);
            template.Name = trimmed;
            template.IsBuiltIn = false;
            template.Description = string.IsNullOrWhiteSpace(copyFromId)
                ? "Custom controller profile."
                : $"Copied from {template.Name}.";

            _profiles.Add(template);
            _settings.ActiveProfileId = template.Id;
            SaveProfilesLocked();
            SaveStudioLocked();
            return template.Clone();
        }
    }

    public Profile DuplicateProfile(string sourceProfileId, string? newName = null)
    {
        lock (_sync)
        {
            var source = _profiles.FirstOrDefault(p => string.Equals(p.Id, sourceProfileId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Profile '{sourceProfileId}' not found.");

            string name = string.IsNullOrWhiteSpace(newName) ? $"{source.Name} Copy" : newName.Trim();
            var copy = source.Clone();
            copy.Id = GenerateUniqueProfileId(name);
            copy.Name = name;
            copy.IsBuiltIn = false;

            _profiles.Add(copy);
            _settings.ActiveProfileId = copy.Id;
            SaveProfilesLocked();
            SaveStudioLocked();
            return copy.Clone();
        }
    }

    public Profile RenameProfile(string profileId, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            throw new ArgumentException("Profile name cannot be empty.", nameof(newName));
        }

        lock (_sync)
        {
            var target = _profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Profile '{profileId}' not found.");

            target.Name = newName.Trim();
            SaveProfilesLocked();
            return target.Clone();
        }
    }

    public void DeleteProfile(string profileId)
    {
        lock (_sync)
        {
            if (_profiles.Count <= 1)
            {
                throw new InvalidOperationException("Cannot delete the last remaining profile.");
            }

            int removed = _profiles.RemoveAll(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
            if (removed == 0)
            {
                throw new InvalidOperationException($"Profile '{profileId}' not found.");
            }

            EnsureValidProfileReferences();
            SaveProfilesLocked();
            SaveStudioLocked();
        }
    }

    public Profile SwitchProfile(string profileId)
    {
        lock (_sync)
        {
            var target = _profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Profile '{profileId}' not found.");

            _settings.ActiveProfileId = target.Id;
            SaveStudioLocked();
            return target.Clone();
        }
    }

    public Profile CycleProfile(int delta)
    {
        lock (_sync)
        {
            if (_profiles.Count == 0)
            {
                _profiles = CreateSeededProfiles();
            }

            int curIdx = _profiles.FindIndex(p => string.Equals(p.Id, _settings.ActiveProfileId, StringComparison.Ordinal));
            if (curIdx < 0) curIdx = 0;

            int nextIdx = ((curIdx + delta) % _profiles.Count + _profiles.Count) % _profiles.Count;
            _settings.ActiveProfileId = _profiles[nextIdx].Id;
            SaveStudioLocked();
            return _profiles[nextIdx].Clone();
        }
    }

    public void SetDefaultProfile(string profileId)
    {
        lock (_sync)
        {
            if (!_profiles.Any(p => string.Equals(p.Id, profileId, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"Profile '{profileId}' not found.");
            }

            _settings.DefaultProfileId = profileId;
            SaveStudioLocked();
        }
    }

    public Profile ImportProfileFromJson(string jsonContent)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
        {
            throw new InvalidDataException("Imported profile JSON is empty.");
        }

        Profile? raw = JsonSerializer.Deserialize<Profile>(jsonContent, JsonOptions);
        string? error = null;
        if (raw == null || !IsValidProfile(raw, out error))
        {
            throw new InvalidDataException($"Invalid profile JSON: {error ?? "deserialization failed"}");
        }

        lock (_sync)
        {
            var imported = ValidateAndNormalizeProfile(raw);
            imported.IsBuiltIn = false;
            imported.Id = GenerateUniqueProfileId(string.IsNullOrWhiteSpace(imported.Id) ? imported.Name : imported.Id);

            _profiles.Add(imported);
            _settings.ActiveProfileId = imported.Id;
            SaveProfilesLocked();
            SaveStudioLocked();
            return imported.Clone();
        }
    }

    public string ExportProfileToJson(string profileId)
    {
        lock (_sync)
        {
            var target = _profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"Profile '{profileId}' not found.");
            return JsonSerializer.Serialize(target, JsonOptions);
        }
    }

    public void ExportProfileToFile(string profileId, string targetPath)
    {
        string json = ExportProfileToJson(profileId);
        AtomicWriteText(targetPath, json);
    }

    public Profile ResetActiveProfileControl(string controlId)
    {
        if (!ControlIds.ValidSet.Contains(controlId))
        {
            throw new ArgumentException($"Unknown control ID '{controlId}'.", nameof(controlId));
        }

        lock (_sync)
        {
            var active = GetActiveProfileLocked();
            var baseline = CreateBuiltInTemplateById(active.Id);
            if (baseline.Bindings.TryGetValue(controlId, out var defBinding))
            {
                active.Bindings[controlId] = defBinding.Clone();
            }
            else
            {
                active.Bindings[controlId] = new ButtonBinding();
            }

            SaveProfilesLocked();
            return active.Clone();
        }
    }

    public Profile ResetActiveProfileToDefaults()
    {
        lock (_sync)
        {
            var active = GetActiveProfileLocked();
            var baseline = CreateBuiltInTemplateById(active.Id);
            baseline.Id = active.Id;
            if (!active.IsBuiltIn)
            {
                baseline.Name = active.Name;
                baseline.IsBuiltIn = false;
            }

            int idx = _profiles.FindIndex(p => string.Equals(p.Id, active.Id, StringComparison.Ordinal));
            _profiles[idx] = baseline;
            SaveProfilesLocked();
            return baseline.Clone();
        }
    }

    private Profile GetActiveProfileLocked()
    {
        return _profiles.FirstOrDefault(p => string.Equals(p.Id, _settings.ActiveProfileId, StringComparison.Ordinal))
            ?? _profiles.First();
    }

    private void LoadFromLegacyConfig(bool studioExists)
    {
        StudioSettings? existingStudio = studioExists ? TryLoadAndValidateStudioSettings(StudioPath) : null;
        LegacyAppConfig? legacy = null;

        try
        {
            string raw = File.ReadAllText(LegacyConfigPath, Encoding.UTF8);
            legacy = JsonSerializer.Deserialize<LegacyAppConfig>(raw, JsonOptions);
            if (legacy == null)
            {
                QuarantineCorruptFile(LegacyConfigPath, "Legacy config.json deserialized to null.");
            }
        }
        catch (Exception ex)
        {
            QuarantineCorruptFile(LegacyConfigPath, $"Legacy config.json was malformed ({ex.Message}).");
        }

        var defaultProfile = CreateDefaultMapsEarthProfile();
        if (legacy != null)
        {
            defaultProfile.CursorSpeed = Math.Clamp(legacy.CursorSpeed, CursorSpeedConverter.MinSpeed, CursorSpeedConverter.MaxSpeed);
            defaultProfile.LeftDeadzone = Math.Clamp(legacy.LeftDeadzone, 1000, 24000);
            defaultProfile.RightDeadzone = Math.Clamp(legacy.RightDeadzone, 1000, 24000);
            if (ActionCatalog.ValidStickModes.Contains(legacy.LeftStickMode))
            {
                defaultProfile.LeftStickMode = legacy.LeftStickMode;
            }

            if (ActionCatalog.ValidStickModes.Contains(legacy.RightStickMode))
            {
                defaultProfile.RightStickMode = legacy.RightStickMode;
            }

            if (legacy.Bindings != null)
            {
                foreach (var kv in legacy.Bindings)
                {
                    if (ControlIds.ValidSet.Contains(kv.Key) && ActionCatalog.IsValidActionCode(kv.Value))
                    {
                        defaultProfile.Bindings[kv.Key] = new ButtonBinding { ShortPress = kv.Value };
                    }
                }
            }

            _diagnostics.Record("LegacyMigrated", "Migrated legacy config.json into schema v2 profiles.json.");
        }

        _profiles = new List<Profile>
        {
            defaultProfile,
            CreateWindowsDesktopProfile(),
            CreateMediaPresentationProfile()
        };

        _settings = existingStudio ?? new StudioSettings();
        EnsureValidProfileReferences();
        SaveStudioLocked();
        SaveProfilesLocked();
    }

    private StudioSettings? TryLoadAndValidateStudioSettings(string path)
    {
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<StudioSettings>(json, JsonOptions);
            if (parsed == null || parsed.SchemaVersion != StudioSettings.CurrentSchemaVersion)
            {
                QuarantineCorruptFile(path, "studio.json failed schema validation.");
                return null;
            }

            return ValidateAndNormalizeSettings(parsed);
        }
        catch (Exception ex)
        {
            QuarantineCorruptFile(path, $"studio.json could not be parsed ({ex.Message}).");
            return null;
        }
    }

    private List<Profile>? TryLoadAndValidateProfiles(string path)
    {
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var doc = JsonSerializer.Deserialize<ProfilesDocument>(json, JsonOptions);
            if (doc == null ||
                doc.SchemaVersion != ProfilesDocument.CurrentSchemaVersion ||
                doc.Profiles == null ||
                doc.Profiles.Count == 0)
            {
                QuarantineCorruptFile(path, "profiles.json failed schema validation.");
                return null;
            }

            var validated = new List<Profile>(doc.Profiles.Count);
            foreach (var profile in doc.Profiles)
            {
                if (!IsValidProfile(profile, out string? error))
                {
                    QuarantineCorruptFile(path, $"profiles.json contained invalid profile: {error}");
                    return null;
                }

                validated.Add(ValidateAndNormalizeProfile(profile));
            }

            return validated;
        }
        catch (Exception ex)
        {
            QuarantineCorruptFile(path, $"profiles.json could not be parsed ({ex.Message}).");
            return null;
        }
    }

    private void QuarantineCorruptFile(string filePath, string reason)
    {
        try
        {
            if (File.Exists(filePath))
            {
                string stamp = _time.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                string candidate = $"{filePath}.corrupt-{stamp}";
                int suffix = 1;
                while (File.Exists(candidate))
                {
                    candidate = $"{filePath}.corrupt-{stamp}-{suffix++}";
                }

                File.Move(filePath, candidate);
            }
        }
        catch (Exception ex)
        {
            _diagnostics.Record("Error", $"Failed to quarantine corrupt config '{Path.GetFileName(filePath)}': {ex.Message}");
        }

        string msg = $"{reason} Seeded clean defaults.";
        _diagnostics.Record("ConfigRecovered", msg);
        _recoveryWarnings.Add(msg);
    }

    private void EnsureValidProfileReferences()
    {
        if (_profiles.Count == 0)
        {
            _profiles = CreateSeededProfiles();
        }

        if (!_profiles.Any(p => string.Equals(p.Id, _settings.DefaultProfileId, StringComparison.Ordinal)))
        {
            _settings.DefaultProfileId = _profiles[0].Id;
        }

        if (!_profiles.Any(p => string.Equals(p.Id, _settings.ActiveProfileId, StringComparison.Ordinal)))
        {
            _settings.ActiveProfileId = _settings.DefaultProfileId;
        }
    }

    private string GenerateUniqueProfileId(string baseName)
    {
        var sb = new StringBuilder();
        bool lastDash = false;
        foreach (char ch in baseName.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                lastDash = false;
            }
            else if (!lastDash && sb.Length > 0)
            {
                sb.Append('-');
                lastDash = true;
            }
        }

        string slug = sb.ToString().Trim('-');
        if (string.IsNullOrEmpty(slug))
        {
            slug = "profile";
        }

        string candidate = slug;
        int i = 2;
        while (_profiles.Any(p => string.Equals(p.Id, candidate, StringComparison.Ordinal)))
        {
            candidate = $"{slug}-{i++}";
        }

        return candidate;
    }

    private void SaveStudioLocked()
    {
        string json = JsonSerializer.Serialize(_settings, JsonOptions);
        AtomicWriteText(StudioPath, json);
    }

    private void SaveProfilesLocked()
    {
        var doc = new ProfilesDocument
        {
            SchemaVersion = ProfilesDocument.CurrentSchemaVersion,
            Profiles = _profiles
        };
        string json = JsonSerializer.Serialize(doc, JsonOptions);
        AtomicWriteText(ProfilesPath, json);
    }

    private static void AtomicWriteText(string targetPath, string content)
    {
        string? dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tmpPath = targetPath + ".tmp";
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            fs.Write(bytes, 0, bytes.Length);
            fs.Flush(flushToDisk: true);
        }

        File.Move(tmpPath, targetPath, overwrite: true);
    }

    public static bool IsValidProfile(Profile? profile, out string? error)
    {
        if (profile == null)
        {
            error = "profile is null";
            return false;
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            error = "profile name is required";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(profile.LeftStickMode) && !ActionCatalog.ValidStickModes.Contains(profile.LeftStickMode))
        {
            error = $"invalid leftStickMode '{profile.LeftStickMode}'";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(profile.RightStickMode) && !ActionCatalog.ValidStickModes.Contains(profile.RightStickMode))
        {
            error = $"invalid rightStickMode '{profile.RightStickMode}'";
            return false;
        }

        if (profile.Bindings != null)
        {
            foreach (var kv in profile.Bindings)
            {
                if (!ControlIds.ValidSet.Contains(kv.Key))
                {
                    error = $"unknown controlId '{kv.Key}'";
                    return false;
                }

                if (kv.Value == null ||
                    !ActionCatalog.IsValidActionCode(kv.Value.ShortPress) ||
                    !ActionCatalog.IsValidActionCode(kv.Value.LongPress) ||
                    !ActionCatalog.IsValidActionCode(kv.Value.DoublePress))
                {
                    error = $"invalid action binding on '{kv.Key}'";
                    return false;
                }
            }
        }

        if (profile.Combos != null)
        {
            foreach (var combo in profile.Combos)
            {
                if (combo == null || string.IsNullOrWhiteSpace(combo.Id))
                {
                    error = "combo id is required";
                    return false;
                }

                if (combo.Buttons == null ||
                    combo.Buttons.Distinct(StringComparer.Ordinal).Count() < 2 ||
                    combo.Buttons.Any(b => !ControlIds.ValidSet.Contains(b)))
                {
                    error = $"combo '{combo.Id}' must reference at least 2 distinct valid control IDs";
                    return false;
                }

                if (!ActionCatalog.IsValidActionCode(combo.Action))
                {
                    error = $"combo '{combo.Id}' has invalid action '{combo.Action}'";
                    return false;
                }
            }
        }

        error = null;
        return true;
    }

    public static Profile ValidateAndNormalizeProfile(Profile source)
    {
        var copy = source.Clone();
        copy.Id = string.IsNullOrWhiteSpace(copy.Id) ? Guid.NewGuid().ToString("N")[..8] : copy.Id.Trim();
        copy.Name = string.IsNullOrWhiteSpace(copy.Name) ? "Untitled Profile" : copy.Name.Trim();
        copy.CursorSpeed = Math.Clamp(copy.CursorSpeed, CursorSpeedConverter.MinSpeed, CursorSpeedConverter.MaxSpeed);
        copy.LeftDeadzone = Math.Clamp(copy.LeftDeadzone, 0, 30000);
        copy.RightDeadzone = Math.Clamp(copy.RightDeadzone, 0, 30000);
        copy.LeftStickCurve = Math.Clamp(copy.LeftStickCurve, 1.0, 3.0);
        copy.RightStickCurve = Math.Clamp(copy.RightStickCurve, 1.0, 3.0);
        copy.LeftStickMode = ActionCatalog.ValidStickModes.Contains(copy.LeftStickMode) ? copy.LeftStickMode : "arrows";
        copy.RightStickMode = ActionCatalog.ValidStickModes.Contains(copy.RightStickMode) ? copy.RightStickMode : "mouse";

        var normalizedBindings = new Dictionary<string, ButtonBinding>(StringComparer.Ordinal);
        foreach (string controlId in ControlIds.All)
        {
            if (copy.Bindings.TryGetValue(controlId, out var existing) && existing != null)
            {
                normalizedBindings[controlId] = new ButtonBinding
                {
                    ShortPress = ActionCatalog.IsValidActionCode(existing.ShortPress) ? existing.ShortPress : "none",
                    LongPress = ActionCatalog.IsValidActionCode(existing.LongPress) ? existing.LongPress : "none",
                    DoublePress = ActionCatalog.IsValidActionCode(existing.DoublePress) ? existing.DoublePress : "none"
                };
            }
            else
            {
                normalizedBindings[controlId] = new ButtonBinding();
            }
        }

        copy.Bindings = normalizedBindings;
        copy.Combos = copy.Combos
            .Where(c => c != null && !string.IsNullOrWhiteSpace(c.Id))
            .Select(c => new ComboBinding
            {
                Id = c.Id.Trim(),
                Name = string.IsNullOrWhiteSpace(c.Name) ? "Button Combo" : c.Name.Trim(),
                Buttons = (c.Buttons ?? Array.Empty<string>())
                    .Where(b => ControlIds.ValidSet.Contains(b))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray(),
                Action = ActionCatalog.IsValidActionCode(c.Action) ? c.Action : "none",
                Enabled = c.Enabled
            })
            .Where(c => c.Buttons.Length >= 2)
            .ToList();

        return copy;
    }

    public static StudioSettings ValidateAndNormalizeSettings(StudioSettings source)
    {
        var s = source.Clone();
        s.SchemaVersion = StudioSettings.CurrentSchemaVersion;
        s.ControllerSlot = Math.Clamp(s.ControllerSlot, 0, 3);
        s.TriggerThreshold = Math.Clamp(s.TriggerThreshold, 10, 200);
        s.LongPressMs = Math.Clamp(s.LongPressMs, 150, 2000);
        s.DoublePressMs = Math.Clamp(s.DoublePressMs, 100, 1000);
        s.ChordArmingMs = Math.Clamp(s.ChordArmingMs, 0, 150);
        return s;
    }

    public static List<Profile> CreateSeededProfiles() => new()
    {
        CreateDefaultMapsEarthProfile(),
        CreateWindowsDesktopProfile(),
        CreateMediaPresentationProfile()
    };

    public static Profile CreateBuiltInTemplateById(string profileId)
    {
        return profileId switch
        {
            "windows-desktop" => CreateWindowsDesktopProfile(),
            "media-presentation" => CreateMediaPresentationProfile(),
            _ => CreateDefaultMapsEarthProfile()
        };
    }

    public static Profile CreateDefaultMapsEarthProfile()
    {
        var bindings = CreateEmptyBindings();
        bindings[ControlIds.A].ShortPress = "left_click";
        bindings[ControlIds.B].ShortPress = "key:VK_ESCAPE";
        bindings[ControlIds.X].ShortPress = "right_click";
        bindings[ControlIds.Y].ShortPress = "key:VK_F11";
        bindings[ControlIds.LB].ShortPress = "ctrl_left_drag";
        bindings[ControlIds.RB].ShortPress = "left_click";
        bindings[ControlIds.LT].ShortPress = "wheel_down";
        bindings[ControlIds.RT].ShortPress = "wheel_up";
        bindings[ControlIds.LS].ShortPress = "none";
        bindings[ControlIds.RS].ShortPress = "middle_click";
        bindings[ControlIds.DpadUp].ShortPress = "key:VK_UP";
        bindings[ControlIds.DpadDown].ShortPress = "key:VK_DOWN";
        bindings[ControlIds.DpadLeft].ShortPress = "key:VK_LEFT";
        bindings[ControlIds.DpadRight].ShortPress = "key:VK_RIGHT";
        bindings[ControlIds.Start].ShortPress = "toggle_pause";
        bindings[ControlIds.Back].ShortPress = "none";

        return new Profile
        {
            Id = DefaultProfileId,
            Name = "Google Maps & Street View",
            Description = "Pre-configured for 2D map panning, 3D tilt/orbit, zooming, and 360 Street View.",
            IsBuiltIn = true,
            AutoSwitchRules = new List<AutoSwitchRule>
            {
                new() { ProcessName = string.Empty, TitleContains = "Google Maps", Enabled = true },
                new() { ProcessName = string.Empty, TitleContains = "Google Earth", Enabled = true }
            },
            CursorSpeed = CursorSpeedConverter.DefaultSpeed,
            LeftDeadzone = 9500,
            RightDeadzone = 7000,
            LeftStickMode = "arrows",
            RightStickMode = "mouse",
            LeftStickCurve = 1.7,
            RightStickCurve = 1.7,
            InvertLeftY = false,
            InvertRightY = false,
            Bindings = bindings,
            Combos = new List<ComboBinding>
            {
                new()
                {
                    Id = "combo-1",
                    Name = "Task Switcher",
                    Buttons = new[] { ControlIds.LB, ControlIds.A },
                    Action = "shortcut:ALT+TAB",
                    Enabled = true
                }
            }
        };
    }

    public static Profile CreateWindowsDesktopProfile()
    {
        var bindings = CreateEmptyBindings();
        bindings[ControlIds.A].ShortPress = "left_click";
        bindings[ControlIds.B].ShortPress = "shortcut:ALT+LEFT";
        bindings[ControlIds.X].ShortPress = "right_click";
        bindings[ControlIds.Y].ShortPress = "shortcut:WIN+TAB";
        bindings[ControlIds.LB].ShortPress = "shortcut:CTRL+SHIFT+TAB";
        bindings[ControlIds.RB].ShortPress = "shortcut:CTRL+TAB";
        bindings[ControlIds.LT].ShortPress = "wheel_down";
        bindings[ControlIds.RT].ShortPress = "wheel_up";
        bindings[ControlIds.LS].ShortPress = "none";
        bindings[ControlIds.RS].ShortPress = "middle_click";
        bindings[ControlIds.DpadUp].ShortPress = "key:VK_UP";
        bindings[ControlIds.DpadDown].ShortPress = "key:VK_DOWN";
        bindings[ControlIds.DpadLeft].ShortPress = "key:VK_LEFT";
        bindings[ControlIds.DpadRight].ShortPress = "key:VK_RIGHT";
        bindings[ControlIds.Back].ShortPress = "shortcut:ALT+TAB";
        bindings[ControlIds.Start].ShortPress = "toggle_pause";

        return new Profile
        {
            Id = "windows-desktop",
            Name = "Windows Desktop & Browser",
            Description = "Desktop cursor navigation, browser tab switching, scrolling, and Task View shortcuts.",
            IsBuiltIn = true,
            AutoSwitchRules = new List<AutoSwitchRule>(),
            CursorSpeed = CursorSpeedConverter.DefaultSpeed,
            LeftDeadzone = 9500,
            RightDeadzone = 7000,
            LeftStickMode = "scroll",
            RightStickMode = "mouse",
            LeftStickCurve = 1.7,
            RightStickCurve = 1.7,
            Bindings = bindings,
            Combos = new List<ComboBinding>()
        };
    }

    public static Profile CreateMediaPresentationProfile()
    {
        var bindings = CreateEmptyBindings();
        bindings[ControlIds.A].ShortPress = "key:VK_MEDIA_PLAY_PAUSE";
        bindings[ControlIds.B].ShortPress = "key:VK_ESCAPE";
        bindings[ControlIds.X].ShortPress = "right_click";
        bindings[ControlIds.Y].ShortPress = "key:VK_F11";
        bindings[ControlIds.LB].ShortPress = "key:VK_MEDIA_PREV_TRACK";
        bindings[ControlIds.RB].ShortPress = "key:VK_MEDIA_NEXT_TRACK";
        bindings[ControlIds.LT].ShortPress = "key:VK_VOLUME_DOWN";
        bindings[ControlIds.RT].ShortPress = "key:VK_VOLUME_UP";
        bindings[ControlIds.LS].ShortPress = "key:VK_VOLUME_MUTE";
        bindings[ControlIds.RS].ShortPress = "left_click";
        bindings[ControlIds.DpadUp].ShortPress = "key:VK_UP";
        bindings[ControlIds.DpadDown].ShortPress = "key:VK_DOWN";
        bindings[ControlIds.DpadLeft].ShortPress = "key:VK_LEFT";
        bindings[ControlIds.DpadRight].ShortPress = "key:VK_RIGHT";
        bindings[ControlIds.Back].ShortPress = "key:VK_HOME";
        bindings[ControlIds.Start].ShortPress = "toggle_pause";

        return new Profile
        {
            Id = "media-presentation",
            Name = "Media & Presentation",
            Description = "Playback control, volume adjustment, fullscreen toggle, and slide navigation.",
            IsBuiltIn = true,
            AutoSwitchRules = new List<AutoSwitchRule>(),
            CursorSpeed = CursorSpeedConverter.DefaultSpeed,
            LeftDeadzone = 9500,
            RightDeadzone = 7000,
            LeftStickMode = "arrows",
            RightStickMode = "mouse",
            LeftStickCurve = 1.7,
            RightStickCurve = 1.7,
            Bindings = bindings,
            Combos = new List<ComboBinding>()
        };
    }

    private static Dictionary<string, ButtonBinding> CreateEmptyBindings()
    {
        var dict = new Dictionary<string, ButtonBinding>(StringComparer.Ordinal);
        foreach (string id in ControlIds.All)
        {
            dict[id] = new ButtonBinding();
        }

        return dict;
    }
}
