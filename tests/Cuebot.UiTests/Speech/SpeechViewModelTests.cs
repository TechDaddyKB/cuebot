using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.Speech;
using Cuebot.Speech;

namespace Cuebot.UiTests.Speech;

/// <summary>Speech tabs write straight through to speech.json, and secrets stay out of strings and logs.</summary>
public sealed class SpeechViewModelTests
{
    private const string Secret = "sk-TOP-SECRET-0123456789";

    [AvaloniaFact]
    public async Task Alias_voices_migrate_from_the_single_voice_form_and_persist()
    {
        await using var h = new SpeechHarness(s => s.Aliases.Add(new VoiceAlias { Name = "Host", EngineId = "fake", VoiceId = "v1", Volume = 80 }));
        var aliases = h.ViewModel.Aliases;
        var editor = Assert.IsType<VoiceAliasEditorViewModel>(aliases.Selected);
        var first = Assert.Single(editor.Voices);
        Assert.Equal("Alice", first.SelectedVoice?.Name);
        Assert.Empty(h.Speech.Settings.Aliases[0].Voices); // nothing changes until edited

        editor.AddVoiceCommand.Execute(null);
        var second = editor.Voices[1];
        second.SelectedVoice = second.VoiceOptions.Single(v => v.Id == "v2");
        second.Weight = 3;
        editor.Selection = VoiceSelection.RoundRobin;
        editor.Style = editor.Styles.Single(s => s.Value == "cheerful");
        editor.Pitch = 4;
        editor.Device = editor.Devices.Single(d => d.Value == "vcable");
        editor.Name = "Host 2";

        var saved = Assert.Single(h.Reload().Aliases);
        Assert.Equal("Host 2", saved.Name);
        Assert.Equal(["v1", "v2"], saved.Voices.Select(v => v.VoiceId));
        Assert.Equal(3, saved.Voices[1].Weight);
        Assert.Equal(VoiceSelection.RoundRobin, saved.Selection);
        Assert.Equal("cheerful", saved.Style);
        Assert.Equal(4, saved.Pitch);
        Assert.Equal(80, saved.Volume);
        Assert.Equal("vcable", saved.DeviceId);
        Assert.Equal(("fake", "v1"), (saved.EngineId, saved.VoiceId)); // single-voice fields mirror the first voice
        Assert.Equal(1, h.Local.VoiceCalls); // the catalog lists each engine's voices once

        editor.RemoveVoiceCommand.Execute(editor.Voices[0]);
        Assert.Equal(["v2"], h.Reload().Aliases[0].Voices.Select(v => v.VoiceId));
        Assert.False(editor.Voices[0].CanRemove); // the last voice stays
    }

    [AvaloniaFact]
    public async Task Pitch_slider_turns_off_for_voices_that_cannot_change_pitch()
    {
        await using var h = new SpeechHarness(s => s.Aliases.Add(new VoiceAlias { Name = "Host", EngineId = "azure", VoiceId = "en-US-JennyNeural" }));
        var editor = Assert.IsType<VoiceAliasEditorViewModel>(h.ViewModel.Aliases.Selected);
        Assert.True(editor.CanChangePitch);
        Assert.False(editor.HasPitchNote);

        h.Cloud.PitchSupport = PitchSupport.None;
        editor.OnStylesChanged();
        Assert.False(editor.CanChangePitch);
        Assert.Equal("Microsoft Azure can't change pitch.", editor.PitchNote);

        // A second voice that can change pitch switches the slider back on; the note says which voices ignore it.
        editor.AddVoiceCommand.Execute(null);
        editor.Voices[1].Engine = editor.Voices[1].EngineChoices.Single(c => c.Value == "fake");
        Assert.True(editor.CanChangePitch);
        Assert.Equal("Microsoft Azure can't change pitch, so those voices ignore it.", editor.PitchNote);
    }

