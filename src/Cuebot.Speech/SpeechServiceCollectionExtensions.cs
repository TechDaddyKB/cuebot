using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Scripting;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Speech;

/// <summary>Registers the speech and audio module.</summary>
public static class SpeechServiceCollectionExtensions
{
    public static IServiceCollection AddSpeech(this IServiceCollection services)
    {
        services.AddSettingsFile<SpeechSettings>("speech.json");
        services.AddSettingsFile<SpeechUserStore>("speech-users.json");
        services.AddSingleton(sp => new SpeechUserDirectory(sp.GetRequiredService<JsonFile<SpeechUserStore>>()));
        services.AddSingleton<Cuebot.Core.Users.IViewerDataStore>(sp => sp.GetRequiredService<SpeechUserDirectory>());

        AddEngines(services);

        // Audio playback and input: one mixing backend serves speech, sounds and the VoiceGate mic monitor.
        services.AddSingleton(sp => AudioPlayerFactory.Create(sp.GetRequiredService<AppLog>()));
        services.AddSingleton<IAudioPlayer>(sp => sp.GetRequiredService<AudioOutput>());
        services.AddSingleton<IAudioInput>(sp => sp.GetRequiredService<AudioOutput>());
        services.AddSingleton<AudioService>();
        services.AddSingleton(sp => new ProfileAudio(sp.GetRequiredService<JsonFile<SpeechSettings>>(), sp.GetRequiredService<AudioService>, sp.GetRequiredService<SpeechService>));
        services.AddSingleton<IImportAudio>(sp => sp.GetRequiredService<ProfileAudio>());
        services.AddSingleton<IImportStore>(sp => sp.GetRequiredService<ProfileAudio>());

        services.AddSingleton<ISpeechChatReplier, ChatHubReplier>();
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<JsonFile<SpeechSettings>>();
            if (VoiceFamily.MoveAliases(settings.Value, sp.GetRequiredService<VoiceLibrary>())) settings.ScheduleSave();
            return new SpeechService(
                settings,
                sp.GetServices<ITtsEngine>(),
                sp.GetRequiredService<IAudioPlayer>(),
                sp.GetRequiredService<EventBus>(),
                sp.GetRequiredService<AppLog>(),
                sp.GetRequiredService<SpeechUserDirectory>(),
                sp.GetService<ISpeechChatReplier>(),
                sp.GetService<IAudioInput>(),
                sp.GetServices<IEmoteNameProvider>(),
                roles: sp.GetServices<Cuebot.Core.Chat.Moderation.IChannelRoles>())
            {
                Standings = sp.GetService<Cuebot.Core.Chat.AccountStandings>(),
            };
        });

        services.AddSingleton<Cuebot.Core.Transfer.IImportDependencySource, VoiceDependencySource>();
        services.AddSingleton<ISubActionHandler, SpeakSubAction>();
        services.AddSingleton<ISubActionHandler, SkipSpeechSubAction>();
        services.AddSingleton<ISubActionHandler, SpeakNextSubAction>();
        services.AddSingleton<ISubActionHandler, ClearSpeechQueueSubAction>();
        services.AddSingleton<ISubActionHandler, PauseSpeechSubAction>();
        services.AddSingleton<ISubActionHandler, SetSpeechEnabledSubAction>();
        services.AddSingleton<ISubActionHandler, SetEventSpeechSubAction>();
        services.AddSingleton<ISubActionHandler, SetSpeechAliasSubAction>();
        services.AddSingleton<ISubActionHandler, SetUserVoiceSubAction>();
        services.AddSingleton<ISubActionHandler, StopUserSpeechSubAction>();
        services.AddSingleton<ISubActionHandler, ActivateVoiceGateSubAction>();
        services.AddSingleton<ISubActionHandler, PlaySoundSubAction>();
        services.AddSingleton<ISubActionHandler, PlaySoundFromFolderSubAction>();
        services.AddSingleton<ISubActionHandler, StopSoundsSubAction>();
        services.AddSingleton<ITriggerProvider, SpeechTriggers>();
        services.AddSingleton<IScriptFunctionProvider, SpeechScriptFunctions>();
        return services;
    }

    private static void AddEngines(IServiceCollection services)
    {
        services.AddSingleton<ITtsEngine, WindowsSpeechEngine>();
        services.AddSingleton<ITtsEngine, EspeakEngine>();
        services.AddSingleton(sp =>
        {
            // The shared voice library. Piper voices of Cuebot 1.0.6 and before move in here once, without downloading.
            var paths = sp.GetRequiredService<AppPaths>();
            var library = new VoiceLibrary(paths.GetSharedDirectory("voices"), sp.GetRequiredService<AppLog>(), sp.GetRequiredService<HttpClient>());
            library.MigrateLegacyPiperVoices(paths.GetSharedDirectory("piper"));
            library.Watch();
            return library;
        });
        services.AddSingleton(sp => new VoiceEngine(sp.GetRequiredService<AppPaths>().GetSharedDirectory("voice-engine"),
            sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp => new PiperStore(sp.GetRequiredService<AppPaths>().GetSharedDirectory("piper"),
            sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<AppLog>(), sp.GetRequiredService<VoiceLibrary>()));
        foreach (var family in VoiceFamily.All)
            services.AddSingleton<ITtsEngine>(sp =>
            {
                var settings = sp.GetRequiredService<JsonFile<SpeechSettings>>();
                return new VoiceLibraryEngine(sp.GetRequiredService<VoiceLibrary>(), sp.GetRequiredService<VoiceEngine>(),
                    sp.GetRequiredService<PiperStore>(), () => settings.Value.Engines.Piper, family);
            });
        services.AddSingleton(sp => new VoxCpm2Voices(sp.GetRequiredService<AppPaths>().GetSharedDirectory(VoxCpm2Voices.FolderName), sp.GetRequiredService<AppLog>()));
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<JsonFile<SpeechSettings>>();
            return new VoxCpm2Runtime(sp.GetRequiredService<AppPaths>().GetSharedDirectory(VoxCpm2Runtime.FolderName),
                sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<AppLog>(), () => settings.Value.Engines.VoxCpm2);
        });
        services.AddSingleton<ITtsEngine, VoxCpm2Engine>();
        AddCloud(services, (http, s) => new ElevenLabsEngine(http, () => s().ElevenLabsApiKey));
        AddCloud(services, (http, s) => new AzureEngine(http, () => s().Engines.Azure));
        AddCloud(services, (http, s) => new PollyEngine(http, () => s().Engines.Polly));
        AddCloud(services, (http, s) => new GoogleEngine(http, () => s().Engines.Google));
        AddCloud(services, (http, s) => new WatsonEngine(http, () => s().Engines.Watson));
        AddCloud(services, (http, s) => new UberDuckEngine(http, () => s().Engines.UberDuck));
        AddCloud(services, (http, s) => new TtsMonsterEngine(http, () => s().Engines.TtsMonster));
        AddCloud(services, (http, s) => new AcapelaEngine(http, () => s().Engines.Acapela));
        AddCloud(services, (http, s) => new CereProcEngine(http, () => s().Engines.CereProc));
        AddCloud(services, (http, s) => new OpenAiEngine(http, () => s().Engines.OpenAi));
    }

    private static void AddCloud(IServiceCollection services, Func<HttpClient, Func<SpeechSettings>, ITtsEngine> create) =>
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<JsonFile<SpeechSettings>>();
            return create(sp.GetRequiredService<HttpClient>(), () => settings.Value);
        });
}

/// <summary>Replies through the combined chat hub to the platform the command came from.</summary>
internal sealed class ChatHubReplier(ChatHub hub) : ISpeechChatReplier
{
    public Task ReplyAsync(string platform, string text, CancellationToken ct) => hub.SendAsync(platform, text, ct);
}
