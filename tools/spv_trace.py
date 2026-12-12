"""Trace a SPIR-V fragment shader's output back to its inputs.

The Aircraft Converter shaders ship without OpName, so this walks the SSA graph from the store to
the fragment output and prints every operation that feeds it, resolving uniforms, textures and
constants to descriptor set / binding / member offsets.
"""
import struct
import sys

OPS = {
    1: "OpUndef", 2: "OpSourceContinued", 3: "OpSource", 4: "OpSourceExtension", 5: "OpName",
    6: "OpMemberName", 7: "OpString", 8: "OpLine", 10: "OpExtension", 11: "OpExtInstImport",
    12: "OpExtInst", 14: "OpMemoryModel", 15: "OpEntryPoint", 16: "OpExecutionMode",
    17: "OpCapability", 19: "OpTypeVoid", 20: "OpTypeBool", 21: "OpTypeInt", 22: "OpTypeFloat",
    23: "OpTypeVector", 24: "OpTypeMatrix", 25: "OpTypeImage", 26: "OpTypeSampler",
    27: "OpTypeSampledImage", 28: "OpTypeArray", 29: "OpTypeRuntimeArray", 30: "OpTypeStruct",
    31: "OpTypeOpaque", 32: "OpTypePointer", 33: "OpTypeFunction", 41: "OpConstantTrue",
    42: "OpConstantFalse", 43: "OpConstant", 44: "OpConstantComposite", 45: "OpConstantSampler",
    46: "OpConstantNull", 48: "OpSpecConstantTrue", 49: "OpSpecConstantFalse",
    50: "OpSpecConstant", 51: "OpSpecConstantComposite", 54: "OpFunction", 55: "OpFunctionParameter",
    56: "OpFunctionEnd", 57: "OpFunctionCall", 59: "OpVariable", 61: "OpLoad", 62: "OpStore",
    65: "OpAccessChain", 66: "OpInBoundsAccessChain", 67: "OpPtrAccessChain", 70: "OpArrayLength",
    71: "OpGenericPtrMemSemantics", 79: "OpVectorExtractDynamic", 80: "OpVectorInsertDynamic",
    81: "OpVectorShuffle", 82: "OpCompositeConstruct", 83: "OpCompositeExtract",
    84: "OpCompositeInsert", 86: "OpCopyObject", 87: "OpTranspose",
    95: "OpImageSampleImplicitLod", 96: "OpImageSampleExplicitLod", 97: "OpImageSampleDrefImplicitLod",
    98: "OpImageSampleDrefExplicitLod", 99: "OpImageSampleProjImplicitLod", 100: "OpImageSampleProjExplicitLod",
    101: "OpImageSampleProjDrefImplicitLod", 102: "OpImageSampleProjDrefExplicitLod", 103: "OpImageFetch",
    105: "OpImageQuerySizeLod", 107: "OpImageQueryLevels", 108: "OpImageQuerySamples",
    109: "OpConvertFToU", 110: "OpConvertFToS", 111: "OpConvertSToF", 112: "OpConvertUToF",
    113: "OpUConvert", 114: "OpSConvert", 115: "OpFConvert", 116: "OpQuantizeToF16",
    117: "OpConvertPtrToU", 120: "OpConvertUToPtr", 121: "OpPtrCastToGeneric", 122: "OpGenericCastToPtr",
    124: "OpBitcast", 126: "OpSNegate", 127: "OpFNegate", 128: "OpIAdd", 129: "OpFAdd", 130: "OpISub",
    131: "OpFSub", 132: "OpIMul", 133: "OpFMul", 134: "OpUDiv", 135: "OpSDiv", 136: "OpFDiv",
    137: "OpUMod", 138: "OpSRem", 139: "OpSMod", 140: "OpFRem", 141: "OpFMod", 142: "OpVectorTimesScalar",
    144: "OpMatrixTimesScalar", 145: "OpVectorTimesMatrix", 146: "OpMatrixTimesVector",
    148: "OpOuterProduct", 149: "OpDot", 150: "OpIAddCarry", 151: "OpISubBorrow",
    154: "OpAny", 155: "OpAll", 156: "OpIsNan", 157: "OpIsInf", 164: "OpLogicalEqual",
    165: "OpLogicalNotEqual", 166: "OpLogicalOr", 167: "OpLogicalAnd", 168: "OpLogicalNot",
    169: "OpSelect", 170: "OpIEqual", 171: "OpINotEqual", 172: "OpUGreaterThan",
    173: "OpSGreaterThan", 174: "OpUGreaterThanEqual", 175: "OpSGreaterThanEqual",
    176: "OpULessThan", 177: "OpSLessThan", 178: "OpULessThanEqual", 179: "OpSLessThanEqual",
    180: "OpFOrdEqual", 181: "OpFUnordEqual", 182: "OpFOrdNotEqual", 183: "OpFUnordNotEqual",
    184: "OpFOrdLessThan", 185: "OpFUnordLessThan", 186: "OpFOrdGreaterThan", 187: "OpFUnordGreaterThan",
    188: "OpFOrdLessThanEqual", 189: "OpFUnordLessThanEqual", 190: "OpFOrdGreaterThanEqual",
    191: "OpFUnordGreaterThanEqual", 194: "OpShiftRightLogical", 195: "OpShiftRightArithmetic",
    196: "OpShiftLeftLogical", 197: "OpBitwiseOr", 198: "OpBitwiseXor", 199: "OpBitwiseAnd",
    200: "OpNot", 207: "OpBitFieldInsert", 208: "OpBitFieldSExtract", 209: "OpBitFieldUExtract",
    210: "OpBitReverse", 211: "OpBitCount", 224: "OpControlBarrier", 225: "OpMemoryBarrier",
    227: "OpAtomicIAdd", 234: "OpPhi", 245: "OpLoopMerge", 246: "OpSelectionMerge", 247: "OpLabel",
    248: "OpBranch", 249: "OpBranchConditional", 250: "OpSwitch", 251: "OpKill", 252: "OpReturn",
    253: "OpReturnValue", 254: "OpUnreachable", 255: "OpLifetimeStart", 256: "OpLifetimeStop",
}