    [AvaloniaFact]
    public async Task Play_and_pause_are_separate_buttons_that_follow_the_one_state()
    {
        await using var h = new SpeechHarness();
        var overview = h.ViewModel.Overview;
        AssertState(overview, SpeechState.Idle, "Idle", canPlay: false, canPause: true);

        overview.PauseCommand.Execute(null);
        Assert.True(h.Speech.Paused);
        AssertState(overview, SpeechState.Paused, "Paused", canPlay: true, canPause: false);

        overview.Enabled = false;   // off beats paused: neither button would do anything
        AssertState(overview, SpeechState.Off, "Speech is off", canPlay: false, canPause: false);
        overview.Enabled = true;
        AssertState(overview, SpeechState.Paused, "Paused", canPlay: true, canPause: false);

        overview.PlayCommand.Execute(null);
        Assert.False(h.Speech.Paused);
        AssertState(overview, SpeechState.Idle, "Idle", canPlay: false, canPause: true);
    }

    [AvaloniaFact]
    public async Task While_a_text_is_read_the_state_is_speaking()
    {
        await using var h = new SpeechHarness(player: new EndlessPlayer());
        await h.Speech.StartAsync(TestContext.Current.CancellationToken);
        await h.Speech.SpeakAsync("Hello");
        for (var i = 0; i < 200 && h.ViewModel.Overview.State != SpeechState.Speaking; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            UiPump.Pump();
        }
        AssertState(h.ViewModel.Overview, SpeechState.Speaking, "Speaking", canPlay: false, canPause: true);
    }

    [AvaloniaFact]
    public async Task The_voice_gate_is_worded_the_same_on_both_tabs()
    {
        await using var h = new SpeechHarness(s => s.VoiceGate.Profiles.Add(new VoiceGateProfile { Name = "Desk", ThresholdDb = -60 }));
        Assert.True(h.Speech.ActivateVoiceGateProfile("Desk"));
        h.Input.Level!(-20);   // you are talking
        UiPump.Pump();
        AssertState(h.ViewModel.Overview, SpeechState.Held, "Held while you talk", canPlay: false, canPause: true);
        Assert.StartsWith("Held while you talk", h.ViewModel.Gate.AvailabilityText);
    }

    [AvaloniaFact]
    public async Task The_page_shows_its_state_once()
    {
        await using var h = new SpeechHarness();
        var window = SpeechWindow.Show(h.ViewModel);
        var shown = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && t.Text is "Idle" or "Playing" or "Speaking" or "Paused").ToList();
        Assert.Equal("SpeechStateText", Assert.Single(shown).Name);

