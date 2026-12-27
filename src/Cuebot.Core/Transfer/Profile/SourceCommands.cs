namespace Cuebot.Core.Transfer.Profile;

/// <summary>Content the streamer has to look at before Cuebot may ever use it. It is kept, cleaned, and marked.</summary>
[Flags]
public enum SourceRisk
{
    None = 0,
    Script = 1,
    Program = 2,
    File = 4,

    /// <summary>Presses keys or moves the mouse.</summary>
    Input = 8,
    WebRequest = 16,

    /// <summary>HTML, CSS or JavaScript for an overlay.</summary>
    PageCode = 32,

    /// <summary>Talks to a device on a serial port.</summary>
    Device = 64,
}

/// <summary>Base of everything read from a source profile. Its text never shows what the item holds.</summary>
public abstract class SourceItem
{
    public required SourceId Id { get; init; }

    /// <summary>
    /// The item's saved fields under their original names, cleaned. For commands and steps, what has a property of its own
    /// (id, name, steps and so on) is only there.
    /// </summary>
    public SourceFields Fields { get; init; } = SourceFields.Empty;

    public sealed override string ToString() => $"{GetType().Name} ({Id})";
}

/// <summary>A condition on a command: who may run it, how often, what it costs.</summary>
public sealed class SourceRequirement : SourceItem
{
    public const string Unknown = "Unknown";

    /// <summary>The saved type name, such as <c>CooldownRequirementModel</c>, or <see cref="Unknown"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>False: never treat the command as unrestricted, because this condition could not be read.</summary>
    public bool IsKnown => Kind != Unknown;
}

/// <summary>One step of a command. Steps that hold others (groups, conditions, loops) have <see cref="Children"/>.</summary>
public sealed class SourceStep : SourceItem
{
    public const string Unknown = "Unknown";

    /// <summary>The id saved with the step. It can repeat (copied steps), so refer to steps by <see cref="SourceItem.Id"/>.</summary>
    public Guid? OwnId { get; init; }

    /// <summary>The saved type name, such as <c>ChatActionModel</c>, or <see cref="Unknown"/>. It decides, not <see cref="Type"/>.</summary>
    public required string Kind { get; init; }
    public SourceChoice? Type { get; init; }
    public string Name { get; init; } = "";
    public bool Enabled { get; init; }
    public IReadOnlyList<SourceStep> Children { get; init; } = [];

    /// <summary>What to review in this step itself, without its children.</summary>
    public SourceRisk Risk { get; init; }
    public bool IsKnown => Kind != Unknown;

    /// <summary>This step and every step inside it, in order. Commands inside overlay or game data are not included.</summary>
    public IEnumerable<SourceStep> All() => Children.SelectMany(c => c.All()).Prepend(this);
}

/// <summary>
/// A command of any kind: chat, event, timer, action group, game, webhook, reward and so on. <see cref="Kind"/> tells which;
/// what only some kinds have is in the nullable properties and in <see cref="SourceItem.Fields"/>.
/// </summary>
public sealed class SourceCommand : SourceItem
{
    public const string Unknown = "Unknown";

    /// <summary>The id other items use for this command. Webhook commands get a new one, here and in every reference.</summary>
    public Guid? OwnId { get; init; }

    /// <summary>The saved type name, such as <c>ChatCommandModel</c>, or <see cref="Unknown"/>.</summary>
    public required string Kind { get; init; }
    public SourceChoice? Type { get; init; }
    public string Name { get; init; } = "";
    public bool Enabled { get; init; }
    public bool Unlocked { get; init; }

    /// <summary>Belongs to another item (a handler) rather than to the command list.</summary>
    public bool Embedded { get; init; }
    public string? Group { get; init; }
    public IReadOnlyList<string> Triggers { get; init; } = [];
    public IReadOnlyList<SourceRequirement> Requirements { get; init; } = [];
    public IReadOnlyList<SourceStep> Steps { get; init; } = [];
    public bool IsKnown => Kind != Unknown;
    public bool IsWebhook => Kind == "WebhookCommandModel";
    public bool IsGame => GameType is not null;

    /// <summary>Which event starts it (event commands).</summary>
    public SourceChoice? EventType => Fields.Choice("EventType");
    public SourceChoice? GameType => Fields.Choice("GameType");

    /// <summary>The platform a timer or similar is limited to.</summary>
    public SourceChoice? Platform => Fields.Choice("Platform");
    public bool NeedsExclamation => Fields.Flag("IncludeExclamation");
    public bool Wildcards => Fields.Flag("Wildcards");

    /// <summary>The channel point reward that starts it: the platform's own id, as text.</summary>
    public string? RewardId => Fields.Text("ChannelPointRewardID");

    /// <summary>The viewer a personal command belongs to.</summary>
    public Guid? ViewerId => Fields.Id("UserID");

    /// <summary>The commands kept inside this one, such as the answers of a game, in stored order.</summary>
    public IEnumerable<SourceCommand> Inner() => InnerOf(Fields);

    /// <summary>Every step of this command and of the commands inside it, nested ones included.</summary>
    public IEnumerable<SourceStep> AllSteps() => Steps.SelectMany(s => s.All()).Concat(Inner().SelectMany(c => c.AllSteps()));

    /// <summary>What to review in the whole command.</summary>
    public SourceRisk Risk => AllSteps().Aggregate(SourceRisk.None, (all, s) => all | s.Risk);

    /// <summary>A part (type, condition or step) this reader does not know: the command must not run as if it were complete.</summary>
    public bool HasUnknownParts => !IsKnown || Requirements.Any(r => !r.IsKnown) || Steps.SelectMany(s => s.All()).Any(s => !s.IsKnown) || Inner().Any(c => c.HasUnknownParts);

    private static IEnumerable<SourceCommand> InnerOf(IEnumerable<KeyValuePair<string, SourceValue>> fields) => fields.SelectMany(f => InnerOf(f.Value));

    private static IEnumerable<SourceCommand> InnerOf(SourceValue value) => value.Kind switch
    {
        SourceValueKind.Command => [value.Command!],
        SourceValueKind.List => value.Items.SelectMany(InnerOf),
        SourceValueKind.Map => InnerOf(value.Fields),
        _ => [],
    };
}
