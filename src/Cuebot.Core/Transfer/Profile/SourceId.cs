using System.Globalization;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>The kinds of rows a source profile has.</summary>
public enum SourceSection
{
    Settings,
    Commands,
    Quotes,
    Viewers,

    /// <summary>Viewers known only from an imported list, who have not been seen yet.</summary>
    PendingViewers,
    Currencies,
    Inventories,
    StreamPasses,
    Counters,
    CommandGroups,
    CooldownGroups,
    StoreProducts,
    StorePurchases,
    OverlayPages,
    Widgets,

    /// <summary>Widgets in the form used before the present one.</summary>
    OldWidgets,
    HotKeys,

    /// <summary>Stream statistics: only counted.</summary>
    Statistics,
}

/// <summary>
/// The stable id of one source row inside its profile (<see cref="SourceProfileInfo.Id"/>): the same on every read of the
/// same profile. Items inside another item add their place, as <c>command/a0/c2</c>. The key can be a name the streamer
/// typed, so <see cref="ToString"/> leaves it out.
/// </summary>
public readonly record struct SourceId(SourceSection Section, string Key)
{
    internal static SourceId Of(SourceSection section, Guid id) => new(section, id.ToString("D"));

    internal SourceId Inside(string part, int index) => this with { Key = string.Create(CultureInfo.InvariantCulture, $"{Key}/{part}{index}") };

    public override string ToString() => Section.ToString();
}
