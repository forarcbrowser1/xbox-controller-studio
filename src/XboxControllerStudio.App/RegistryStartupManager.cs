using System.Runtime.Versioning;
using Microsoft.Win32;
using XboxControllerStudio.Core;

namespace XboxControllerStudio.App;

public interface IRegistryRunStore
{
    string? GetValue(string name);
    void SetValue(string name, string value);
    void DeleteValue(string name);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryRunStore : IRegistryRunStore
{
    public const string RunKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";

    public string? GetValue(string name)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(name) as string;
        }
        catch
        {
            return null;
        }
    }

    public void SetValue(string name, string value)
    {
        using RegistryKey? key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key?.SetValue(name, value, RegistryValueKind.String);
    }

    public void DeleteValue(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}

public sealed class RegistryStartupManager : IStartupManager
{
    public const string ValueName = "XboxControllerStudio";

    private readonly IRegistryRunStore _store;
    private readonly Func<string?> _executablePathProvider;

    public RegistryStartupManager(
        IRegistryRunStore? store = null,
        Func<string?>? executablePathProvider = null)
    {
        _store = store ?? (OperatingSystem.IsWindows()
            ? new WindowsRegistryRunStore()
            : throw new PlatformNotSupportedException("Windows registry startup is only supported on Windows."));
        _executablePathProvider = executablePathProvider ?? (() => Environment.ProcessPath);
    }

    public bool IsEnabled()
    {
        try
        {
            string? current = _store.GetValue(ValueName);
            return !string.IsNullOrWhiteSpace(current);
        }
        catch
        {
            return false;
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            string? exePath = _executablePathProvider();
            if (string.IsNullOrWhiteSpace(exePath))
            {
                throw new InvalidOperationException("Unable to determine executable path for startup registration.");
            }

            string command = $"\"{exePath}\" --background";
            _store.SetValue(ValueName, command);
        }
        else
        {
            _store.DeleteValue(ValueName);
        }
    }
}
