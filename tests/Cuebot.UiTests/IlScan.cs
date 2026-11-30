using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace Cuebot.UiTests;

/// <summary>Reads what compiled methods call, for the tests that prove what code cannot reach.</summary>
internal static class IlScan
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!).ToDictionary(c => c.Value);

    public static bool IsOurs(Assembly assembly) => assembly.GetName().Name!.StartsWith("Cuebot", StringComparison.Ordinal);

    public static IEnumerable<MethodBase> Methods(Type type)
    {
        IEnumerable<MethodBase> methods = [.. type.GetMethods(Declared), .. type.GetConstructors(Declared)];
        return methods.Concat(type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(Methods));
    }

    /// <summary>The members one method's code names.</summary>
    public static IEnumerable<(OpCode Code, MemberInfo Member)> References(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } il) yield break;
        var typeArgs = method.DeclaringType is { IsGenericType: true } t ? t.GetGenericArguments() : null;
        var methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (var i = 0; i < il.Length;)
        {
            var value = il[i++];
            var code = value == 0xFE ? Codes[(short)(0xFE00 | il[i++])] : Codes[value];
            switch (code.OperandType)
            {
                case OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok:
                    yield return (code, method.Module.ResolveMember(BitConverter.ToInt32(il, i), typeArgs, methodArgs)!);
                    i += 4;
                    break;
                case OperandType.InlineSig:
                    throw new InvalidOperationException($"{method.DeclaringType}.{method.Name} calls through a pointer, which this scan cannot follow");
                case OperandType.InlineSwitch:
                    i += 4 + 4 * BitConverter.ToInt32(il, i);
                    break;
                case OperandType.InlineI8 or OperandType.InlineR:
                    i += 8;
                    break;
                case OperandType.InlineBrTarget or OperandType.InlineI or OperandType.InlineString or OperandType.ShortInlineR:
                    i += 4;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                    i += 1;
                    break;
            }
        }
    }

    /// <summary>
    /// Everything the roots can reach: our methods, followed all the way, and the members of other assemblies they use. A
    /// method counts as reached when its address is taken (lambdas), and so does every virtual method of every type that is
    /// made on the way (so calls through interfaces and base classes are covered), and static constructors.
    /// </summary>
    public static (HashSet<MethodBase> Ours, HashSet<MemberInfo> Outside) Reach(IEnumerable<MethodBase> roots)
    {
        var ours = new HashSet<MethodBase>();
        var outside = new HashSet<MemberInfo>();
        var made = new HashSet<Type>();
        var queue = new Queue<MethodBase>();
        foreach (var root in roots) Enqueue(root);
        while (queue.TryDequeue(out var method))
        {
            foreach (var (_, member) in References(method))
            {
                switch (member)
                {
                    case MethodBase called:
                        Touch(called.DeclaringType);
                        if (called.IsGenericMethod) foreach (var a in called.GetGenericArguments()) Make(a);
                        if (called is ConstructorInfo) Make(called.DeclaringType!);
                        if (IsOurs(called.Module.Assembly)) Enqueue(called);
                        else outside.Add(Definition(called));
                        break;
                    case FieldInfo field:
                        Touch(field.DeclaringType);
                        if (!IsOurs(field.Module.Assembly)) outside.Add(field);
                        break;
                    case Type type:
                        Make(type);
                        break;
                }
            }
        }
        return (ours, outside);

        void Enqueue(MethodBase method)
        {
            var definition = Definition(method);
            if (!ours.Add(definition)) return;
            queue.Enqueue(definition);
            Touch(definition.DeclaringType);
            // Compiler-made state machines are started by the framework.
            if (definition.GetCustomAttribute<StateMachineAttribute>() is { } machine) Make(machine.StateMachineType);
        }

        void Touch(Type? type)
        {
            if (type is null) return;
            if (type.IsGenericType) foreach (var a in type.GetGenericArguments()) if (!a.IsGenericParameter) Make(a);
            type = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
            if (IsOurs(type.Assembly) && type.TypeInitializer is { } initializer) Enqueue(initializer);
        }

        void Make(Type type)
        {
            if (type.HasElementType) type = type.GetElementType()!;
            if (type.IsGenericParameter) return;
            Touch(type);
            type = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
            if (!IsOurs(type.Assembly) || type.IsInterface || !made.Add(type)) return;
            for (var t = type; t is not null && IsOurs(t.Assembly); t = t.BaseType is { IsGenericType: true } g ? g.GetGenericTypeDefinition() : t.BaseType)
                foreach (var m in t.GetMethods(Declared).Where(m => m.IsVirtual && !m.IsAbstract)) Enqueue(m);
        }
    }

    private static MethodBase Definition(MethodBase method) =>
        method.DeclaringType is { IsArray: true } ? method   // the runtime's own array accessors
        : method.Module.ResolveMethod(method.MetadataToken) ?? throw new InvalidOperationException($"{method} has no definition");
}
