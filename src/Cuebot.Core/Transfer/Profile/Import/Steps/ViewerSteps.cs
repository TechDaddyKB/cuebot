using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Points;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed class ViewerSteps(IImportLinks links) : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["ConsumablesActionModel", "ModerationActionModel", "UserLookupActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context) => step.Kind switch
    {
        "ModerationActionModel" => Moderate(step.Fields, context),
        "UserLookupActionModel" => Lookup(step.Fields, context),
        _ => Points(step.Fields, context),
    };

    internal static string? Problem(SourceStep step)
    {
        var f = step.Fields;
        var mode = f.Integer("ActionType", -1);
        if (step.Kind == "ModerationActionModel") return mode is not (>= 0 and <= 8 or 11) ? "Cuebot cannot switch chat on or off this way." : null;
        if (mode is 6 or 7) return null;
        if (mode is < 0 or > 7) return "Cuebot does not know this points change.";
        var amount = (f.Text("Amount") ?? "").Trim();
        if (amount.Length == 0 || StepTexts.TryNumber(amount, out var number) && number is < 0 or > long.MaxValue) return "Check the number of points. It must be zero or more.";
        if (mode != 1 && f.Flag("DeductFromUser") && (mode != 2 || f.Flag("UsersMustBePresent", true) && !string.IsNullOrWhiteSpace(f.Text("Username"))))
            return "This step charges one viewer and changes other balances. Cuebot cannot check all recipients before charging.";
        return mode is 3 or 5 && Role(f) is null ? "Cuebot cannot limit this change to the selected role." : null;
    }

    private static string? Role(SourceFields fields) => fields.Integer("UserRoleToApplyTo", 100) switch
    {
        100 => "Anyone", 500 or 501 => "VIPs", 600 or 601 => "Subscribers", 800 => "Moderators", _ => null,
    };

    /// <summary>Whether a step about points names a currency that has a place in Cuebot.</summary>
    internal static string? LinkProblem(SourceFields fields, SourceProfile profile, IImportLinks links) =>
        fields.Id("CurrencyID") is { } id && profile.Currencies.FirstOrDefault(c => c.OwnId == id) is { } source && links.Currency(source) is not null ? null
            : "Link this currency before moving its points steps. No other points will be used.";

    private StepTranslation Points(SourceFields fields, SourceStepContext context)
    {
        if (LinkProblem(fields, context.Builder.Source, links) is { } why)
        {
            context.Item.KeepOff(why);
            return StepTranslation.NotYet(why);
        }
        var currency = links.Currency(context.Builder.Source.Currencies.First(c => c.OwnId == fields.Id("CurrencyID")))!;
        var mode = fields.Integer("ActionType", -1);
        if (mode == 6) return StepTranslation.Of(context.Make("points.resetAll", ("currency", currency)));
        if (mode == 7) return StepTranslation.Of(context.Make("points.resetUser", ("currency", currency)));
        var amount = context.Text(fields.Text("Amount")).Trim();
        var dynamicAmount = !StepTexts.TryNumber(amount, out var number);
        if (!dynamicAmount) amount = StepTexts.Text(decimal.Floor(number));
        var variable = context.OwnVariable("pointAmount");
        var value = dynamicAmount ? $"%{variable}%" : amount;
                SubActionDefinition change;
        switch (mode)
        {
            case 0: change = context.Make("points.add", ("amount", value), ("currency", currency)); break;
            case 1:
                change = context.Make("points.spend", ("amount", value), ("currency", currency));
                change.Branches[SpendPointsSubAction.NotEnough] = [context.Make("chat.send", ("sameAsTrigger", "true"), ("message", "You don’t have enough points."))];
                break;
            case 2 or 4:
                var name = context.Text(fields.Text("Username"));
                // Without a name it was the viewer the command is about, or else the one who used it. Nobody asked if they are here.
                var present = !string.IsNullOrWhiteSpace(name) && fields.Flag("UsersMustBePresent", true);
                if (string.IsNullOrWhiteSpace(name)) name = context.Text("$targetusername");
                change = fields.Flag("DeductFromUser") ? context.Make("points.transfer", ("toUserName", name), ("amount", value), ("currency", currency))
                    : context.Make(mode == 2 ? "points.add" : "points.remove", ("userName", name), ("amount", value),
                        ("onlyIfPresent", LocalReview.Flag(present)), ("currency", currency));
                break;
            case 3 or 5:
                change = context.Make("points.changeMany", ("who", ChangePointsForManySubAction.Present), ("role", Role(fields)!), ("currency", currency),
                    ("change", mode == 3 ? "Add" : "Remove"), ("amount", value), ("applyMultipliers", "false"));
                break;
            default: return StepTranslation.NotYet("Cuebot does not know this points change.");
        }
        if (!dynamicAmount) return StepTranslation.Of(change);
        context.UseResolver();
        var check = context.Make("core.if", ("left", value), ("operator", "at least"), ("right", "0"));
        check.Branches[IfSubAction.True] = [change];
        return StepTranslation.Of(context.Make("core.setArgument", ("name", variable), ("value", $"$math(floor({amount}))$")), check);
    }

    private static StepTranslation Moderate(SourceFields fields, SourceStepContext context)
    {
        var mode = fields.Integer("ActionType", -1);
        if (mode == 2) return StepTranslation.Of(context.Make(ModerateSubAction.Id, ("action", ModerateSubAction.Clear)));
        if (mode == 11) return StepTranslation.Of(context.Make("automod.resetStrikes", ("who", "Everyone")));
        var user = context.Text(fields.Text("TargetUsername"));
        if (mode is 7 or 8)
        {
            var target = string.IsNullOrWhiteSpace(user) || user is "%user%" or "%userName%" or "%userId%" ? ("userId", "%userId%") : ("userName", user);
            return StepTranslation.Of(mode == 7
                ? context.Make("automod.addStrike", target, ("reason", context.Text(fields.Text("ModerationReason"))))
                : context.Make("automod.removeStrike", target, ("count", "1")));
        }
        if (string.IsNullOrWhiteSpace(user)) user = "%userId%";
        if (mode is 5 or 6)
        {
            var branch = context.Make(SwitchSubAction.Id, ("input", "%platform%"), ("cases", "Twitch\nYouTube"));
            foreach (var platform in new[] { "Twitch", "YouTube" })
                branch.Branches[platform] = [context.Make(platform.ToLowerInvariant() + (mode == 5 ? ".addModerator" : ".removeModerator"), ("user", user))];
            return StepTranslation.Of(branch);
        }
        var action = mode switch { 3 => ModerateSubAction.Ban, 4 => ModerateSubAction.Unban, _ => ModerateSubAction.Timeout };
        var change = context.Make(ModerateSubAction.Id, ("action", action), ("user", user), ("reason", context.Text(fields.Text("ModerationReason"))));
        if (mode is 0 or 1) change.Parameters["duration"] = mode == 1 ? "1" : context.Text(fields.Text("TimeoutAmount"));
        return StepTranslation.Of(change);
    }

    private static StepTranslation Lookup(SourceFields fields, SourceStepContext context)
    {
        var user = context.Text(fields.Text("UsernameOrID"));
        var platform = fields.Choice("Platform")?.Number;
        if (platform == ViewerAccounts.EveryPlatform)
        {
            var branch = context.Make(SwitchSubAction.Id, ("input", "%platform%"), ("cases", string.Join('\n', ViewerAccounts.Platforms.Values)));
            foreach (var (id, name) in ViewerAccounts.Platforms) branch.Branches[name] = On(id);
            return StepTranslation.Of(branch);
        }
        return platform is 2 or 3 or 7 ? StepTranslation.Of(On(platform.Value)) : StepTranslation.NotYet("Choose where to look up the viewer.");

        List<SubActionDefinition> On(long id)
        {
            if (id == 2) return [context.Make("twitch.getUserInfo", ("user", user))];
            var channel = id == 3;
            var key = channel ? "channelId" : "targetUserId";
            var found = context.Make("core.if", ("left", $"%{key}%"), ("operator", "not equals"), ("right", ""));
            found.Branches[IfSubAction.True] = channel
                ? [Set("targetUserId", "%channelId%"), Set("targetUserName", "%channelTitle%"), Set("targetUser", "%channelTitle%"),
                    Set("targetProfileImageUrl", "%channelProfileImageUrl%"), Set("targetFound", "True")]
                : [Set("targetProfileImageUrl", "%targetProfilePicture%"), Set("targetFound", "True")];
            return [Set("targetFound", "False"), Set(key, ""), context.Make(channel ? "youtube.getChannelInfo" : "kick.getUserInfo", ("user", user)), found];
        }
        SubActionDefinition Set(string key, string value) => context.Make("core.setArgument", ("name", key), ("value", value));
    }
}
