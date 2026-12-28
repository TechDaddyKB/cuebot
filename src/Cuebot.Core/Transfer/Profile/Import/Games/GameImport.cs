using Cuebot.Core.Actions;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

internal static class GameImport
{
    internal const string Check = "Review the bets, chances and replies in Chat games. Games come over switched off. Steal also needs your permission.";
    internal const string Skipped = "This game stays in your backup until its settings can be matched.";
    internal const string NoSuchGame = "Cuebot has no game like this one. The game and its settings stay in your backup.";

    /// <summary>For a game Cuebot does not have: the same words as in the report.</summary>
    internal static string WhyNoGame(SourceCommand command)
    {
        var catalog = ProfileDestinationCatalog.Default;
        var entry = catalog.Lookup(DestinationArea.RecordType, "Record:" + command.Kind);
        return entry.IsKnown ? catalog.FormatReason(entry) : NoSuchGame;
    }

    internal static void Add(ProfileImportBuilder builder, SourceCommand command, ProfileImportDraft item, SourceStepTranslators steps,
        Func<IEnumerable<string>>? reserved = null)
    {
        using var reads = builder.Reads.Follow(command.Id);
        var mapping = new GameMapping(builder.Source, command, id => builder.Source.Currencies.Count(c => c.OwnId == id) == 1
            ? builder.Currencies.GetValueOrDefault(id)?.Variable : null);
        var game = mapping.Read();
        foreach (var review in mapping.Review.Distinct(StringComparer.Ordinal)) item.KeepOff(review);
        if (game is null)
        {
            item.Skip(GameMapping.Supports(command) ? Skipped : WhyNoGame(command));
            return;
        }

        game.Id = builder.IdOf(command.Id, GameStore.Id);
        game.Name = builder.NameFor(GameStore.Id, game.Id, game.Name);
        if (builder.Profile.ChatGames.Any(g => g.Id != game.Id && Same(g.Command)) || builder.Commands.Any(c => c.Commands.Any(Same)) || reserved?.Invoke().Any(Same) == true ||
            builder.Source.Commands.Any(c => c != command && c.Triggers.Any(t => Same(c.NeedsExclamation && !t.StartsWith('!') ? "!" + t : t))))
        {
            const string clash = "Another game or chat command uses these words. Choose a different command before switching the game on.";
            item.KeepOff(clash);
            if (!builder.Options.Leave.Contains(command.Id)) builder.Tasks.Add(new(MoveTaskKind.Review, clash, [game.Name]));
        }
        var converter = new SourceTextConverter(builder) { Versus = game.Versus };
        foreach (var (inner, reply) in mapping.Replies)
        {
            var role = "reply/" + inner.Id.Key;
            var id = builder.IdOf(command.Id, role);
            reply.ActionId = id;
            converter.BeginCommand(inner);
            var context = new SourceStepContext(builder, item, steps, converter);
            var action = new ActionDefinition
            {
                Id = id, Name = builder.NameFor(ActionStore.Id, id, $"{game.Name} - {MoveTexts.Line(inner.Name)}"),
                Group = "Imported game replies", Enabled = false, Review = new() { FromProfile = true }, ContinueAfterFailure = true,
                SubActions = context.Steps(inner.Steps),
            };
            if (context.NeedsResolver) action.SourceText = true;
            item.Put(ActionStore.Id, role, action, wasOn: inner.Enabled);
        }
        item.Note(Check);
        foreach (var rule in command.Requirements.Where(r => r.Kind == DeleteMessageRule.Kind))
            if (DeleteMessageRule.NoteOf(command, rule.Fields, builder.Source.Settings) is { } note) item.Note(note);
        item.Put(GameStore.Id, GameStore.Id, game, wasOn: command.Enabled);

        bool Same(string word) => game.Command.Equals(word.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed class GameStore(ProfileService profile) : ProfileStore<ChatGame>(profile)
{
    internal const string Id = "chatGame";
    public override string Kind => Id;
    public override string Title => "chat games";
    protected override IReadOnlyList<ChatGame> Items(ProfileSnapshot snapshot) => snapshot.ChatGames;
    protected override List<ChatGame> Items(BotProfile profile) => profile.ChatGames ??= [];
    protected override void AfterWrite(BotProfile profile)
    {
        if (profile.ChatGames is { Count: 0 }) profile.ChatGames = null;
    }
    protected override Guid IdOf(ChatGame item) => item.Id;
    protected override string NameOf(ChatGame item) => item.Name;
    protected override string Print(ChatGame item) => ImportJson.Hash(ImportJson.Write(item));
}
