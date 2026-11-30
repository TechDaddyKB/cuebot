using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cuebot.Core.Status;

/// <summary>How far a part of Cuebot was tried with the real app, device or service.</summary>
public enum Maturity
{
    /// <summary>Tried with the real thing. The app shows nothing for these.</summary>
    Tested,

    /// <summary>Tried with the real thing, but only some of it.</summary>
    Partly,

    /// <summary>Only Cuebot's own tests checked it, with a pretend copy of the other side.</summary>
    Untested,

    /// <summary>It relies on something undocumented or unofficial, or a real try could not confirm it. It may not work.</summary>
    Experimental,
}

/// <summary>One integration, or a capability of one that has its own status ("rumble.writing").</summary>
public sealed record IntegrationStatus
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required Maturity Maturity { get; init; }

    /// <summary>Where it is in the app: a page title, or "page > sub-page". Empty when it is only a trigger, a sub-action or part of its parent.</summary>
    public IReadOnlyList<string> Pages { get; init; } = [];

    /// <summary>Trigger and sub-action type ids it covers; one ending in a dot covers every type starting with it.</summary>
    public IReadOnlyList<string> Types { get; init; } = [];

    /// <summary>Speech engine ids.</summary>
    public IReadOnlyList<string> Engines { get; init; } = [];

    /// <summary>Assistant provider ids.</summary>
    public IReadOnlyList<string> Providers { get; init; } = [];

    /// <summary>The systems ("windows", "linux", "macos") Cuebot must run on for this status to apply; empty: all.</summary>
    public IReadOnlyList<string> Platforms { get; init; } = [];

    /// <summary>What a badge beside something bigger is about ("newer extras").</summary>
    public string? Scope { get; init; }

    /// <summary>When it was last tried with the real thing, when a file in the repository (<see cref="Evidence"/>) records that.</summary>
    public DateOnly? LastVerified { get; init; }

    public string? Evidence { get; init; }

    /// <summary>One or two plain sentences, for the badge's tooltip.</summary>
    public string Note { get; init; } = "";

    public IReadOnlyList<IntegrationStatus> Capabilities { get; init; } = [];

    public bool AppliesTo(string platform) => Platforms.Count == 0 || Platforms.Contains(platform);
}

/// <summary>Something in the app without a recorded status, and why.</summary>
public sealed record MissingStatus
{
    public required string Engine { get; init; }
    public required string Reason { get; init; }
}

/// <summary>
/// <c>integrations-status.json</c> (embedded), the one list of what was tried with the real thing. The app's badges read
/// it here; the docs build reads the same file (website/hooks/integrations_status.py) for the tables on the
/// "What's experimental" page. See docs/WRITING_HELP.md.
/// </summary>
public static class IntegrationStatuses
{
    private sealed record StatusFile
    {
        public required string DocsPage { get; init; }
        public required IReadOnlyList<IntegrationStatus> Integrations { get; init; }
        public IReadOnlyList<MissingStatus> NoStatus { get; init; } = [];
    }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private static readonly StatusFile File = Load();

    /// <summary>Every integration, without the capabilities.</summary>
    public static IReadOnlyList<IntegrationStatus> Integrations => File.Integrations;

    /// <summary>Every integration and capability.</summary>
    public static IReadOnlyList<IntegrationStatus> All { get; } =
        File.Integrations.SelectMany(i => i.Capabilities.Prepend(i)).ToArray();

    public static IReadOnlyList<MissingStatus> NoStatus => File.NoStatus;

    /// <summary>The "What's experimental" page of the documentation site.</summary>
    public static string DocsPage => File.DocsPage;

    private static readonly FrozenDictionary<string, IntegrationStatus> ById = All.ToFrozenDictionary(s => s.Id, StringComparer.Ordinal);

    private static readonly (string Type, IntegrationStatus Status)[] ByType =
        All.SelectMany(s => s.Types.Select(t => (t, s))).OrderByDescending(t => t.t.Length).ToArray();

    /// <summary>"windows", "linux" or "macos".</summary>
    public static string CurrentPlatform { get; } =
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    public static IntegrationStatus? Find(string? id) => id is null ? null : ById.GetValueOrDefault(id);

    /// <summary>
    /// The status to show for an id on this system: a capability for this system ("now-playing.windows") stands in for
    /// its parent, and a status for another system gives nothing.
    /// </summary>
    public static IntegrationStatus? FindHere(string? id, string? platform = null)
    {
        platform ??= CurrentPlatform;
        if (Find(id) is not { } status || !status.AppliesTo(platform)) return null;
        // A capability with a scope is an extra beside its parent (OpenDeck beside Stream Deck), so it never stands in.
        return status.Capabilities.FirstOrDefault(c => c.Scope is null && c.Platforms.Contains(platform)) ?? status;
    }

    /// <summary>The status of a trigger or sub-action type, the most exact entry first.</summary>
    public static IntegrationStatus? ForType(string typeId, string? platform = null)
    {
        foreach (var (type, status) in ByType)
        {
            // "elgato.cameraHub" is also the start of type ids with more parts.
            var prefix = type.EndsWith('.') ? type : type + ".";
            if (typeId == type || typeId.StartsWith(prefix, StringComparison.Ordinal)) return FindHere(status.Id, platform);
        }
        return null;
    }

    public static IntegrationStatus? ForEngine(string engineId) =>
        All.FirstOrDefault(s => s.Engines.Contains(engineId, StringComparer.OrdinalIgnoreCase));

    public static IntegrationStatus? ForProvider(string providerId) =>
        All.FirstOrDefault(s => s.Providers.Contains(providerId, StringComparer.OrdinalIgnoreCase));

    private static StatusFile Load()
    {
        using var stream = typeof(IntegrationStatuses).Assembly.GetManifestResourceStream("Cuebot.Core.Status.integrations-status.json")
            ?? throw new InvalidOperationException("integrations-status.json is not embedded");
        return JsonSerializer.Deserialize<StatusFile>(stream, Options) ?? throw new InvalidDataException("integrations-status.json is empty");
    }
}
