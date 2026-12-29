using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Scripting.Compat;
using Cuebot.Server.StreamerBot;

namespace Cuebot.UiTests;

/// <summary>
/// Checks the Streamer.bot WebSocket event names against the real composition root: every event type a loaded module's
/// triggers can raise maps to a name GetEvents advertises, and names under a Streamer.bot source are documented ones.
/// </summary>
public sealed class StreamerBotEventCatalogTests : IAsyncDisposable
{
    /// <summary>
    /// Cuebot events under a documented Streamer.bot source that Streamer.bot itself does not document. They keep the
    /// generic name (the module's event, PascalCased) so clients can still subscribe to them.
    /// </summary>
    internal static readonly HashSet<string> CuebotExtras = new(StringComparer.Ordinal)
    {
        "Command.Denied",
        "CrowdControl.Connected", "CrowdControl.Disconnected", "CrowdControl.EffectRefund", "CrowdControl.EffectRetry",
        "CrowdControl.GameSessionPaused",
        "DonorDrive.Connected", "DonorDrive.Disconnected",
        "Elgato.ControlCenterColorChanged", "Elgato.ControlCenterDeviceOffline", "Elgato.ControlCenterDeviceOnline",
        "Fourthwall.CollectionUpdated", "Fourthwall.PromotionCreated", "Fourthwall.PromotionStatusChanged", "Fourthwall.PromotionUpdated",
        "Kick.Host", "Kick.MessageDeleted", "Kick.UserUnbanned",
        "Kofi.GoalReached", "Kofi.MembershipLapsed",
        "Misc.BecameRegular", "Misc.FirstWords", "Misc.PresentViewers", "Misc.ProfileStarted", "Misc.ProfileStopping",
        "Obs.FilterStateChanged", "Obs.InputMuteChanged", "Obs.InputVolumeChanged", "Obs.MediaAction",
        "Obs.MediaEnded", "Obs.MediaStarted", "Obs.PreviewSceneChanged", "Obs.ProfileChanged", "Obs.RecordFileChanged",
        "Obs.RecordPaused", "Obs.RecordResumed", "Obs.ReplayBufferSaved", "Obs.ReplayBufferStarted",
        "Obs.ReplayBufferStopped", "Obs.SceneCollectionChanged", "Obs.ScreenshotSaved", "Obs.SourceVisibilityChanged",
        "Obs.StudioModeChanged", "Obs.TransitionChanged", "Obs.TransitionDurationChanged", "Obs.TransitionEnded",
        "Obs.TransitionStarted", "Obs.VirtualCamStarted", "Obs.VirtualCamStopped",
        "Obs.CustomEvent", "Obs.Exiting", "Obs.SourceActiveChanged", "Obs.SourceShowChanged", "Obs.SourceTransformChanged", "Obs.Talking",
        "Obs.AudioBalanceChanged", "Obs.AudioMonitorChanged", "Obs.AudioSyncOffsetChanged", "Obs.AudioTracksChanged", "Obs.FilterAdded",
        "Obs.FilterOrderChanged", "Obs.FilterRemoved", "Obs.FilterRenamed", "Obs.FilterSettingsChanged", "Obs.InputSettingsChanged",
        "Obs.ProfileChanging", "Obs.SceneCollectionChanging", "Obs.SourceLockChanged", "Obs.SourceOrderChanged", "Obs.TransitionVideoEnded",
        "Patreon.MemberUpdated", "Patreon.PostPublished", "Patreon.PostUpdated", "Patreon.PostDeleted",
        "Pulsoid.Connected", "Pulsoid.Disconnected",
        "Quote.Removed", "Quote.Updated",
        "Shopify.GoalReached", "Shopify.LowStock", "Shopify.OrderCancelled", "Shopify.RefundCreated", "Shopify.Restocked", "Shopify.SoldOut",
        "StreamElements.Activity", "StreamElements.CharityDonation", "StreamElements.Cheer",
        "StreamElements.CommunityGift", "StreamElements.Follow", "StreamElements.Host", "StreamElements.Raid",
        "StreamElements.Redemption", "StreamElements.Sponsor", "StreamElements.Subscriber", "StreamElements.Superchat",
        "StreamElements.BotStatus", "StreamElements.ChatCleared", "StreamElements.ChatMessage", "StreamElements.ChatMessageDeleted",
        "StreamElements.ChatUserCleared", "StreamElements.ContestBet", "StreamElements.ContestStateChanged", "StreamElements.ContestWinner",
        "StreamElements.CounterChanged", "StreamElements.EmoteCombo", "StreamElements.GiveawayEntered", "StreamElements.GiveawayStateChanged",
        "StreamElements.GiveawayWinner", "StreamElements.OverlayAction", "StreamElements.OverlayBroadcast", "StreamElements.OverlayUpdated",
        "StreamElements.Pyramid", "StreamElements.SessionReset", "StreamElements.SessionUpdated", "StreamElements.SongRequest",
        "StreamElements.StreamOffline", "StreamElements.StreamOnline", "StreamElements.TipPending", "StreamElements.TipRejected",
        "StreamElements.ViewerQueue",
        "StreamLoots.Alert", "StreamLoots.Connected", "StreamLoots.Disconnected",
        "Streamlabs.Bits", "Streamlabs.Follow", "Streamlabs.Host", "Streamlabs.LoyaltyStoreRedemption",
        "Streamlabs.PrimeSubGift", "Streamlabs.Raid", "Streamlabs.Subscription", "Streamlabs.Superchat",
        "StreamlabsDesktop.ReplayBufferSaved", "StreamlabsDesktop.ReplayBufferStarted", "StreamlabsDesktop.ReplayBufferStopped",
        "StreamlabsDesktop.SceneCollectionChanged", "StreamlabsDesktop.StreamError", "StreamlabsDesktop.StreamReconnecting",
        "StreamlabsDesktop.StudioModeChanged",
        "ThrowingSystem.Disconnected",
        "TipeeeStream.Cheer", "TipeeeStream.Connected", "TipeeeStream.Disconnected", "TipeeeStream.Follow",
        "TipeeeStream.Host", "TipeeeStream.Raid", "TipeeeStream.Subscription",
        "Twitch.BitsUsed", "Twitch.ChatSettingsUpdated", "Twitch.GiftSubscriptions", "Twitch.UserMessagesCleared",
        "Twitch.AutomodSettingsUpdated", "Twitch.GiftedDrops", "Twitch.SentMessageHeld", "Twitch.SentMessageUpdated",
        "Twitch.SharedChatGiftedDrops", "Twitch.SubEnded", "Twitch.WatchedChannelOffline", "Twitch.WatchedChannelOnline",
        "Twitch.WatchedChannelUpdate",
        "VTubeStudio.Event", "VTubeStudio.ExpressionToggled", "VTubeStudio.ModelMoved",
        "VTubeStudio.CubismEditorConnection", "VTubeStudio.HandFound", "VTubeStudio.HandLost",
        "VTubeStudio.PostProcessingChanged", "VTubeStudio.TrackingFound", "VTubeStudio.TrackingLost",
        "VoiceMod.BackgroundEffectsToggled", "VoiceMod.HearMyselfToggled", "VoiceMod.MuteToggled",
        "VoiceMod.VoiceChangerToggled", "VoiceMod.MemesMutedForMeToggled", "VoiceMod.LicenseChanged",
        "YouTube.QuotaExceeded",
    };

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-sbmap-").FullName;
    private readonly AppHost _host;

    public StreamerBotEventCatalogTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    private IEnumerable<string> EventTypes() => _host.Get<Registry>().Triggers.SelectMany(t => t.EventTypes).Distinct();

    [Fact]
    public void GetEvents_lists_every_name_the_modules_can_emit()
    {
        var catalog = StreamerBotRequests.Catalog(_host.Get<Registry>());
        foreach (var type in EventTypes())
        {
            foreach (var name in StreamerBotEventMap.PossibleNames(type))
            {
                Assert.True(catalog[name.Source] is { } list && list.AsArray().Any(t => t!.GetValue<string>() == name.Type),
                    $"{type} → {name} is not in GetEvents");
            }
        }
    }

    [Fact]
    public void Names_under_streamerbot_sources_are_documented()
    {
        var undocumented = EventTypes()
            .SelectMany(type => StreamerBotEventMap.PossibleNames(type).Select(name => (type, name)))
            .Where(x => StreamerBotEventNames.IsDocumentedSource(x.name.Source)
                        && !StreamerBotEventNames.IsDocumented(x.name.Source, x.name.Type)
                        && !CuebotExtras.Contains(x.name.ToString()))
            .Select(x => $"{x.type} → {x.name}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        var dump = Environment.GetEnvironmentVariable("CUEBOT_DUMP_EVENTS");
        if (!string.IsNullOrEmpty(dump)) File.WriteAllLines(dump, undocumented);
        Assert.True(undocumented.Length == 0, "Undocumented names (fix the map or add to CuebotExtras):\n" + string.Join("\n", undocumented));
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }
}
