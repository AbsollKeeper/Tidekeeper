# Builds rod_painter.html from the template and the model the mod exported
# (BepInEx/config/Tidekeeper_models/FishingRod.json, written when a Rod Stand is opened with DetailedLog on).
# usage: python make_rod_painter.py <FishingRod.json> <out.html> [parts map .txt]
import json, sys, os
here = os.path.dirname(os.path.abspath(__file__))
src, out = sys.argv[1], sys.argv[2]
model = json.load(open(src, encoding="utf-8"))
if len(sys.argv) > 3:   # a parts map to show on this model (checking the cast rod)
    model["preset"] = open(sys.argv[3], encoding="utf-8").read().strip()
    counts = [len(p["t"]) // 3 for p in model["parts"]]
    model["presetNote"] = "Your map on the " + model.get("name", "model") + ": " + ("same triangles, it fits." if len(model["preset"]) in counts else "different triangles " + str(counts) + " vs " + str(len(model["preset"])) + ", it does not fit.")
    print(model["presetNote"])
assert model.get("parts"), "no parts in the export"
tpl = open(os.path.join(here, "rod_painter.template.html"), encoding="utf-8").read()
data = json.dumps(model, separators=(",", ":")).replace("</", "<\\/")
open(out, "w", encoding="utf-8").write(tpl.replace("__ROD__", data))
p = model["parts"][0]
print("ok:", len(model["parts"]), "part(s);", len(p["v"]) // 3, "verts;", "tex", p.get("texW"), "x", p.get("texH"), ";", os.path.getsize(out) // 1024, "KB")
