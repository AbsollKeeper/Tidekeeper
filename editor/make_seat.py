# Builds seat.html, the Rod Stand seat editor. Its head and style are the base editor's
# (Beastkeeper/editor/light/index.html, see COMO-FAZEMOS-MODS.md section 6), the body is seat.body.html.
# usage: python make_seat.py <FishingRod.json> <rod_parts.txt> <out.html> [rod scale]
import json, sys, os
here = os.path.dirname(os.path.abspath(__file__))
base = open(os.path.join(here, "..", "..", "Beastkeeper", "editor", "light", "index.html"), encoding="utf-8").read()
head = base[:base.index("</style>") + len("</style>")].replace("<title>Totem Light Spots</title>", "<title>Rod Stand Seat</title>")
body = open(os.path.join(here, "seat.body.html"), encoding="utf-8").read()
model = json.load(open(sys.argv[1], encoding="utf-8"))
model["map"] = open(sys.argv[2], encoding="utf-8").read().strip()
model["scale"] = float(sys.argv[4]) if len(sys.argv) > 4 else 1.0
import base64
resd = os.path.dirname(os.path.abspath(sys.argv[2]))   # next to the parts map: the grip's handle and the shaft's dirt
for k in ("worn",):   # the shaft's dirt with a Bronze or Iron grip (RodLook.Dirty)
    f = os.path.join(resd, "rod_" + k + ".png")
    if os.path.exists(f): model[k] = "data:image/png;base64," + base64.b64encode(open(f, "rb").read()).decode()
f = os.path.join(resd, "rod_handle.txt")
if os.path.exists(f): model["handle"] = open(f, encoding="utf-8").read().strip()
data = json.dumps(model, separators=(",", ":")).replace("</", "<\\/")
open(sys.argv[3], "w", encoding="utf-8").write(head + "\n\n" + body.replace("__ROD__", data))
print("ok", os.path.getsize(sys.argv[3]) // 1024, "KB")
