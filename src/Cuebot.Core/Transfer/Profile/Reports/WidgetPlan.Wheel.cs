using Cuebot.Core.Overlays.Wheels;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

internal sealed partial class WidgetPlan
{
    public Wheel? PrizeWheel { get; private set; }

    private void WheelWidget()
    {
        if (HasOwnCode)
        {
            Differs("This wheel has changed page code. Cuebot leaves that code behind and draws its own wheel.");
            HasOwnCode = false;
        }
        var rows = _item.List("Outcomes");
        if (rows.Count is < 2 or > 40)
        {
            None("A wheel needs 2 to 40 prizes.");
            return;
        }
        try
        {
            if (_item["EqualProbabilityForOutcomes"] is { Flag: null })
                throw new InvalidOperationException("Cuebot cannot tell whether the chances should be equal.");
            var equal = _item.Flag("EqualProbabilityForOutcomes");
            var prizes = new List<WheelPrize>();
            var share = 10000 / rows.Count;
            foreach (var (i, row) in rows.Index())
            {
                var fields = row.Fields;
                var color = fields.Text("Color")?.Trim();
                if (color is not { Length: 7 } || color[0] != '#' || !color.Skip(1).All(char.IsAsciiHexDigit))
                {
                    color = Wheel.Sample().Prizes[i % 4].Color;
                    Differs("Some colours could not be read. Choose new ones in the wheel editor.");
                }
                var chance = equal ? (share + (i == 0 ? 10000 % rows.Count : 0)) / 100m : Percent(fields, "Probability");
                prizes.Add(new(fields.Text("Name") ?? "", chance, color, equal ? 0 : Percent(fields, "Modifier"), Link(fields, "CommandID")));
            }
            var design = new Wheel([.. prizes], Fallback: Link(_item, "DefaultOutcomeCommand"));
            design.Validate();
            PrizeWheel = design;
            Target = "wheel";
            Differs("The wheel uses Cuebot's letters, pointer and sounds. Spins take six seconds. Check the chances before going live.");
            if (design.Fallback.HasValue || design.Prizes.Any(p => p.Action.HasValue))
                Differs("Prize actions start off and locked. Check each action and turn it on before spinning.");
            if (equal && 10000 % rows.Count != 0) Differs("The first prize gets the leftover hundredths so chances add up to 100%.");
            if (design.Prizes.Any(p => p.Change != 0)) Differs("Changed chances survive a restart. Reset them if a change would go outside 0–100%.");
        }
        catch (InvalidOperationException ex) { None(ex.Message); }

        static decimal Percent(SourceFields fields, string key)
        {
            if (key == "Modifier" && fields[key] is null) return 0;
            if (fields[key]?.Number is not (>= -100 and <= 100) || !double.IsFinite(fields.Number(key)))
                throw new InvalidOperationException("A wheel chance or change is missing or outside the range.");
            return (decimal)fields.Number(key);
        }

        static Guid? Link(SourceFields fields, string key)
        {
            if (fields[key] is { Kind: not SourceValueKind.None, Text: not "" } && fields.PageId(key) is null)
                throw new InvalidOperationException("A prize action has an unreadable ID.");
            return fields.Id(key);
        }
    }

    public static HashSet<Guid> WheelCommands(SourceProfile source) => source.Widgets.Where(w => w.Type?.Number == 17)
        .Select(w => For(w).PrizeWheel).OfType<Wheel>()
        .SelectMany(w => w.Prizes.Select(p => p.Action).Append(w.Fallback)).OfType<Guid>().ToHashSet();

    /// <summary>Bind only unique source commands. A broken prize must never silently fall through to the fallback.</summary>
    public Wheel? BindWheel(SourceProfile source, Func<SourceCommand, Guid?> target)
    {
        if (PrizeWheel is not { } wheel) return null;
        Guid? Resolve(Guid? key)
        {
            if (key is null) return null;
            var found = source.Commands.Where(c => c.OwnId == key).Take(2).ToArray();
            if (found is [{ IsKnown: true, IsGame: false } command] &&
                (CommandImport.HasAction(command) || command.Kind == "CustomCommandModel") && target(command) is { } id) return id;
            NeedsYou("A prize action is missing or unclear. Choose it in the wheel editor before spinning.");
            return Guid.Empty;
        }
        return wheel with
        {
            Fallback = Resolve(wheel.Fallback),
            Prizes = wheel.Prizes.Select(p => p with { Action = Resolve(p.Action) }).ToArray(),
        };
    }
}
