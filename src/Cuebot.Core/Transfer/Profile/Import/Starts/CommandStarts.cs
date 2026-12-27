using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Destinations;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Extra checks on the native trigger. Absent on actions created in Cuebot.</summary>
public sealed class ImportedStart
{
    public int Event { get; set; }
    public Guid? Rules { get; set; }
    public string? RewardId { get; set; }

    /// <summary>A reward that was made again has a new ID. One with this title then runs, unless another trigger knows the ID.</summary>
    public string? RewardName { get; set; }

    /// <summary>Of the triggers whose amounts fit, only the one with the smallest range runs. The amounts are ordinary settings.</summary>
    public bool? SmallestRange { get; set; }
    public Dictionary<string, string>? BodyFields { get; set; }
    public long? GiftLimit { get; set; }
}

internal sealed class CommandStarts : ISourceStartTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } =
    [
        "EventCommandModel", "TwitchChannelPointsCommandModel", "KickChannelPointsCommandModel", "TwitchCustomPowerUpCommandModel",
        "TwitchBitsCommandModel", "KickKicksCommandModel", "WebhookCommandModel", "StreamlootsCardCommandModel", "CrowdControlEffectCommandModel",
    ];

    internal static string? Problem(SourceCommand command) => command.Kind switch
    {
        "EventCommandModel" => command.EventType?.Number switch
        {
            50 => ProfileDestinationCatalog.Default.FormatReason(ProfileDestinationCatalog.Default.LookupEvent(50)),
            _ => null,
        },
        "TwitchChannelPointsCommandModel" when !Guid.TryParse(command.RewardId, out var id) || id == Guid.Empty => MissingReward,
        "KickChannelPointsCommandModel" when string.IsNullOrWhiteSpace(command.RewardId) => MissingReward,
        "TwitchCustomPowerUpCommandModel" when string.IsNullOrWhiteSpace(command.Fields.Text("CustomPowerUpID")) => MissingReward,
        "TwitchBitsCommandModel" or "KickKicksCommandModel" when command.Fields["StartingAmount"]?.Integer is not (>= 0 and <= int.MaxValue)
            || command.Fields["EndingAmount"]?.Integer is not (>= 1 and <= int.MaxValue)
            || command.Fields.Integer("EndingAmount") < command.Fields.Integer("StartingAmount") => "Check the lowest and highest amounts for this command.",
        "StreamlootsCardCommandModel" when string.IsNullOrWhiteSpace(command.Name) || command.Name.Contains(',') => "Choose the card that runs this command.",
        "CrowdControlEffectCommandModel" when string.IsNullOrWhiteSpace(command.Fields.Text("EffectID")) => "Choose the effect that runs this command.",
        _ => null,
    };

    private const string MissingReward = "Choose the reward again. Cuebot has no usable reward ID.";

    public void Start(SourceCommand command, ActionDefinition action, ProfileImportDraft item, ProfileImportBuilder builder)
    {
        var catalog = ProfileDestinationCatalog.Default;
        var number = command.EventType?.Number is >= 1 and <= int.MaxValue and var value ? (int)value : 0;
        var isEvent = command.Kind == "EventCommandModel";
        var entry = isEvent ? catalog.LookupEvent(number) : catalog.Lookup(DestinationArea.RecordType, "Record:" + command.Kind);
        if (entry.Targets.Count == 0)
        {
            item.KeepOff(entry.IsKnown && number != 0 ? catalog.FormatReason(entry) : "Cuebot has no trigger for this event.");
            return;
        }
        if (isEvent && !builder.EventNumbers.Add(number))
        {
            item.KeepOff("Another command comes first for this event. Only that command can start this way.");
            return;
        }
        var problem = Problem(command);
        if (problem is not null) item.KeepOff(problem);
        foreach (var target in entry.Targets.Where(t => t.Kind == DestinationKind.Trigger))
        {
            // The giver notification and the bundle notification describe the same Twitch gift.
            if (number == 223 && target.Id == "twitch.giftSub") continue;
            var filter = new ImportedStart { Event = number, Rules = Rules(action) };
            var trigger = new TriggerDefinition
            {
                Id = builder.IdOf(command.Id, "start/" + target.Id), Type = target.Id, Imported = filter,
                Enabled = problem is null, OnlyWhileLive = number == 59 && builder.Source.Settings.Flag("UserEntranceCommandsOnlyWhenLive"),
            };
            action.Triggers.Add(trigger);
            if (problem is not null) continue;
            var settings = trigger.Settings;
            switch (command.Kind)
            {
                case "TwitchBitsCommandModel" or "KickKicksCommandModel":
                    var unit = target.Id == "twitch.cheer" ? "Bits" : "Kicks";
                    filter.SmallestRange = true;
                    settings["min" + unit] = ChatArgs.Invariant((int)command.Fields.Integer("StartingAmount"));
                    settings["max" + unit] = ChatArgs.Invariant((int)command.Fields.Integer("EndingAmount"));
                    break;
                case "TwitchChannelPointsCommandModel" or "KickChannelPointsCommandModel" or "TwitchCustomPowerUpCommandModel":
                    if (target.Id == "twitch.customPowerUpRedemption") settings["powerUp"] = command.Fields.Text("CustomPowerUpID")!;
                    else (filter.RewardId, filter.RewardName) = (command.RewardId, command.Name.Length > 0 ? command.Name : null);
                    if (target.Id == "kick.rewardRedemption") settings["status"] = "accepted";
                    item.Note(target.Id == "twitch.customPowerUpRedemption" ? "It runs for the same power-up as before. If you ever make it again, choose the new one in the trigger."
                        : "It runs for the same reward as before. If you make that reward again, give it the name of this command or choose it in the trigger.");
                    break;
                case "StreamlootsCardCommandModel": settings["cardName"] = command.Name; break;
                case "CrowdControlEffectCommandModel": settings["effectName"] = command.Fields.Text("EffectID")!; break;
                case "WebhookCommandModel":
                    settings["hookName"] = "Imported-" + trigger.Id.ToString("N");
                    item.KeepOff($"Create a custom webhook named {settings["hookName"]} and use its new address.");
                    filter.BodyFields = [];
                    foreach (var param in command.Fields.List("JSONParameters"))
                    {
                        var source = param.Fields.Text("JSONParameterName");
                        var name = SetTextStep.NameOf(param.Fields.Text("SpecialIdentifierName"));
                        if (string.IsNullOrWhiteSpace(source) || name.Length == 0) item.KeepOff("Check the webhook field names.");
                        else filter.BodyFields[name] = source;
                    }
                    break;
                case "EventCommandModel":
                    if (number == 270) trigger.AlwaysRun = true;
                    if (number is 242 or 243 or 244) settings["powerUpType"] = number switch { 242 => "message_effect", 243 => "gigantify_an_emote", _ => "celebration" };
                    if (ImportedEventTexts.Plugin(number) is { } plugin) (settings["vendor"], settings["vendorEventType"]) = plugin;
                    if (number == 250) settings["minutes"] = ChatArgs.Invariant((int)Math.Clamp(builder.Source.Settings.Integer("TwitchUpcomingAdCommandTriggerAmount", 5), 1, 5));
                    if (number == 670) settings["status"] = "accepted";
                    if (number is 22 or 23 or 222 or 223 or 322 or 323 or 622 or 623) filter.GiftLimit = builder.Source.Settings.Integer("MassGiftedSubsFilterAmount", 1);
                    break;
            }
        }
    }

    internal static Guid? Rules(ActionDefinition action) =>
        Guid.TryParse(action.Triggers.FirstOrDefault(t => t.Type == CommandService.TriggeredEvent)?.Settings.GetValueOrDefault("command"), out var id) ? id : null;
}
