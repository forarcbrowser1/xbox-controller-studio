namespace XboxControllerStudio.Core;

public sealed class WindowAutoSwitchService
{
    public const int PollIntervalMs = 250;

    private readonly IWindowProvider _windowProvider;
    private readonly ITimeProvider _time;
    private long _lastPollMs = long.MinValue;
    private ForegroundWindowInfo _lastWindow = new(string.Empty, string.Empty, 0);

    public WindowAutoSwitchService(IWindowProvider windowProvider, ITimeProvider? time = null)
    {
        _windowProvider = windowProvider ?? throw new ArgumentNullException(nameof(windowProvider));
        _time = time ?? SystemTimeProvider.Instance;
    }

    public ForegroundWindowInfo LastWindow => _lastWindow;

    public ForegroundWindowInfo Poll(
        StudioSettings settings,
        IReadOnlyList<Profile> profiles,
        out string? matchedProfileId)
    {
        matchedProfileId = null;
        long nowMs = _time.GetTimestampMs();
        if (_lastPollMs != long.MinValue && nowMs - _lastPollMs < PollIntervalMs)
        {
            return _lastWindow;
        }

        _lastPollMs = nowMs;
        var current = _windowProvider.GetForegroundWindowInfo();
        _lastWindow = current;

        if (!settings.AutoSwitchByWindow)
        {
            return current;
        }

        int ownPid = _windowProvider.GetCurrentProcessId();
        if (current.ProcessId != 0 && current.ProcessId == ownPid)
        {
            // Ignore Xbox Controller Studio itself so editing profiles never triggers a hijack switch.
            return current;
        }

        foreach (var profile in profiles)
        {
            if (profile.AutoSwitchRules == null || profile.AutoSwitchRules.Count == 0)
            {
                continue;
            }

            foreach (var rule in profile.AutoSwitchRules)
            {
                if (!rule.Enabled)
                {
                    continue;
                }

                if (MatchesRule(current, rule))
                {
                    if (!string.Equals(profile.Id, settings.ActiveProfileId, StringComparison.Ordinal))
                    {
                        matchedProfileId = profile.Id;
                    }

                    return current;
                }
            }
        }

        return current;
    }

    public static bool MatchesRule(ForegroundWindowInfo window, AutoSwitchRule rule)
    {
        bool hasProc = !string.IsNullOrWhiteSpace(rule.ProcessName);
        bool hasTitle = !string.IsNullOrWhiteSpace(rule.TitleContains);
        if (!hasProc && !hasTitle)
        {
            return false;
        }

        if (hasProc)
        {
            string expected = NormalizeProcessName(rule.ProcessName);
            string actual = NormalizeProcessName(window.ProcessName);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (hasTitle)
        {
            if (string.IsNullOrEmpty(window.Title) ||
                !window.Title.Contains(rule.TitleContains.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeProcessName(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed[..^4];
        }

        return trimmed;
    }
}
