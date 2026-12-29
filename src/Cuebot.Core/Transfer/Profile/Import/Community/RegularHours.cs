using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>The hours that make a viewer a regular, unless the streamer has set them in Cuebot.</summary>
internal sealed class RegularHoursImport : IProfileImportPart
{
    public const string Setting = "RegularUserMinimumHours";
    private const string Role = "hours";
    private const int Most = 1_000_000;   // what the watch time settings can hold

    public int Order => 6;

    public void Plan(ProfileImportBuilder builder)
    {
        var hours = builder.Source.Settings.Integer(Setting);
        if (hours == 0) return;
        var item = builder.Item(new SourceId(SourceSection.Settings, Setting), "Hours to become a regular", MoveGroup.Settings, "Setting");
        if (hours is < 0 or > Most)
        {
            item.Skip("It is not a usable number of hours.");
            return;
        }
        if (!builder.IsKnown(item.Source, Role) && builder.Store(RegularHoursStore.Id).Read([RegularHoursStore.Key]).Count > 0)
        {
            item.Clash("You have set the hours in Cuebot already. They stay as they are.");
            return;
        }
        item.Note("Everybody who has watched that long is a regular in Cuebot.");
        item.Put(RegularHoursStore.Id, Role, (int)hours, RegularHoursStore.Key);
    }
}

/// <summary>One number in the watch time settings; there is none while nobody can be a regular.</summary>
internal sealed class RegularHoursStore(WatchTimeService watch) : IImportStore
{
    public const string Id = "regularHours";
    public const string Key = "hours";
    public string Kind => Id;
    public string Title => "watch time settings";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys) =>
        keys.Contains(Key) && watch.Settings.RegularHours is > 0 and var hours ? new Dictionary<string, string> { [Key] = ImportJson.Write(hours) } : new Dictionary<string, string>();

    public string Print(string json) => json;
    public string Name(string key, string json) => "Hours to become a regular";

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        ImportJson.ThrowIfStale(writes, Read([Key]));
        foreach (var write in writes) watch.UpdateSettings(s => s.RegularHours = write.After is null ? 0 : ImportJson.Read<int>(write.After));
        return Task.CompletedTask;
    }

    public Exception? TrySave() => watch.TrySaveSettings();
}
