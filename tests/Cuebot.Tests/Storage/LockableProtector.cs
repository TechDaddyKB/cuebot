using System.Collections.Concurrent;
using Cuebot.Core.Storage;

namespace Cuebot.Tests.Storage;

/// <summary>
/// Keys kept in memory, one per folder, that can be out of reach like a locked Keychain. Used for every folder under
/// <paramref name="root"/> until disposed; other folders (tests running at the same time) keep their own protector.
/// </summary>
internal sealed class LockableProtector : ISecretKeyProtector, IDisposable
{
    private static readonly ConcurrentDictionary<string, LockableProtector> Roots = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte[]> _keys = new(StringComparer.Ordinal);
    private readonly string _root;

    static LockableProtector()
    {
        var before = SecretStore.ProtectorFor;
        SecretStore.ProtectorFor = folder => Roots.FirstOrDefault(r => folder == r.Key || folder.StartsWith(r.Key + Path.DirectorySeparatorChar, StringComparison.Ordinal)).Value
            ?? before(folder);
    }

    public LockableProtector(string root)
    {
        _root = Path.GetFullPath(root);
        Roots[_root] = this;
        SecretStore.ResetCache(_root);
    }

    /// <summary>As after a restart in which the key can or cannot be read.</summary>
    public void Restart(bool locked)
    {
        Locked = locked;
        SecretStore.ResetCache(_root);
    }

    public bool Locked { get; private set; }

    public string Name => "test";

    public byte[]? Load(string folder) => Locked ? throw new SecretKeyUnavailableException("locked") : _keys.GetValueOrDefault(folder);

    public void Save(string folder, byte[] key) => _keys[folder] = key;

    public void Dispose()
    {
        Roots.TryRemove(_root, out _);
        SecretStore.ResetCache(_root);
    }
}
