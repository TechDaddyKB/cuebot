using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What the translators need to know about a text before it is stored.</summary>
internal static class StepTexts
{
    public const string Yes = "true", No = "false";

    /// <summary>Holds nothing that is filled in later, so it can be judged now.</summary>
    public static bool IsFixed(string text) => text.AsSpan().IndexOfAny('$', '%', '~') < 0;

    public static bool TryNumber(string text, out decimal number) =>
        decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out number);

    public static string Text(decimal number) => number.ToString("0.############", CultureInfo.InvariantCulture);
}

/// <summary>A chat message, as the bot or as the streamer, or a whisper.</summary>
internal sealed class ChatStep : ISourceStepTranslator
{
    private static readonly (string Platform, string Type, (string, string)[] AsStreamer)[] Platforms =
    [
        ("Twitch", "twitch.sendMessage", [("sendAs", "Broadcaster")]),
        ("YouTube", "youtube.sendMessage", [("useBot", StepTexts.No)]),
        ("Kick", "kick.sendMessage", [("useBot", StepTexts.No)]),
    ];

    public IReadOnlyCollection<string> Kinds { get; } = ["ChatActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var message = context.Text(step.Fields.Text("ChatText"));
        if (string.IsNullOrWhiteSpace(message)) return StepTranslation.Nothing("The message is empty.");
        if (step.Fields.Flag("IsWhisper"))
        {
            var user = context.Text(step.Fields.Text("WhisperUserName"));
            context.Item.Note("Whispers are sent on Twitch only.");
            return StepTranslation.Of(context.Make("twitch.sendWhisper", ("user", user.Length > 0 ? user : "%userName%"), ("message", message)));
        }
        if (!step.Fields.Flag("SendAsStreamer")) return StepTranslation.Of(Everywhere(context, message));

        var choose = context.Make(SwitchSubAction.Id, ("input", "%platform%"), ("cases", string.Join('\n', Platforms.Select(p => p.Platform))));
        foreach (var (platform, type, sender) in Platforms) choose.Branches[platform] = [context.Make(type, [("message", message), .. sender])];
        choose.Branches[SwitchSubAction.Default] = [Everywhere(context, message)];
        return StepTranslation.Of(choose);
    }

    private static SubActionDefinition Everywhere(SourceStepContext context, string message) =>
        context.Make("chat.send", ("platform", ChatHub.AllPlatforms), ("message", message), ("sameAsTrigger", StepTexts.Yes));
}

/// <summary>Waits: seconds become milliseconds.</summary>
internal sealed class WaitStep : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["WaitActionModel"];

    private static string AmountOf(SourceFields fields) =>
        fields.Text("Amount") ?? (fields["Amount"]?.Number is { } saved ? saved.ToString(CultureInfo.InvariantCulture) : "");

    internal static string? Problem(SourceStep step)
    {
        var amount = AmountOf(step.Fields);
        if (string.IsNullOrWhiteSpace(amount)) return null; // it never waited
        if (StepTexts.TryNumber(amount, out var seconds)) return seconds > int.MaxValue / 1000 ? "This wait is longer than Cuebot can wait." : null;
        return !StepTexts.IsFixed(amount) || amount.All(c => char.IsAsciiDigit(c) || " .+-*/()".Contains(c)) ? null : "Its time is not a number.";
    }

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var amount = context.Text(AmountOf(step.Fields));
        if (string.IsNullOrWhiteSpace(amount)) return StepTranslation.Nothing("It has no time.");
        string milliseconds;
        if (StepTexts.TryNumber(amount, out var seconds))
        {
            if (seconds <= 0) return StepTranslation.Nothing("Its time is 0.");
            milliseconds = decimal.Round(seconds * 1000).ToString("0", CultureInfo.InvariantCulture);
        }
        else milliseconds = $"$math(round(({amount})*1000))$";
        return StepTranslation.Of(context.Make("core.delay", ("milliseconds", milliseconds)));
    }
}

/// <summary>Steps that hold others: a group, a random pick, a repeat.</summary>
internal sealed class ContainerSteps : ISourceStepTranslator
{
    private const int MostRounds = 10000;

    public IReadOnlyCollection<string> Kinds { get; } = ["GroupActionModel", "RandomActionModel", "RepeatActionModel"];

    internal static string? Problem(SourceStep step)
    {
        if (step.Kind == "GroupActionModel") return null;
        var amount = (step.Fields.Text("Amount") ?? "").Trim();
        if (!amount.Contains('$'))
        {
            if (!int.TryParse(amount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number <= 0) return "How many times it runs is not a whole number.";
            if (number > MostRounds) return $"It runs more than {MostRounds.ToString("N0", CultureInfo.InvariantCulture)} times.";
            if (number == 1) return null;
        }
        return step.Kind == "RandomActionModel" && step.Fields.Flag("NoDuplicates") ? "Cuebot cannot pick several different steps at random yet." : null;
    }

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        if (step.Kind == "GroupActionModel") return StepTranslation.Of(Group(step, context, null));
        var amount = context.Text(step.Fields.Text("Amount")).Trim();
        var random = step.Kind == "RandomActionModel";
        int? times = null;
        if (StepTexts.IsFixed(amount))
        {
            times = int.Parse(amount, NumberStyles.Integer, CultureInfo.InvariantCulture); // see Problem
        }
        if (!random) return Repeat(times, amount, context, () => context.Steps(step.Children));

        var (once, remember) = (step.Fields.Flag("NoDuplicates"), step.Fields.Flag("PersistNoDuplicates"));
        if (times == 1) return StepTranslation.Of(Group(step, context, once && remember));
        return Repeat(times, amount, context, () => [Group(step, context, false)]);
    }

