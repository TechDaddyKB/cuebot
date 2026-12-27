namespace Cuebot.Core.Transfer.Profile;

public sealed record SourceRank(string Name, long Amount)
{
    public override string ToString() => nameof(SourceRank);
}

/// <summary>Points, or a rank system when it has <see cref="Ranks"/>. Earning rules and resets are in the fields.</summary>
public sealed class SourceCurrency : SourceItem
{
    public Guid OwnId { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyList<SourceRank> Ranks { get; init; } = [];
    public bool IsRankSystem => Ranks.Count > 0;

    /// <summary>The word its text codes start with.</summary>
    public string Identifier => Fields.Text("SpecialIdentifier") ?? "";
    public bool IsPrimary => Fields.Flag("IsPrimary");
    public long AcquireAmount => Fields.Integer("AcquireAmount");

    /// <summary>Minutes between two payments.</summary>
    public long AcquireInterval => Fields.Integer("AcquireInterval");
    public long MaxAmount => Fields.Integer("MaxAmount", int.MaxValue);
    public SourceChoice? ResetInterval => Fields.Choice("ResetInterval");
    public DateTimeOffset? LastReset => Fields.Date("LastReset");
    public Guid? RankUpCommandId => Fields.Id("RankChangedCommandID");
    public Guid? RankDownCommandId => Fields.Id("RankDownCommandID");
}

public sealed class SourceInventoryItem : SourceItem
{
    public Guid OwnId { get; init; }
    public string Name { get; init; } = "";

    /// <summary>-1 where the inventory's own limit or no price applies.</summary>
    public long MaxAmount => Fields.Integer("MaxAmount");
    public long BuyAmount => Fields.Integer("BuyAmount");
    public long SellAmount => Fields.Integer("SellAmount");
}

public sealed class SourceInventory : SourceItem
{
    public Guid OwnId { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyList<SourceInventoryItem> Items { get; init; } = [];
    public string Identifier => Fields.Text("SpecialIdentifier") ?? "";
    public bool ShopEnabled => Fields.Flag("ShopEnabled");
    public bool TradeEnabled => Fields.Flag("TradeEnabled");
    public Guid? ShopCurrencyId => Fields.Id("ShopCurrencyID");
}

/// <summary>A pass viewers level up in by watching. Its rules are in the fields.</summary>
public sealed class SourceStreamPass : SourceItem
{
    public Guid OwnId { get; init; }
    public string Name { get; init; } = "";
    public long MaxLevel => Fields.Integer("MaxLevel");
    public long PointsForLevelUp => Fields.Integer("PointsForLevelUp");
}

/// <summary>Something viewers buy with points.</summary>
public sealed class SourceStoreProduct : SourceItem
{
    public Guid OwnId { get; init; }
    public string Name { get; init; } = "";
    public IReadOnlyList<SourceRequirement> Requirements { get; init; } = [];
    public Guid? CommandId => Fields.Id("CommandID");
}

public sealed class SourceStorePurchase : SourceItem
{
    public Guid? ViewerId => Fields.Id("UserID");
    public Guid? ProductId => Fields.Id("ProductID");
    public DateTimeOffset? At => Fields.Date("PurchaseDate");
    public SourceChoice? State => Fields.Choice("State");
}

public sealed class SourceCounter : SourceItem
{
    public string Name { get; init; } = "";

    /// <summary>Null when the saved number is not readable.</summary>
    public double? Amount { get; init; }
    public bool SaveToFile { get; init; }

    /// <summary>The other bot sets it to 0 each time it starts.</summary>
    public bool ResetOnStart { get; init; }
}

/// <summary>A named group of commands. Timers in a group with an interval take turns.</summary>
public sealed class SourceCommandGroup : SourceItem
{
    public string Name { get; init; } = "";

    /// <summary>Minutes; 0 when timers in it use the general interval.</summary>
    public long TimerInterval { get; init; }
}

/// <summary>A cooldown several commands share.</summary>
public sealed class SourceCooldownGroup : SourceItem
{
    public string Name { get; init; } = "";
    public long Seconds { get; init; }
}

/// <summary>What is known about the day a quote was made.</summary>
public enum SourceDateStatus
{
    /// <summary>No date was saved.</summary>
    None,

    /// <summary>Day and month are certain, from this date itself or from the other quotes of the profile.</summary>
    Certain,

    /// <summary>Could be day-month or month-day: ask once, then use <see cref="SourceQuoteDates.Read"/>.</summary>
    Unclear,
    Unreadable,
}

public sealed class SourceQuote : SourceItem
{
    /// <summary>The number viewers use. Gaps are normal.</summary>
    public long Number { get; init; }
    public string Text { get; init; } = "";
    public string? Game { get; init; }

    /// <summary>Set only when <see cref="DateStatus"/> is <see cref="SourceDateStatus.Certain"/>.</summary>
    public DateTimeOffset? Date { get; init; }
    public SourceDateStatus DateStatus { get; init; }

    /// <summary>The date as it was saved, in the regional format of the streamer's PC.</summary>
    public string? DateText { get; init; }
}

/// <summary>A page in the streaming program that shows overlays. The all-zero id is a real page: the default one.</summary>
public sealed class SourceOverlayPage : SourceItem
{
    public Guid OwnId { get; init; }
    public string Name { get; init; } = "";
}

public sealed class SourceWidget : SourceItem
{
    public const string Unknown = "Unknown";

    public Guid? OwnId { get; init; }
    public string Name { get; init; } = "";
    public bool Enabled { get; init; }
    public long RefreshSeconds { get; init; }
    public Guid? PageId { get; init; }

    /// <summary>The saved type name, such as <c>OverlayGoalV3Model</c>, or <see cref="Unknown"/>.</summary>
    public required string Kind { get; init; }
    public SourceChoice? Type { get; init; }

    /// <summary>
    /// SHA-256 (hex) of its saved HTML, CSS and JavaScript before cleaning, with line ends as LF. Compare them with known
    /// standard code to tell a widget the streamer changed from one they did not.
    /// </summary>
    public IReadOnlyDictionary<string, string> CodeHashes { get; init; } = new Dictionary<string, string>();
    public bool IsKnown => Kind != Unknown;
}

public sealed class SourceHotKey : SourceItem
{
    public Guid? CommandId => Fields.Id("CommandID");
}
