using System;
using System.Linq;
using System.Reflection;
using Mono.Cecil.Cil;
using MonoMod.Cil;

namespace CRC3D3_Tracy;

/// <summary>
/// Rewrites a method's IL into <c>zone = begin(location, 1); try { body } finally { end(zone); }</c>.
/// The location is a constant in the code, so a call costs nothing but the two calls into Tracy: a Harmony prefix
/// would look up the method and then its location every time.
/// </summary>
static class ZoneWeaver
{
    public static void Wrap(ILContext il, IntPtr location, MethodInfo begin, MethodInfo end)
    {
        var body = il.Body;
        var code = body.Instructions;
        var processor = body.GetILProcessor();

        var zone = new VariableDefinition(il.Import(begin.ReturnType));
        body.Variables.Add(zone);
        body.InitLocals = true;
        var returnType = il.Method.ReturnType;
        VariableDefinition result = null;
        if (returnType.FullName != "System.Void")
            body.Variables.Add(result = new VariableDefinition(returnType));

        var first = code[0];
        var finallyStart = processor.Create(OpCodes.Ldloc, zone);
        var ret = processor.Create(OpCodes.Ret);
        var exit = result == null ? ret : processor.Create(OpCodes.Ldloc, result);

        // A return cannot leave a try block: keep the value, leave, and return after the finally.
        // The instruction is changed in place, so that jumps to it still arrive.
        foreach (var instruction in code.Where(i => i.OpCode == OpCodes.Ret).ToArray())
        {
            int index = code.IndexOf(instruction);
            // A tail call would return from inside the try
            if (index >= 2 && code[index - 2].OpCode == OpCodes.Tail)
                code[index - 2].OpCode = OpCodes.Nop;
            if (result == null)
            {
                instruction.OpCode = OpCodes.Leave;
                instruction.Operand = exit;
            }
            else
            {
                instruction.OpCode = OpCodes.Stloc;
                instruction.Operand = result;
                processor.InsertAfter(instruction, processor.Create(OpCodes.Leave, exit));
            }
        }

        // Handlers that ran to the end of the method now end where ours begins
        foreach (var handler in body.ExceptionHandlers)
            handler.HandlerEnd ??= finallyStart;

        foreach (var instruction in new[]
        {
            processor.Create(OpCodes.Ldc_I8, location.ToInt64()),
            processor.Create(OpCodes.Conv_I),
            processor.Create(OpCodes.Ldc_I4_1),
            processor.Create(OpCodes.Call, il.Import(begin)),
            processor.Create(OpCodes.Stloc, zone),
        })
            processor.InsertBefore(first, instruction);

        processor.Append(finallyStart);
        processor.Append(processor.Create(OpCodes.Call, il.Import(end)));
        processor.Append(processor.Create(OpCodes.Endfinally));
        processor.Append(exit);
        if (exit != ret)
            processor.Append(ret);

        // Last in the list: the outermost one
        body.ExceptionHandlers.Add(new ExceptionHandler(ExceptionHandlerType.Finally)
        {
            TryStart = first,
            TryEnd = finallyStart,
            HandlerStart = finallyStart,
            HandlerEnd = exit,
        });
    }
}
