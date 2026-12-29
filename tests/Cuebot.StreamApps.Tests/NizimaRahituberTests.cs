using System.Text.Json;
using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.StreamApps.Nizima;
using Cuebot.StreamApps.Tests.Support;

namespace Cuebot.StreamApps.Tests;

public sealed class NizimaServiceTests : IAsyncLifetime
{
    private readonly TestEnvironment _env = new();
    private NizimaService _nizima = null!;
    private FakeSocket _socket = null!;

    private static string Message(string type, string method, string? id, string data) =>
        $$"""{"nLPlugin":"1.0.0","Id":{{(id is null ? "null" : $"\"{id}\"")}},"Type":"{{type}}","Method":"{{method}}","Data":{{data}}}""";

    /// <summary>Reads the next request, checks its method, and answers it.</summary>
    private async Task<JsonElement> AnswerAsync(string method, string data = "{}", string type = "Response")
    {
        var sent = JsonDocument.Parse(await _socket.NextSentAsync()).RootElement;
        Assert.Equal("1.0.0", sent.GetProperty("nLPlugin").GetString());
        Assert.Equal("Request", sent.GetProperty("Type").GetString());
        Assert.Equal(method, sent.GetProperty("Method").GetString());
        _socket.Push(Message(type, method, sent.GetProperty("Id").GetString(), data));
        return sent.GetProperty("Data");
    }

    private const string Sparkles = """{"EffectGroups":[{"Name":"Sparkles","GroupId":"g1","SceneId":"0","Target":"","Enabled":false}]}""";

    private Task Event(string method, string data)
    {
        _socket.Push(Message("Event", method, null, data));
        return Task.CompletedTask;
    }

    private async Task AnswerRefreshAsync(string effects = Sparkles)
    {
        await AnswerAsync("NotifyCurrentModelChanged");
        await AnswerAsync("NotifyModelsChanged");
        await AnswerAsync("NotifyItemsChanged");
        await AnswerAsync("GetModels", """{"Models":[{"Local":true,"Name":"Hiyori","ModelId":"1","SceneId":"0"},{"Local":true,"Name":"Mao","ModelId":"2","SceneId":"0"}]}""");
        await AnswerAsync("GetCurrentModelId", """{"SceneId":"0","ModelId":"1"}""");
        await AnswerAsync("GetRegisteredModels", """{"RegisteredModels":[{"Name":"Natori","ModelPath":"C:/m/natori.model3.json","IconPath":""}]}""");
        await AnswerAsync("GetRegisteredItems", """{"RegisteredItems":[{"Name":"Cat ears","ItemType":"Still","ItemPath":"C:/i/ears.png"}]}""");
        await AnswerAsync("GetItems", """{"Items":[{"Name":"Cat ears","ItemType":"Still","ItemId":"9","SceneId":"0"}]}""");
        await AnswerAsync("GetEffectGroups", effects);
        await AnswerAsync("GetExpressions", """{"Expressions":[{"Name":"Smile","ExpressionPath":"exp/smile.exp3.json","Active":false},{"Name":"Angry","ExpressionPath":"exp/angry.exp3.json","Active":true}]}""");
        await AnswerAsync("GetMotions", """{"Motions":[{"Name":"Wave","MotionPath":"mtn/wave.motion3.json"}]}""");
        await Wait.UntilAsync(() => _nizima.StatusMessage.Contains("motions"), "lists");
    }

    public async Task InitializeAsync()
    {
        _nizima = new NizimaService(_env.Settings, _env.Bus, _env.Log, _env.Server.Create, TestTimings.Fast);
        await _nizima.ConnectAsync();
        _socket = await _env.Server.NextAsync();
        Assert.Equal("ws://localhost:22022/", _socket.Url!.ToString());
        // First time: register, keep the token, wait for the user to switch Cuebot on.
        var register = await AnswerAsync("RegisterPlugin", """{"Token":"tok-1"}""");
        Assert.Equal("Cuebot", register.GetProperty("Name").GetString());
        await Wait.UntilAsync(() => _nizima.StatusMessage.Contains("Plugin Manager"), "waiting");
        Assert.Equal("tok-1", _nizima.Settings.Token);
        Assert.False(_nizima.PluginEnabled);
        await Event("NotifyEnabledChanged", """{"Enabled":true}""");
        await AnswerRefreshAsync();
    }

    public async Task DisposeAsync()
    {
        await _nizima.DisposeAsync();
        _env.Dispose();
    }

