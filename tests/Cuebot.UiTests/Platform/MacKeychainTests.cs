using Cuebot.App.Platform;
using Cuebot.Core.Storage;

namespace Cuebot.UiTests.Platform;

public sealed class MacKeychainTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-keychain").FullName;
    private readonly List<string> _warnings = [];

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class FakeKeychain : IKeychain
    {
        public readonly Dictionary<string, byte[]> Items = [];
        public bool Refuse;
        public bool Corrupt;

        public byte[]? Read(string account) => Refuse ? throw new InvalidOperationException("refused")
            : Items.TryGetValue(account, out var key) ? Corrupt ? [1] : key : null;

        public void Write(string account, byte[] key)
        {
            if (Refuse) throw new InvalidOperationException("refused");
            Items[account] = key;
        }
    }

    private string KeyFile => Path.Combine(_dir, FileKeyProtector.FileName);

    private MacKeychainKeyProtector Protector(FakeKeychain keychain, bool signed = true) => new(keychain, signed, _warnings.Add);

    [Fact]
    public void A_new_key_goes_into_the_Keychain_and_not_into_a_file()
    {
        var keychain = new FakeKeychain();
        Protector(keychain).Save(_dir, [1, 2, 3]);
        Assert.False(File.Exists(KeyFile));
        Assert.Equal([1, 2, 3], Protector(keychain).Load(_dir));
    }

    [Fact]
    public void The_key_file_of_an_older_Cuebot_moves_into_the_Keychain()
    {
        FileKeyProtector.Instance.Save(_dir, [4, 5, 6]);
        var stored = FileKeyProtector.Instance.Load(_dir);
        var keychain = new FakeKeychain();
        Assert.Equal(stored, Protector(keychain).Load(_dir));
        Assert.False(File.Exists(KeyFile));
        Assert.Equal(stored, Protector(keychain).Load(_dir));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void The_key_file_stays_when_the_Keychain_refuses_or_does_not_read_back(bool refuse, bool corrupt)
    {
        FileKeyProtector.Instance.Save(_dir, [4, 5, 6]);
        var protector = Protector(new FakeKeychain { Refuse = refuse, Corrupt = corrupt });
        Assert.Equal(new byte[] { 4, 5, 6 }, protector.Load(_dir));
        Assert.Equal(new byte[] { 4, 5, 6 }, protector.Load(_dir));
        Assert.True(File.Exists(KeyFile));
        Assert.Single(_warnings);
        Assert.Equal("key file", protector.Name);
    }

    [Fact]
    public void A_refused_Keychain_is_not_taken_for_a_missing_key()
    {
        var keychain = new FakeKeychain();
        Protector(keychain).Save(_dir, [1, 2, 3]);
        keychain.Refuse = true;
        Assert.Throws<SecretKeyUnavailableException>(() => Protector(keychain).Load(_dir));
    }

    [Fact]
    public void A_build_without_a_developer_signature_keeps_new_keys_in_the_file_but_can_read_the_Keychain()
    {
        var keychain = new FakeKeychain();
        Protector(keychain).Save(_dir, [1, 2, 3]);
        Assert.Equal([1, 2, 3], Protector(keychain, signed: false).Load(_dir));
        Protector(keychain, signed: false).Save(_dir, [7, 8]);
        Assert.True(File.Exists(KeyFile));
    }

    /// <summary>The real login Keychain, in CI on macOS only: a Mac someone uses could show a prompt.</summary>
    [Fact]
    public void The_real_Keychain_stores_replaces_and_removes_an_item()
    {
        if (!OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return;
        var keychain = new MacKeychain("Cuebot test " + Guid.NewGuid().ToString("N"));
        _ = MacKeychain.IsDeveloperSigned();   // must not throw, whoever signed the test host
        Assert.Null(keychain.Read(_dir));
        try
        {
            keychain.Write(_dir, [0, 1, 2, 255]);
            Assert.Equal([0, 1, 2, 255], keychain.Read(_dir));
            keychain.Write(_dir, [9]);
            Assert.Equal([9], keychain.Read(_dir));
        }
        finally
        {
            keychain.Delete(_dir);
        }
        Assert.Null(keychain.Read(_dir));
    }
}
