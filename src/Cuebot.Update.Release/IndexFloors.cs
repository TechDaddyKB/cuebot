using System.Globalization;
using System.Reflection;

namespace Cuebot.Update.Release;

/// <summary>
/// The oldest channel index this build accepts, per channel: serial and date, as published when it was built
/// ("stable=12@2026-12-01T10:00:00Z;prerelease=30@..."). Empty in builds from source.
/// </summary>
public sealed class IndexFloors
{
    private readonly Dictionary<string, (long Serial, DateTimeOffset Issued)> _floors = new(StringComparer.Ordinal);

    public static IndexFloors BuiltIn { get; } = Parse(typeof(IndexFloors).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "CuebotUpdateFloors")?.Value);

    public static IndexFloors Parse(string? text)
    {
        var floors = new IndexFloors();
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = part.Split('=', 2);
            var value = name.Length == 2 ? name[1].Split('@', 2) : [];
            if (value.Length == 2 && UpdateChannelNames.IsKnown(name[0]) && long.TryParse(value[0], NumberStyles.None, CultureInfo.InvariantCulture, out var serial)
                && DateTimeOffset.TryParse(value[1], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var issued))
                floors._floors[name[0]] = (serial, issued);
        }
        return floors;
    }

    public long SerialOf(string channel) => _floors.GetValueOrDefault(channel).Serial;

    public DateTimeOffset IssuedOf(string channel) => _floors.TryGetValue(channel, out var f) ? f.Issued : DateTimeOffset.MinValue;
}
