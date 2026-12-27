using Cuebot.Core.Actions;
using Cuebot.Scripting.Compat;

namespace Cuebot.Scripting.Tests;

/// <summary>
/// The code of a locked action does not run on any way that reaches it without starting the action: "Precompile on
/// application start" (which runs Init()), "Execute C# method" and CPH.ExecuteMethod.
/// </summary>
public sealed class ActionLockScriptTests : IDisposable
{
    private readonly TestBot _bot;
    private CSharpScriptEngine _engine = null!;

    public ActionLockScriptTests()
    {
        _bot = new TestBot((b, api) =>
        {
            _engine = new CSharpScriptEngine(api, new CphServices { Profile = b.Profile, Bus = b.Bus, Globals = b.Globals, Log = b.Log });
            return [new CSharpCodeSubAction(_engine), new CSharpMethodSubAction(_engine)];
        });
    }

    public void Dispose()
    {
        _engine.Dispose();
        _bot.Dispose();
    }

    /// <summary>A CPHInline class that leaves a global behind for every method of it that runs.</summary>
    private static string Marking(string marker) => $$"""
        using System;

        public class CPHInline
        {
            public void Init() => CPH.SetGlobalVar("{{marker}}Init", true, false);

            public bool Execute() => true;

            public bool Mark()
            {
                CPH.SetGlobalVar("{{marker}}Ran", true, false);
                return true;
            }
        }
        """;

    private ActionDefinition Add(string name, ActionReview? review, params SubActionDefinition[] steps)
    {
        var action = new ActionDefinition { Name = name, Review = review };
        action.SubActions.AddRange(steps);
        _bot.Profile.Profile.Actions.Add(action);
        _bot.Profile.NotifyChanged();
        return action;
    }

    private static SubActionDefinition Code(string code, params (string Key, string Value)[] extra)
    {
        var step = new SubActionDefinition { Type = CSharpCodeSubAction.Id, Parameters = { ["code"] = code, ["timeoutSeconds"] = "30" } };
        foreach (var (key, value) in extra) step.Parameters[key] = value;
        return step;
    }

    private static SubActionDefinition Method(string codeName) =>
        new() { Type = CSharpMethodSubAction.Id, Parameters = { ["codeName"] = codeName, ["method"] = "Mark" } };

    private void Approve(ActionDefinition action)
    {
        StepApproval.Approve(action, StepApproval.Pending(action).Select(s => s.Hash));
        _bot.Profile.NotifyChanged();
    }

    [Theory]
    [InlineData("never approved")]
    [InlineData("changed after approval")]
    public async Task Precompile_at_startup_leaves_a_locked_actions_code_alone(string state)
    {
        var locked = Add("Imported", new ActionReview(), Code(Marking("imported"), ("precompile", "true")));
        if (state == "changed after approval")
        {
            Approve(locked);
            locked.SubActions[0].Parameters["code"] = Marking("edited");
            _bot.Profile.NotifyChanged();
        }
        Add("Mine", null, Code(Marking("mine"), ("precompile", "true")));

        await new CSharpPrecompiler(_engine, _bot.Profile, _bot.Bus, _bot.Log).StartAsync();

        Assert.Null(_bot.Globals.GetValue("importedInit"));
        Assert.Null(_bot.Globals.GetValue("editedInit"));
        Assert.Equal(true, _bot.Globals.GetValue("mineInit"));

        Approve(locked);
        await new CSharpPrecompiler(_engine, _bot.Profile, _bot.Bus, _bot.Log).StartAsync();
        Assert.Equal(true, _bot.Globals.GetValue(state == "changed after approval" ? "editedInit" : "importedInit"));
    }

    [Theory]
    [InlineData("its code name", "Helper")]
    [InlineData("the action's name", "Imported")]
    public async Task Run_csharp_method_does_not_reach_into_a_locked_action(string by, string codeName)
    {
        var locked = Add("Imported", new ActionReview(), Code(Marking("imported"), by == "its code name" ? [("name", codeName)] : []));
        var caller = Add("Caller", null, Method(codeName), new SubActionDefinition { Type = CaptureSubAction.Id });

        var run = await _bot.RunAsync(caller);

        Assert.False(run.Success);
        Assert.Contains("is locked", run.Error, StringComparison.Ordinal);
        Assert.Null(_bot.Capture.Args);
        Assert.Null(_bot.Globals.GetValue("importedInit"));
        Assert.Null(_bot.Globals.GetValue("importedRan"));

        Approve(locked);
        run = await _bot.RunAsync(_bot.Profile.Snapshot.FindAction("Caller")!);
        Assert.True(run.Success, run.Error);
        Assert.Equal(true, _bot.Globals.GetValue("importedRan"));
    }

    [Fact]
    public async Task CPH_ExecuteMethod_answers_false_for_code_in_a_locked_action()
    {
        Add("Imported", new ActionReview(), Code(Marking("imported"), ("name", "Helper")));
        var caller = Add("Caller", null, Code("""Args["ok"] = CPH.ExecuteMethod("Helper", "Mark");"""),
            new SubActionDefinition { Type = CaptureSubAction.Id });

        var run = await _bot.RunAsync(caller);

        Assert.True(run.Success, run.Error);
        Assert.Equal(false, _bot.Capture.Args!["ok"]);
        Assert.Null(_bot.Globals.GetValue("importedInit"));
        Assert.Null(_bot.Globals.GetValue("importedRan"));
        Assert.Contains(_bot.Log.Recent(), e => e.Message.Contains("is locked"));
    }

    [Fact]
    public async Task A_locked_import_does_not_take_over_a_name_the_streamers_own_code_has()
    {
        Add("Imported", new ActionReview(), Code(Marking("imported"), ("name", "Helper")));
        Add("Mine", null, Code(Marking("mine"), ("name", "Helper")));

        var run = await _bot.RunAsync(Add("Caller", null, Method("Helper")));

        Assert.True(run.Success, run.Error);
        Assert.Equal(true, _bot.Globals.GetValue("mineRan"));
        Assert.Null(_bot.Globals.GetValue("importedRan"));
    }
}
