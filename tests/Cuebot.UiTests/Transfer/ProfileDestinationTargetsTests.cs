using System.Reflection;
using Avalonia.Headless.XUnit;
using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Speech;

namespace Cuebot.UiTests.Transfer;

/// <summary>
/// Verifies that every trigger, sub-action, built-in widget, speech engine, setting property, store, and feature
/// referenced by <see cref="ProfileDestinationCatalog"/> really exists in the full Cuebot application.
/// </summary>
public sealed class ProfileDestinationTargetsTests
{
    private static readonly HashSet<string> ExtraBuiltInWidgets = new(StringComparer.Ordinal)
    {
        BuiltInWidgets.AlertBoxKind,
        "chatbox",
        "blank",
    };

    [AvaloniaFact]
    public async Task Every_destination_target_exists_in_the_full_app()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-ui-profile-dest-").FullName;
        try
        {
            await using var host = AppHost.Create(new AppPaths(dir));
            var registry = host.Get<Registry>();
            var speechEngines = host.Get<IEnumerable<ITtsEngine>>()
                .Select(e => e.Id)
                .ToHashSet(StringComparer.Ordinal);
            var widgetIds = BuiltInWidgets.Kinds
                .Select(k => k.Id)
                .Concat(ExtraBuiltInWidgets)
                .ToHashSet(StringComparer.Ordinal);

            var cuebotTypes = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name is { } name && (name == "Cuebot" || name.StartsWith("Cuebot.", StringComparison.Ordinal)))
                .SelectMany(GetExportedAndInternalTypes)
                .GroupBy(t => t.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

            var catalog = ProfileDestinationCatalog.Default;
            var checkedTargets = 0;

            foreach (var entry in catalog.All)
            {
                foreach (var target in entry.Targets)
                {
                    checkedTargets++;
                    switch (target.Kind)
                    {
                        case DestinationKind.Trigger:
                            Assert.True(
                                registry.GetTrigger(target.Id) is not null,
                                $"{entry.Key}: trigger '{target.Id}' is not registered in AppHost.");
                            break;

                        case DestinationKind.SubAction:
                            Assert.True(
                                registry.GetSubAction(target.Id) is not null,
                                $"{entry.Key}: sub-action '{target.Id}' is not registered in AppHost.");
                            break;

                        case DestinationKind.Widget:
                            Assert.True(
                                widgetIds.Contains(target.Id),
                                $"{entry.Key}: widget '{target.Id}' is not a known built-in widget.");
                            break;

                        case DestinationKind.SpeechEngine:
                            Assert.True(
                                speechEngines.Contains(target.Id),
                                $"{entry.Key}: speech engine '{target.Id}' is not registered in AppHost.");
                            break;

                        case DestinationKind.Setting:
                            var dot = target.Id.IndexOf('.');
                            Assert.True(dot > 0 && dot < target.Id.Length - 1,
                                $"{entry.Key}: setting target '{target.Id}' must be 'TypeName.PropertyName'.");
                            var typeName = target.Id[..dot];
                            var propName = target.Id[(dot + 1)..];
                            Assert.True(cuebotTypes.TryGetValue(typeName, out var settingTypes),
                                $"{entry.Key}: setting type '{typeName}' was not found in Cuebot assemblies.");
                            Assert.True(
                                settingTypes.Any(t => t.GetProperty(propName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static) is not null),
                                $"{entry.Key}: property '{propName}' was not found on '{typeName}'.");
                            break;

                        case DestinationKind.Store:
                        case DestinationKind.Feature:
                            Assert.True(
                                cuebotTypes.ContainsKey(target.Id),
                                $"{entry.Key}: {target.Kind} type '{target.Id}' was not found in Cuebot assemblies.");
                            break;

                        default:
                            Assert.Fail($"{entry.Key}: unhandled DestinationKind '{target.Kind}'.");
                            break;
                    }
                }
            }

            Assert.True(checkedTargets > 500, $"Expected >500 verified targets, checked {checkedTargets}.");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static IEnumerable<Type> GetExportedAndInternalTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }
}
