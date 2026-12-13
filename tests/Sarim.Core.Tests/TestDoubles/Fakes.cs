using Sarim.Core.Enforcement;

namespace Sarim.Core.Tests.TestDoubles;

public sealed class FakeGuard : ISystemEnvironmentGuard
{
    public bool Strict { get; set; } = true;
    public bool Basic { get; set; } = true;

    public bool IsDebugBuild => !Strict;
    public bool IsDevBypassActive => !Basic;
    public bool IsStrictEnforcementAllowed() => Strict;
    public bool IsBasicEnforcementAllowed() => Basic;
}

public sealed class FakeRegistryStore : IRegistryStore
{
    private readonly Dictionary<(string Key, string Name), object> _values = new(new KeyComparer());

    public object? GetValue(string keyPath, string valueName) =>
        _values.TryGetValue((keyPath, valueName), out var v) ? v : null;

    public void SetValue(string keyPath, string valueName, object value) => _values[(keyPath, valueName)] = value;

    public void DeleteValue(string keyPath, string valueName) => _values.Remove((keyPath, valueName));

    public List<string> KeysDeletedIfEmpty { get; } = [];

    public void DeleteKeyIfEmpty(string keyPath) => KeysDeletedIfEmpty.Add(keyPath);

    private sealed class KeyComparer : IEqualityComparer<(string Key, string Name)>
    {
        public bool Equals((string Key, string Name) x, (string Key, string Name) y) =>
            string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Key, string Name) obj) =>
            HashCode.Combine(obj.Key.ToUpperInvariant(), obj.Name.ToUpperInvariant());
    }
}

public sealed class FakeSessionValidator : Sarim.Service.Ipc.IInteractiveSessionValidator
{
    public bool Allowed { get; set; } = true;
    public Sarim.Service.Ipc.IpcCaller? LastCaller { get; private set; }

    public bool IsInteractiveConsoleCaller(Sarim.Service.Ipc.IpcCaller caller)
    {
        LastCaller = caller;
        return Allowed;
    }
}
