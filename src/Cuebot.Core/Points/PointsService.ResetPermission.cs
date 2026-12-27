using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Points;

public sealed partial class PointsService
{
    // A schedule travels with points.json. Permission to delete balances stays here and expires on restore.
    public const string ResetPermissionFile = "points-reset.local";
    private sealed record Permission(string Profile, string Zone, DateOnly Seen, Dictionary<string, PointsReset> Schedules);
    private DateOnly _seen;
    private string _zone = "";

    private string PermissionPath => Path.Combine(Path.GetDirectoryName(_file!.FilePath)!, ResetPermissionFile);
    private string ProfileKey => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(_file!.FilePath))));

    private void LoadPermission()
    {
        _zone = _time.LocalTimeZone.Id;
        _seen = Today;
        if (_file is null || !All(_settings).Any(c => c.Reset?.Confirmed == true)) return;
        Permission? saved = null;
        try
        {
            if (File.Exists(PermissionPath)) saved = JsonSerializer.Deserialize<Permission>(File.ReadAllText(PermissionPath), Json.Options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _log.Warn("Points", "Could not read permission to reset balances. Please confirm the schedule again.");
        }
        if (saved?.Profile != ProfileKey || saved.Zone != _zone || saved.Schedules is null) saved = null;
        if (saved is not null) _seen = saved.Seen;
        foreach (var c in All(_settings))
            if (c.Reset is { Confirmed: true } reset && (reset.Last is null || saved is null ||
                !saved.Schedules.TryGetValue(c.VariableName, out var prior) || !Json.Same(prior, reset)))
                reset.Confirmed = false;
        CheckCalendar(Today, checkpoint: false);
    }

    // With a long gap we cannot tell a sleeping computer from a clock set a year ahead.
    private void CheckCalendar(DateOnly today, bool checkpoint = true)
    {
        if (_zone != _time.LocalTimeZone.Id || today.DayNumber - _seen.DayNumber > 90)
        {
            foreach (var c in All(_settings))
                if (c.Reset is { } reset) reset.Confirmed = false;
            _file?.ScheduleSave();
            _log.Warn("Points", "The date or time zone changed. Confirm automatic resets again on the Points page.");
            _zone = _time.LocalTimeZone.Id;
            _seen = today;
        }
        else if (checkpoint && today.DayNumber - _seen.DayNumber >= 7) SavePermission(today);
    }

    private void SavePermission(DateOnly today)
    {
        if (_file is not null)
        {
            var schedules = All(_settings).Where(c => c.Reset?.Confirmed == true).ToDictionary(c => c.VariableName, c => c.Reset!);
            var temp = PermissionPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new Permission(ProfileKey, _zone, today, schedules), Json.Options));
            File.Move(temp, PermissionPath, overwrite: true);
        }
        _seen = today;
    }
}
