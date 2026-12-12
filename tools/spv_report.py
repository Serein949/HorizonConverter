import sys, io, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import spv_info

for path in sys.argv[1:]:
    r = spv_info.parse(path)
    if not r:
        continue
    print("==", os.path.basename(path))
    for ep in r["entry_points"]:
        print("  entry", ep["name"], "model", ep["model"])
    inputs = [v for v in r["variables"] if "location" in v and v["storage"] == 1]
    outputs = [v for v in r["variables"] if "location" in v and v["storage"] == 3]
    uniforms = [v for v in r["variables"] if "set" in v]
    if inputs:
        print("  inputs:", ", ".join(f"{v['location']}={v['type']}" for v in sorted(inputs, key=lambda x: x['location'])))
    if outputs:
        print("  outputs:", ", ".join(f"{v['location']}={v['type']}" for v in sorted(outputs, key=lambda x: x['location'])))
    for v in sorted(uniforms, key=lambda x: (x.get('set', 0), x.get('binding', 0))):
        print(f"  set{v.get('set')}/bind{v.get('binding')} {v['storage']} {v['type']} {v.get('name','')}")
        for m in v.get("members", []):
            print(f"      +{m['off']}: {m['type']} {m['name']}")
