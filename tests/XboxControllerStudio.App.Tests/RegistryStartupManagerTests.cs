using Xunit;

namespace XboxControllerStudio.App.Tests;

public sealed class RegistryStartupManagerTests
{
    private sealed class FakeRegistryRunStore : IRegistryRunStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public string? GetValue(string name) => Values.TryGetValue(name, out string? v) ? v : null;

        public void SetValue(string name, string value) => Values[name] = value;

        public void DeleteValue(string name) => Values.Remove(name);
    }

    [Fact]
    public void EnableAndDisableStartup_UsesQuotedExecutableAndBackgroundFlag_WithoutTouchingRealRegistry()
    {
        var store = new FakeRegistryRunStore();
        var manager = new RegistryStartupManager(
            store,
            () => @"C:\Program Files\XboxControllerStudio\XboxControllerStudio.exe");

        Assert.False(manager.IsEnabled());

        manager.SetEnabled(true);
        Assert.True(manager.IsEnabled());
        Assert.Equal(
            "\"C:\\Program Files\\XboxControllerStudio\\XboxControllerStudio.exe\" --background",
            store.Values[RegistryStartupManager.ValueName]);

        manager.SetEnabled(false);
        Assert.False(manager.IsEnabled());
        Assert.False(store.Values.ContainsKey(RegistryStartupManager.ValueName));
    }

    [Fact]
    public void EnableStartup_ThrowsWhenExecutablePathIsUnavailable()
    {
        var store = new FakeRegistryRunStore();
        var manager = new RegistryStartupManager(store, () => null);

        Assert.Throws<InvalidOperationException>(() => manager.SetEnabled(true));
        Assert.False(manager.IsEnabled());
    }
}
