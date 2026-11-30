using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;

namespace Cuebot.App;

/// <summary>Starter actions created on first launch so the editor isn't empty.</summary>
public static class SampleProfile
{
    public const string Group = "Examples";

    public static void Seed(BotProfile profile)
    {
        profile.Actions.Add(HelloCommand());
        profile.Actions.Add(FollowThanks());
        profile.Actions.Add(CheerReaction());
    }

    /// <summary>It is one of the examples, exactly as it was made: not changed, and not switched on or off.</summary>
    public static bool IsUntouched(ActionDefinition action) => action.Group == Group && Seeds.Value.Contains(Fingerprint(action));

    private static readonly Lazy<HashSet<string>> Seeds = new(() => [Fingerprint(HelloCommand()), Fingerprint(FollowThanks()), Fingerprint(CheerReaction())]);

    /// <summary>The action without what says nothing about it: ids, and where its boxes are in the flowchart.</summary>
    private static string Fingerprint(ActionDefinition action)
    {
        var json = JsonSerializer.SerializeToNode(action)!;
        Strip(json);
        return json.ToJsonString();

        static void Strip(JsonNode? node)
        {
            if (node is JsonArray list)
            {
                foreach (var item in list) Strip(item);
            }
            else if (node is JsonObject values)
            {
                values.Remove(nameof(ActionDefinition.Id));
                values.Remove(nameof(ActionDefinition.Layout));
                foreach (var (_, value) in values) Strip(value);
            }
        }
    }

    private static ActionDefinition HelloCommand() => new()
    {
        Name = "!hello",
        Group = Group,
        Enabled = false,   // the setup checklist makes a !hello command of the streamer's own; two would answer twice
        Triggers = [new TriggerDefinition { Type = "twitch.command", Settings = { ["command"] = "!hello" } }],
        SubActions =
        [
            new SubActionDefinition { Type = "twitch.sendMessage", Parameters = { ["message"] = "Hello %user%, welcome in!" } },
        ],
    };

    private static ActionDefinition FollowThanks() => new()
    {
        Name = "Thank new followers",
        Group = Group,
        Triggers = [new TriggerDefinition { Type = "twitch.follow" }],
        SubActions =
        [
            new SubActionDefinition { Type = "twitch.sendMessage", Parameters = { ["message"] = "Thanks for the follow, %user%!" } },
            new SubActionDefinition { Type = "speech.speak", Parameters = { ["text"] = "%user% just followed" } },
        ],
    };

    private static ActionDefinition CheerReaction()
    {
        var big = new SubActionDefinition
        {
            Type = "core.if",
            Parameters = { ["left"] = "%bits%", ["operator"] = "greater than", ["right"] = "499" },
        };
        big.Branch(IfSubAction.True).Add(new SubActionDefinition
        {
            Type = "obs.setScene", Parameters = { ["scene"] = "Celebration" },
        });
        big.Branch(IfSubAction.True).Add(new SubActionDefinition
        {
            Type = "core.delay", Parameters = { ["milliseconds"] = "5000" },
        });
        big.Branch(IfSubAction.False).Add(new SubActionDefinition
        {
            Type = "speech.speak", Parameters = { ["text"] = "%user% cheered %bits% bits" },
        });
        return new ActionDefinition
        {
            Name = "Cheer reaction",
            Group = Group,
            Enabled = false,
            Triggers = [new TriggerDefinition { Type = "twitch.cheer" }],
            SubActions =
            [
                big,
                new SubActionDefinition { Type = "twitch.sendMessage", Parameters = { ["message"] = "Thank you for the %bits% bits, %user%!" } },
            ],
        };
    }
}
