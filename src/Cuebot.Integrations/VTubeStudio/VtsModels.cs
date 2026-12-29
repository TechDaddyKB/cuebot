using System.Text.Json;
using Cuebot.Integrations.Common;

namespace Cuebot.Integrations.VTubeStudio;

/// <summary>ArtMeshes of the current model (ArtMeshListResponse).</summary>
public sealed record VtsArtMeshList(IReadOnlyList<string> Names, IReadOnlyList<string> Tags, IReadOnlyList<VtsArtMeshGroup> Groups)
{
    public static VtsArtMeshList Empty { get; } = new([], [], []);
}

/// <summary>An ArtMesh/layer group the user set up in VTube Studio (group names need not be unique, ids are).</summary>
public sealed record VtsArtMeshGroup(string Id, string Name, IReadOnlyList<string> ArtMeshNames);

/// <summary>Physics of the current model (GetCurrentModelPhysicsResponse).</summary>
public sealed record VtsPhysics(bool HasPhysics, bool SwitchedOn, int BaseStrength, int BaseWind, IReadOnlyList<VtsPhysicsGroup> Groups)
{
    public static VtsPhysics None { get; } = new(false, false, 0, 0, []);
}

public sealed record VtsPhysicsGroup(string Id, string Name, double StrengthMultiplier, double WindMultiplier)
{
    public string DisplayName => Name.Length > 0 ? Name : Id;
}

/// <summary>The visual effects (post-processing) state (PostProcessingListResponse / PostProcessingUpdateResponse).</summary>
public sealed record VtsVfxState(bool Supported, bool Active, bool PresetActive, string ActivePreset, int ActiveEffectCount);

/// <summary>One effect setting as VTube Studio reported it, with its value as the text an update takes.</summary>
internal sealed record VtsVfxValue(string Effect, string Id, string Value, bool IsDefault, bool Restricted);

/// <summary>Every effect setting, and whether the user allows restricted effects in VTube Studio.</summary>
internal sealed record VtsVfxValues(IReadOnlyList<VtsVfxValue> All, bool RestrictedAllowed);

/// <summary>The visual effects before the first timed change.</summary>
internal sealed class VtsVfxBefore(VtsVfxState state)
{
    public VtsVfxState State { get; } = state;

    /// <summary>A timed change replaced the settings (not only turned the effects on or off).</summary>
    public bool ValuesChanged { get; set; }

    /// <summary>The settings before that change; null when a preset was active or they could not be read.</summary>
    public VtsVfxValues? Values { get; set; }
}

/// <summary>Where an ArtMesh was clicked, usable to pin an item at that exact spot (ModelClickedEvent artMeshHits).</summary>
public sealed record VtsArtMeshHit(string ModelId, string ArtMeshId, int Order, bool IsMasked, int VertexId1, int VertexId2, int VertexId3,
    double VertexWeight1, double VertexWeight2, double VertexWeight3);

/// <summary>One VTube Studio instance announced over UDP (VTubeStudioAPIStateBroadcast).</summary>
public sealed record VtsInstance(string InstanceId, string WindowTitle, int Port, bool Active, DateTimeOffset SeenAt);

/// <summary>A custom parameter Cuebot created (kept in the settings and created again on every connection).</summary>
public sealed class VtsCustomParameter
{
    public string Name { get; set; } = "";
    public string Explanation { get; set; } = "";
    public double Min { get; set; }
    public double Max { get; set; } = 1;
    public double DefaultValue { get; set; }
}

internal static partial class VtsProtocol
{
    public static VtsArtMeshList ParseArtMeshes(JsonElement data) => new(
        data.Array("artMeshNames").Select(n => n.GetString() ?? "").Where(n => n.Length > 0).ToArray(),
        data.Array("artMeshTags").Select(n => n.GetString() ?? "").Where(n => n.Length > 0).ToArray(),
        data.Array("artMeshGroups").Select(g => new VtsArtMeshGroup(g.Str("groupID"), g.Str("groupName"),
            g.Array("artMeshNames").Select(n => n.GetString() ?? "").ToArray())).ToArray());

    public static VtsPhysics ParsePhysics(JsonElement data) =>
        data.Bool("modelLoaded") == false
            ? VtsPhysics.None
            : new VtsPhysics(data.Bool("modelHasPhysics") ?? false, data.Bool("physicsSwitchedOn") ?? false,
                (int)(data.Num("baseStrength") ?? 0), (int)(data.Num("baseWind") ?? 0),
                data.Array("physicsGroups").Select(g => new VtsPhysicsGroup(g.Str("groupID"), g.Str("groupName"),
                    g.Num("strengthMultiplier") ?? 1, g.Num("windMultiplier") ?? 1)).ToArray());

