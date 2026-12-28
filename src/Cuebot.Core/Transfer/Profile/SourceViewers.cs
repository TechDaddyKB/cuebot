using System.Collections;
using System.Text;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>A viewer's account on one platform.</summary>
public sealed class SourceAccount
{
    public required SourceChoice Platform { get; init; }

    /// <summary>The platform's own id. Null when only the name is known.</summary>
    public string? PlatformId { get; init; }
    public string? Username { get; init; }
    public string? DisplayName { get; init; }
    public IReadOnlyList<SourceChoice> Roles { get; init; } = [];
    public DateTimeOffset? AccountDate { get; init; }
    public DateTimeOffset? FollowDate { get; init; }
    public DateTimeOffset? SubscribeDate { get; init; }
    public long SubscriberTier { get; init; }

    public override string ToString() => nameof(SourceAccount);
}

/// <summary>
/// One viewer row, or one waiting viewer. Two rows can have the same platform account; they are not merged here
/// (<see cref="SourceViewers.SharedAccounts"/>).
/// </summary>
public sealed class SourceViewer
{
    public required SourceId Id { get; init; }

    /// <summary>The id other items use for this viewer.</summary>
    public Guid OwnId { get; init; }
    public IReadOnlyList<SourceAccount> Accounts { get; init; } = [];
    public long MinutesWatched { get; init; }

    /// <summary>By currency id, ranks included.</summary>
    public IReadOnlyDictionary<Guid, long> Currencies { get; init; } = new Dictionary<Guid, long>();

    /// <summary>By inventory id, then item id.</summary>
    public IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, long>> Inventories { get; init; } = new Dictionary<Guid, IReadOnlyDictionary<Guid, long>>();
    public IReadOnlyDictionary<Guid, long> StreamPasses { get; init; } = new Dictionary<Guid, long>();
    public string? CustomTitle { get; init; }
    public string? Notes { get; init; }
    public bool IsSpecialtyExcluded { get; init; }
    public Guid? EntranceCommandId { get; init; }
    public IReadOnlyList<Guid> CustomCommandIds { get; init; } = [];
    public DateTimeOffset? LastActivity { get; init; }
    public DateTimeOffset? LastUpdated { get; init; }
    internal bool HasStrikeCount { get; init; }
    public long ModerationStrikes { get; init; }
    public long StreamsWatched { get; init; }
    public double AmountDonated { get; init; }
    public long SubsGifted { get; init; }
    public long SubsReceived { get; init; }
    public long MessagesSent { get; init; }
    public long TimesTagged { get; init; }
    public long CommandsRun { get; init; }
    public long MonthsSubscribed { get; init; }

    /// <summary>On Twitch.</summary>
    public long BitsCheered { get; init; }

    public override string ToString() => $"{nameof(SourceViewer)} ({Id})";
}

/// <summary>One platform account that several viewer rows have.</summary>
public sealed record SourceSharedAccount(SourceChoice Platform, IReadOnlyList<SourceId> Viewers)
{
    public override string ToString() => $"{Platform}: {Viewers.Count} viewers";
}

/// <summary>
/// The viewers of a source, read one by one from Cuebot's cleaned private copy, so any number of them needs little memory.
/// Can be read again and again until the <see cref="SourceProfile"/> is disposed.
/// </summary>
public sealed class SourceViewers : IEnumerable<SourceViewer>
{
    private readonly string _file;
    private readonly SourceSection _section;
    private volatile bool _closed;

    internal SourceViewers(string file, SourceSection section, int count, IReadOnlyList<SourceSharedAccount> shared) =>
        (_file, _section, Count, SharedAccounts) = (file, section, count, shared);

    public int Count { get; }

    /// <summary>The platform accounts found in more than one row.</summary>
    public IReadOnlyList<SourceSharedAccount> SharedAccounts { get; }

    public IEnumerator<SourceViewer> GetEnumerator()
    {
        ObjectDisposedException.ThrowIf(_closed, this);
        using var file = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        using var reader = new BinaryReader(file, Encoding.UTF8);
        for (var i = 0; i < Count; i++)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            yield return SourceViewerFile.Read(reader, _section);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal void Close() => _closed = true;

    public override string ToString() => $"{Count} viewers";
}

/// <summary>The form of one viewer in the cleaned private copy.</summary>
internal static class SourceViewerFile
{
    // Buffered writes can fail on the final flush, after the last viewer was accepted.
    public static void WriteTo(Stream stream, Action<BinaryWriter> write)
    {
        try
        {
            using var writer = new BinaryWriter(new BufferedStream(stream, 1 << 16), Encoding.UTF8);
            write(writer);
        }
        catch (IOException)
        {
            throw SourceWorkFolder.NotWritten();
        }
    }

