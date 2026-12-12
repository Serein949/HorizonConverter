using System.Text;

namespace PreviewRender;

/// <summary>
/// Emits the tiny debug fragment shaders used to validate the harness: one that writes a constant
/// colour, one that shows the interpolated UV set. Hand-written SPIR-V keeps the tool free of a
/// GLSL compiler dependency.
/// </summary>
internal static class SpirvBuilder
{
    public static byte[] Build(string kind)
    {
        List<uint> w = [];
        uint next = 1;

        uint NewId() => next++;

        void Op(ushort opcode, params uint[] operands)
        {
            w.Add(((uint)(operands.Length + 1) << 16) | opcode);
            w.AddRange(operands);
        }

        void LiteralString(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text + "\0");
            int padded = (bytes.Length + 3) / 4 * 4;
            byte[] buffer = new byte[padded];
            bytes.CopyTo(buffer, 0);
            for (int i = 0; i < padded; i += 4) w.Add(BitConverter.ToUInt32(buffer, i));
        }

        uint idVoid = NewId(), idF32 = NewId(), idVec2 = NewId(), idVec4 = NewId(),
            idFnType = NewId(), idPtrIn = NewId(), idPtrOut = NewId(),
            idInUv = NewId(), idOutColor = NewId(), idMain = NewId(), idLabel = NewId(),
            idZero = NewId(), idOne = NewId();

        uint NeedVec4() => NewId();
        uint NeedF32() => NewId();

        uint inUv = idInUv, outColor = idOutColor;

        Op(17, 1);                                   // OpCapability Shader
        Op(14, 0, 1);                                // OpMemoryModel Logical GLSL450

        // OpEntryPoint Fragment %main "main" %in_uv %out_color - the literal name has to be part
        // of the instruction word count, so it cannot go through the Op() helper.
        List<uint> entry = [4u, idMain];
        byte[] nameBytes = Encoding.UTF8.GetBytes("main\0");
        byte[] namePadded = new byte[(nameBytes.Length + 3) / 4 * 4];
        nameBytes.CopyTo(namePadded, 0);
        for (int i = 0; i < namePadded.Length; i += 4) entry.Add(BitConverter.ToUInt32(namePadded, i));
        entry.Add(inUv);
        entry.Add(outColor);
        w.Add(((uint)(entry.Count + 1) << 16) | 15);
        w.AddRange(entry);

        Op(16, idMain, 7);                           // OpExecutionMode %main OriginUpperLeft

        Op(19, idVoid);                              // %void = OpTypeVoid
        Op(22, idF32, 32);                           // %f32 = OpTypeFloat 32
        Op(23, idVec2, idF32, 2);                    // %v2 = OpTypeVector %f32 2
        Op(23, idVec4, idF32, 4);                    // %v4 = OpTypeVector %f32 4
        Op(33, idFnType, idVoid);                    // %fn = OpTypeFunction %void
        Op(32, idPtrIn, 1, idVec2);                  // %pin = OpTypePointer Input %v2
        Op(32, idPtrOut, 3, idVec4);                 // %pout = OpTypePointer Output %v4
        Op(71, inUv, 30, 2);                         // Location 2 on the uv input
        Op(71, outColor, 30, 0);                     // Location 0 on the colour output
        Op(43, idF32, idZero, 0u);                   // 0.0
        Op(43, idF32, idOne, 0x3F800000u);           // 1.0

        Op(54, idVoid, idMain, 0, idFnType);         // %main = OpFunction
        Op(248, idLabel);                            // OpLabel
        Op(59, idPtrIn, inUv, 1);                    // OpVariable Input
        Op(59, idPtrOut, outColor, 3);               // OpVariable Output

        if (kind == "const")
        {
            uint color = NeedVec4();
            Op(80, idVec4, color, idOne, idZero, idOne, idOne);   // vec4(1,0,1,1)
            Op(62, outColor, color);
        }
        else
        {
            uint uv = NeedVec4();
            uint u = NeedF32(), v = NeedF32();
            uint color = NeedVec4();
            Op(61, idVec2, uv, inUv);                             // uv = load %in_uv
            Op(81, idF32, u, uv, 0);                              // u = uv.x
            Op(81, idF32, v, uv, 1);                              // v = uv.y
            Op(80, idVec4, color, u, v, idZero, idOne);           // vec4(u, v, 0, 1)
            Op(62, outColor, color);
        }

        Op(253);                                     // OpReturn
        Op(56);                                      // OpFunctionEnd

        byte[] result = new byte[20 + w.Count * 4];
        BitConverter.GetBytes(0x07230203u).CopyTo(result, 0);
        BitConverter.GetBytes(0x00010000u).CopyTo(result, 4);
        BitConverter.GetBytes(0u).CopyTo(result, 8);
        BitConverter.GetBytes(next).CopyTo(result, 12);
        BitConverter.GetBytes(0u).CopyTo(result, 16);
        for (int i = 0; i < w.Count; i++) BitConverter.GetBytes(w[i]).CopyTo(result, 20 + i * 4);
        return result;
    }
}