    public static VtsVfxState ParseVfx(JsonElement data) => new(data.Bool("postProcessingSupported") ?? true,
        data.Bool("postProcessingActive") ?? false, data.Bool("presetIsActive") ?? false, data.Str("activePreset"),
        (int)(data.Num("activeEffectCount") ?? 0));

    /// <summary>The effect settings of a PostProcessingListResponse; null when it has none, or one this cannot read.</summary>
    public static VtsVfxValues? ParseVfxValues(JsonElement data)
    {
        var all = new List<VtsVfxValue>();
        foreach (var effect in data.Array("postProcessingEffects"))
        {
            foreach (var config in effect.Array("configEntries"))
            {
                // Only the fields of the setting's own type are filled. The docs write the types as "Float" and as "color".
                var kind = config.Str("type").ToLowerInvariant();
                var id = config.Str("enumID");
                // One unknown setting would be lost without a word, so then nothing counts as read.
                if (kind is not ("float" or "int" or "bool" or "string" or "color" or "sceneitem") || id.Length == 0
                    || config.Prop(kind + "Value") is null || config.Prop(kind + "Default") is null) return null;
                var (value, @default) = (config.Str(kind + "Value"), config.Str(kind + "Default"));
                var isDefault = kind is "float" or "int"
                    ? config.Num(kind + "Value") == config.Num(kind + "Default")
                    : string.Equals(value, @default, kind == "color" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
                all.Add(new VtsVfxValue(effect.Str("enumID"), id, value, isDefault, effect.Bool("effectIsRestricted") ?? false));
            }
        }
        return all.Count == 0 ? null : new VtsVfxValues(all, data.Bool("restrictedEffectsAllowed") ?? false);
    }

    public static string[] ParsePresets(JsonElement data) =>
        data.Array("postProcessingPresets").Select(p => p.GetString() ?? "").Where(p => p.Length > 0).ToArray();

    public static VtsArtMeshHit[] ParseHits(JsonElement data) =>
        data.Array("artMeshHits").Select(h =>
        {
            var info = h.Obj("hitInfo");
            return new VtsArtMeshHit(info.Str("modelID"), info.Str("artMeshID"), (int)(h.Num("artMeshOrder") ?? 0), h.Bool("isMasked") ?? false,
                (int)(info.Num("vertexID1") ?? 0), (int)(info.Num("vertexID2") ?? 0), (int)(info.Num("vertexID3") ?? 0),
                info.Num("vertexWeight1") ?? 0, info.Num("vertexWeight2") ?? 0, info.Num("vertexWeight3") ?? 0);
        }).OrderBy(h => h.Order).ToArray();

    /// <summary>A VTubeStudioAPIStateBroadcast datagram, or null for anything else.</summary>
    public static VtsInstance? ParseBroadcast(string text, DateTimeOffset now)
    {
        if (Parse(text) is not { MessageType: "VTubeStudioAPIStateBroadcast" } message) return null;
        var port = (int)(message.Data.Num("port") ?? 0);
        return port is > 0 and < 65536
            ? new VtsInstance(message.Data.Str("instanceID"), message.Data.Str("windowTitle"), port, message.Data.Bool("active") ?? false, now)
            : null;
    }

    /// <summary>Custom parameter names: 4-32 letters and digits (no spaces).</summary>
    public static string CustomParameterName(string name)
    {
        name = Steps.Require(name, "Parameter name");
        if (name.Length is < 4 or > 32 || !name.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException($"'{name}' is not a valid parameter name: use 4 to 32 letters and digits, no spaces.");
        return name;
    }

    /// <summary>Checks injected values against the API limits (±1,000,000; weight 0-1).</summary>
    public static void ValidateInjection(IReadOnlyList<VtsParameterValue> values)
    {
        foreach (var v in values)
        {
            if (double.IsNaN(v.Value) || Math.Abs(v.Value) > 1_000_000)
                throw new ArgumentException($"The value of {v.Id} must be between -1000000 and 1000000.");
            if (v.Weight is { } w && (double.IsNaN(w) || w is < 0 or > 1))
                throw new ArgumentException($"The weight of {v.Id} must be between 0 and 1.");
        }
    }
}