    public static void Write(BinaryWriter to, SourceViewer v)
    {
        to.Write(v.Id.Key);
        Write(to, v.OwnId);
        to.Write7BitEncodedInt(v.Accounts.Count);
        foreach (var a in v.Accounts)
        {
            to.Write7BitEncodedInt64(a.Platform.Number);
            Write(to, a.PlatformId);
            Write(to, a.Username);
            Write(to, a.DisplayName);
            to.Write7BitEncodedInt(a.Roles.Count);
            foreach (var role in a.Roles) to.Write7BitEncodedInt64(role.Number);
            Write(to, a.AccountDate);
            Write(to, a.FollowDate);
            Write(to, a.SubscribeDate);
            to.Write7BitEncodedInt64(a.SubscriberTier);
        }
        to.Write7BitEncodedInt64(v.MinutesWatched);
        Write(to, v.Currencies);
        to.Write7BitEncodedInt(v.Inventories.Count);
        foreach (var (id, items) in v.Inventories)
        {
            Write(to, id);
            Write(to, items);
        }
        Write(to, v.StreamPasses);
        Write(to, v.CustomTitle);
        Write(to, v.Notes);
        to.Write(v.IsSpecialtyExcluded);
        Write(to, v.EntranceCommandId ?? Guid.Empty);
        to.Write7BitEncodedInt(v.CustomCommandIds.Count);
        foreach (var id in v.CustomCommandIds) Write(to, id);
        Write(to, v.LastActivity);
        Write(to, v.LastUpdated);
        to.Write(v.AmountDonated);
        to.Write(v.HasStrikeCount);
        foreach (var number in (long[])[v.ModerationStrikes, v.StreamsWatched, v.SubsGifted, v.SubsReceived, v.MessagesSent, v.TimesTagged, v.CommandsRun, v.MonthsSubscribed, v.BitsCheered])
            to.Write7BitEncodedInt64(number);
    }

    public static SourceViewer Read(BinaryReader from, SourceSection section)
    {
        var key = from.ReadString();
        var own = Id(from);
        var accounts = new SourceAccount[from.Read7BitEncodedInt()];
        for (var i = 0; i < accounts.Length; i++)
        {
            accounts[i] = new SourceAccount
            {
                Platform = SourceSchema.Choice(SourceSchema.Platforms, from.Read7BitEncodedInt64()),
                PlatformId = Text(from),
                Username = Text(from),
                DisplayName = Text(from),
                Roles = Roles(from),
                AccountDate = Date(from),
                FollowDate = Date(from),
                SubscribeDate = Date(from),
                SubscriberTier = from.Read7BitEncodedInt64(),
            };
        }
        return new SourceViewer
        {
            Id = new SourceId(section, key),
            OwnId = own,
            Accounts = accounts,
            MinutesWatched = from.Read7BitEncodedInt64(),
            Currencies = Amounts(from),
            Inventories = Inventories(from),
            StreamPasses = Amounts(from),
            CustomTitle = Text(from),
            Notes = Text(from),
            IsSpecialtyExcluded = from.ReadBoolean(),
            EntranceCommandId = Id(from) is var id && id != Guid.Empty ? id : null,
            CustomCommandIds = Ids(from),
            LastActivity = Date(from),
            LastUpdated = Date(from),
            AmountDonated = from.ReadDouble(),
            HasStrikeCount = from.ReadBoolean(),
            ModerationStrikes = from.Read7BitEncodedInt64(),
            StreamsWatched = from.Read7BitEncodedInt64(),
            SubsGifted = from.Read7BitEncodedInt64(),
            SubsReceived = from.Read7BitEncodedInt64(),
            MessagesSent = from.Read7BitEncodedInt64(),
            TimesTagged = from.Read7BitEncodedInt64(),
            CommandsRun = from.Read7BitEncodedInt64(),
            MonthsSubscribed = from.Read7BitEncodedInt64(),
            BitsCheered = from.Read7BitEncodedInt64(),
        };
    }

    private static void Write(BinaryWriter to, Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        to.Write(bytes);
    }

    private static void Write(BinaryWriter to, string? text)
    {
        to.Write(text is not null);
        if (text is not null) to.Write(text);
    }

    private static void Write(BinaryWriter to, DateTimeOffset? date)
    {
        to.Write(date?.UtcTicks ?? 0);
        if (date is { } d) to.Write((short)d.Offset.TotalMinutes);
    }

    private static void Write(BinaryWriter to, IReadOnlyDictionary<Guid, long> amounts)
    {
        to.Write7BitEncodedInt(amounts.Count);
        foreach (var (id, amount) in amounts)
        {
            Write(to, id);
            to.Write7BitEncodedInt64(amount);
        }
    }

    private static Guid Id(BinaryReader from)
    {
        Span<byte> bytes = stackalloc byte[16];
        from.BaseStream.ReadExactly(bytes);
        return new Guid(bytes);
    }

    private static string? Text(BinaryReader from) => from.ReadBoolean() ? from.ReadString() : null;

    private static DateTimeOffset? Date(BinaryReader from) =>
        from.ReadInt64() is var ticks && ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero).ToOffset(TimeSpan.FromMinutes(from.ReadInt16()));

    private static SourceChoice[] Roles(BinaryReader from)
    {
        var roles = new SourceChoice[from.Read7BitEncodedInt()];
        for (var i = 0; i < roles.Length; i++) roles[i] = SourceSchema.Choice(SourceSchema.Roles, from.Read7BitEncodedInt64());
        return roles;
    }

    private static Guid[] Ids(BinaryReader from)
    {
        var ids = new Guid[from.Read7BitEncodedInt()];
        for (var i = 0; i < ids.Length; i++) ids[i] = Id(from);
        return ids;
    }

    private static Dictionary<Guid, long> Amounts(BinaryReader from)
    {
        var count = from.Read7BitEncodedInt();
        var amounts = new Dictionary<Guid, long>(count);
        for (var i = 0; i < count; i++) amounts.Add(Id(from), from.Read7BitEncodedInt64());
        return amounts;
    }

    private static Dictionary<Guid, IReadOnlyDictionary<Guid, long>> Inventories(BinaryReader from)
    {
        var count = from.Read7BitEncodedInt();
        var inventories = new Dictionary<Guid, IReadOnlyDictionary<Guid, long>>(count);
        for (var i = 0; i < count; i++) inventories.Add(Id(from), Amounts(from));
        return inventories;
    }
}
