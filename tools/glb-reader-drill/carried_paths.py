"""Every `extensions` object and every `extras` value (any JSON type - the schema allows any) in a source file must sit
at a path the model CARRIES (review of PR #110):
the reader does not model what lives elsewhere, so the writer would drop it without a word, and the writer drill's
field compare - reader against reader - cannot see that. This reads the files' JSON directly and names the first
object at a path the model does not carry.

    python carried_paths.py <file.glb or .gltf>...      ->  CARRIED <n files> <k objects>   |   FAIL <file> <path>

One kind of object is neither carried nor a FAIL (2026-12-14): the Workshop's own note on an index accessor. Since
2026-12-08 the Model Splitter writes `accessors[].extras.hafSplitWeldCells` (editor/GlbDisconnectedParts.cs: the weld
cells a part was split with, so a later split of that file welds no coarser), and the Fuser's output keeps it. The
Splitter, Cutter and Fuser read it from the file's JSON; nothing reads it through the model, which has no accessors.
The registry's first source split after that date (the HMS Bellona, 2,973 such notes) turned this check red with no
code change. A file the model's writer wrote has lost the note - a later split of THAT file takes its weld cells from
the positions it sees, as every split did before - and that is the stated loss, counted here on every run. Only an
extras object made of these keys ALONE passes: one other key beside them is still a FAIL.
"""
import json, struct, sys

# a path is carried when it is one of these, or lies inside one (a nested extension inside a material's payload,
# a value inside an extras object); array indices are written [] - keep in step with HafModel's verbatim fields
CARRIED = (
    "asset.extras",                         # HafModel.AssetExtrasJson
    "materials[].extensions",               # HafMaterial.ExtensionsJson
    "materials[].extras",                   # HafMaterial.ExtrasJson
    "nodes[].extras",                       # HafNode.ExtrasJson
    "meshes[].extras",                      # HafMesh.ExtrasJson
    "scenes[].extras",                      # HafScene.ExtrasJson
    "samplers[].extensions", "samplers[].extras",   # HafModel.Samplers (the whole object, verbatim)
    "cameras[].extensions", "cameras[].extras", "cameras[].perspective.extensions", "cameras[].perspective.extras",
    "cameras[].orthographic.extensions", "cameras[].orthographic.extras",   # HafModel.Cameras (the whole object, verbatim)
)


# the Workshop's notes: per path, the keys an extras object there may consist of (all of them known, at least one present)
WORKSHOP_NOTES = {
    "accessors[].extras": ("hafSplitWeldCells",),   # GlbDisconnectedParts.SplitWeldCellsKey
}


def workshop_note(path, value):
    keys = WORKSHOP_NOTES.get(path)
    return bool(keys) and isinstance(value, dict) and len(value) > 0 and all(k in keys for k in value)


def carried(path):
    # inside a carried value everything is carried, whether reached through a key (".") or an array ("[]")
    return any(path == c or path.startswith(c + ".") or path.startswith(c + "[") for c in CARRIED)


def read_json(path):
    with open(path, "rb") as fh:
        head = fh.read(12)
        if len(head) == 12 and struct.unpack("<I", head[:4])[0] == 0x46546C67:
            clen, _ = struct.unpack("<II", fh.read(8))
            return json.loads(fh.read(clen).decode("utf-8"))
        fh.seek(0)
        return json.loads(fh.read().decode("utf-8"))


def walk(node, path, found, bad, notes):
    if isinstance(node, dict):
        for k, v in node.items():
            p = path + "." + k if path else k
            if k == "extras" or (k == "extensions" and isinstance(v, dict) and v):   # an empty extensions object carries nothing; an extras of any shape is data
                if k == "extras" and workshop_note(p, v):
                    notes.append(p)
                    continue          # the Workshop's note: not carried, and said so in the total
                found.append(p)
                if carried(p):
                    continue          # verbatim from here down: an extras nested inside it travels with it
                bad.append(p)
            walk(v, p, found, bad, notes)
    elif isinstance(node, list):
        for v in node:
            walk(v, path + "[]", found, bad, notes)


def main(files):
    total = 0; dropped = 0; with_notes = 0
    for f in files:
        found, bad, notes = [], [], []
        walk(read_json(f), "", found, bad, notes)
        total += len(found); dropped += len(notes); with_notes += 1 if notes else 0
        if bad:
            print(f"FAIL\t{f}\t{bad[0]} (and {len(bad) - 1} more)" if len(bad) > 1 else f"FAIL\t{f}\t{bad[0]}")
            return 1
    line = f"CARRIED\t{len(files)} files\t{total} extension/extras objects, every one at a path the model carries"
    if dropped:
        line += f"; {dropped} Workshop note(s) on index accessors in {with_notes} file(s) are NOT carried (hafSplitWeldCells: the writer drops them)"
    print(line)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