    [Fact]
    public async Task A_token_saved_as_plain_text_still_signs_in_without_registering_again()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-nizima-").FullName;
        try
        {
            var path = Path.Combine(dir, "streamapps.json");
            File.WriteAllText(path, """{"nizima":{"token":"tok-old"}}""");
            using var settings = new JsonFile<StreamAppsSettings>(path, _env.Log);
            Assert.DoesNotContain("tok-old", File.ReadAllText(path));
            var server = new FakeServer();
            await using var nizima = new NizimaService(settings, _env.Bus, _env.Log, server.Create, TestTimings.Fast);
            await nizima.ConnectAsync();
            var sent = JsonDocument.Parse(await (await server.NextAsync()).NextSentAsync()).RootElement;
            Assert.Equal("EstablishConnection", sent.GetProperty("Method").GetString());
            Assert.Equal("tok-old", sent.GetProperty("Data").GetProperty("Token").GetString());
        }
        finally
        {
            SecretStore.ResetCache(dir);
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Effects_that_are_empty_while_nizima_LIVE_starts_are_read_again()
    {
        await _nizima.DisconnectAsync();
        await _nizima.ConnectAsync();
        _socket = await _env.Server.NextAsync();
        await AnswerAsync("EstablishConnection", """{"Enabled":true}""");
        await AnswerRefreshAsync("""{"EffectGroups":[]}""");
        await AnswerAsync("GetEffectGroups", """{"EffectGroups":[]}""");
        await AnswerAsync("GetEffectGroups", Sparkles);
        await Wait.UntilAsync(() => _nizima.EffectNames.Count == 1, "effects");
    }

    [Fact]
    public async Task Registers_once_then_reconnects_with_the_token()
    {
        Assert.Equal("Connected to nizima LIVE at localhost:22022: model Hiyori, 2 expressions, 1 motions", _nizima.StatusMessage);
        Assert.Equal(["Hiyori", "Mao"], _nizima.Models.Select(m => m.Name));
        Assert.Equal(["Cat ears"], _nizima.Items.Select(i => i.Name));

        await _nizima.DisconnectAsync();
        await _nizima.ConnectAsync();
        _socket = await _env.Server.NextAsync();
        var established = await AnswerAsync("EstablishConnection", """{"Enabled":true}""");
        Assert.Equal("tok-1", established.GetProperty("Token").GetString());
        await AnswerRefreshAsync();

        // A token nizima LIVE forgot (plug-in removed) means registering again.
        await _nizima.DisconnectAsync();
        await _nizima.ConnectAsync();
        _socket = await _env.Server.NextAsync();
        await AnswerAsync("EstablishConnection", """{"ErrorType":"InvalidToken"}""", type: "Error");
        await AnswerAsync("RegisterPlugin", """{"Token":"tok-2"}""");
        await Wait.UntilAsync(() => _nizima.Settings.Token == "tok-2", "new token");
    }

    [Fact]
    public async Task Expressions_motions_and_hotkeys_use_paths_and_the_selected_model()
    {
        var on = _nizima.SetExpressionAsync("", "smile", SwitchMode.On, only: true);
        await AnswerAsync("GetExpressions", """{"Expressions":[{"Name":"Smile","ExpressionPath":"exp/smile.exp3.json","Active":false}]}""");
        Assert.Equal("1", (await AnswerAsync("StopAllExpressions")).GetProperty("ModelId").GetString());
        var start = await AnswerAsync("StartExpression");
        Assert.Equal("exp/smile.exp3.json", start.GetProperty("ExpressionPath").GetString());
        Assert.True(await on);

        var toggle = _nizima.SetExpressionAsync("Hiyori", "Smile", SwitchMode.Toggle, only: false);
        await AnswerAsync("GetExpressions", """{"Expressions":[{"Name":"Smile","ExpressionPath":"exp/smile.exp3.json","Active":true}]}""");
        await AnswerAsync("StopExpression");
        Assert.False(await toggle);

        var motion = _nizima.StartMotionAsync("", "WAVE");
        Assert.Equal("mtn/wave.motion3.json", (await AnswerAsync("StartMotion")).GetProperty("MotionPath").GetString());
        Assert.Equal("Wave", await motion);

        var hotkey = _nizima.TriggerHotkeyAsync("Mao", "Ctrl+A");
        var sent = await AnswerAsync("TriggerModelHotkey");
        Assert.Equal("2", sent.GetProperty("ModelId").GetString());
        Assert.Equal("Ctrl+A", sent.GetProperty("Key").GetString());
        await hotkey;

        await Assert.ThrowsAsync<StreamAppRequestException>(() => _nizima.StartMotionAsync("", "Dance"));
        await Assert.ThrowsAsync<StreamAppRequestException>(() => _nizima.TriggerHotkeyAsync("Nobody", "F1"));
    }

    [Fact]
    public async Task Items_models_and_effects_go_by_their_names()
    {
        var add = _nizima.AddItemAsync("", "cat ears");
        var added = await AnswerAsync("AddItem", """{"ItemId":"10"}""");
        Assert.Equal("C:/i/ears.png", added.GetProperty("ItemPath").GetString());
        Assert.Equal("0", added.GetProperty("SceneId").GetString());
        Assert.Equal("10", await add);

        var remove = _nizima.RemoveItemsAsync("Cat ears");
        await AnswerAsync("GetItems", """{"Items":[{"Name":"Cat ears","ItemId":"9","SceneId":"0"},{"Name":"Cat ears","ItemId":"10","SceneId":"0"}]}""");
        Assert.Equal("9", (await AnswerAsync("RemoveItem")).GetProperty("ItemId").GetString());
        Assert.Equal("10", (await AnswerAsync("RemoveItem")).GetProperty("ItemId").GetString());
        Assert.Equal(2, await remove);

        var change = _nizima.ChangeModelAsync("", "Natori");
        Assert.Equal("C:/m/natori.model3.json", (await AnswerAsync("ChangeModel", """{"ModelId":"1"}""")).GetProperty("ModelPath").GetString());
        await change;

        var effect = _nizima.SetEffectAsync("sparkles", SwitchMode.Toggle);
        await AnswerAsync("GetEffectGroups", """{"EffectGroups":[{"Name":"Sparkles","GroupId":"g1","Enabled":false}]}""");
        Assert.Equal("g1", (await AnswerAsync("EnableEffectGroup")).GetProperty("GroupId").GetString());
        Assert.True(await effect);

        var refused = _nizima.StopMotionAsync("");
        await AnswerAsync("StopMotion", """{"ErrorType":"InvalidModelId"}""", type: "Error");
        Assert.Contains("InvalidModelId", (await Assert.ThrowsAsync<StreamAppRequestException>(() => refused)).Message);
    }

    [Fact]
    public async Task A_model_that_is_not_downloaded_is_never_sent()
    {
        // 2026-12-28, nizima LIVE 2.7.2: ChangeModel with the empty path took the model on screen away.
        var change = _nizima.ChangeModelAsync("", "02_Emi");
        await AnswerAsync("GetRegisteredModels", """{"RegisteredModels":[{"Name":"02_Emi","ModelPath":"","IconPath":""}]}""");
        Assert.Equal("'02_Emi' is not downloaded in nizima LIVE yet. Download it there first.",
            (await Assert.ThrowsAsync<StreamAppRequestException>(() => change)).Message);

        // Downloaded meanwhile: the list is read again.
        change = _nizima.ChangeModelAsync("", "02_Emi");
        await AnswerAsync("GetRegisteredModels", """{"RegisteredModels":[{"Name":"02_Emi","ModelPath":"C:/m/emi.model3.json"}]}""");
        Assert.Equal("C:/m/emi.model3.json", (await AnswerAsync("ChangeModel", """{"ModelId":"1"}""")).GetProperty("ModelPath").GetString());
        await change;

        var add = _nizima.AddItemAsync("", "Hat.png");   // added in nizima LIVE while connected
        await AnswerAsync("GetRegisteredItems", """{"RegisteredItems":[{"Name":"Hat.png","ItemPath":"C:/i/Hat.png"}]}""");
        await AnswerAsync("AddItem", """{"ItemId":"10"}""");
        await add;
        var remove = _nizima.RemoveItemsAsync("hat.png");   // on screen it has no .png
        await AnswerAsync("GetItems", """{"Items":[{"Name":"Hat","ItemId":"10","SceneId":"0"},{"Name":"Hatch","ItemId":"11","SceneId":"0"}]}""");
        Assert.Equal("10", (await AnswerAsync("RemoveItem")).GetProperty("ItemId").GetString());
        Assert.Equal(1, await remove);
    }

    [Fact]
    public async Task Effects_with_the_same_name_are_told_apart()
    {
        const string groups = """{"EffectGroups":[{"Name":"colorCorrection","GroupId":"0","Target":"A","Enabled":false},{"Name":"colorCorrection","GroupId":"1","Target":"B","Enabled":false}]}""";
        foreach (var (name, id) in new[] { ("colorCorrection (B)", "1"), ("colorCorrection", "0"), ("1", "1") })
        {
            var effect = _nizima.SetEffectAsync(name, SwitchMode.On);
            await AnswerAsync("GetEffectGroups", groups);
            Assert.Equal(id, (await AnswerAsync("EnableEffectGroup")).GetProperty("GroupId").GetString());
            await effect;
        }
        Assert.Equal(["colorCorrection (A)", "colorCorrection (B)"], _nizima.EffectNames);
        NizimaEffectGroup[] bare = [new("0", "x", false), new("1", "x", false)];
        Assert.Equal("x (1)", NizimaService.EffectName(bare[1], bare));
    }

    [Fact]
    public async Task A_new_models_name_is_looked_up_and_an_empty_screen_shows_in_the_status()
    {
        await Event("NotifyCurrentModelChanged", """{"ModelId":"7"}""");
        await AnswerAsync("GetModels", """{"Models":[{"Name":"Natori","ModelId":"7","SceneId":"0"}]}""");
        var changed = await _env.WaitForEventAsync(NizimaEvents.ModelChanged);
        Assert.Equal(("Natori", "Hiyori"), (changed.Args["model"], changed.Args["previousModel"]));
        await AnswerAsync("GetExpressions", """{"Expressions":[]}""");
        await AnswerAsync("GetMotions", """{"Motions":[]}""");

        await Event("NotifyModelsChanged", """{"Models":[]}""");
        await Wait.UntilAsync(() => _nizima.StatusMessage.EndsWith("no model on screen", StringComparison.Ordinal), "status");
        Assert.Equal("nizima LIVE shows no model.", Assert.Throws<StreamAppRequestException>(() => { _ = _nizima.StopMotionAsync(""); }).Message);
    }

    [Fact]
    public async Task A_late_answer_about_the_old_model_does_not_bring_it_back()
    {
        await Event("NotifyCurrentModelChanged", """{"ModelId":"2"}""");
        await _env.WaitForEventAsync(NizimaEvents.ModelChanged);
        await Event("NotifyModelsChanged", """{"Models":[]}""");
        await Wait.UntilAsync(() => _nizima.StatusMessage.EndsWith("no model on screen", StringComparison.Ordinal), "status");

        var changes = 0;
        _nizima.DataChanged += () => Interlocked.Increment(ref changes);
        await AnswerAsync("GetExpressions", """{"Expressions":[{"Name":"Old","ExpressionPath":"old.exp3.json","Active":true}]}""");
        await AnswerAsync("GetMotions", """{"Motions":[]}""");
        await Task.Delay(200);
        Assert.EndsWith("no model on screen", _nizima.StatusMessage);
        Assert.Empty(_nizima.Expressions);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task Steps_give_the_real_reason_when_not_connected()
    {
        await _nizima.DisconnectAsync();
        Assert.Throws<StreamAppNotConnectedException>(() => { _ = _nizima.StopMotionAsync(""); });
        await Assert.ThrowsAsync<StreamAppNotConnectedException>(() => _nizima.ChangeModelAsync("", "02_Emi"));
        await Assert.ThrowsAsync<StreamAppNotConnectedException>(() => _nizima.AddItemAsync("", "Hat"));
    }

    [Fact]
    public async Task Model_changes_are_triggers_and_switching_the_plugin_off_blocks_steps()
    {
        await Event("NotifyCurrentModelChanged", """{"ModelId":"2"}""");
        var changed = await _env.WaitForEventAsync(NizimaEvents.ModelChanged);
        Assert.Equal("Mao", changed.Args["model"]);
        Assert.Equal("Hiyori", changed.Args["previousModel"]);
        await AnswerAsync("GetExpressions", """{"Expressions":[]}""");
        await AnswerAsync("GetMotions", """{"Motions":[]}""");
        await Wait.UntilAsync(() => _nizima.Expressions.Count == 0, "re-read");

        await Event("NotifyEnabledChanged", """{"Enabled":false}""");
        await Wait.UntilAsync(() => !_nizima.PluginEnabled, "disabled");
        var ex = await Assert.ThrowsAsync<StreamAppRequestException>(() => _nizima.TriggerHotkeyAsync("", "F1"));
        Assert.Contains("Plugin Manager", ex.Message);
    }
}