DECORATION_OFFSET = 35
DECORATION_LOCATION = 30
DECORATION_BINDING = 33
DECORATION_DESCRIPTOR_SET = 34


def parse(path):
    data = open(path, "rb").read()
    magic, version, generator, bound, schema = struct.unpack_from("<IIIII", data, 0)
    words = struct.unpack_from("<%dI" % ((len(data) - 20) // 4), data, 20)
    instrs = []
    i = 0
    while i < len(words):
        w = words[i]
        op = w & 0xFFFF
        cnt = w >> 16
        args = words[i + 1:i + cnt]
        instrs.append((op, args))
        i += cnt
    return data, instrs


def main(path, focus=None):
    data, instrs = parse(path)

    idtype = {}       # id -> type id
    types = {}        # id -> ("float", bits) etc
    consts = {}       # id -> value
    var_set = {}      # id -> (set, binding, storage class)
    decorations = {}  # (target, member) -> {kind: value}
    struct_members = {}  # struct type id -> [member type ids]
    struct_offsets = {}  # struct type id -> {member: offset}
    funcs = []

    for op, a in instrs:
        name = OPS.get(op, f"Op{op}")
        if name in ("OpTypeFloat", "OpTypeInt") and len(a) >= 2:
            types[a[0]] = (name, a[1])
        elif name == "OpTypeVector":
            types[a[0]] = ("vec", a[1], a[2])
        elif name == "OpTypeMatrix":
            types[a[0]] = ("mat", a[1], a[2])
        elif name == "OpTypePointer":
            types[a[0]] = ("ptr", a[1], a[2])
        elif name == "OpTypeStruct":
            struct_members[a[0]] = list(a[1:])
        elif name == "OpConstant" and len(a) >= 3:
            consts[a[1]] = a[2]
        elif name == "OpVariable" and len(a) >= 3:
            var_set[a[1]] = (a[0], a[2])
        elif name == "OpDecorate" and len(a) >= 3:
            decorations.setdefault((a[0], None), {})[a[1]] = a[2]
        elif name == "OpMemberDecorate" and len(a) >= 4:
            decorations.setdefault((a[0], a[1]), {})[a[2]] = a[3]
        elif name in ("OpFunction", "OpLabel", "OpFunctionEnd"):
            funcs.append(name)

    for (target, member), deco in decorations.items():
        if member is not None and DECORATION_OFFSET in deco:
            struct_offsets.setdefault(target, {})[member] = deco[DECORATION_OFFSET]

    # variables -> which descriptor set/binding
    bindings = {}
    for target, deco in decorations.items():
        if target[1] is None and DECORATION_BINDING in deco:
            bindings[target[0]] = (deco.get(DECORATION_DESCRIPTOR_SET), deco[DECORATION_BINDING])

    defining = {}
    for idx, (op, a) in enumerate(instrs):
        name = OPS.get(op, "")
        if not a or name.startswith("OpType") or name.startswith("OpDecorate") or name.startswith("OpMember"):
            continue
        if name in ("OpName", "OpMemberName", "OpExecutionMode", "OpCapability", "OpExtension",
                    "OpExtInstImport", "OpMemoryModel", "OpEntryPoint", "OpSource", "OpSourceContinued",
                    "OpSourceExtension", "OpStore", "OpBranch", "OpBranchConditional", "OpSelectionMerge",
                    "OpLoopMerge", "OpFunctionEnd", "OpReturn", "OpReturnValue", "OpKill", "OpUnreachable"):
            continue
        if name == "OpLabel":
            defining[a[0]] = idx
        elif len(a) >= 2:
            defining[a[1]] = idx

    def var_name(var_id):
        t, storage = var_set.get(var_id, (None, None))
        if var_id in bindings:
            s, b = bindings[var_id]
            return f"set{s}bind{b}(storage {storage})"
        return f"var{var_id}(storage {storage})"

    def struct_info(type_id):
        return struct_members.get(type_id)

    def describe_access_chain(instr_idx, indent):
        op, a = instrs[instr_idx]
        base, rest = a[2], a[3:]
        lines = []
        for idx in rest:
            if idx in consts:
                lines.append(f"[{consts[idx]}]")
            else:
                lines.append(f"[dyn:{idx}]")
        return "".join(lines)

    # locate the store to Output (execution model fragment output variable)
    output_var = None
    for var_id, (ptr_type, storage) in var_set.items():
        if storage != 3:
            continue
        deco = decorations.get((var_id, None), {})
        if deco.get(DECORATION_LOCATION, 0) == 0:
            output_var = var_id
            break

    print("output variable:", var_name(output_var) if output_var else "?")

    store_idx = None
    for idx, (op, a) in enumerate(instrs):
        if OPS.get(op) == "OpStore" and output_var is not None and a[0] == output_var:
            store_idx = idx
    if store_idx is None:
        print("no direct store to the output variable (composite or pointer chain?)")
        # fall back: any store mentioning a pointer chain from the output
        for idx, (op, a) in enumerate(instrs):
            if OPS.get(op) == "OpStore":
                store_idx = idx
        if store_idx is not None:
            print("using last OpStore at", store_idx)

    seen = set()

    def trace(ident, depth=0, max_depth=14):
        if depth > max_depth:
            return
        idx = defining.get(ident)
        if idx is None:
            if ident in consts:
                print("  " * depth + f"%{ident} = const {consts[ident]}")
            return
        op, a = instrs[idx]
        name = OPS.get(op, f"Op{op}")
        extra = ""
        if name == "OpAccessChain":
            extra = describe_access_chain(idx, depth)
            # describe the UBO member offset
            base_id = a[2]
            if base_id in var_set:
                ptr_type = var_set[base_id][0]
                pointee = types.get(ptr_type, (None, None, None))[2]
                offs = struct_offsets.get(pointee, {})
                if len(a) > 3 and a[3] in consts:
                    extra += f" -> +{offs.get(consts[a[3]], '?')}"
        if name in ("OpLoad", "OpAccessChain", "OpImageSampleImplicitLod"):
            extra += f" src={a[2] if name != 'OpImageSampleImplicitLod' else ''}"
        print("  " * depth + f"%{ident} = {name}{extra}")
        for arg in a:
            if arg in defining and arg not in seen:
                seen.add(arg)
                trace(arg, depth + 1, max_depth)

    if store_idx is not None:
        op, a = instrs[store_idx]
        print(f"OpStore ptr=%{a[0]} value=%{a[1]}")
        trace(a[1], 0, 30)


if __name__ == "__main__":
    main(sys.argv[1])
