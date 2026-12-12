import struct, sys, json

MAGIC = 0x07230203
NAMES = {5: "OpName", 6: "OpMemberName", 71: "OpDecorate", 72: "OpMemberDecorate", 15: "OpEntryPoint",
         16: "OpExecutionMode", 30: "OpTypeStruct", 32: "OpTypePointer", 25: "OpTypeImage",
         27: "OpTypeSampledImage", 59: "OpVariable", 21: "OpTypeInt", 22: "OpTypeFloat",
         23: "OpTypeVector", 24: "OpTypeMatrix", 28: "OpTypeArray", 29: "OpTypeRuntimeArray",
         43: "OpConstant", 20: "OpTypeBool", 19: "OpTypeVoid"}
DEC = {1: "Block", 2: "BufferBlock", 11: "BuiltIn", 30: "Location", 33: "Binding", 34: "DescriptorSet",
       35: "Offset", 36: "ArrayStride", 37: "MatrixStride", 3: "RowMajor", 4: "ColMajor"}


def u32(data, i):
    return data[i]


def read_string(words):
    raw = b"".join(struct.pack("<I", w) for w in words)
    s = raw.split(b"\x00", 1)[0]
    return s.decode("utf-8", "replace")


def parse(path):
    b = open(path, "rb").read()
    if len(b) < 20:
        return None
    magic, ver, gen, bound, schema = struct.unpack_from("<5I", b, 0)
    if magic != MAGIC:
        return None
    words = struct.unpack_from("<%dI" % (len(b) // 4), b, 0)
    names, member_names, decos, mdecos = {}, {}, {}, {}
    entry_points, types, consts, variables = [], {}, {}, []
    i = 5
    while i < len(words):
        wc = words[i] >> 16
        op = words[i] & 0xFFFF
        if wc == 0:
            break
        args = words[i + 1:i + wc]
        if op == 15 and len(args) >= 2:
            entry_points.append({"model": args[0], "id": args[1], "name": read_string(args[2:])})
        elif op == 5 and len(args) >= 2:
            names[args[0]] = read_string(args[2:])
        elif op == 6 and len(args) >= 3:
            member_names[(args[0], args[1])] = read_string(args[3:])
        elif op == 71 and len(args) >= 2:
            decos.setdefault(args[0], []).append(tuple(args[1:]))
        elif op == 72 and len(args) >= 3:
            mdecos.setdefault((args[0], args[1]), []).append(tuple(args[2:]))
        elif op in (21, 22) and len(args) >= 2:
            types[args[0]] = ("int" if op == 21 else "float", args[1])
        elif op == 20:
            types[args[0]] = ("bool",)
        elif op == 23 and len(args) >= 3:
            types[args[0]] = ("vec", args[1], args[2])
        elif op == 24 and len(args) >= 3:
            types[args[0]] = ("mat", args[1], args[2])
        elif op == 30:
            types[args[0]] = ("struct", list(args[1:]))
        elif op == 28 and len(args) >= 3:
            types[args[0]] = ("array", args[1], args[2])
        elif op == 32 and len(args) >= 3:
            types[args[0]] = ("ptr", args[1], args[2])
        elif op == 25:
            types[args[0]] = ("image",)
        elif op == 27 and len(args) >= 2:
            types[args[0]] = ("sampled", args[1])
        elif op == 43 and len(args) >= 3:
            consts[args[0]] = args[2:]
        elif op == 59 and len(args) >= 3:
            variables.append({"id": args[1], "ptr": args[0], "storage": args[2], "init": args[3] if len(args) > 3 else None})
        i += wc

    def typename(tid, depth=0):
        t = types.get(tid)
        if not t or depth > 6:
            return "?"
        if t[0] in ("int", "float"):
            return f"{t[0]}{t[1]}"
        if t[0] == "vec":
            return f"vec{t[2]}{typename(t[1], depth + 1)}"
        if t[0] == "mat":
            return f"mat{t[2]}x{typename(t[1], depth + 1)}"
        if t[0] == "array":
            n = consts.get(t[2], ("?",))[0]
            return f"{typename(t[1], depth + 1)}[{n}]"
        if t[0] == "struct":
            return "struct{" + ", ".join(typename(m, depth + 1) for m in t[1]) + "}"
        if t[0] == "ptr":
            return typename(t[2], depth + 1)
        if t[0] == "sampled":
            return typename(t[1], depth + 1)
        return t[0]

    result = {"file": path.split("\\")[-1], "entry_points": entry_points,
              "variables": [], "decorations": {}}
    for v in variables:
        t = types.get(v["ptr"])
        pointee = t[2] if t and t[0] == "ptr" else None
        d = {"id": v["id"], "name": names.get(v["id"], ""), "storage": v["storage"],
             "type": typename(pointee) if pointee else "?"}
        for dec in decos.get(v["id"], []):
            if dec[0] == 33:
                d["binding"] = dec[1]
            if dec[0] == 34:
                d["set"] = dec[1]
            if dec[0] == 30:
                d["location"] = dec[1]
        if decos.get(v["id"]) and any(x[0] == 11 for x in decos[v["id"]]):
            d["builtin"] = True
        if pointee and types.get(pointee) and types[pointee][0] == "struct":
            members = []
            for mi, mt in enumerate(types[pointee][1]):
                off = next((x[1] for x in mdecos.get((pointee, mi), []) if x[0] == 35), None)
                members.append({"i": mi, "name": member_names.get((pointee, mi), ""),
                                "off": off, "type": typename(mt)})
            d["members"] = members
        result["variables"].append(d)
    return result


if __name__ == "__main__":
    for p in sys.argv[1:]:
        r = parse(p)
        if r:
            print(json.dumps(r, ensure_ascii=False, indent=1))
