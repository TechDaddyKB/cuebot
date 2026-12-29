using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;
using Cuebot.Core.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>Registers what a Streamer.bot folder knows about the community: variables, viewers, groups, counters and quotes.</summary>
internal static class StreamerBotCommunityParts
{
    public static IServiceCollection AddStreamerBotCommunityParts(this IServiceCollection services)
    {
        services.AddSingleton(sp => new SbViewers(sp.GetRequiredService<UserRegistry>(), sp.GetRequiredService<YouTubeViewerKeeper>())
        {
            WasErased = (platform, id) => sp.GetRequiredService<Profile.Import.ImportedViewers>().WasErased(platform, id),
        });
        services.AddSingleton<IStreamerBotPart>(sp => new GlobalVariablesPart(sp.GetRequiredService<GlobalVariables>()));
        services.AddSingleton<IStreamerBotPart>(sp => new ViewersPart(sp.GetRequiredService<SbViewers>(), sp.GetRequiredService<UserRegistry>()));
        services.AddSingleton<IStreamerBotPart>(sp => new ViewerVariablesPart(sp.GetRequiredService<SbViewers>(), sp.GetRequiredService<UserVariables>(), sp.GetRequiredService<PointsService>()));
        services.AddSingleton<IStreamerBotPart>(sp => new GroupsPart(sp.GetRequiredService<SbViewers>(), sp.GetRequiredService<GroupStore>()));
        services.AddSingleton<IStreamerBotPart>(sp => new CommandCountersPart(sp.GetRequiredService<SbViewers>(), sp.GetRequiredService<CommandStore>()));
        services.AddSingleton<IStreamerBotPart>(sp => new QuotesPart(sp.GetRequiredService<SbViewers>(), sp.GetRequiredService<QuoteStore>()));
        return services;
    }
}

/// <summary>Sentences with a count in them. A count of zero says nothing.</summary>
internal sealed class SbNotes : List<string>
{
    /// <param name="many">With {0} for the number.</param>
    public void Say(int count, string one, string many)
    {
        if (count > 0) Add(Text(count, one, many));
    }

    public static string Text(int count, string one, string many) => count == 1 ? one : string.Format(CultureInfo.InvariantCulture, many, count.ToString("N0", CultureInfo.InvariantCulture));
}

internal static class SbWriting
{
    /// <summary>Does it, or puts it back and throws. Returns the way back.</summary>
    public static Func<Task> Carry(Action write, Action undo)
    {
        try
        {
            write();
        }
        catch (Exception ex)
        {
            try { undo(); }
            catch (Exception undoError) { throw new ImportPartsNotPutBackException(ex, [undoError]); }
            throw;
        }
        return () =>
        {
            undo();
            return Task.CompletedTask;
        };
    }

    public static void Check(Exception? unsaved)
    {
        if (unsaved is not null) throw new IOException("Could not save.", unsaved);
    }
}

/// <summary>The value of a Streamer.bot variable as Cuebot stores it.</summary>
internal static class SbValue
{
    /// <summary>
    /// False when it holds something that cannot be saved. Numbers get the form they have after a restart, or a second import would
    /// see a difference. A date, list or object becomes the text that imported C# code reads back (as SetGlobalVar does).
    /// </summary>
    public static bool TryRead(object? value, out object? stored)
    {
        stored = value;
        try
        {
            if (value is double or decimal) stored = VariableValues.FromJson(JsonSerializer.SerializeToElement(value, value.GetType()));
            else if (value is DateTimeOffset date) stored = date.ToString("o", CultureInfo.InvariantCulture);
            else if (value is not (null or string or long or bool)) stored = JsonSerializer.Serialize(value);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or JsonException)
        {
            return false;   // not a number, or infinite
        }
    }

    public static bool Same(object? a, object? b) => Equals(a, b)
        || a is not string && b is not string && VariableValues.TryGetNumber(a, out var x) && VariableValues.TryGetNumber(b, out var y) && x == y
        || VariableResolver.Format(a) == VariableResolver.Format(b);
}