        var play = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SpeechPlay");
        var pause = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SpeechPause");
        Assert.Equal(("Play", "Pause"), (AutomationProperties.GetName(play), AutomationProperties.GetName(pause)));
        Assert.Equal((false, true), (play.IsEffectivelyEnabled, pause.IsEffectivelyEnabled));
        h.Speech.Paused = true;   // from a hotkey or an action
        UiPump.Pump();
        Assert.Equal("Paused", shown[0].Text);
        var pill = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SpeechStatePill");
        Assert.Equal(pill.FindResource(pill.ActualThemeVariant, "CuebotWarn"), pill.BorderBrush);
        Assert.Equal((true, false), (play.IsEffectivelyEnabled, pause.IsEffectivelyEnabled));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Waiting_texts_can_be_skipped_one_by_one_and_their_viewer_muted()
    {
        await using var h = new SpeechHarness();
        h.Speech.Paused = true;
        foreach (var (text, user, source) in new[] { ("one", "alice", "chat"), ("two", "bob", "chat"), ("three", "alice", "chat"), ("raid", "carl", "event"), ("plain", "", "action") })
            await h.Speech.SpeakAsync(text, new SpeakOptions { UserName = user, UserId = user.Length > 0 ? "id-" + user : "", Platform = user.Length > 0 ? "Twitch" : "", Source = source });
        var window = SpeechWindow.Show(h.ViewModel);
        Button[] Buttons(string content) => window.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "QueueList")
            .GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content as string == content).ToArray();

        // Every row has Skip; only chat texts can mute (an event is announced, not read from the viewer's chat).
        Assert.Equal(5, Buttons("Skip").Length);
        Assert.Equal(["Mute alice", "Mute bob", "Mute alice"], Buttons("Mute user").Select(b => AutomationProperties.GetName(b)));
        Assert.Equal("Skip the waiting text from bob: two", AutomationProperties.GetName(Buttons("Skip")[1]));
        Assert.Equal("Skip the waiting text: plain", AutomationProperties.GetName(Buttons("Skip")[4]));

        // The keyboard reaches them too.
        Assert.True(Buttons("Skip")[1].Focus());
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        UiPump.Pump();
        Assert.Equal(["one", "three", "raid", "plain"], h.Speech.Queue.Select(q => q.Text));
        Assert.DoesNotContain(h.Speech.Users.All, u => u.Ignored);

        Buttons("Mute user")[0].Command!.Execute(Buttons("Mute user")[0].CommandParameter);
        UiPump.Pump();
        Assert.Equal(["raid", "plain"], h.Speech.Queue.Select(q => q.Text));
        var alice = Assert.Single(h.Speech.Users.All, u => u.Ignored);
        Assert.Equal(("Twitch", "id-alice", "alice"), (alice.Platform, alice.UserId, alice.UserName));

        // It is the Users tab's Ignored, so it can be undone there.
        h.ViewModel.Users.Refresh();
        Assert.True(h.ViewModel.Users.Users.Single(u => u.Title == "alice").Ignored);
        window.Close();
    }

    private static void AssertState(SpeechOverviewViewModel overview, SpeechState state, string text, bool canPlay, bool canPause)
    {
        Assert.Equal((state, text), (overview.State, overview.StateText));
        Assert.Equal((canPlay, canPause), (overview.PlayCommand.CanExecute(null), overview.PauseCommand.CanExecute(null)));
    }

    [AvaloniaFact]
    public async Task Renaming_an_alias_updates_references_and_pickers()
    {
        await using var h = new SpeechHarness(s =>
        {
            s.Aliases.Add(new VoiceAlias { Name = "Host", EngineId = "fake", VoiceId = "v1" });
            s.DefaultAlias = "Host";
            s.SpeakChat.Alias = "Host";
        });
        h.ViewModel.Aliases.Selected!.Name = "Anchor";
        Assert.Equal("Anchor", h.ViewModel.Aliases.DefaultAlias?.Value);
        Assert.Contains(h.ViewModel.Chat.AliasChoices, c => c.Value == "Anchor");
        Assert.Equal("Anchor", h.ViewModel.Chat.Alias?.Value);
        var saved = h.Reload();
        Assert.Equal("Anchor", saved.DefaultAlias);
        Assert.Equal("Anchor", saved.SpeakChat.Alias);
    }

    [AvaloniaFact]
    public async Task Filter_profile_edits_persist_and_follow_renames()
    {
        await using var h = new SpeechHarness();
        var filters = h.ViewModel.Filters;
        Assert.True(filters.Profiles[0].IsDefault);
        Assert.False(filters.RemoveProfileCommand.CanExecute(null));

        filters.AddProfileCommand.Execute(null);
        var profile = filters.SelectedProfile!;
        profile.Name = "Strict";
        profile.BadWords = "heck\ndarn, gosh";
        profile.BadWordAction = BadWordAction.Replace;
        profile.BadWordReplacement = "bleep";
        profile.UrlMode = UrlMode.Strip;
        profile.MaxWords = 25;
        profile.IgnoredPrefixes = "!, #";
        profile.StripEmoji = true;
        profile.IgnoreSharedChat = true;
        filters.ChatProfile = filters.FilterProfileChoices.Single(c => c.Value == "Strict");
        profile.Name = "Strict 2";
        filters.Profiles[0].MaxRepeatedCharacters = 5;
        filters.AddReplacementCommand.Execute(null);
        filters.Replacements[0].Find = "(";
        filters.Replacements[0].IsRegex = true;
        Assert.True(filters.Replacements[0].HasError);
        filters.AddIgnoreProfileCommand.Execute(null);
        filters.SelectedIgnoreProfile!.Locales = "de, en-GB";
        filters.ActiveIgnoreProfile = filters.IgnoreChoices[1];

        var saved = h.Reload();
        var stored = Assert.Single(saved.FilterProfiles);
        Assert.Equal("Strict 2", stored.Name);
        Assert.Equal(["heck", "darn", "gosh"], stored.BadWords);
        Assert.Equal(BadWordAction.Replace, stored.BadWordAction);
        Assert.Equal("bleep", stored.BadWordReplacement);
        Assert.Equal(UrlMode.Strip, stored.UrlMode);
        Assert.Equal(25, stored.MaxWords);
        Assert.Equal(["!", "#"], stored.IgnoredPrefixes);
        Assert.True(stored.StripEmoji && stored.IgnoreSharedChat);
        Assert.Equal("Strict 2", saved.SpeakChat.FilterProfile);
        Assert.Equal(5, saved.Filters.MaxRepeatedCharacters);
        Assert.True(Assert.Single(saved.Replacements).IsRegex);
        Assert.Equal(["de", "en-GB"], Assert.Single(saved.VoiceIgnoreProfiles).Locales);
        Assert.Equal(saved.VoiceIgnoreProfiles[0].Name, saved.ActiveVoiceIgnoreProfile);

        filters.RemoveProfileCommand.Execute(null);
        Assert.Equal("", h.Reload().SpeakChat.FilterProfile); // chat falls back to the default profile
    }

    [AvaloniaFact]
    public async Task Engine_credentials_are_stored_but_never_exposed()
    {
        await using var h = new SpeechHarness();
        var card = h.ViewModel.Engines.Cards.Single(c => c.Id == "azure");
        Assert.False(card.IsAvailable);
        var key = card.Fields.Single(f => f.IsSecret);
        Assert.Equal('•', key.PasswordChar);

        key.Value = $"  {Secret}  ";
        card.Fields.Single(f => f.Label == "Region").Value = "westeurope";
        Assert.Equal(Secret, h.Speech.Settings.Engines.Azure.Key);
        Assert.True(card.IsAvailable);
        await card.TestCommand.ExecuteAsync(null);
        Assert.Equal("1 voice", card.TestResult);

        var saved = h.Reload();
        Assert.Equal(Secret, saved.Engines.Azure.Key);
        Assert.Equal("westeurope", saved.Engines.Azure.Region);

        foreach (var text in new[] { key.ToString(), card.ToString(), h.ViewModel.ToString(), h.ViewModel.Engines.ToString()! })
            Assert.DoesNotContain(Secret, text);
        Assert.DoesNotContain(h.Log.Recent(), e => e.Message.Contains(Secret, StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, card.Redact($"401 for key {Secret}"));

        // Rendered: the key sits only in a masked text box, never in a text block or tooltip.
        var window = SpeechWindow.Show(h.ViewModel);
        h.ViewModel.SelectedTab = 1;
        window.OpenCards();
        var visuals = window.GetVisualDescendants().ToArray();
        Assert.DoesNotContain(visuals.OfType<TextBlock>(), t => t.Text?.Contains(Secret, StringComparison.Ordinal) == true);
        Assert.DoesNotContain(visuals.OfType<Control>(), c => ToolTip.GetTip(c)?.ToString()?.Contains(Secret, StringComparison.Ordinal) == true);
        var box = Assert.Single(visuals.OfType<TextBox>(), t => t.Text == Secret);
        Assert.Equal('•', box.PasswordChar);
        Assert.False(box.RevealPassword);
        key.Revealed = true;
        UiPump.Pump();
        Assert.True(box.RevealPassword);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Chat_commands_and_events_write_overrides_only_when_changed()
    {
        await using var h = new SpeechHarness(s => s.Aliases.Add(new VoiceAlias { Name = "Host", EngineId = "fake", VoiceId = "v1" }));
        var chat = h.ViewModel.Chat;
        chat.SpeakChatEnabled = true;
        chat.Mode = SpeakMode.Command;
        chat.Permission.Everyone = false;
        chat.Permission.Subscribers = true;
        chat.Platforms = "Twitch, Rumble";
        chat.Prefix = "!speak";

        var voice = chat.SubCommands.Single(c => c.Name == "voice");
        voice.Audience.Everyone = false;
        voice.Audience.Vips = true;
        voice.Cooldown = 20;
        var pause = chat.SubCommands.Single(c => c.Name == "pause");
        pause.Enabled = false;
        chat.SubCommands.Single(c => c.Name == "skip").Audience.Moderators = true; // already the default

        chat.AddCustomCommandCommand.Execute(null);
        chat.CustomCommands[0].Text = "!pirate";
        chat.CustomCommands[0].Alias = chat.CommandAliasChoices.Single(c => c.Value == "Host");

        var raid = h.ViewModel.Events.Kinds.Single(k => k.Kind == "Raid");
        Assert.False(raid.IsCustomized);
        raid.Messages[0].Weight = 2;
        raid.AddMessageCommand.Execute(null);
        raid.Messages[1].Text = "Raid!";
        h.ViewModel.Events.MinRaidViewers = 5;

        var saved = h.Reload();
        Assert.True(saved.SpeakChat.Enabled);
        Assert.Equal(SpeakMode.Command, saved.SpeakChat.Mode);
        Assert.Equal(ChatAudience.Subscribers, saved.SpeakChat.Permission);
        Assert.Equal(["Twitch", "Rumble"], saved.SpeakChat.Platforms);
        Assert.Equal("!speak", saved.Commands.Prefix);
        Assert.Equal(ChatAudience.Vips, saved.Commands.Permissions["voice"]);
        Assert.Equal(20, saved.Commands.Cooldowns["voice"]);
        Assert.Equal(ChatAudience.None, saved.Commands.Permissions["pause"]);
        Assert.False(saved.Commands.Permissions.ContainsKey("skip"));
        Assert.Equal(("!pirate", "Host"), (saved.Commands.CustomCommands[0].Command, saved.Commands.CustomCommands[0].Alias));
        var template = Assert.Single(saved.Events.Templates);
        Assert.Equal("Raid", template.Kind);
        Assert.Equal([2, 1], template.Messages.Select(m => m.Weight));
        Assert.Equal("Raid!", template.Messages[1].Text);
        Assert.Equal(5, saved.Events.MinRaidViewers);

        voice.ResetCommand.Execute(null);
        raid.ResetToDefaultCommand.Execute(null);
        saved = h.Reload();
        Assert.False(saved.Commands.Permissions.ContainsKey("voice"));
        Assert.Empty(saved.Events.Templates);
    }

    [AvaloniaFact]
    public async Task Users_voicegate_and_overview_write_through()
    {
        await using var h = new SpeechHarness();
        h.Speech.Users.Update("Twitch", "1", "alice", _ => { });
        h.Speech.Users.Update("Twitch", "2", "bob", _ => { });
        var users = h.ViewModel.Users;
        users.Refresh();
        users.Search = "ali";
        var alice = Assert.Single(users.Users);
        alice.Nickname = "Ally";
        alice.Rate = 3;
        alice.Forced = true;
        Assert.Equal("Ally", h.Speech.Users.Find("Twitch", "1", null)!.Nickname);
        Assert.Equal(3, h.Speech.Users.Find("Twitch", "1", null)!.Rate);
        alice.Rate = null;
        Assert.Null(h.Speech.Users.Find("Twitch", "1", null)!.Rate);
        users.Selected = alice;
        users.RemoveCommand.Execute(null);
        Assert.Null(h.Speech.Users.Find("Twitch", "1", "alice"));

        var gate = h.ViewModel.Gate;
        gate.AddCommand.Execute(null);
        gate.Selected!.Device = gate.InputDevices.Single(d => d.Value == "headset");
        gate.Selected.ThresholdDb = -42;
        gate.ActiveProfile = gate.ActiveChoices[1];
        gate.IsMonitoring = true;
        UiPump.Pump();
        Assert.Equal(-20, gate.LevelDb);
        Assert.True(gate.IsAboveThreshold);
        gate.IsMonitoring = false;
        gate.MaxQueueLength = 10;
        gate.DropPolicy = QueueDropPolicy.DropOldest;

        h.ViewModel.Overview.MasterVolume = 55;
        h.ViewModel.Overview.OutputDevice = h.ViewModel.Overview.OutputDevices.Single(d => d.Value == "vcable");
        h.ViewModel.Overview.Paused = true;
        await h.ViewModel.Overview.SpeakCommand.ExecuteAsync(null);
        UiPump.Pump();
        Assert.Single(h.ViewModel.Overview.Queue);
        h.ViewModel.Overview.ClearQueueCommand.Execute(null);
        UiPump.Pump();
        Assert.Empty(h.ViewModel.Overview.Queue);

        var saved = h.Reload();
        var profile = Assert.Single(saved.VoiceGate.Profiles);
        Assert.Equal(("headset", -42.0), (profile.DeviceId, profile.ThresholdDb));
        Assert.Equal(profile.Name, saved.VoiceGate.ActiveProfile);
        Assert.Equal(10, saved.Queue.MaxLength);
        Assert.Equal(QueueDropPolicy.DropOldest, saved.Queue.DropPolicy);
        Assert.Equal(55, saved.MasterVolume);
        Assert.Equal("vcable", saved.OutputDeviceId);
    }

    [AvaloniaFact]
    public async Task Play_test_speaks_the_sample_with_the_selected_voice_and_can_be_stopped()
    {
        var player = new EndlessPlayer();
        await using var h = new SpeechHarness(player: player);
        await h.Speech.StartAsync();
        var card = h.ViewModel.Engines.Cards.Single(c => c.Id == "fake");
        Assert.False(card.PlayTestCommand.CanExecute(null)); // no voices listed yet
        await card.TestCommand.ExecuteAsync(null);
        Assert.Equal("Alice", card.SelectedVoice?.Name); // the first voice is picked for you
        card.SelectedVoice = card.Voices.Single(v => v.Name == "Bob");
        Assert.Equal("This is a test of the currently selected voice.", card.SampleText);

        var playing = card.PlayTestCommand.ExecuteAsync(null);
        Assert.True(card.IsPlaying);
        await player.Started.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(card.SampleText, h.Speech.CurrentText);
        card.StopTestCommand.Execute(null);
        await playing;
        Assert.False(card.IsPlaying);
        Assert.Equal("", card.TestError);
        for (var i = 0; i < 1000 && h.Speech.History.Count == 0; i++) await Task.Delay(10); // the queue finishes a moment after Stop
        Assert.Equal(("fake", "v2"), h.Speech.History.Select(e => (e.EngineId, e.VoiceId)).First());

        h.Speech.Paused = true;
        await card.PlayTestCommand.ExecuteAsync(null);
        Assert.Contains("paused", card.TestError);
        h.Speech.Paused = false;
        h.Speech.Enabled = false;
        await card.PlayTestCommand.ExecuteAsync(null);
        Assert.Contains("Speech is off", card.TestError);
    }
}
