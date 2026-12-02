using System.Reflection;
using System.Reflection.Emit;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal sealed record MethodCall(MethodBase Caller, MethodBase Callee);

internal static class MethodCalls
{
    private const BindingFlags _declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static
        | BindingFlags.DeclaredOnly;

    private const byte _twoByteOpCodePrefix = 0xFE;

    private static readonly Dictionary<short, OpCode> _opCodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(opCode => opCode.Value);

    internal static IEnumerable<MethodCall> In(Assembly assembly) =>
        assembly.GetTypes()
            .SelectMany(type => type.GetMethods(_declared).Cast<MethodBase>().Concat(type.GetConstructors(_declared)))
            .SelectMany(caller => CalleesOf(caller).Select(callee => new MethodCall(caller, callee)));

    private static IEnumerable<MethodBase> CalleesOf(MethodBase caller)
    {
        byte[] il = caller.GetMethodBody()?.GetILAsByteArray() ?? [];
        int position = 0;

        while (position < il.Length)
        {
            var opCode = ReadOpCode(il, ref position);

            if (opCode.OperandType == OperandType.InlineMethod)
            {
                yield return Resolve(caller, BitConverter.ToInt32(il, position));
            }

            position += OperandSize(opCode.OperandType, il, position);
        }
    }

    private static OpCode ReadOpCode(byte[] il, ref int position)
    {
        byte first = il[position++];

        return first == _twoByteOpCodePrefix
            ? _opCodes[unchecked((short)((first << 8) | il[position++]))]
            : _opCodes[first];
    }

    private static MethodBase Resolve(MethodBase caller, int token) =>
        caller.Module.ResolveMethod(
            token,
            caller.DeclaringType?.GetGenericArguments(),
            caller.IsGenericMethod ? caller.GetGenericArguments() : null)
        ?? throw new InvalidOperationException($"Token {token} of {caller.Name} names no method.");

    private static int OperandSize(OperandType operand, byte[] il, int position) => operand switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
        _ => 4,
    };
}
