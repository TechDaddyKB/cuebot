using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.ViewerQueues;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// The settings of the viewer queue. Who waited was never saved, so there is nobody to bring over. The two commands that
/// ran for somebody who joined or was taken come over with the other commands (<see cref="CommandImport"/>).
/// </summary>
internal sealed class ViewerQueueImport : IProfileImportPart
{
    private const string SubscribersFirst = "GameQueueSubPriority";
    internal static readonly SourceId Source = new(SourceSection.Settings, "viewerQueue");

    public int Order => 25;

    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<IProfileImportPart, ViewerQueueImport>();
        services.AddSingleton<IImportStore>(sp => new ViewerQueueImportStore(sp.GetRequiredService<ViewerQueue>));
    }

    /// <summary>The queue triggers that start a command of the source.</summary>
    public static IEnumerable<string> TriggersOf(SourceCommand command, SourceProfile source)
    {
        if (command is not { IsKnown: true, Kind: "CustomCommandModel", OwnId: { } id }) yield break;
        if (source.Settings.Id("GameQueueUserJoinedCommandID") == id) yield return ViewerQueueEvents.Joined;
        if (source.Settings.Id("GameQueueUserSelectedCommandID") == id) yield return ViewerQueueEvents.Taken;
    }

    public void Plan(ProfileImportBuilder builder)
    {
        if (builder.Source.Settings.Flag(SubscribersFirst))
            builder.Item(Source, "Subscribers first in the viewer queue", MoveGroup.Settings, "Setting")
                .Put(ViewerQueueImportStore.Id, "subscribersFirst", true, key: ViewerQueueImportStore.SubscribersFirst);
    }
}

/// <summary>Rules of the viewer queue. A rule that is off counts as missing, so a rule the streamer switched off stays off.</summary>
/// <param name="queue">Asked for when an import needs it: the stores are made at the start, and must not wake other services.</param>
internal sealed class ViewerQueueImportStore(Func<ViewerQueue> queue) : IImportStore
{
    public const string Id = "viewerQueue", SubscribersFirst = "subscribersFirst";

    public string Kind => Id;
    public string Title => "rules of the viewer queue";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (keys.Contains(SubscribersFirst) && queue().Settings.SubscribersFirst) found[SubscribersFirst] = ImportJson.Write(true);
        return found;
    }

    public string Print(string json) => ImportJson.Hash(json);
    public string Name(string key, string json) => "Subscribers first in the viewer queue";

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        ImportJson.ThrowIfStale(writes, Read([.. writes.Select(w => w.Key)]));
        foreach (var write in writes.Where(w => w.Key == SubscribersFirst))
        {
            var on = write.After is { } after && ImportJson.Read<bool>(after);
            queue().UpdateSettings(s => s.SubscribersFirst = on);
        }
        return Task.CompletedTask;
    }

    public Exception? TrySave() => queue().TrySave();
}
