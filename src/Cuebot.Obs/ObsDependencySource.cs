using Cuebot.Core.Transfer;

namespace Cuebot.Obs;

/// <summary>
/// Whether the scenes, sources and other OBS things an import names exist, from the lists a connection already keeps.
/// Sends nothing to OBS. While OBS is not connected the answer is "unknown", never "missing": those lists are then from
/// before, or empty.
/// </summary>
internal sealed class ObsDependencySource(ObsService obs) : IImportDependencySource
{
    public IReadOnlyCollection<DependencyKind> Kinds { get; } =
    [
        DependencyKind.ObsConnection, DependencyKind.ObsScene, DependencyKind.ObsSource, DependencyKind.ObsInput, DependencyKind.ObsTransition,
        DependencyKind.ObsProfile, DependencyKind.ObsSceneCollection, DependencyKind.ObsFile, DependencyKind.StreamlabsScene, DependencyKind.StreamlabsSource,
    ];

    public DependencyAnswer Check(DependencyQuery query)
    {
        if (query.Kind == DependencyKind.ObsConnection)
            return DependencyAnswer.Of(query.Value, obs.ConnectionNames.ToArray(), StringComparer.OrdinalIgnoreCase, "Add it on Apps > Stream apps, or pick one you have.");
        if (query.Kind is DependencyKind.StreamlabsScene or DependencyKind.StreamlabsSource) return Streamlabs(query);

        var connections = Connections(query);
        if (connections.Count == 0) return DependencyAnswer.Unknown($"There is no OBS connection named '{query.Connection}'.");
        if (query.Kind == DependencyKind.ObsFile)
            return connections[0].Settings.Host.Trim().ToLowerInvariant() is "localhost" or "127.0.0.1" or "::1" or "[::1]"
                ? ImportFiles.Check(query.Value, folder: false)
                : DependencyAnswer.Unknown("OBS runs on another computer.");
        if (query.Canvas.Length > 0) return DependencyAnswer.Unknown("It is on another canvas, which Cuebot does not check.");

        var comparer = query.OnlyTriggers ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var current = connections.Where(c => c.HasCurrentLists).ToList();
        var names = current.SelectMany(c => Names(c, query.Kind)).Distinct(StringComparer.Ordinal).ToList();
        if (names.Contains(query.Value, comparer)) return new(DependencyState.Present, names);
        return current.Count < connections.Count
            ? new(DependencyState.Unknown, names, "OBS is not connected, so Cuebot cannot look.")
            : new(DependencyState.Missing, names);
    }

    /// <summary>A step without a connection uses the default one; a trigger without one hears all of them.</summary>
    private IReadOnlyList<ObsConnection> Connections(DependencyQuery query) =>
        query.Connection.Length > 0 ? obs.Connections.Where(c => string.Equals(c.Name, query.Connection, StringComparison.OrdinalIgnoreCase)).ToList()
        : query.OnlyTriggers ? obs.Connections
        : [obs.Default];

    private static IEnumerable<string> Names(ObsConnection c, DependencyKind kind) => kind switch
    {
        DependencyKind.ObsScene => c.Scenes,
        DependencyKind.ObsSource => c.Inputs.Concat(c.Scenes).Concat(c.Groups),
        DependencyKind.ObsInput => c.Inputs,
        DependencyKind.ObsTransition => c.Transitions,
        DependencyKind.ObsProfile => c.Profiles,
        _ => c.SceneCollections,
    };

    private DependencyAnswer Streamlabs(DependencyQuery query)
    {
        // Without scenes the lists are not in yet: there is always one.
        if (obs.StreamlabsDesktop is not { IsConnected: true } slobs || slobs.Scenes.Count == 0)
            return DependencyAnswer.Unknown("Streamlabs Desktop is not connected, so Cuebot cannot look.");
        IReadOnlyList<string> names = query.Kind == DependencyKind.StreamlabsScene
            ? slobs.SceneNames
            : slobs.SourceNames.Concat(slobs.Scenes.SelectMany(s => s.Items).Select(i => i.Name)).Distinct(StringComparer.Ordinal).ToList();
        return DependencyAnswer.Of(query.Value, names, StringComparer.Ordinal);
    }
}