    /// <param name="noRepeat">Null for a plain group; otherwise one step at random, and whether each has its turn first.</param>
    private static SubActionDefinition Group(SourceStep step, SourceStepContext context, bool? noRepeat)
    {
        var name = string.IsNullOrWhiteSpace(step.Name) ? noRepeat is null ? "Group" : "Random" : Reports.MoveTexts.Line(step.Name);
        var group = context.Make(GroupSubAction.Id, ("name", name));
        if (noRepeat is { } each)
        {
            group.Parameters["random"] = StepTexts.Yes;
            if (each) group.Parameters["noRepeat"] = StepTexts.Yes;
        }
        group.Branches[GroupSubAction.Steps] = context.Steps(step.Children);
        return group;
    }

    /// <summary>The number is read once, before the first round, as in the other bot; a text that is no number runs nothing.</summary>
    private static StepTranslation Repeat(int? times, string amount, SourceStepContext context, Func<List<SubActionDefinition>> body)
    {
        if (times is { } fixedTimes) return StepTranslation.Of(Loop(fixedTimes.ToString(CultureInfo.InvariantCulture)));
        var name = context.OwnVariable("repeat");
        var check = context.Make("core.if", ("left", $"%{name}%"), ("operator", "between"), ("right", $"1..{MostRounds.ToString(CultureInfo.InvariantCulture)}"));
        check.Branches[IfSubAction.True] = [Loop($"%{name}%")];
        return StepTranslation.Of(context.Make("core.setArgument", ("name", name), ("value", amount)), check);

        SubActionDefinition Loop(string right)
        {
            var loop = context.Make(WhileSubAction.Id, ("left", $"%{WhileSubAction.IterationArg}%"), ("operator", "less than"), ("right", right), ("maxIterations", MostRounds.ToString(CultureInfo.InvariantCulture)));
            loop.Branches[WhileSubAction.Body] = body();
            return loop;
        }
    }
}

/// <summary>Counters live on as global variables.</summary>
internal sealed class CounterStep : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["CounterActionModel"];

    /// <summary>The step adds or sets a fraction that is written in it.</summary>
    internal static bool Fraction(SourceStep step) => step.Fields.Choice("ActionType")?.Number is 0 or 2
        && StepTexts.TryNumber(step.Fields.Text("Amount") ?? step.Fields["Amount"]?.Number?.ToString(CultureInfo.InvariantCulture) ?? "", out var number) && number != decimal.Truncate(number);

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var name = step.Fields.Text("CounterName") ?? "";
        if (name.Length == 0 || !context.Builder.Counters.ContainsKey(name)) return StepTranslation.Nothing("Its counter no longer exists.");
        if (context.Variable(name, out var problem) is not { } variable) return StepTranslation.NotYet(problem);

        var mode = step.Fields.Choice("ActionType")?.Number;
        if (mode == 1) return Set("Value", "0");
        if (mode is not (0 or 2)) return StepTranslation.NotYet("Cuebot does not know what it does to the counter.");
        var amount = context.Text(step.Fields.Text("Amount") ?? (step.Fields["Amount"]?.Number is { } saved ? saved.ToString(CultureInfo.InvariantCulture) : "")).Trim();
        if (StepTexts.TryNumber(amount, out var number))
        {
            amount = number.ToString("0.############################", CultureInfo.InvariantCulture);
        }
        else if (StepTexts.IsFixed(amount)) return StepTranslation.Nothing("Its amount is not a number.");
        return Set(mode == 0 ? "Increment" : "Value", amount);

        StepTranslation Set(string how, string value) =>
            StepTranslation.Of(context.Make("core.setGlobal", ("name", variable), ("mode", how), ("value", value), ("persisted", StepTexts.Yes), ("autoType", StepTexts.Yes)));
    }
}

/// <summary>A text code of the streamer's own: a variable of this action, or one for all actions until Cuebot closes.</summary>
internal sealed class SetTextStep : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["SpecialIdentifierActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var name = NameOf(step.Fields.Text("SpecialIdentifierName"));
        if (name.Length == 0) return StepTranslation.Nothing("It has no name.");
        var value = context.Text(step.Fields.Text("ReplacementText"));
        if (step.Fields.Flag("ShouldProcessMath") && value.Trim().Length > 0) value = $"$math({value.Trim()})$";
        if (!step.Fields.Flag("MakeGloballyUsable")) return StepTranslation.Of(context.Make("core.setArgument", ("name", name), ("value", value)));
        var variable = context.Builder.SharedVariables[name];
        if (variable != name) context.Item.Note($"The shared variable {name} is called {variable} in Cuebot.");
        return StepTranslation.Of(context.Make("core.setGlobal", ("name", variable), ("mode", "Value"), ("value", value), ("persisted", StepTexts.No), ("storeIn", name)));
    }

    /// <summary>Only letters and digits count in the other bot.</summary>
    public static string NameOf(string? name) => string.Concat((name ?? "").Where(char.IsLetterOrDigit));
}
