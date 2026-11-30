using System.Security.Cryptography;
using System.Text;

namespace Cuebot.Core.Actions;

/// <summary>
/// A hash of what an action does: its steps (types, settings, on/off, weights, branches) and how they run. What does
/// not change what a run does is left out: the name, group, triggers, queue settings, step ids and canvas positions.
/// </summary>
public static class ActionDefinitionHash
{
    public static string Of(ActionDefinition action)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(action.RandomAction);
            writer.Write(action.ConcurrentSubActions);
            Write(writer, action.SubActions);
        }
        return Convert.ToHexStringLower(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
    }

    private static void Write(BinaryWriter writer, List<SubActionDefinition> steps)
    {
        writer.Write(steps.Count);
        foreach (var step in steps)
        {
            writer.Write(step.Type);
            writer.Write(step.Enabled);
            writer.Write(step.Weight);
            writer.Write(step.EditedBy?.ToString() ?? "");   // decides whether later code steps may run
            writer.Write(step.Parameters.Count);
            foreach (var (key, value) in step.Parameters.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                writer.Write(key);
                writer.Write(value ?? "");
            }
            // The editor adds empty branches just by showing them.
            var branches = step.Branches.Where(b => b.Value.Count > 0).OrderBy(b => b.Key, StringComparer.Ordinal).ToArray();
            writer.Write(branches.Length);
            foreach (var (name, children) in branches)
            {
                writer.Write(name);
                Write(writer, children);
            }
        }
    }
}
