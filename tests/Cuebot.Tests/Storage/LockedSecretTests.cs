using System.Text.Json.Nodes;
using Cuebot.Core.Logging;
using Cuebot.Core.Profiles;
using Cuebot.Core.Storage;

namespace Cuebot.Tests.Storage;

/// <summary>
/// While the key of the stored secrets cannot be read, nothing done in Cuebot may lose a secret or give it to another
/// entry: a saved file refers to the same secrets for the same things, and to nothing that is not there.
/// </summary>
public sealed class LockedSecretTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cuebot-locked-" + Guid.NewGuid().ToString("N"));
    private readonly AppLog _log = new();
    private readonly LockableProtector _key;

    public LockedSecretTests()
    {
        Directory.CreateDirectory(_dir);
        _key = new LockableProtector(_dir);
    }

    public void Dispose()
    {
        _key.Dispose();
        Directory.Delete(_dir, recursive: true);
        _log.Dispose();
    }

    public sealed class Connection
    {
        public string Name { get; set; } = "";
        [Secret] public string Password { get; set; } = "";
    }

    public sealed class Settings
    {
        public string Title { get; set; } = "";
        [Secret] public string Token { get; set; } = "";
        public Connection Main { get; set; } = new();
        public List<Connection> Connections { get; set; } = [];
        public Dictionary<string, Connection> ByName { get; set; } = [];
    }

    private string FilePath => Path.Combine(_dir, "obs.json");

    private JsonFile<Settings> Open(string? path = null) => new(path ?? FilePath, _log);

    private void Seed(params string[] names)
    {
        using var file = Open();
        file.Value.Token = "TOKEN";
        foreach (var name in names)
        {
            file.Value.Connections.Add(new Connection { Name = name, Password = "pw-" + name });
            file.Value.ByName[name] = new Connection { Name = name, Password = "dict-" + name };
        }
        file.SaveNow();
    }

    private void WhileLocked(Action<Settings> edit)
    {
        _key.Restart(locked: true);
        using (var file = Open())
        {
            Assert.True(file.SecretsLocked);
            Assert.Equal("", file.Value.Token);
            edit(file.Value);
            file.SaveNow();
            file.SaveNow();
        }
        AssertNoDanglingReference();
    }

    private Settings AfterUnlocking()
    {
        _key.Restart(locked: false);
        using var file = Open();
        Assert.False(file.SecretsLocked);
        return file.Value;
    }

    private void AssertNoDanglingReference()
    {
        _key.Restart(locked: false);
        var store = SecretStore.For(_dir);
        Check(JsonNode.Parse(File.ReadAllText(FilePath)));
        void Check(JsonNode? node)
        {
            if (node is JsonObject o) foreach (var child in o) Check(child.Value);
            else if (node is JsonArray a) foreach (var child in a) Check(child);
            else if (node is JsonValue v && v.TryGetValue(out string? s) && s.StartsWith(SecretJson.Prefix, StringComparison.Ordinal))
                Assert.NotNull(store.Get("check", "/x", s[SecretJson.Prefix.Length..]));
        }
    }

    [Fact]
    public void Removing_an_entry_leaves_the_others_their_own_secrets()
    {
        Seed("a", "b", "c");
        WhileLocked(s => s.Connections.RemoveAt(0));
        Assert.Equal(["b:pw-b", "c:pw-c"], AfterUnlocking().Connections.Select(c => $"{c.Name}:{c.Password}"));
    }

    [Fact]
    public void Moving_and_inserting_entries_leaves_every_secret_with_its_entry()
    {
        Seed("a", "b");
        WhileLocked(s =>
        {
            s.Connections.Reverse();
            s.Connections.Insert(0, new Connection { Name = "new" });
        });
        Assert.Equal(["new:", "b:pw-b", "a:pw-a"], AfterUnlocking().Connections.Select(c => $"{c.Name}:{c.Password}"));
    }

    [Fact]
    public void A_new_entry_never_gets_the_secret_of_one_that_was_removed()
    {
        Seed("a");
        WhileLocked(s =>
        {
            s.Connections[0] = new Connection { Name = "other" };
            s.ByName["a"] = new Connection { Name = "other" };
        });
        var after = AfterUnlocking();
        Assert.Equal("", after.Connections[0].Password);
        Assert.Equal("", after.ByName["a"].Password);
        Assert.Equal("TOKEN", after.Token);
    }

    [Fact]
    public void A_settings_object_that_is_replaced_keeps_the_secret_of_its_place()
    {
        using (var file = Open())
        {
            file.Value.Main.Password = "MAIN";
            file.Value.Token = "TOKEN";
            file.SaveNow();
        }
        WhileLocked(s => s.Main = new Connection { Name = "edited" });
        Assert.Equal("MAIN", AfterUnlocking().Main.Password);
    }

    [Fact]
    public void A_secret_written_in_the_file_stays_there_until_it_can_be_moved()
    {
        Seed("a");
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;
        json["main"] = new JsonObject { ["name"] = "main", ["password"] = "INLINE" };
        File.WriteAllText(FilePath, json.ToJsonString());

        WhileLocked(s =>
        {
            Assert.Equal("INLINE", s.Main.Password);
            s.Title = "changed";
        });
        Assert.Contains("INLINE", File.ReadAllText(FilePath));

        var after = AfterUnlocking();
        Assert.Equal(("changed", "INLINE", "pw-a"), (after.Title, after.Main.Password, after.Connections[0].Password));
        Assert.DoesNotContain("INLINE", File.ReadAllText(FilePath));   // moved into the store now
    }

    [Fact]
    public void A_new_secret_is_neither_written_in_clear_nor_as_a_reference_to_nothing()
    {
        Seed("a");
        WhileLocked(s =>
        {
            s.Main.Password = "TYPED-WHILE-LOCKED";
            s.Connections.Add(new Connection { Name = "new", Password = "TYPED-TOO" });
        });
        Assert.DoesNotContain("TYPED", File.ReadAllText(FilePath));
        var after = AfterUnlocking();
        Assert.Equal("", after.Main.Password);
        Assert.Equal(["pw-a", ""], after.Connections.Select(c => c.Password));
    }

    [Fact]
    public void Moving_entries_while_unlocked_keeps_older_files_pointing_at_the_right_secrets()
    {
        Seed("a", "b");
        var backup = File.ReadAllText(FilePath);
        using (var file = Open())
        {
            file.Value.Connections.Reverse();
            file.SaveNow();
        }
        File.WriteAllText(FilePath, backup);   // what a restore does
        Assert.Equal(["a:pw-a", "b:pw-b"], AfterUnlocking().Connections.Select(c => $"{c.Name}:{c.Password}"));
    }

    [Fact]
    public void A_duplicated_reference_parts_when_one_of_the_two_changes()
    {
        Seed("a");
        var json = JsonNode.Parse(File.ReadAllText(FilePath))!;
        json["connections"]!.AsArray().Add(json["connections"]![0]!.DeepClone());
        File.WriteAllText(FilePath, json.ToJsonString());
        using (var file = Open())
        {
            file.Value.Connections[1].Password = "other";
            file.SaveNow();
        }
        Assert.Equal(["pw-a", "other"], AfterUnlocking().Connections.Select(c => c.Password));
    }

    [Fact]
    public void Whether_a_secret_was_set_but_unreadable_is_known()
    {
        Seed("a");
        _key.Restart(locked: true);
        using (var file = Open())
        {
            Assert.True(SecretJson.WasUnreadable(file.Value, nameof(Settings.Token)));
            Assert.False(SecretJson.WasUnreadable(file.Value.Main, nameof(Connection.Password)));
        }
        _key.Restart(locked: false);
        using var again = Open();
        Assert.False(SecretJson.WasUnreadable(again.Value, nameof(Settings.Token)));
    }

    // ---- Profiles --------------------------------------------------------------------------------------------------

    private void OldLayout()
    {
        using (var twitch = new JsonFile<Connection>(Path.Combine(_dir, "twitch.json"), _log))
        {
            twitch.Value.Password = "TWITCH";
            twitch.SaveNow();
        }
        using (var app = new JsonFile<Connection>(Path.Combine(_dir, "app.json"), _log))
        {
            app.Value.Password = "DRIVE";
            app.SaveNow();
        }
        File.WriteAllText(Path.Combine(_dir, "actions.json"), "{\"a\":1}");
    }

    private string Read(string folder, string file)
    {
        using var json = new JsonFile<Connection>(Path.Combine(folder, file), _log);
        return json.Value.Password;
    }

    [Fact]
    public void The_move_into_the_first_profile_waits_until_the_sign_ins_can_come_along()
    {
        OldLayout();
        _key.Restart(locked: true);
        Assert.True(ProfileCatalog.MustPostponeMove(_dir));

        var catalog = ProfileCatalog.Open(_dir);
        Assert.True(catalog.MovePostponed);
        Assert.False(catalog.MovedExistingData);
        Assert.Equal(Path.GetFullPath(_dir), catalog.ActiveFolder);
        Assert.Equal("Main", Assert.Single(catalog.Profiles).Name);
        Assert.False(File.Exists(Path.Combine(_dir, ProfileCatalog.FileName)));
        Assert.Contains("cannot be read", Assert.Throws<InvalidOperationException>(() => catalog.Create("Other")).Message);
        catalog.SetActive("main");
        Assert.False(File.Exists(Path.Combine(_dir, ProfileCatalog.FileName)));
        using (var file = new JsonFile<Connection>(Path.Combine(_dir, "twitch.json"), _log))
        {
            file.Value.Name = "edited while locked";
            file.SaveNow();
        }

        _key.Restart(locked: false);
        var moved = ProfileCatalog.Open(_dir);
        Assert.True(moved.MovedExistingData);
        Assert.False(moved.MovePostponed);
        SecretStore.ResetCache(_dir);
        Assert.Equal("TWITCH", Read(moved.ActiveFolder, "twitch.json"));
        Assert.Equal("DRIVE", Read(_dir, "app.json"));
        Assert.Equal("{\"a\":1}", File.ReadAllText(Path.Combine(moved.ActiveFolder, "actions.json")));
    }

    [Fact]
    public void A_move_cut_off_after_the_sign_ins_were_copied_finishes_even_while_locked()
    {
        OldLayout();
        var main = Path.Combine(_dir, "profiles", "main");
        Directory.CreateDirectory(main);
        SecretStore.For(_dir).CopyAllTo(main);   // ... and then the power went

        _key.Restart(locked: true);
        var catalog = ProfileCatalog.Open(_dir);
        Assert.True(catalog.MovedExistingData);

        _key.Restart(locked: false);
        Assert.Equal("TWITCH", Read(main, "twitch.json"));
        Assert.Equal("DRIVE", Read(_dir, "app.json"));
    }

    [Fact]
    public void The_data_folders_own_store_never_replaces_the_profiles()
    {
        OldLayout();
        var main = ProfileCatalog.Open(_dir).ActiveFolder;
        SecretStore.ResetCache(_dir);
        File.Delete(Path.Combine(_dir, ProfileCatalog.FileName));
        File.WriteAllText(Path.Combine(_dir, "old-layout.json"), "{}");   // a backup from before profiles was restored

        ProfileCatalog.Open(_dir);
        SecretStore.ResetCache(_dir);
        Assert.Equal("TWITCH", Read(main, "twitch.json"));
        Assert.Equal("DRIVE", Read(_dir, "app.json"));
    }

    [Fact]
    public void A_profile_is_not_copied_without_its_secrets()
    {
        var catalog = ProfileCatalog.Open(_dir);
        using (var obs = new JsonFile<Connection>(Path.Combine(catalog.ActiveFolder, "obs.json"), _log))
        {
            obs.Value.Password = "OBS";
            obs.SaveNow();
        }
        _key.Restart(locked: true);
        catalog = ProfileCatalog.Open(_dir);

        var refused = Assert.Throws<InvalidOperationException>(() => catalog.Create("Copy", copyFrom: "main", parts: ProfileParts.AppsAndDevices));
        Assert.Contains("cannot be read right now", refused.Message);
        Assert.Single(catalog.Profiles);
        Assert.False(Directory.Exists(catalog.FolderOf("copy")));
        Assert.Equal("Empty", catalog.Create("Empty").Name);

        _key.Restart(locked: false);
        var copy = ProfileCatalog.Open(_dir).Create("Copy", copyFrom: "main", parts: ProfileParts.AppsAndDevices);
        Assert.Equal("OBS", Read(catalog.FolderOf(copy.Id), "obs.json"));
    }

    [Fact]
    public void Server_settings_stay_in_the_profile_until_their_token_can_come_along()
    {
        var catalog = ProfileCatalog.Open(_dir);
        var main = catalog.ActiveFolder;
        using (var servers = new JsonFile<Connection>(Path.Combine(main, ProfileCatalog.ServerSettingsFile), _log))
        {
            servers.Value.Password = "API";
            servers.SaveNow();
        }
        _key.Restart(locked: true);
        ProfileCatalog.Open(_dir);
        var paths = new Cuebot.Core.AppPaths(main, _dir);
        Assert.Equal(Path.Combine(main, ProfileCatalog.ServerSettingsFile), ProfileCatalog.ServerSettingsPath(paths));

        _key.Restart(locked: false);
        ProfileCatalog.Open(_dir);
        Assert.Equal(paths.SharedFile(ProfileCatalog.ServerSettingsFile), ProfileCatalog.ServerSettingsPath(paths));
        Assert.Equal("API", Read(_dir, ProfileCatalog.ServerSettingsFile));
    }
}
