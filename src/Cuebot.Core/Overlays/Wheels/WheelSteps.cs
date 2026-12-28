using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Core.Overlays.Wheels;

public sealed class WheelStep(WheelService service, string type, string title) : ISubActionHandler
{
    public string TypeId => type;
    public string Category => OverlayCategories.Overlays;
    public string DisplayName => title;
    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("wheel", "Wheel", ParameterKind.Choice) { ResolveVariables = false },
        .. type == "wheel.spin" ? new ParameterDescriptor[] { new("wait", "Wait for the result", ParameterKind.Boolean) { DefaultValue = "false" } } : [],
    ];

    public ParameterDescriptor Picker(ParameterDescriptor descriptor, string value)
    {
        var choices = service.Choices();
        if (value.Length != 0) choices.TryAdd(value, "Missing wheel — choose again");
        return descriptor with { Choices = [.. choices.Keys], ChoiceLabels = choices };
    }

    public async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var args = context.Args;
        if (TypeId == "wheel.spin")
        {
            WheelTicket ticket;
            try
            {
                if (args.GetString("spinId").Length > 0 && args.GetString("wheelId").Length > 0)
                    throw new InvalidOperationException("A wheel result cannot start another spin.");
                ticket = service.SpinWheel(service.Resolve(p["wheel"]), new(args.GetString("platform"), args.GetString("userId"),
                    args.GetString("user") is { Length: > 0 } user ? user : args.GetString("userName")));
            }
            catch
            {
                context.Turns.Refuse();
                throw;
            }
            args["spinId"] = ticket.Id.ToString("D");
            // The spin outlives this run: it still gives its prize when the run is stopped or a later step fails.
            if (ticket.Refund) context.Turns.Accept(until: ticket.Completion.ContinueWith(t => t.IsCompletedSuccessfully && t.Result is null, TaskScheduler.Default));
            else context.Turns.Accept();
            if (p.GetBool("wait"))
            {
                if (await ticket.Completion.WaitAsync(ct).ConfigureAwait(false) is not { } result)
                    throw new InvalidOperationException("This waiting spin was cancelled.");
                args["prize"] = result.Prize;
                args["chance"] = result.Chance;
                args["wheel"] = result.Wheel;
            }
        }
        else
        {
            var id = service.Resolve(p["wheel"]);
            if (TypeId == "wheel.resetOdds") service.ResetOdds(id);
            if (TypeId == "wheel.cancelPending") service.CancelPending(id);
            var status = service.Status(id);
            args["wheel"] = status.Name;
            args["spinning"] = status.Spinning;
            args["queueDepth"] = status.Waiting;
            args["needsReset"] = status.NeedsReset;
            args["chances"] = string.Join(", ", status.Chances.Select((chance, i) =>
                FormattableString.Invariant($"{status.Design.Prizes[i].Name} {chance:0.##}%")));
        }
        return SubActionResult.Next;
    }

    internal static void Register(IServiceCollection services)
    {
        services.AddSingleton(sp => new WheelService(sp.GetRequiredService<AppPaths>(), sp.GetRequiredService<Logging.AppLog>(),
            sp.GetRequiredService<ElementStore>(), sp.GetRequiredService<Cuebot.Core.Events.EventBus>(), sp.GetRequiredService<OverlayFeed>(),
            sp.GetRequiredService<ActionEngine>));
        services.AddSingleton<Users.IViewerDataStore>(sp => sp.GetRequiredService<WheelService>());
        services.AddSingleton<ITriggerType>(sp => new EventTriggerType(WheelService.ResultEvent, OverlayCategories.Overlays,
            "Wheel result", WheelService.ResultEvent,
            [new ParameterDescriptor("wheel", "Wheel") { ResolveVariables = false, Suggestions = sp.GetRequiredService<WheelService>().Names }],
            (e, p, _) => string.IsNullOrWhiteSpace(p["wheel"]) || new[] { "wheel", "wheelId" }
                .Any(k => e.Args.GetString(k).Equals(p["wheel"].Trim(), StringComparison.OrdinalIgnoreCase))));
        Add("wheel.spin", "Spin a wheel");
        Add("wheel.resetOdds", "Reset wheel chances");
        Add("wheel.cancelPending", "Cancel waiting spins");
        Add("wheel.get", "Read a wheel");

        void Add(string id, string name) => services.AddSingleton<ISubActionHandler>(sp => new WheelStep(sp.GetRequiredService<WheelService>(), id, name));
    }
}
