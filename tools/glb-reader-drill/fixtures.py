"""Synthetic glTF files for the shapes the registry does NOT have (review of PR #109 round 5 made the first one; the
round-trip diversity PR made a library of them). Every registry file is a Blender or Sketchfab export: .glb only,
float attributes, one tight buffer view per attribute, TRIANGLES only, one scene, LINEAR/STEP keys, 4 influences.
A reader that only ever saw those has not been tested on the rest of the specification. Each fixture here is small,
deterministic (no timestamps, no randomness), named for the one shape it exercises, and goes through BOTH drills:
the reader against Blender (values), the writer round trip (field by field) and back through Blender.

    python fixtures.py <outDir>        -> writes every fixture, prints one path per line

Blender notes, measured 2026-10-02 (Blender 5.1): it imports EVERY node, the other scenes' and the orphans' too (the
scenes fixture: 4 triangles drawn on both sides); POINTS become loose vertices and LINES loose edges (no faces, no
area); strips and fans arrive triangulated; normalized integer attributes arrive dequantized; a material is created
only when a primitive uses it, and one is INVENTED for a COLOR_0 primitive that has none.
"""
import base64, json, math, os, struct, sys, zlib

# ---------------------------------------------------------------------------------------------- a buffer builder
CT = {"b": 5120, "B": 5121, "h": 5122, "H": 5123, "I": 5125, "f": 5126}
NCOMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class Buf:
    """One glTF buffer with its views and accessors; every accessor tight unless `view` names a shared one."""

    def __init__(self):
        self.bytes = bytearray(); self.views = []; self.accessors = []

    def pad(self, n=4):
        while len(self.bytes) % n:
            self.bytes.append(0)

    def view(self, raw, stride=None, target=None):
        self.pad()
        v = {"buffer": 0, "byteOffset": len(self.bytes), "byteLength": len(raw)}
        if stride:
            v["byteStride"] = stride
        if target:
            v["target"] = target
        self.views.append(v); self.bytes.extend(raw)
        return len(self.views) - 1

    def accessor(self, data, fmt, kind, normalized=False, minmax=None, view=None, offset=0, count=None):
        n = NCOMP[kind]
        if view is None:
            raw = b"".join(struct.pack("<" + fmt * n, *(v if n > 1 else (v,))) for v in data)
            view = self.view(raw)
        a = {"bufferView": view, "byteOffset": offset, "componentType": CT[fmt], "type": kind, "count": count if count is not None else len(data)}
        if offset == 0:
            del a["byteOffset"]
        if normalized:
            a["normalized"] = True
        if minmax or (kind == "VEC3" and fmt == "f" and minmax is None and data):
            a["min"] = [min(v[i] for v in data) for i in range(n)]
            a["max"] = [max(v[i] for v in data) for i in range(n)]
        if kind == "SCALAR" and fmt == "f" and data and minmax is None:
            a["min"] = [min(data)]; a["max"] = [max(data)]
        self.accessors.append(a)
        return len(self.accessors) - 1

    def blob(self, raw):
        """An opaque view (an image), its index."""
        return self.view(raw)


def png(w, h, rgb):
    """A valid PNG of one colour, written by hand (no library): what an image loader and Blender both accept."""
    raw = b"".join(b"\x00" + bytes(rgb) * w for _ in range(h))

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


def write_glb(path, root, buf):
    buf.pad()
    root["buffers"] = [{"byteLength": len(buf.bytes)}]
    root["bufferViews"] = buf.views; root["accessors"] = buf.accessors
    js = json.dumps(root, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    while len(js) % 4:
        js += b" "
    with open(path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(buf.bytes)) + struct.pack("<II", len(js), 0x4E4F534A) + js + struct.pack("<II", len(buf.bytes), 0x004E4942) + bytes(buf.bytes))


def write_gltf(path, root, buf, bin_name):
    buf.pad()
    root["buffers"] = [{"byteLength": len(buf.bytes), "uri": bin_name}]
    root["bufferViews"] = buf.views; root["accessors"] = buf.accessors
    with open(os.path.join(os.path.dirname(path), bin_name), "wb") as f:
        f.write(bytes(buf.bytes))
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(root, f, indent=1, ensure_ascii=False)


def base(generator, **extra):
    r = {"asset": {"version": "2.0", "generator": "fixtures.py " + generator}}
    r.update(extra)
    return r


def grid(nx, ny, size=1.0):
    """A flat grid in XY: positions, normals, uvs, indices."""
    pos, nrm, uv = [], [], []
    for j in range(ny + 1):
        for i in range(nx + 1):
            pos.append((i * size / nx, j * size / ny, 0.0)); nrm.append((0.0, 0.0, 1.0)); uv.append((i / nx, 1 - j / ny))
    idx = []
    for j in range(ny):
        for i in range(nx):
            a = j * (nx + 1) + i; b = a + 1; c = a + nx + 1; d = c + 1
            idx += [a, b, d, a, d, c]
    return pos, nrm, uv, idx


# ---------------------------------------------------------------------------------------------- the fixtures

def fx_two_targets(out):
    """One animation driving TWO nodes whose channels end at different times (1 s and 2 s), one starting at 0.5 s:
    Blender 5.1 makes ONE slotted action spanning 0..2 s (review of PR #109, round 5)."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    idx = b.accessor([0, 1, 2], "H", "SCALAR")
    t_a = b.accessor([0.0, 1.0], "f", "SCALAR"); v_a = b.accessor([(0, 0, 0), (1, 0, 0)], "f", "VEC3")
    t_b = b.accessor([0.5, 2.0], "f", "SCALAR"); v_b = b.accessor([(0, 0, 0), (0, 1, 0)], "f", "VEC3")
    root = base("two_targets",
                meshes=[{"name": "tri", "primitives": [{"attributes": {"POSITION": pos}, "indices": idx}]}],
                nodes=[{"name": "A", "mesh": 0}, {"name": "B", "mesh": 0, "translation": [3, 0, 0]}],
                scenes=[{"nodes": [0, 1]}], scene=0,
                animations=[{"name": "both", "samplers": [{"input": t_a, "output": v_a}, {"input": t_b, "output": v_b}],
                             "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}},
                                          {"sampler": 1, "target": {"node": 1, "path": "translation"}}]}])
    write_glb(os.path.join(out, "two_targets.glb"), root, b)


def fx_normalized(out):
    """Normalized integer attributes, as quantizing exporters and many game rips write them: UV as unsigned short,
    colour as unsigned byte VEC3, joints as unsigned byte, weights as unsigned short; one skin of two joints with
    inverse bind matrices. The reader must dequantize every one; Blender does. No material anywhere: Blender invents
    one per mesh that has a COLOR_0 primitive without one (two meshes here -> two; the drill states that count)."""
    b = Buf()
    pos, nrm, uv, idx = grid(2, 2, 2.0)
    P = b.accessor(pos, "f", "VEC3"); N = b.accessor(nrm, "f", "VEC3")
    UV = b.accessor([(int(u * 65535), int(v * 65535)) for u, v in uv], "H", "VEC2", normalized=True, minmax=False)
    COL = b.accessor([(255, 128, 0)] * len(pos), "B", "VEC3", normalized=True, minmax=False)
    J = b.accessor([(0, 1, 0, 0)] * len(pos), "B", "VEC4", minmax=False)
    W = b.accessor([(int(0.75 * 65535), 65535 - int(0.75 * 65535), 0, 0)] * len(pos), "H", "VEC4", normalized=True, minmax=False)
    I = b.accessor(idx, "H", "SCALAR")
    ibm = b.accessor([(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1), (1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -1, 0, 1)], "f", "MAT4", minmax=False)
    P2 = b.accessor([(4, 0, 0), (5, 0, 0), (4, 1, 0)], "f", "VEC3"); COL2 = b.accessor([(0, 0, 255, 255)] * 3, "B", "VEC4", normalized=True, minmax=False)
    root = base("normalized",
                meshes=[{"name": "quad", "primitives": [{"attributes": {"POSITION": P, "NORMAL": N, "TEXCOORD_0": UV, "COLOR_0": COL, "JOINTS_0": J, "WEIGHTS_0": W}, "indices": I}]},
                        {"name": "tri", "primitives": [{"attributes": {"POSITION": P2, "COLOR_0": COL2}}]}],
                nodes=[{"name": "Mesh", "mesh": 0, "skin": 0}, {"name": "Root", "children": [2]}, {"name": "Tip", "translation": [0, 1, 0]}, {"name": "Tri", "mesh": 1}],
                skins=[{"name": "Skin", "joints": [1, 2], "inverseBindMatrices": ibm, "skeleton": 1}],
                scenes=[{"nodes": [0, 1, 3]}], scene=0)
    write_glb(os.path.join(out, "normalized.glb"), root, b)


def fx_interleaved(out):
    """One buffer view holding POSITION, NORMAL and TEXCOORD_0 interleaved (byteStride 32), accessors at byte offsets
    into it; UNSIGNED_INT indices for a small mesh; two primitives whose index accessors share one view at offsets."""
    b = Buf()
    pos, nrm, uv, idx = grid(3, 1)
    raw = bytearray()
    for p, n, t in zip(pos, nrm, uv):
        raw += struct.pack("<3f3f2f", *p, *n, *t)
    v = b.view(bytes(raw), stride=32, target=34962)
    P = b.accessor(pos, "f", "VEC3", view=v, offset=0, count=len(pos))
    N = b.accessor(nrm, "f", "VEC3", view=v, offset=12, count=len(pos), minmax=False)
    UV = b.accessor(uv, "f", "VEC2", view=v, offset=24, count=len(pos), minmax=False)
    half = len(idx) // 2
    iv = b.view(struct.pack("<%dI" % len(idx), *idx), target=34963)
    I1 = b.accessor(idx[:half], "I", "SCALAR", view=iv, offset=0, count=half, minmax=False)
    I2 = b.accessor(idx[half:], "I", "SCALAR", view=iv, offset=half * 4, count=len(idx) - half, minmax=False)
    root = base("interleaved",
                materials=[{"name": "left", "pbrMetallicRoughness": {"baseColorFactor": [1, 0, 0, 1]}}, {"name": "right", "pbrMetallicRoughness": {"baseColorFactor": [0, 0, 1, 1]}}],
                meshes=[{"name": "strip", "primitives": [{"attributes": {"POSITION": P, "NORMAL": N, "TEXCOORD_0": UV}, "indices": I1, "material": 0},
                                                         {"attributes": {"POSITION": P, "NORMAL": N, "TEXCOORD_0": UV}, "indices": I2, "material": 1}]}],
                nodes=[{"name": "Strip", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "interleaved.glb"), root, b)


def fx_modes(out):
    """Every primitive mode in one mesh: non-indexed TRIANGLES, TRIANGLE_STRIP, TRIANGLE_FAN, LINES, POINTS; and a
    second mesh of LINES only on its own node (a node that draws nothing: the preview must allocate nothing for it).
    Triangles as drawn: 2 + 2 + 3 = 7; the lines and points draw none (Blender: loose edges and vertices)."""
    b = Buf()
    tri = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 0, 0), (1, 1, 0), (0, 1, 0)], "f", "VEC3")
    strip = b.accessor([(2, 0, 0), (2, 1, 0), (3, 0, 0), (3, 1, 0)], "f", "VEC3")
    fan = b.accessor([(5, 0.5, 0), (4, 0, 0), (6, 0, 0), (6, 1, 0), (4, 1, 0), (4, 0, 0)], "f", "VEC3")
    fan_idx = b.accessor([0, 1, 2, 3, 4], "H", "SCALAR")
    lines = b.accessor([(7, 0, 0), (8, 0, 0), (7, 1, 0), (8, 1, 0)], "f", "VEC3")
    points = b.accessor([(9, 0, 0), (9, 1, 0), (9, 2, 0)], "f", "VEC3")
    wire = b.accessor([(10, 0, 0), (11, 0, 0), (11, 1, 0), (10, 1, 0)], "f", "VEC3")
    root = base("modes",
                meshes=[{"name": "modes", "primitives": [{"attributes": {"POSITION": tri}},
                                                         {"attributes": {"POSITION": strip}, "mode": 5},
                                                         {"attributes": {"POSITION": fan}, "indices": fan_idx, "mode": 6},
                                                         {"attributes": {"POSITION": lines}, "mode": 1},
                                                         {"attributes": {"POSITION": points}, "mode": 0}]},
                        {"name": "wire", "primitives": [{"attributes": {"POSITION": wire}, "mode": 2}]}],   # LINE_LOOP
                nodes=[{"name": "Modes", "mesh": 0}, {"name": "Wire", "mesh": 1}], scenes=[{"nodes": [0, 1]}], scene=0)
    write_glb(os.path.join(out, "modes.glb"), root, b)


def fx_external(out):
    """A .gltf with its buffer in a .bin beside it, one image in a .png file beside it and one as a data URI; the
    textured quad references both through two textures of one material (base colour, emissive)."""
    b = Buf()
    pos, nrm, uv, idx = grid(1, 1)
    P = b.accessor(pos, "f", "VEC3"); N = b.accessor(nrm, "f", "VEC3"); UV = b.accessor(uv, "f", "VEC2", minmax=False); I = b.accessor(idx, "H", "SCALAR")
    with open(os.path.join(out, "external_base.png"), "wb") as f:
        f.write(png(4, 4, (200, 40, 40)))
    data_uri = "data:image/png;base64," + base64.b64encode(png(2, 2, (0, 255, 0))).decode("ascii")
    root = base("external",
                images=[{"name": "base", "uri": "external_base.png"}, {"name": "glow", "uri": data_uri}],
                samplers=[{"magFilter": 9728, "minFilter": 9728, "wrapS": 33071, "wrapT": 33648}],
                textures=[{"source": 0, "sampler": 0}, {"source": 1}],
                materials=[{"name": "painted", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}, "metallicFactor": 0.0}, "emissiveTexture": {"index": 1}, "emissiveFactor": [1, 1, 1]}],
                meshes=[{"name": "quad", "primitives": [{"attributes": {"POSITION": P, "NORMAL": N, "TEXCOORD_0": UV}, "indices": I, "material": 0}]}],
                nodes=[{"name": "Quad", "mesh": 0}], scenes=[{"name": "Scene", "nodes": [0]}], scene=0)
    write_gltf(os.path.join(out, "external.gltf"), root, b, "external.bin")


def fx_cubic(out):
    """CUBICSPLINE translation and rotation (in-tangent, value, out-tangent per key), STEP scale, LINEAR rotation on
    the same node in a second animation, a third animation with no name. The pose both sides state is animation 0 at
    t = 0: translation (0, 2, 0) from the first key's VALUE, not its tangent."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3"); idx = b.accessor([0, 1, 2], "H", "SCALAR")
    t3 = b.accessor([0.0, 0.5, 1.0], "f", "SCALAR")
    tr = b.accessor([(0, 0, 0), (0, 2, 0), (1, 0, 0), (0, 0, 0), (1, 2, 0), (1, 0, 0), (0, 0, 0), (2, 2, 0), (0, 0, 0)], "f", "VEC3", minmax=False)
    s2 = math.sqrt(0.5)
    rot = b.accessor([(0, 0, 0, 0), (0, 0, 0, 1), (0, 0, 0, 0), (0, 0, 0, 0), (0, 0, s2, s2), (0, 0, 0, 0), (0, 0, 0, 0), (0, 0, 1, 0), (0, 0, 0, 0)], "f", "VEC4", minmax=False)
    t2 = b.accessor([0.0, 1.5], "f", "SCALAR")
    sc = b.accessor([(1, 1, 1), (2, 2, 2)], "f", "VEC3", minmax=False)
    rl = b.accessor([(0, 0, 0, 1), (0, s2, 0, s2)], "f", "VEC4", minmax=False)
    root = base("cubic",
                meshes=[{"name": "tri", "primitives": [{"attributes": {"POSITION": pos}, "indices": idx}]}],
                nodes=[{"name": "Mover", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0,
                animations=[{"name": "cubic", "samplers": [{"input": t3, "output": tr, "interpolation": "CUBICSPLINE"}, {"input": t3, "output": rot, "interpolation": "CUBICSPLINE"}],
                             "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}, {"sampler": 1, "target": {"node": 0, "path": "rotation"}}]},
                            {"name": "stepped", "samplers": [{"input": t2, "output": sc, "interpolation": "STEP"}, {"input": t2, "output": rl}],
                             "channels": [{"sampler": 0, "target": {"node": 0, "path": "scale"}}, {"sampler": 1, "target": {"node": 0, "path": "rotation"}}]},
                            {"samplers": [{"input": t2, "output": sc}], "channels": [{"sampler": 0, "target": {"node": 0, "path": "scale"}}]}])
    write_glb(os.path.join(out, "cubic.glb"), root, b)


def fx_scenes(out):
    """Two scenes, the default the SECOND one (both named, the first with extras); a node in no scene at all (orphan,
    with a mesh); a child placed by a matrix with a negative scale (mirrored winding). Both scenes and the orphan
    survive the round trip (review of PR #111: the non-default scene used to be dropped); Blender imports every node
    (the drill counts 4 triangles), a viewer - the Model Reader's preview - draws the default scene's B and D only."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3"); idx = b.accessor([0, 1, 2], "H", "SCALAR")
    root = base("scenes",
                meshes=[{"name": "tri", "primitives": [{"attributes": {"POSITION": pos}, "indices": idx}]}],
                nodes=[{"name": "A", "mesh": 0}, {"name": "B", "mesh": 0, "children": [3]}, {"name": "C", "mesh": 0, "translation": [10, 0, 0]},
                       {"name": "D", "mesh": 0, "matrix": [-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 2, 0, 1]}],
                scenes=[{"name": "First", "nodes": [0], "extras": {"camera": "front"}}, {"name": "Second", "nodes": [1]}], scene=1)
    write_glb(os.path.join(out, "scenes.glb"), root, b)


def fx_materials(out):
    """Material variety on four primitives of one mesh: MASK with cutoff and double-sided, a base-colour texture on
    TEXCOORD_1 and an occlusion of strength 0.5, a normal map of scale 2; BLEND with emissive texture, factor and
    KHR_materials_emissive_strength and KHR_materials_specular with a texture; KHR_materials_unlit; a material with
    no pbr block and a unicode name. Two textures share one image; one texture has no sampler; the sampler sets all
    four fields. Extras of every JSON type on asset, node, mesh and material. Tangents with both handednesses."""
    b = Buf()
    pos, nrm, uv, idx = grid(2, 1)
    P = b.accessor(pos, "f", "VEC3"); N = b.accessor(nrm, "f", "VEC3")
    UV0 = b.accessor(uv, "f", "VEC2", minmax=False); UV1 = b.accessor([(v, u) for u, v in uv], "f", "VEC2", minmax=False)
    T = b.accessor([(1, 0, 0, 1 if i % 2 == 0 else -1) for i in range(len(pos))], "f", "VEC4", minmax=False)
    C = b.accessor([(0.2, 0.4, 0.6, 1.0)] * len(pos), "f", "VEC4", minmax=False)
    I = b.accessor(idx, "H", "SCALAR")
    img = b.blob(png(4, 4, (90, 90, 200))); img2 = b.blob(png(2, 2, (255, 255, 255)))
    attrs = {"POSITION": P, "NORMAL": N, "TANGENT": T, "TEXCOORD_0": UV0, "TEXCOORD_1": UV1, "COLOR_0": C}
    root = base("materials",
                images=[{"name": "blue", "mimeType": "image/png", "bufferView": img}, {"name": "white", "mimeType": "image/png", "bufferView": img2}],
                samplers=[{"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 33071, "name": "mip"}],
                textures=[{"name": "blueA", "source": 0, "sampler": 0}, {"name": "blueB", "source": 0}, {"name": "white", "source": 1, "sampler": 0}],
                materials=[
                    {"name": "masked", "alphaMode": "MASK", "alphaCutoff": 0.3, "doubleSided": True,
                     "pbrMetallicRoughness": {"baseColorTexture": {"index": 0, "texCoord": 1}, "baseColorFactor": [0.5, 0.5, 0.5, 1]},
                     "occlusionTexture": {"index": 2, "texCoord": 1, "strength": 0.5}, "normalTexture": {"index": 1, "scale": 2.0}, "extras": {}},
                    {"name": "glowing", "alphaMode": "BLEND", "emissiveTexture": {"index": 2}, "emissiveFactor": [1, 0.5, 0],
                     "pbrMetallicRoughness": {"metallicFactor": 0.0, "roughnessFactor": 0.3},
                     "extensions": {"KHR_materials_emissive_strength": {"emissiveStrength": 4.0}, "KHR_materials_specular": {"specularFactor": 0.5, "specularTexture": {"index": 1}}}},
                    {"name": "flat", "extensions": {"KHR_materials_unlit": {}}, "pbrMetallicRoughness": {"baseColorFactor": [0, 1, 0, 1]}},
                    {"name": "Stahl – ø \"quoted\" \\ back", "extras": [1, "two", None]}],
                extensionsUsed=["KHR_materials_emissive_strength", "KHR_materials_specular", "KHR_materials_unlit"],
                meshes=[{"name": "four", "extras": 7, "primitives": [{"attributes": attrs, "indices": I, "material": i} for i in range(4)]}],
                nodes=[{"name": "Four", "mesh": 0, "extras": "a note"}], scenes=[{"nodes": [0]}], scene=0)
    root["asset"]["extras"] = [{"author": "fixtures.py"}, 2, "three"]
    root["asset"]["copyright"] = "CC0 – nobody"
    write_glb(os.path.join(out, "materials.glb"), root, b)


def fx_skin8(out):
    """Eight influences per vertex (JOINTS_1 / WEIGHTS_1) over eight joints in a chain; the skin names a skeleton and
    carries NO inverse bind matrices (identity); the mesh node sits under a translated parent, which the spec says a
    skinned mesh ignores."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0), (1, 1, 0)], "f", "VEC3")
    idx = b.accessor([0, 1, 3, 0, 3, 2], "H", "SCALAR")
    J0 = b.accessor([(0, 1, 2, 3)] * 4, "H", "VEC4", minmax=False); J1 = b.accessor([(4, 5, 6, 7)] * 4, "H", "VEC4", minmax=False)
    W0 = b.accessor([(0.125, 0.125, 0.125, 0.125)] * 4, "f", "VEC4", minmax=False); W1 = b.accessor([(0.125, 0.125, 0.125, 0.125)] * 4, "f", "VEC4", minmax=False)
    joints = [{"name": "j%d" % i, "translation": [0, 0.25, 0], "children": [3 + i]} for i in range(7)] + [{"name": "j7", "translation": [0, 0.25, 0]}]
    joints[0]["translation"] = [0, 0, 0]
    # two joints turned (30 degrees about X, 40 about Y): a chain whose bone matrices are not axis-aligned, so Eigen's
    # inverse of a parent's matrix (the bone part's chain) and mathutils' adjugate no longer give the same bits
    joints[2]["rotation"] = [0.2588190, 0, 0, 0.9659258]; joints[4]["rotation"] = [0, 0.3420201, 0, 0.9396926]
    root = base("skin8",
                meshes=[{"name": "quad", "primitives": [{"attributes": {"POSITION": pos, "JOINTS_0": J0, "WEIGHTS_0": W0, "JOINTS_1": J1, "WEIGHTS_1": W1}, "indices": idx}]}],
                nodes=[{"name": "Holder", "translation": [100, 0, 0], "children": [1]}, {"name": "Skinned", "mesh": 0, "skin": 0}] + joints,
                skins=[{"name": "chain", "joints": list(range(2, 10)), "skeleton": 2}],
                scenes=[{"nodes": [0, 2]}], scene=0)
    write_glb(os.path.join(out, "skin8.glb"), root, b)


def fx_big(out):
    """A grid of 70,000+ vertices: UNSIGNED_INT indices in the source, and the writer must keep them wide (65,535 is
    the restart value, unusable as an index)."""
    b = Buf()
    pos, nrm, uv, idx = grid(300, 240, 10.0)
    P = b.accessor(pos, "f", "VEC3"); I = b.accessor(idx, "I", "SCALAR", minmax=False)
    root = base("big", meshes=[{"name": "grid", "primitives": [{"attributes": {"POSITION": P}, "indices": I}]}],
                nodes=[{"name": "Grid", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "big.glb"), root, b)


def fx_names(out):
    """Names: empty everywhere a name may be, duplicates, unicode, JSON escapes; a mesh instanced by three nodes in a
    chain with TRS at every level; a node with a mesh and children; a material with an empty name; a material no
    primitive uses."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    root = base("names",
                materials=[{"name": ""}, {"name": "same"}, {"name": "same"}],   # material 1 is used by nothing: Blender creates a material only when a primitive uses it (the drill states that count)
                meshes=[{"primitives": [{"attributes": {"POSITION": pos}, "material": 2}]}, {"name": "", "primitives": [{"attributes": {"POSITION": pos}, "material": 0}]}],
                nodes=[{"name": "Ärmel \"x\" \\ 日本", "mesh": 0, "children": [1], "translation": [1, 0, 0], "rotation": [0, 0.7071068, 0, 0.7071068]},
                       {"name": "", "mesh": 0, "children": [2], "scale": [2, 2, 2]},
                       {"name": "Ärmel \"x\" \\ 日本", "mesh": 1, "translation": [0, 0, 1]}],
                scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "names.glb"), root, b)


def fx_no_default_scene(out):
    """Two scenes and NO `scene` property: the specification gives that a meaning of its own (a viewer shows nothing at
    load), so the round trip must keep it absent rather than pick scene 0 (review of PR #111, round 4)."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3"); idx = b.accessor([0, 1, 2], "H", "SCALAR")
    root = base("no_default_scene",
                meshes=[{"name": "tri", "primitives": [{"attributes": {"POSITION": pos}, "indices": idx}]}],
                nodes=[{"name": "A", "mesh": 0}, {"name": "B", "mesh": 0, "translation": [2, 0, 0]}],
                scenes=[{"name": "One", "nodes": [0]}, {"name": "Two", "nodes": [1]}])
    write_glb(os.path.join(out, "no_default_scene.glb"), root, b)


def fx_dropped(out):
    """What Blender's import DROPS of a file, all valid glTF and all kept by the reader and the writer: a mesh no node
    uses (with a material and an image only it names), a triangle that repeats a vertex, and a second triangle over
    the same three vertices (a face made double-sided by duplication - the Workshop writes such). A Workshop-fused Lab
    source carries all three at scale (2,084 unused meshes of 2,107; 6,003 dropped triangles); the drill states
    Blender's view beside the file's."""
    b = Buf()
    pos, nrm, uv, idx = grid(2, 1)
    P = b.accessor(pos, "f", "VEC3"); UV = b.accessor(uv, "f", "VEC2", minmax=False)
    # 4 real triangles, then one degenerate (0, 0, 1) and the first triangle again with its winding reversed
    I = b.accessor(idx + [0, 0, 1] + [idx[0], idx[2], idx[1]], "H", "SCALAR")
    P2 = b.accessor([(9, 0, 0), (10, 0, 0), (9, 1, 0)], "f", "VEC3")
    used_img = b.blob(png(2, 2, (10, 200, 10))); spare_img = b.blob(png(2, 2, (200, 10, 10)))
    root = base("dropped",
                images=[{"name": "used", "mimeType": "image/png", "bufferView": used_img}, {"name": "spare", "mimeType": "image/png", "bufferView": spare_img}],
                textures=[{"source": 0}, {"source": 1}],
                materials=[{"name": "kept", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}, {"name": "orphaned", "pbrMetallicRoughness": {"baseColorTexture": {"index": 1}}}],
                meshes=[{"name": "strip", "primitives": [{"attributes": {"POSITION": P, "TEXCOORD_0": UV}, "indices": I, "material": 0}]},
                        {"name": "left_behind", "primitives": [{"attributes": {"POSITION": P2}, "material": 1}]}],
                nodes=[{"name": "Strip", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "dropped.glb"), root, b)


def fx_mixed_skin(out):
    """A skinned node whose mesh MIXES a skinned primitive and an unskinned one (no file of the registry, the recipes or the
    Khronos samples has this shape - 0 of 275 skinned nodes, counted 2026-10-03): Blender assigns the unskinned triangle
    all-zero joint data, so both primitives ride joint 0. The reader, probe and live rig share this measured rule."""
    b = Buf()
    tri = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    tri2 = b.accessor([(0, 0, 2), (1, 0, 2), (0, 1, 2)], "f", "VEC3")
    J0 = b.accessor([(0, 0, 0, 0)] * 3, "H", "VEC4", minmax=False); W0 = b.accessor([(1, 0, 0, 0)] * 3, "f", "VEC4", minmax=False)
    root = base("mixed_skin",
                meshes=[{"name": "mixed", "primitives": [{"attributes": {"POSITION": tri, "JOINTS_0": J0, "WEIGHTS_0": W0}}, {"attributes": {"POSITION": tri2}}]}],
                nodes=[{"name": "Holder", "translation": [5, 0, 0], "children": [1, 2]}, {"name": "Mixed", "mesh": 0, "skin": 0, "rotation": [0, 0.3826834, 0, 0.9238795]},
                       {"name": "Joint", "translation": [0, 3, 0]}],
                skins=[{"joints": [2], "skeleton": 2}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "mixed_skin.glb"), root, b)


def fx_skinless_joints(out):
    """A mesh with JOINTS_0 / WEIGHTS_0 on a node that names NO skin, beside a skinned node (2026-11-30, the user's spar
    torpedo boat: its 'Flag'). glTF has a client ignore such attributes; Blender's importer makes no armature for the node.
    The mesh sits where its node puts it (turned and moved, so a joint's matrix would put it elsewhere)."""
    b = Buf()
    tri = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    tri2 = b.accessor([(0, 0, 2), (1, 0, 2), (0, 1, 2)], "f", "VEC3")
    J0 = b.accessor([(0, 0, 0, 0)] * 3, "H", "VEC4", minmax=False); W0 = b.accessor([(1, 0, 0, 0)] * 3, "f", "VEC4", minmax=False)
    root = base("skinless_joints",
                meshes=[{"name": "flag", "primitives": [{"attributes": {"POSITION": tri, "JOINTS_0": J0, "WEIGHTS_0": W0}}]},
                        {"name": "skinned", "primitives": [{"attributes": {"POSITION": tri2, "JOINTS_0": J0, "WEIGHTS_0": W0}}]}],
                nodes=[{"name": "Holder", "translation": [5, 0, 0], "children": [1, 2, 3]},
                       {"name": "Flag", "mesh": 0, "translation": [0, 1, 0], "rotation": [0, 0.3826834, 0, 0.9238795]},
                       {"name": "Skinned", "mesh": 1, "skin": 0},
                       {"name": "Joint", "translation": [0, 3, 0]}],
                skins=[{"joints": [3], "skeleton": 3}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "skinless_joints.glb"), root, b)


def fx_clip_switch(out):
    """Consecutive clips animate different nodes and different properties of the same node. Sampling a clip must reset
    properties that only another clip animates, including translation and scale left at the previous clip's middle frame."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    times = b.accessor([0, 1], "f", "SCALAR")
    move = b.accessor([(0, 0, 0), (4, 0, 0)], "f", "VEC3")
    scale = b.accessor([(1, 1, 1), (2, 2, 2)], "f", "VEC3")
    turn = b.accessor([(0, 0, 0, 1), (0, 0, 0.70710677, 0.70710677)], "f", "VEC4", minmax=False)
    other = b.accessor([(0, 0, 0), (0, 3, 0)], "f", "VEC3")
    root = base("clip_switch", meshes=[{"primitives": [{"attributes": {"POSITION": pos}}]}],
                nodes=[{"name": "Mover", "mesh": 0}, {"name": "Other", "mesh": 0}], scenes=[{"nodes": [0, 1]}], scene=0,
                animations=[{"name": "Move", "samplers": [{"input": times, "output": move}, {"input": times, "output": scale}],
                             "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}, {"sampler": 1, "target": {"node": 1, "path": "scale"}}]},
                            {"name": "Turn", "samplers": [{"input": times, "output": turn}], "channels": [{"sampler": 0, "target": {"node": 0, "path": "rotation"}}]},
                            {"name": "Other", "samplers": [{"input": times, "output": other}], "channels": [{"sampler": 0, "target": {"node": 1, "path": "translation"}}]}])
    write_glb(os.path.join(out, "clip_switch.glb"), root, b)


def fx_path_clip(out):
    """A legal glTF node name containing Unity's animation path separator: '/' is a name character, not a parent."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    times = b.accessor([0, 1], "f", "SCALAR")
    values = b.accessor([(0, 0, 0), (4, 0, 0)], "f", "VEC3")
    root = base("path_clip", meshes=[{"primitives": [{"attributes": {"POSITION": pos}}]}],
                nodes=[{"name": "Part/Port", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0,
                animations=[{"name": "Move", "samplers": [{"input": times, "output": values}], "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}]}])
    write_glb(os.path.join(out, "path_clip.glb"), root, b)


def fx_far_clip(out):
    """A large translation at frame zero has acceptable float32 rounding; the middle frame at the origin is exact.
    The rig gate must judge each pose with its own deviation, rather than reuse the first pose's worst error."""
    b = Buf()
    # Keep the triangle in the YZ plane: the rounding along X is a uniform offset, preserving its area in Blender.
    pos = b.accessor([(0.012345, 0, 0), (0.012345, 1, 0), (0.012345, 0, 1)], "f", "VEC3")
    times = b.accessor([0, 0.5, 1], "f", "SCALAR")
    values = b.accessor([(100000, 0, 0), (0, 0, 0), (0, 0, 0)], "f", "VEC3")
    root = base("far_clip", meshes=[{"primitives": [{"attributes": {"POSITION": pos}}]}],
                nodes=[{"name": "Mover", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0,
                animations=[{"name": "Return", "samplers": [{"input": times, "output": values}], "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}]}])
    write_glb(os.path.join(out, "far_clip.glb"), root, b)


def fx_unicode_clip(out):
    """A clip name truncated to Blender's 63-byte limit must preserve whole Unicode code points, even before a suffix."""
    b = Buf()
    pos = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    times = b.accessor([0, 1], "f", "SCALAR")
    values = b.accessor([(0, 0, 0), (1, 0, 0)], "f", "VEC3")
    anim = {"name": "\U0001F680" * 40, "samplers": [{"input": times, "output": values}], "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}]}
    root = base("unicode_clip", meshes=[{"primitives": [{"attributes": {"POSITION": pos}}]}],
                nodes=[{"name": "Mover", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0, animations=[anim, anim])
    write_glb(os.path.join(out, "unicode_clip.glb"), root, b)


def bent_grid(nx, ny, ox, oy):
    """A curved grid (so the Decimate quadrics see real costs), its outward normals, three UV sets, indices."""
    pos, nrm, uv0, uv1, uv2 = [], [], [], [], []
    for j in range(ny + 1):
        for i in range(nx + 1):
            x, y = ox + i / nx, oy + j / ny
            z = 0.3 * math.sin(2.0 * x) * math.cos(1.5 * y)
            dzx, dzy = 0.6 * math.cos(2.0 * x) * math.cos(1.5 * y), -0.45 * math.sin(2.0 * x) * math.sin(1.5 * y)
            ln = math.sqrt(dzx * dzx + dzy * dzy + 1.0)
            pos.append((x, z, -y)); nrm.append((-dzx / ln, 1.0 / ln, dzy / ln))   # glTF Y up: the grid lies in XZ
            uv0.append((i / nx, j / ny)); uv1.append((0.5 * i / nx, 0.25 + 0.5 * j / ny)); uv2.append((1.0 - j / ny, i / nx))
    idx = []
    for j in range(ny):
        for i in range(nx):
            a = j * (nx + 1) + i; b = a + 1; c = a + nx + 1; d = c + 1
            idx += [a, d, b, a, c, d]
    return pos, nrm, uv0, uv1, uv2, idx


def fx_decimate_attrs(out):
    """The attribute combinations the Decimate port (step 5 c) must lay out as Blender's importer does, which no registry,
    recipe or Khronos file has (counted 2026-10-03): in ONE mesh, a coloured and a plain primitive on the SAME material (two
    Blender materials, blender_material[vertex_color]), a coloured primitive with no material (the invented "default +
    vertex colour" slot) and a plain one with none (the empty slot); a primitive without NORMAL beside ones with (the
    importer's zeros, replaced by the vertex normal before encoding); TEXCOORD_2 on one primitive only (zeros elsewhere);
    COLOR_1 as unsigned short on one primitive (white elsewhere); colours as float VEC4, unsigned byte VEC3 and unsigned
    short. A second mesh carries COLOR_0 on a LINES primitive too, which puts its colour layer on the POINT domain; a
    third has no normals at all (flat faces, no custom normals), which the drill's Mono pass can collapse."""
    b = Buf()
    prims = []
    specs = [  # (offset, material, colour, normals, texcoords)
        (0.0, 0, "float4", True, 3),
        (1.2, 0, None, True, 1),
        (2.4, None, "ubyte3", False, 2),
        (3.6, None, None, True, 1),
    ]
    for k, (ox, mat, col, normals, nuv) in enumerate(specs):
        pos, nrm, uv0, uv1, uv2, idx = bent_grid(5, 5, ox, 0.0)
        attrs = {"POSITION": b.accessor(pos, "f", "VEC3")}
        if normals:
            attrs["NORMAL"] = b.accessor(nrm, "f", "VEC3", minmax=False)
        for t, uv in enumerate([uv0, uv1, uv2][:nuv]):
            attrs["TEXCOORD_%d" % t] = b.accessor(uv, "f", "VEC2", minmax=False)
        n = len(pos)
        if col == "float4":
            attrs["COLOR_0"] = b.accessor([(0.1 + 0.8 * (i % 6) / 5.0, 0.5, 0.9 - 0.8 * (i // 6) / 5.0, 1.0) for i in range(n)], "f", "VEC4", minmax=False)
        elif col == "ubyte3":
            attrs["COLOR_0"] = b.accessor([(20 + 7 * (i % 6), 200, 3 * (i // 6)) for i in range(n)], "B", "VEC3", normalized=True, minmax=False)
            attrs["COLOR_1"] = b.accessor([(65535, 1000 * (i % 6), 30000, 65535) for i in range(n)], "H", "VEC4", normalized=True, minmax=False)
        p = {"attributes": attrs, "indices": b.accessor(idx, "H", "SCALAR")}
        if mat is not None:
            p["material"] = mat
        prims.append(p)
    # the second mesh: a coloured surface and a coloured line strip -> COLOR_0 on the POINT domain
    pos, nrm, uv0, uv1, uv2, idx = bent_grid(4, 4, 0.0, 2.0)
    c0 = b.accessor([(0.25 * (i % 5), 0.75, 0.25 * (i // 5), 1.0) for i in range(len(pos))], "f", "VEC4", minmax=False)
    line = b.accessor([(0, 0, -3.5), (1, 0.2, -3.5), (2, 0, -3.5)], "f", "VEC3")
    lcol = b.accessor([(1.0, 0.0, 0.0, 1.0), (0.0, 1.0, 0.0, 1.0), (0.0, 0.0, 1.0, 1.0)], "f", "VEC4", minmax=False)
    point_mesh = {"name": "point_colours", "primitives": [
        {"attributes": {"POSITION": b.accessor(pos, "f", "VEC3"), "NORMAL": b.accessor(nrm, "f", "VEC3", minmax=False), "TEXCOORD_0": b.accessor(uv0, "f", "VEC2", minmax=False), "COLOR_0": c0},
         "indices": b.accessor(idx, "H", "SCALAR"), "material": 1},
        {"attributes": {"POSITION": line, "COLOR_0": lcol}, "mode": 3, "material": 1}]}
    # the third mesh: no normals at all, UVs only - every face flat-shaded, no custom normals, so the collapse needs no
    # cosine and the drill's 32-bit Mono pass can run it (the float32 discipline of the quadrics, the costs and the UV blend)
    pos, nrm, uv0, uv1, uv2, idx = bent_grid(7, 7, 0.0, 5.0)
    bare_mesh = {"name": "bare", "primitives": [{"attributes": {"POSITION": b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": b.accessor(uv0, "f", "VEC2", minmax=False)},
                                                 "indices": b.accessor(idx, "H", "SCALAR"), "material": 0}]}
    root = base("decimate_attrs",
                materials=[{"name": "painted", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.8, 0.8, 1]}}, {"name": "lined", "pbrMetallicRoughness": {"baseColorFactor": [0.3, 0.6, 0.9, 1]}}],
                meshes=[{"name": "attrs", "primitives": prims}, point_mesh, bare_mesh],
                nodes=[{"name": "Attrs", "mesh": 0}, {"name": "PointColours", "mesh": 1}, {"name": "Bare", "mesh": 2}], scenes=[{"nodes": [0, 1, 2]}], scene=0)
    write_glb(os.path.join(out, "decimate_attrs.glb"), root, b)


def fx_decimate_limits(out):
    """Review of PR #120: Blender imports only eight UV/colour layers, and a large flat grid exposes
    the thread-dependent edge order that the reducer's runtime default must reproduce."""
    b = Buf()
    meshes = []
    for kind in ("uv9", "color9", "thread_grid"):
        n = 25 if kind == "thread_grid" else 5
        pos, _, uv0, _, _, idx = bent_grid(n, n, 0.0, 0.0)
        if kind == "thread_grid":
            pos = [(x, 0.0, z) for x, _, z in pos]
        attrs = {"POSITION": b.accessor(pos, "f", "VEC3")}
        if kind == "uv9":
            for i in range(9):
                attrs["TEXCOORD_%d" % i] = b.accessor([(u + i / 10.0, v) for u, v in uv0], "f", "VEC2", minmax=False)
        if kind == "color9":
            for i in range(9):
                attrs["COLOR_%d" % i] = b.accessor([(0.2, 0.4, i / 10.0, 1.0)] * len(pos), "f", "VEC4", minmax=False)
        meshes.append({"name": kind, "primitives": [{"attributes": attrs, "indices": b.accessor(idx, "H", "SCALAR")}]})
    root = base("decimate_limits", meshes=meshes,
                nodes=[{"name": mesh["name"], "mesh": i} for i, mesh in enumerate(meshes)],
                scenes=[{"nodes": [0, 1, 2]}], scene=0)
    write_glb(os.path.join(out, "decimate_limits.glb"), root, b)


def fx_export_layout(out):
    """The rules of Blender's glTF EXPORTER (step 5 d, tools/prep_drill.sh) that no other fixture and no registry file
    exercised (counted 2026-10-05 by the drill's COVER rows): a mesh whose FIRST material slot in use is the empty one while
    another primitive is coloured (COLOR_0 then carries alpha - and these alphas vary); a mesh whose faces are all on a plain
    material while a LINES primitive brings a colour layer (the exporter forces a COLOR_0 of 255s ahead of it); a triangle of
    no area on a mesh without normals (Blender gives such a face the normal +Z) and one on a mesh with them, standing along
    Blender's Z: at its middle vertex the fan's normal (+Z again) runs along the fan's own edges, the custom-normal space is
    invalid, the corner normal decodes to ZERO and the exporter makes it "up" - which that triangle cannot tell from "the
    fan's normal is kept", +Z as well; so a fan of three faces follows whose angle-weighted normal runs along its own first
    edge, +X: Blender's `corner_normals` there is (0, 0, 0) (read 2026-10-05), exported as up. And small closed solids - a tetrahedron, a
    bipyramid, an octahedron, a box, each with normals and without: at a third of the faces the collapse closes them onto
    themselves, leaving two faces on the same three vertices, and the exporter's `mesh.validate()` removes the later one
    (found on five fused ships by the full run, 2026-10-05: their bolts and rivets are such solids). Then coloured meshes
    on materials with alpha, one per branch of the vertex colour's alpha wiring (see the comments at the materials)."""
    b = Buf()

    def surface(ox, oy, normals=True, colour=None, material=None, extra=None):
        pos, nrm, uv0, _, _, idx = bent_grid(4, 4, ox, oy)
        if extra:   # three more vertices on one line: a triangle of no area
            n0 = len(pos); pos += extra; nrm += [(0.0, 1.0, 0.0)] * 3; uv0 += [(0.0, 0.0), (0.5, 0.0), (1.0, 0.0)]; idx += [n0, n0 + 1, n0 + 2]
        attrs = {"POSITION": b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": b.accessor(uv0, "f", "VEC2", minmax=False)}
        if normals:
            attrs["NORMAL"] = b.accessor(nrm, "f", "VEC3", minmax=False)
        if colour:
            attrs["COLOR_0"] = b.accessor([colour(i) for i in range(len(pos))], "f", "VEC4", minmax=False)
        p = {"attributes": attrs, "indices": b.accessor(idx, "H", "SCALAR")}
        if material is not None:
            p["material"] = material
        return p

    alpha_first = {"name": "alpha_first", "primitives": [
        surface(0.0, 0.0),
        surface(1.2, 0.0, colour=lambda i: (0.1 + 0.2 * (i % 5), 0.6, 0.9 - 0.2 * (i // 5), 0.15 + 0.2 * (i % 5)), material=0)]}
    line = b.accessor([(0, 0, -2.5), (1, 0.2, -2.5), (2, 0, -2.5)], "f", "VEC3")
    lcol = b.accessor([(1.0, 0.0, 0.0, 0.25), (0.0, 1.0, 0.0, 0.5), (0.0, 0.0, 1.0, 1.0)], "f", "VEC4", minmax=False)
    forced = {"name": "forced", "primitives": [surface(0.0, 2.0, material=0), {"attributes": {"POSITION": line, "COLOR_0": lcol}, "mode": 3, "material": 1}]}
    flat = {"name": "flat_degenerate", "primitives": [surface(0.0, 4.0, normals=False, material=0, extra=[(3.0, 0.0, -4.0), (4.0, 0.0, -4.0), (5.0, 0.0, -4.0)])]}
    smooth = {"name": "smooth_degenerate", "primitives": [surface(0.0, 6.0, material=0, extra=[(3.0, 0.0, -6.0), (3.0, 1.0, -6.0), (3.0, 2.0, -6.0)])]}
    # the invalid fan, in Blender's frame (written (x, z, -y)): a sliver along +X, a quarter in the XZ plane (both with
    # the normal -Y), then 120 degrees in a plane whose normal is (0.661, 0.75, 0): 90 x -Y + 120 x 0.75 Y leaves +X
    fan_bl = [(0.0, 0.0, 0.0), (1.0, 0.0, -0.004), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0), (0.6495, -0.5727, -0.5)]
    fan_gl = [(x + 8.0, z, -y) for x, y, z in fan_bl]
    invalid_fan = {"name": "invalid_fan", "primitives": [{
        "attributes": {"POSITION": b.accessor(fan_gl, "f", "VEC3"), "NORMAL": b.accessor([(0.0, 1.0, 0.0)] * 5, "f", "VEC3", minmax=False)},
        "indices": b.accessor([0, 1, 2, 0, 2, 3, 0, 3, 4], "H", "SCALAR"), "material": 0}]}
    meshes = [alpha_first, forced, flat, smooth, invalid_fan]
    names = ["AlphaFirst", "Forced", "FlatDegenerate", "SmoothDegenerate", "InvalidFan"]
    # a coloured primitive on a material with alpha (materials 2..8): the importer drops the vertex colour's alpha for
    # OPAQUE and for MASK at a cutoff of 0 or over 1, and wires it for everything else - and only a wired alpha makes the
    # exporter write COLOR_0 with alpha (2026-10-06, the 96 such object runs of the population)
    colour = lambda i: (0.1 + 0.2 * (i % 5), 0.6, 0.9 - 0.2 * (i // 5), 0.15 + 0.2 * (i % 5))
    for k, label in enumerate(["Blend", "MaskHalf", "MaskZero", "MaskOver", "MaskOne", "MaskJustOverOne", "MaskTiny"]):
        meshes.append({"name": "coloured_" + label.lower(), "primitives": [surface(8.0 + 1.2 * k, 2.0, colour=colour, material=2 + k)]})
        names.append("Coloured" + label)
    # review of PR #128: the same wiring through a base colour TEXTURE (the importer mixes the texture's alpha with the
    # vertex colour's; materials 9 and 10), on an UNLIT material (11, 12), and on closed solids whose collapse leaves a twin
    # face (validate rebuilds the mesh: its slots' alpha modes must come along; the "_alpha" solids below)
    # ... and (review of PR #128, each measured in Blender) unlit MASK, MASK without a cutoff (the default 0.5), a mode
    # string the spec does not know ("Blend": wired - the importer drops the socket only for OPAQUE) and a NEGATIVE cutoff (wired)
    for k, label in enumerate(["BlendTextured", "MaskTextured", "BlendUnlit", "MaskUnlit", "MaskNoCutoff", "OddMode", "MaskNegative"]):
        meshes.append({"name": "coloured_" + label.lower(), "primitives": [surface(8.0 + 1.2 * k, 4.0, colour=colour, material=9 + k)]})
        names.append("Coloured" + label)
    # A JSON alpha just below 1 creates a factor node that rounds to float32 1: RGB for BLEND, RGBA for MASK.
    # Exactly 1 creates no factor node and keeps RGBA. Exercise the textured, unlit and specular-glossiness paths too.
    # ... and MASK at -1e-50: a cutoff that is 0 in float32 only (wired - not 0 as a double)
    for k, label in enumerate(["NearOne", "NearOneTextured", "NearOneUnlit", "NearOneMask", "ExactlyOne", "NearOneSpecGloss", "CoreNearOneSpecGloss", "MaskTinyNegative"]):
        meshes.append({"name": "coloured_" + label.lower(), "primitives": [surface(8.0 + 1.2 * k, 6.0, colour=colour, material=16 + k)]})
        names.append("Coloured" + label)
    tetra = [(14.0, 3.0, -9.0), (15.0, 3.0, -9.0), (14.4, 3.9, -9.0), (14.45, 3.3, -8.2)]
    tetra_attrs = {"POSITION": b.accessor(tetra, "f", "VEC3"), "COLOR_0": b.accessor([colour(i) for i in range(4)], "f", "VEC4", minmax=False)}
    meshes.append({"name": "coloured_tetra", "primitives": [{"attributes": tetra_attrs, "indices": b.accessor([0, 2, 1, 0, 1, 3, 1, 2, 3, 2, 0, 3], "H", "SCALAR"), "material": 2}]})
    names.append("ColouredTetra")
    tex = b.blob(png(4, 4, (200, 120, 60)))
    solids = [
        ("Tetra", [(0, 0, 0), (1, 0, 0), (0.4, 0.9, 0), (0.45, 0.3, 0.8)], [(0, 2, 1), (0, 1, 3), (1, 2, 3), (2, 0, 3)]),
        ("Bipyramid", [(0, 0, 0), (1, 0, 0), (0.4, 0.9, 0), (0.45, 0.3, 0.8), (0.5, 0.35, -0.7)], [(0, 1, 3), (1, 2, 3), (2, 0, 3), (1, 0, 4), (2, 1, 4), (0, 2, 4)]),
        ("Octa", [(1, 0, 0), (-1, 0, 0.1), (0, 1.1, 0), (0, -0.9, 0), (0.1, 0, 1.2), (0, 0.1, -1)], [(0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4), (2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5)]),
        ("Box", [(0, 0, 0), (1, 0, 0), (1, 0.6, 0), (0, 0.6, 0), (0, 0, 0.3), (1, 0, 0.3), (1, 0.6, 0.3), (0, 0.6, 0.3)],
         [(0, 2, 1), (0, 3, 2), (4, 5, 6), (4, 6, 7), (0, 1, 5), (0, 5, 4), (1, 2, 6), (1, 6, 5), (2, 3, 7), (2, 7, 6), (3, 0, 4), (3, 4, 7)]),
    ]
    for with_normals in (True, False):
        for i, (name, verts, faces) in enumerate(solids):
            verts = [(x + 2.0 * i, y + 3.0, z - (9.0 if with_normals else 12.0)) for x, y, z in verts]
            centre = [sum(v[k] for v in verts) / len(verts) for k in range(3)]
            attrs = {"POSITION": b.accessor(verts, "f", "VEC3")}
            if with_normals:   # outward from the centre
                nrm = []
                for v in verts:
                    d = [v[k] - centre[k] for k in range(3)]; ln = math.sqrt(sum(x * x for x in d))
                    nrm.append(tuple(x / ln for x in d))
                attrs["NORMAL"] = b.accessor(nrm, "f", "VEC3", minmax=False)
            meshes.append({"name": name.lower() + ("" if with_normals else "_flat"), "primitives": [{"attributes": attrs, "indices": b.accessor([k for f in faces for k in f], "H", "SCALAR"), "material": 0}]})
            names.append(name + ("" if with_normals else "Flat"))
            if not with_normals and name in ("Tetra", "Octa"):
                # Reduction leaves twins; export validation must retain this BLEND slot's alpha metadata.
                coloured = dict(attrs)
                coloured["COLOR_0"] = b.accessor([colour(i) for i in range(len(verts))], "f", "VEC4", minmax=False)
                meshes.append({"name": name.lower() + "_alpha", "primitives": [{"attributes": coloured, "indices": b.accessor([k for f in faces for k in f], "H", "SCALAR"), "material": 2}]})
                names.append(name + "Alpha")
    root = base("export_layout",
                materials=[{"name": "plain", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.8, 0.8, 1]}}, {"name": "lined", "pbrMetallicRoughness": {"baseColorFactor": [0.3, 0.6, 0.9, 1]}},
                           {"name": "glass", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 0.5]}},
                           {"name": "leaves", "alphaMode": "MASK", "alphaCutoff": 0.5, "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.7, 0.2, 1]}},
                           {"name": "mask_zero", "alphaMode": "MASK", "alphaCutoff": 0.0, "pbrMetallicRoughness": {"baseColorFactor": [0.7, 0.7, 0.2, 1]}},
                           {"name": "mask_over", "alphaMode": "MASK", "alphaCutoff": 1.5, "pbrMetallicRoughness": {"baseColorFactor": [0.7, 0.2, 0.7, 1]}},
                           {"name": "mask_one", "alphaMode": "MASK", "alphaCutoff": 1.0, "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.7, 0.7, 1]}},
                           {"name": "mask_just_over_one", "alphaMode": "MASK", "alphaCutoff": 1.00000001},
                           {"name": "mask_tiny", "alphaMode": "MASK", "alphaCutoff": 1e-50},
                           {"name": "glass_textured", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}, "baseColorFactor": [1, 1, 1, 0.8]}},
                           {"name": "leaves_textured", "alphaMode": "MASK", "alphaCutoff": 0.4, "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}},
                           {"name": "glass_unlit", "alphaMode": "BLEND", "extensions": {"KHR_materials_unlit": {}}, "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.9, 1, 0.6]}},
                           {"name": "leaves_unlit", "alphaMode": "MASK", "alphaCutoff": 0.5, "extensions": {"KHR_materials_unlit": {}}, "pbrMetallicRoughness": {"baseColorFactor": [0.3, 0.8, 0.3, 1]}},
                           {"name": "mask_default", "alphaMode": "MASK", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.5, 0.3, 1]}},
                           {"name": "odd_mode", "alphaMode": "Blend", "pbrMetallicRoughness": {"baseColorFactor": [0.5, 0.5, 0.8, 0.7]}},
                           {"name": "mask_negative", "alphaMode": "MASK", "alphaCutoff": -0.5, "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.3, 0.5, 1]}},
                           {"name": "near_one", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 0.99999999]}},
                           {"name": "near_one_textured", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 0.99999999], "baseColorTexture": {"index": 0}}},
                           {"name": "near_one_unlit", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 0.99999999]}, "extensions": {"KHR_materials_unlit": {}}},
                           {"name": "near_one_mask", "alphaMode": "MASK", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 0.99999999]}},
                           {"name": "exactly_one", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 1]}},
                           {"name": "near_one_spec_gloss", "alphaMode": "BLEND", "extensions": {"KHR_materials_pbrSpecularGlossiness": {"diffuseFactor": [0.8, 0.9, 1, 0.99999999]}}},
                           {"name": "core_near_one_spec_gloss", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1, 0.99999999]}, "extensions": {"KHR_materials_pbrSpecularGlossiness": {"diffuseFactor": [0.8, 0.9, 1, 0.5]}}},
                           {"name": "mask_tiny_negative", "alphaMode": "MASK", "alphaCutoff": -1e-50, "pbrMetallicRoughness": {"baseColorFactor": [0.6, 0.9, 0.6, 1]}}],
                images=[{"name": "orange", "mimeType": "image/png", "bufferView": tex}],
                textures=[{"name": "orange", "source": 0}],
                extensionsUsed=["KHR_materials_unlit", "KHR_materials_pbrSpecularGlossiness"],
                meshes=meshes,
                nodes=[{"name": name, "mesh": i} for i, name in enumerate(names)],
                scenes=[{"nodes": list(range(len(names)))}], scene=0)
    write_glb(os.path.join(out, "export_layout.glb"), root, b)


def export_skin(out, name, bad_weights, bone_child=False, faceless=False):
    """The rules of the glTF exporter's SKINNED layout (step 5 d) no other fixture reaches (the drill's COVER rows,
    2026-10-06): the armature is the turned, unevenly scaled node above the joints, so positions and normals really go
    through its matrix; vertex 1 has two EQUAL weights listed joint 1 first (a stable sort keeps that order); vertex 2 a
    weight of float32 0.0001 (not over the exporter's 0.0001: dropped) beside a full one; vertex 3 one of 0.00011 (kept).
    With bad_weights, vertex 0 carries one weight of 0.00005 and nothing else: under the threshold, so it is left with no
    bone and the exporter adds its "neutral bone" to the skin shared with a fully weighted second mesh.
    That breaks the contract every other file keeps (a skinned vertex's weights sum to about 1), which the reader drill checks - hence a file of its own, marked in its NAME."""
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(4, 4, 0.0, 0.0)
    J, Wt = [], []
    for i in range(len(pos)):
        t = (i % 5) / 4.0
        J.append((0, 1, 0, 0)); Wt.append((1.0 - t, t, 0.0, 0.0))
    if bad_weights:
        J[0], Wt[0] = (0, 0, 0, 0), (0.00005, 0.0, 0.0, 0.0)
    J[1], Wt[1] = (1, 0, 0, 0), (0.5, 0.5, 0.0, 0.0)
    J[2], Wt[2] = (0, 1, 0, 0), (0.0001, 1.0, 0.0, 0.0)
    J[3], Wt[3] = (0, 1, 0, 0), (0.00011, 0.99989, 0.0, 0.0)
    attrs = {"POSITION": b.accessor(pos, "f", "VEC3"), "NORMAL": b.accessor(nrm, "f", "VEC3", minmax=False), "TEXCOORD_0": b.accessor(uv0, "f", "VEC2", minmax=False),
             "JOINTS_0": b.accessor(J, "H", "VEC4", minmax=False), "WEIGHTS_0": b.accessor(Wt, "f", "VEC4", minmax=False)}
    root = base(name,
                meshes=[{"name": "body", "primitives": [{"attributes": attrs, "indices": b.accessor(idx, "H", "SCALAR")}]}],
                nodes=[{"name": "Rig", "translation": [2.0, 0.5, -1.0], "rotation": [0.2886751, 0.2886751, 0.2886751, 0.8660254], "scale": [1.5, 0.75, 1.25], "children": [1, 2]},
                       {"name": "Body", "mesh": 0, "skin": 0},
                       {"name": "Root", "translation": [0.0, 0.1, 0.0], "children": [3]},
                       {"name": "Tip", "translation": [1.0, 0.2, 0.0]}],
                skins=[{"name": "rig", "joints": [2, 3]}],
                scenes=[{"nodes": [0]}], scene=0)
    if faceless:
        # Lines only: the exporter writes the node without a mesh and without a skin, so the serializer does not reach the
        # joints through it and Body precedes them. The object still hangs under the ARMATURE with the identity (the
        # armature modifier moves it, faces or not; measured 2026-10-07 in Blender 5.1.2), so Body sits under a turned
        # Holder of its own with a transform of its own here: a fixture with Body already under Rig and without a
        # transform could not tell that rule from "it stays with its parent and keeps its transform".
        root["meshes"][0]["primitives"][0]["mode"] = 1
        root["nodes"][1]["translation"] = [0.5, 0.0, 0.0]
        root["nodes"][1]["rotation"] = [0.0, 0.3826834, 0.0, 0.9238795]
        root["nodes"][0]["children"].remove(1)
        root["nodes"].append({"name": "Holder", "translation": [0.0, 3.0, 0.0], "rotation": [0.3826834, 0.0, 0.0, 0.9238795], "children": [1]})
        root["scenes"][0]["nodes"].append(len(root["nodes"]) - 1)
    if bad_weights:
        # GoodBody itself needs no neutral joint, but Blender appends one to their shared armature/skin.
        # Put it first in object order to also catch a checker that only accumulates requirements as it compares.
        good_attrs = dict(attrs)
        good_attrs["WEIGHTS_0"] = b.accessor([(1.0, 0.0, 0.0, 0.0)] + Wt[1:], "f", "VEC4", minmax=False)
        root["meshes"].append({"name": "good_body", "primitives": [{"attributes": good_attrs, "indices": root["meshes"][0]["primitives"][0]["indices"]}]})
        root["nodes"].append({"name": "GoodBody", "mesh": len(root["meshes"]) - 1, "skin": 0})
        root["nodes"][0]["children"].insert(0, len(root["nodes"]) - 1)
    if bone_child:
        lamp = b.accessor([(0.0, 0.0, 0.0), (0.2, 0.0, 0.0), (0.0, 0.2, 0.0)], "f", "VEC3")
        root["meshes"].append({"name": "lamp", "primitives": [{"attributes": {"POSITION": lamp}}]})
        root["nodes"].append({"name": "Lamp", "mesh": len(root["meshes"]) - 1, "translation": [0.0, 0.3, 0.0]})
        root["nodes"][3]["children"] = [len(root["nodes"]) - 1]
    write_glb(os.path.join(out, name + ".glb"), root, b)


def fx_export_skin(out):
    export_skin(out, "export_skin", False)


def fx_export_skin_lines(out):
    export_skin(out, "export_skin_lines", False, faceless=True)


def fx_export_skin_badweights(out):
    export_skin(out, "export_skin_badweights", True)


def fx_export_skin_bonechild(out):
    """A mesh node under the Tip joint that is no joint itself: Blender parents the object to the BONE (parent_type BONE;
    the dug-out canoe of the registry has eleven), and the exporter hangs it from the joint after the joint's bone children
    (step 5 d, part 4a). The probe does not model such a placement yet (its matrix is the node chain's, said in
    docs/Review-Backlog.md), so the vehicle probe drill names this file and skips its placement rows - hence a file of its
    own, marked "bonechild" in its NAME."""
    export_skin(out, "export_skin_bonechild", False, bone_child=True)


def export_bones(out, name, joints, rig=None, ibms=None, above=False, doc=""):
    """One rig for a branch of the bone chain no other fixture takes (review of PR #129; the prep drill's "bones:" COVER
    rows): `joints` is a list of (name, parent index or -1, translation, rotation or None); every joint is in the skin,
    the mesh is weighted to the first two. With `above`, an empty sits between the rig node and the root joints and the
    skin names it as its skeleton - a skeleton that is not a joint, which matters only with inverse bind matrices."""
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(4, 4, 0.0, 0.0)
    second = 1 if len(joints) > 1 else 0
    J, Wt = [], []
    for i in range(len(pos)):
        t = (i % 5) / 4.0
        J.append((0, second, 0, 0)); Wt.append((1.0 - t, t, 0.0, 0.0) if second else (1.0, 0.0, 0.0, 0.0))
    attrs = {"POSITION": b.accessor(pos, "f", "VEC3"), "NORMAL": b.accessor(nrm, "f", "VEC3", minmax=False),
             "JOINTS_0": b.accessor(J, "H", "VEC4", minmax=False), "WEIGHTS_0": b.accessor(Wt, "f", "VEC4", minmax=False)}
    nodes = [dict({"name": "Rig", "children": [1]}, **(rig or {})), {"name": "Body", "mesh": 0, "skin": 0}]
    first = len(nodes) + (1 if above else 0)
    if above:
        nodes.append({"name": "Above", "translation": [0.25, 0.5, 0.0], "children": []})
    for jn, parent, translation, rotation in joints:
        node = {"name": jn, "translation": list(translation)}
        if rotation:
            node["rotation"] = list(rotation)
        nodes.append(node)
    for i, (jn, parent, translation, rotation) in enumerate(joints):
        holder = nodes[first + parent] if parent >= 0 else nodes[2] if above else nodes[0]
        holder.setdefault("children", []).append(first + i)
    if above:
        nodes[0]["children"].append(2)
    skin = {"name": "rig", "joints": [first + i for i in range(len(joints))]}
    if above:
        skin["skeleton"] = 2
    if ibms:
        skin["inverseBindMatrices"] = b.accessor(ibms, "f", "MAT4", minmax=False)
    root = base(name + " " + doc, meshes=[{"name": "body", "primitives": [{"attributes": attrs, "indices": b.accessor(idx, "H", "SCALAR")}]}],
                nodes=nodes, skins=[skin], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, name + ".glb"), root, b)


def fx_export_bones(out):
    def shift(x, y, z):
        return (1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -x, -y, -z, 1)
    # a joint at its parent's origin whose only child is 3 mm away: no child far enough, no parent bone, no translation -
    # the length of 1. A bone's length does not show in its OWN matrices, only in its children's (their heads are taken
    # against the parent's tail and the length is added back, in float32): hence the child. A planted length of 3
    # fails on it; a lone joint could not tell (planted, not caught)
    export_bones(out, "export_bones_single", [("Solo", -1, (0.0, 0.0, 0.0), None), ("Near", 0, (0.0, 0.003, 0.0), None)], doc="length 1")
    # a child 3 mm away is not a length: Root takes its own translation, Near its parent's length
    export_bones(out, "export_bones_near", [("Root", -1, (0.0, 0.1, 0.0), None), ("Near", 0, (0.0, 0.003, 0.0), None)], doc="child nearer than 0.004")
    # a bone pointing down its parent's -Y: a half turn about X (the mirrored matrix), and one 0.0088 rad short of it (the series)
    export_bones(out, "export_bones_down", [("Root", -1, (0.0, 0.1, 0.0), None), ("Flip", 0, (0.0, 1.0, 0.0), (1.0, 0.0, 0.0, 0.0)), ("FlipTip", 1, (0.0, 1.0, 0.0), None),
                                            ("Almost", 0, (0.5, 1.0, 0.0), (0.99999032, 0.0, 0.0, 0.0043999858)), ("AlmostTip", 3, (0.0, 1.0, 0.0), None)], doc="-Y")
    # two root bones under one armature
    export_bones(out, "export_bones_forest", [("RootA", -1, (-1.0, 0.1, 0.0), None), ("RootB", -1, (1.0, 0.2, 0.0), (0.0, 0.3826834, 0.0, 0.9238795)), ("TipA", 0, (0.0, 1.0, 0.0), None), ("TipB", 1, (0.0, 0.5, 0.5), None)], doc="two roots")
    # the skeleton is an empty above the joints, and the skin has inverse bind matrices that are not the nodes' own
    export_bones(out, "export_bones_skeleton", [("Root", -1, (0.0, 0.1, 0.0), None), ("Tip", 0, (1.0, 0.2, 0.0), None)], above=True, ibms=[shift(0.3, 0.15, 0.0), shift(1.2, 0.4, 0.1)],
                 rig={"translation": [2.0, 0.5, -1.0], "rotation": [0.2886751, 0.2886751, 0.2886751, 0.8660254]}, doc="skeleton not a joint")
    # an armature scaled by millions: every bone is shorter than 1e-6 and is elongated along itself
    export_bones(out, "export_bones_tiny", [("Root", -1, (0.0, 0.1, 0.0), None), ("Tip", 0, (0.0, 1.0, 0.0), None)], rig={"scale": [4.0e6, 4.0e6, 4.0e6]}, doc="shorter than 1e-6")
    # an armature scaled by a billion with its root bone at (1, 1, 1): the bone's length of 1e-9 is under half an ulp of
    # every coordinate of its head, so head and tail coincide and the tail moves 2e-6 along Z - which, at 1, shows.
    # (With a zero among the head's coordinates the 1e-8 the bone's direction carries there survives: an edit bone of
    # 1e-17, elongated along that. And 200 km out the 2e-6 is itself lost: a plant moving it along Y was not caught)
    export_bones(out, "export_bones_nolength", [("Root", -1, (1.0, 1.0, 1.0), None), ("Tip", 0, (0.0, 1.0, 0.0), None)], rig={"scale": [1.0e9, 1.0e9, 1.0e9]}, doc="no length")


def fx_export_review(out):
    """Shapes the second review of PR #129 found the structure wrong on (each measured in Blender 5.1.2, 2026-10-07)."""
    tri = [(0.0, 0.0, 0.0), (0.2, 0.0, 0.0), (0.0, 0.2, 0.0)]
    cam = {"type": "perspective", "perspective": {"yfov": 0.6, "znear": 0.1, "aspectRatio": 1.5}}
    # a camera is not exported: the leaf Cam goes, and so does the camera object the importer splits off Both
    b = Buf()
    root = base("export_camera", meshes=[{"name": "t", "primitives": [{"attributes": {"POSITION": b.accessor(tri, "f", "VEC3")}}]}],
                nodes=[{"name": "Root", "children": [1, 2, 3, 4]}, {"name": "Cam", "camera": 0, "translation": [0.0, 1.0, 0.0], "rotation": [0.0, 0.3826834, 0.0, 0.9238795]},
                       {"name": "Alpha", "mesh": 0}, {"name": "Zed", "mesh": 0, "translation": [0.0, 0.0, 1.0]}, {"name": "Both", "mesh": 0, "camera": 0, "translation": [1.0, 0.0, 0.0]}],
                cameras=[cam], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "export_camera.glb"), root, b)
    # a camera WITH a child: the child goes to the end of Root's children with the camera's transform folded in; its matrix
    # carries the importer's camera correction, which the C# world matrices do not model - left to Blender, named. The
    # file also declares lights (a light is an object the exporter leaves out; the reader does not carry which node)
    b = Buf()
    root = base("export_camera_child", meshes=[{"name": "t", "primitives": [{"attributes": {"POSITION": b.accessor(tri, "f", "VEC3")}}]}],
                nodes=[{"name": "Root", "children": [1, 3, 4]}, {"name": "Cam", "camera": 0, "translation": [0.0, 1.0, 0.0], "rotation": [0.0, 0.3826834, 0.0, 0.9238795], "children": [2]},
                       {"name": "Kid", "mesh": 0, "translation": [0.5, 0.0, 0.0]}, {"name": "Alpha", "mesh": 0}, {"name": "Lamp", "extensions": {"KHR_lights_punctual": {"light": 0}}}],
                cameras=[cam], extensionsUsed=["KHR_lights_punctual"], extensions={"KHR_lights_punctual": {"lights": [{"type": "point", "intensity": 10.0}]}}, scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "export_camera_child.glb"), root, b)
    # a skin on a mesh WITHOUT weights: no vertex group, so no skin on the node - yet positions through the armature and
    # JOINTS_0 of a neutral bone that is never added. Left to Blender (BlenderReduce.FallbackReason)
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(4, 4, 0.0, 0.0)
    root = base("export_skin_noweights", meshes=[{"name": "body", "primitives": [{"attributes": {"POSITION": b.accessor(pos, "f", "VEC3"), "NORMAL": b.accessor(nrm, "f", "VEC3", minmax=False)}, "indices": b.accessor(idx, "H", "SCALAR")}]}],
                nodes=[{"name": "Rig", "translation": [2.0, 0.5, -1.0], "rotation": [0.2886751, 0.2886751, 0.2886751, 0.8660254], "children": [2]}, {"name": "Body", "mesh": 0, "skin": 0, "translation": [0.5, 0.0, 0.0]},
                       {"name": "Root", "translation": [0.0, 0.1, 0.0], "children": [3]}, {"name": "Tip", "translation": [1.0, 0.2, 0.0]}, {"name": "Holder", "translation": [0.0, 3.0, 0.0], "children": [1]}],
                skins=[{"name": "rig", "joints": [2, 3]}], scenes=[{"nodes": [0, 4]}], scene=0)
    write_glb(os.path.join(out, "export_skin_noweights.glb"), root, b)
    # one material whose texture reads TEXCOORD_1, on a mesh with two UV sets and on a mesh with one: the exporter writes
    # it twice (once per set of UV indices). Left to Blender, named
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(2, 2, 0.0, 0.0)
    p = b.accessor(pos, "f", "VEC3"); u = b.accessor(uv0, "f", "VEC2", minmax=False); i = b.accessor(idx, "H", "SCALAR")
    root = base("export_material_uv", images=[{"bufferView": b.blob(png(2, 2, (200, 60, 30))), "mimeType": "image/png", "name": "red"}], textures=[{"source": 0}],
                materials=[{"name": "M", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0, "texCoord": 1}}}],
                meshes=[{"name": "two", "primitives": [{"attributes": {"POSITION": p, "TEXCOORD_0": u, "TEXCOORD_1": u}, "indices": i, "material": 0}]},
                        {"name": "one", "primitives": [{"attributes": {"POSITION": p, "TEXCOORD_0": u}, "indices": i, "material": 0}]}],
                nodes=[{"name": "A", "mesh": 0}, {"name": "B", "mesh": 1, "translation": [2.0, 0.0, 0.0]}], scenes=[{"nodes": [0, 1]}], scene=0)
    write_glb(os.path.join(out, "export_material_uv.glb"), root, b)
    # a material whose name is JSON null: no name to the importer (Material_1), not an empty one (Material)
    b = Buf()
    p = b.accessor(pos, "f", "VEC3"); i = b.accessor(idx, "H", "SCALAR")
    root = base("export_material_null", materials=[{"name": "First"}, {"name": None, "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.4, 0.6, 1.0]}}],
                meshes=[{"name": "nul", "primitives": [{"attributes": {"POSITION": p}, "indices": i, "material": 1}]}], nodes=[{"name": "C", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "export_material_null.glb"), root, b)
    # bones Root -> {L, R}; a mesh object NAMED "R" is parented to bone L, and X to bone R: the exporter looks the parent
    # joint up by name, depth first, and meets the object "R" under L before the joint R - X hangs from the object
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(4, 4, 0.0, 0.0)
    attrs = {"POSITION": b.accessor(pos, "f", "VEC3"), "JOINTS_0": b.accessor([(0, 1, 0, 0)] * len(pos), "H", "VEC4", minmax=False), "WEIGHTS_0": b.accessor([(0.5, 0.5, 0.0, 0.0)] * len(pos), "f", "VEC4", minmax=False)}
    root = base("export_bone_name_clash", meshes=[{"name": "body", "primitives": [{"attributes": attrs, "indices": b.accessor(idx, "H", "SCALAR")}]}, {"name": "t", "primitives": [{"attributes": {"POSITION": b.accessor(tri, "f", "VEC3")}}]}],
                nodes=[{"name": "Rig", "children": [1, 2]}, {"name": "Body", "mesh": 0, "skin": 0}, {"name": "Root", "children": [3, 4]}, {"name": "L", "translation": [-1.0, 0.5, 0.0], "children": [5]},
                       {"name": "R", "translation": [1.0, 0.5, 0.0], "children": [6]}, {"name": "R", "mesh": 1, "translation": [0.0, 0.3, 0.0]}, {"name": "X", "mesh": 1, "translation": [0.0, 0.4, 0.0]}],
                skins=[{"name": "rig", "joints": [2, 3, 4]}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "export_bone_name_clash.glb"), root, b)


def fx_export_skin_twins(out):
    """Separate armatures with identical joint names and bind matrices: skin wiring must compare indices."""
    b = Buf()
    attrs = {"POSITION": b.accessor([(0., 0., 0.), (1., 0., 0.), (0., 1., 0.)], "f", "VEC3"),
             "JOINTS_0": b.accessor([(0, 0, 0, 0)] * 3, "H", "VEC4", minmax=False),
             "WEIGHTS_0": b.accessor([(1., 0., 0., 0.)] * 3, "f", "VEC4", minmax=False)}
    root = base("export_skin_twins", meshes=[{"name": "tri", "primitives": [{"attributes": attrs}]}],
                nodes=[{"name": "RigA", "children": [1, 2]}, {"name": "BodyA", "mesh": 0, "skin": 0},
                       {"name": "Root", "children": [3]}, {"name": "Tip", "translation": [0., 1., 0.]},
                       {"name": "RigB", "children": [5, 6]}, {"name": "BodyB", "mesh": 0, "skin": 1},
                       {"name": "Root", "children": [7]}, {"name": "Tip", "translation": [0., 1., 0.]}],
                skins=[{"name": "ArmA", "joints": [2, 3]}, {"name": "ArmB", "joints": [6, 7]}],
                scenes=[{"nodes": [0, 4]}], scene=0)
    write_glb(os.path.join(out, "export_skin_twins.glb"), root, b)


def fx_export_flat_alpha(out):
    """baseColorFactor's alpha as it comes back out of Blender for a material with NEITHER a base colour texture NOR
    vertex colours - the importer sets the Principled alpha socket itself there (step 5 d, part 4c; every alpha material
    of export_layout is a vertex-colour variant, which takes the other branch): OPAQUE writes 1 whatever the factor
    says, MASK 1 or 0 by `alpha >= cutoff`, BLEND the alpha in float32. Six materials on six parts, so the converter's
    faithful mode writes a swatch each - the alpha is its fourth byte. Three more materials hold what the plain six
    cannot (see each)."""
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(2, 2, 0.0, 0.0)
    p = b.accessor(pos, "f", "VEC3"); n = b.accessor(nrm, "f", "VEC3", minmax=False); i = b.accessor(idx, "H", "SCALAR")
    mats = [{"name": "opaque_half", "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.2, 0.2, 0.5]}},
            {"name": "mask_under", "alphaMode": "MASK", "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.9, 0.2, 0.3]}},
            {"name": "mask_at", "alphaMode": "MASK", "alphaCutoff": 0.3, "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.2, 0.9, 0.3]}},
            {"name": "mask_over_factor", "alphaMode": "MASK", "alphaCutoff": 0.25, "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.9, 0.2, 0.3]}},
            {"name": "blend_flat", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.2, 0.9, 0.4]}},
            {"name": "mask_zero_flat", "alphaMode": "MASK", "alphaCutoff": 0.0, "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.9, 0.9, 0.0]}},
            # the OTHER branch, where export_layout's mask_zero has an alpha of 1 and could not tell: with vertex colours a
            # MASK at a cutoff of 0 is opaque - 1 written, not the factor's 0.4 (planted: not caught before this material)
            {"name": "mask_zero_coloured", "alphaMode": "MASK", "alphaCutoff": 0.0, "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.6, 0.2, 0.4]}},
            # specular-glossiness with every diffuse value at its default: metallic 0 and roughness 1 - glossiness still make
            # a pbrMetallicRoughness object, which the converter's swatch depends on (white with one, grey without)
            {"name": "spec_gloss_white", "extensions": {"KHR_materials_pbrSpecularGlossiness": {"glossinessFactor": 0.25}}},
            # and a material of nothing but defaults: no pbrMetallicRoughness object at all (the grey swatch)
            {"name": "all_defaults"},
            # unlit, every value at its default: the exporter writes an unlit material with metallic 0 and roughness 0.9
            # whatever the source says - so the object is there, and the swatch white (review of the writer, 2026-10-08)
            {"name": "unlit_white", "extensions": {"KHR_materials_unlit": {}}},
            # unlit beside specular-glossiness: the importer takes the unlit path and never looks at the diffuse colour
            {"name": "unlit_over_spec_gloss", "pbrMetallicRoughness": {"baseColorFactor": [0.3, 0.6, 0.9, 1.0]},
             "extensions": {"KHR_materials_unlit": {}, "KHR_materials_pbrSpecularGlossiness": {"diffuseFactor": [0.9, 0.1, 0.1, 1.0]}}},
            # an alpha mode of "": OPAQUE to the importer (`alpha_mode or 'OPAQUE'`) - 1 written, not the factor's 0.5
            {"name": "mode_empty", "alphaMode": "", "pbrMetallicRoughness": {"baseColorFactor": [0.4, 0.4, 0.9, 0.5]}},
            # the plain branch under the OTHER shaders and modes (self-review of PR #130: each was held by reading alone):
            # unlit goes through the same base_color with the Mix shader's factor as its alpha socket; specular-glossiness
            # through it with the diffuse values; a mode the specification does not know is neither OPAQUE nor MASK
            {"name": "unlit_mask_under", "alphaMode": "MASK", "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.5, 0.1, 0.3]}, "extensions": {"KHR_materials_unlit": {}}},
            {"name": "unlit_mask_over", "alphaMode": "MASK", "alphaCutoff": 0.2, "pbrMetallicRoughness": {"baseColorFactor": [0.1, 0.5, 0.9, 0.3]}, "extensions": {"KHR_materials_unlit": {}}},
            {"name": "unlit_blend", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [0.5, 0.9, 0.1, 0.4]}, "extensions": {"KHR_materials_unlit": {}}},
            {"name": "unlit_opaque_half", "pbrMetallicRoughness": {"baseColorFactor": [0.5, 0.1, 0.9, 0.5]}, "extensions": {"KHR_materials_unlit": {}}},
            {"name": "odd_mode_flat", "alphaMode": "Blend", "pbrMetallicRoughness": {"baseColorFactor": [0.6, 0.6, 0.1, 0.7]}},
            {"name": "spec_gloss_mask_under", "alphaMode": "MASK", "extensions": {"KHR_materials_pbrSpecularGlossiness": {"diffuseFactor": [0.7, 0.3, 0.3, 0.2]}}},
            {"name": "spec_gloss_blend", "alphaMode": "BLEND", "extensions": {"KHR_materials_pbrSpecularGlossiness": {"diffuseFactor": [0.3, 0.7, 0.3, 0.6], "glossinessFactor": 1.0}}},
            # a COLOUR outside 0..1 is clamped by the exporter: "hot" comes back white, with no pbrMetallicRoughness object
            # at all (the grey swatch), "negative" with a 0; an unlit colour loses only what is under 0 (measured)
            {"name": "hot", "pbrMetallicRoughness": {"baseColorFactor": [1.5, 1.5, 1.5, 1.0]}},
            {"name": "negative", "pbrMetallicRoughness": {"baseColorFactor": [-0.5, 0.5, 0.5, 1.0]}},
            {"name": "unlit_negative", "pbrMetallicRoughness": {"baseColorFactor": [0.9, 0.5, -0.5, 1.0]}, "extensions": {"KHR_materials_unlit": {}}},
            {"name": "spec_gloss_hot", "extensions": {"KHR_materials_pbrSpecularGlossiness": {"diffuseFactor": [2.0, 0.5, 0.5, 1.0]}}}]
    white = b.accessor([(1.0, 1.0, 1.0, 1.0)] * len(pos), "f", "VEC4", minmax=False)
    root = base("export_flat_alpha", materials=mats, extensionsUsed=["KHR_materials_pbrSpecularGlossiness", "KHR_materials_unlit"],
                meshes=[{"name": "part%d" % k, "primitives": [{"attributes": dict({"POSITION": p, "NORMAL": n}, **({"COLOR_0": white} if mats[k]["name"] == "mask_zero_coloured" else {})), "indices": i, "material": k}]} for k in range(len(mats))],
                nodes=[{"name": "Part%d" % k, "mesh": k, "translation": [1.5 * k, 0.0, 0.0]} for k in range(len(mats))],
                scenes=[{"nodes": list(range(len(mats)))}], scene=0)
    write_glb(os.path.join(out, "export_flat_alpha.glb"), root, b)


def fx_export_material_edges(out):
    """The material round trip's edges the sources do not reach (deploy_convert part 8a-ii, the material plants): a flat
    MASK whose alpha is under the cutoff by less than float32 tells (the importer compares the JSON doubles: 0), an IOR
    without a specular extension (dropped by the exporter), an image declared PNG that holds JPEG bytes (the exporter
    writes the type the bytes say), and an occlusion strength of 0.99999999 (the importer makes the Mix node on the
    double, the exporter writes its float32: 1)."""
    import base64
    jpeg = base64.b64decode("/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAAMCAgICAgMCAgIDAwMDBAYEBAQEBAgGBgUGCQgKCgkICQkKDA8MCgsOCwkJDRENDg8QEBEQCgwSExIQEw8QEBD/yQALCAABAAEBAREA/8wABgAQEAX/2gAIAQEAAD8A0s8g/9k=")
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(2, 2, 0.0, 0.0)
    p = b.accessor(pos, "f", "VEC3"); n = b.accessor(nrm, "f", "VEC3", minmax=False); uv = b.accessor(uv0, "f", "VEC2", minmax=False); i = b.accessor(idx, "H", "SCALAR")
    mats = [{"name": "mask_edge", "alphaMode": "MASK", "alphaCutoff": 0.30000001, "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.9, 0.2, 0.3]}},
            {"name": "ior_only", "extensions": {"KHR_materials_ior": {"ior": 1.4}}},
            {"name": "mime_lies", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}},
            {"name": "occlusion_near_one", "occlusionTexture": {"index": 1, "strength": 0.99999999}},
            # a clearcoat without textures: the weight written when not 0, the roughness when not within 1e-5 of Blender's 0.03
            {"name": "coated", "extensions": {"KHR_materials_clearcoat": {"clearcoatFactor": 0.3, "clearcoatRoughnessFactor": 0.2}}},
            {"name": "coated_default_roughness", "extensions": {"KHR_materials_clearcoat": {"clearcoatFactor": 1.0, "clearcoatRoughnessFactor": 0.03}}},
            # the second review's shapes: beside a specular colour TEXTURE the colour factor is written whenever the source's
            # is not white (a list compared to a tuple) and (fac, fac, fac) when the factor is over 1; a texCoord the mesh has
            # no layer for is written as 0; a grey emissive factor is folded into the strength on the JSON doubles (3 x 0.3
            # is 0.8999999999999999, not float32(0.3) x 3); a negative colour component is clamped to 0 by the socket; a
            # wrap value the importer does not know reads back as CLAMP on both axes
            {"name": "spec_colour_textured", "extensions": {"KHR_materials_specular": {"specularColorTexture": {"index": 1}, "specularColorFactor": [0.5, 0.5, 0.5]}}},
            {"name": "spec_over_one_textured", "extensions": {"KHR_materials_specular": {"specularColorTexture": {"index": 1}, "specularFactor": 1.5}}},
            {"name": "texcoord_beyond", "pbrMetallicRoughness": {"baseColorTexture": {"index": 1, "texCoord": 1}}},
            {"name": "grey_glow", "emissiveFactor": [0.3, 0.3, 0.3], "extensions": {"KHR_materials_emissive_strength": {"emissiveStrength": 3.0}}},
            {"name": "negative_glow", "emissiveFactor": [-0.5, 0.5, 0.25]},
            {"name": "odd_wrap", "pbrMetallicRoughness": {"baseColorTexture": {"index": 2}}}]
    root = base("export_material_edges", images=[{"bufferView": b.blob(jpeg), "mimeType": "image/png", "name": "liar"}, {"bufferView": b.blob(png(2, 2, (120, 120, 120))), "mimeType": "image/png", "name": "ao"}],
                textures=[{"source": 0}, {"source": 1}, {"source": 1, "sampler": 0}], samplers=[{"wrapS": 12345, "wrapT": 12345}],
                materials=mats, extensionsUsed=["KHR_materials_ior", "KHR_materials_clearcoat", "KHR_materials_specular", "KHR_materials_emissive_strength"],
                meshes=[{"name": "part%d" % k, "primitives": [{"attributes": {"POSITION": p, "NORMAL": n, "TEXCOORD_0": uv}, "indices": i, "material": k}]} for k in range(len(mats))],
                nodes=[{"name": "Part%d" % k, "mesh": k, "translation": [1.5 * k, 0.0, 0.0]} for k in range(len(mats))],
                scenes=[{"nodes": list(range(len(mats)))}], scene=0)
    write_glb(os.path.join(out, "export_material_edges.glb"), root, b)


def fx_export_material_review(out):
    """PR 149: ORM sharing across UV layers, ignored unlit slots, and an unused mesh's UV layers."""
    for mode in ("orm_uv", "unlit_images", "unused_mesh", "uv_variants"):
        b = Buf()
        p = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
        uv = b.accessor([(0, 0), (1, 0), (0, 1)], "f", "VEC2")
        attrs = {"POSITION": p, "TEXCOORD_0": uv, "TEXCOORD_1": uv}
        root = base(mode, meshes=[{"primitives": [{"attributes": attrs, "material": 0}]}],
                    nodes=[{"mesh": 0}], scenes=[{"nodes": [0]}], scene=0,
                    images=[{"name": "shared.png", "mimeType": "image/png", "bufferView": b.blob(png(2, 2, (50, 100, 150)))}],
                    textures=[{"source": 0}], materials=[])
        if mode == "orm_uv":
            root["textures"] = [{"source": 0, "sampler": 0}, {"source": 0, "sampler": 1}]
            root["samplers"] = [{"magFilter": 9728, "minFilter": 9728}, {"magFilter": 9729, "minFilter": 9729}]
            root["materials"] = [{"name": mode, "occlusionTexture": {"index": 0},
                                  "pbrMetallicRoughness": {"metallicRoughnessTexture": {"index": 1, "texCoord": 1}}}]
        elif mode == "unlit_images":
            root["images"].append({"name": "shared.png", "mimeType": "image/png", "bufferView": b.blob(png(2, 2, (100, 150, 50)))})
            root["textures"].append({"source": 1})
            root["materials"] = [{"name": mode, "extensions": {"KHR_materials_unlit": {}}, "emissiveTexture": {"index": 0},
                                  "pbrMetallicRoughness": {"baseColorTexture": {"index": 1}}}]
            root["extensionsUsed"] = ["KHR_materials_unlit"]
        else:
            del attrs["TEXCOORD_1"]
            root["meshes"].append({"primitives": [{"attributes": dict(attrs, TEXCOORD_1=uv), "material": 0}]})
            root["materials"] = [{"name": mode, "pbrMetallicRoughness": {"baseColorTexture": {"index": 0, "texCoord": 1}}}]
            if mode == "uv_variants":
                root["meshes"][1]["primitives"][0]["attributes"]["COLOR_0"] = b.accessor([(1, 1, 1, 1)] * 3, "f", "VEC4", minmax=False)
                root["nodes"].append({"mesh": 1}); root["scenes"][0]["nodes"].append(1)
        write_glb(os.path.join(out, "export_review_" + mode + ".glb"), root, b)


def fx_export_uri_mime(out):
    """A .gltf whose image FILE is named as a PNG but holds JPEG bytes: Blender's importer loads it from the file, and the
    exporter takes the type from the file's extension - the bytes' magic then does not match and the image is encoded
    again; the material port leaves such a file by name (the second review of part 8a-ii)."""
    import base64
    jpeg = base64.b64decode("/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAAMCAgICAgMCAgIDAwMDBAYEBAQEBAgGBgUGCQgKCgkICQkKDA8MCgsOCwkJDRENDg8QEBEQCgwSExIQEw8QEBD/yQALCAABAAEBAREA/8wABgAQEAX/2gAIAQEAAD8A0s8g/9k=")
    with open(os.path.join(out, "liar.png"), "wb") as f:
        f.write(jpeg)
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(2, 2, 0.0, 0.0)
    root = base("export_uri_mime", images=[{"uri": "liar.png"}], textures=[{"source": 0}],
                materials=[{"name": "wall", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}],
                meshes=[{"name": "pane", "primitives": [{"attributes": {"POSITION": b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": b.accessor(uv0, "f", "VEC2", minmax=False)}, "indices": b.accessor(idx, "H", "SCALAR"), "material": 0}]}],
                nodes=[{"name": "Pane", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_gltf(os.path.join(out, "export_uri_mime.gltf"), root, b, "export_uri_mime.bin")


def png_typed(w, h, colour, seed):
    """An 8-bit PNG of colour type 0 (grey), 2 (RGB) or 3 (palette, no tRNS), varied pixels: no alpha channel."""
    raw = b"".join(b"\x00" + bytes((seed * 31 + x * 7 + y * 13 + c) % (4 if colour == 3 else 256) for x in range(w) for c in range({0: 1, 2: 3, 3: 1}[colour])) for y in range(h))

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body) & 0xFFFFFFFF)
    plte = chunk(b"PLTE", bytes([10, 20, 30, 200, 100, 50, 0, 255, 0, 255, 255, 255])) if colour == 3 else b""
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, colour, 0, 0, 0)) + plte + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


def fx_export_spec_gloss_texture(out):
    """A specular-glossiness TEXTURE without alpha (2026-12-11, the MiG-21 and the Bomb Ketch's mortar): the importer bakes
    1 - glossinessFactor * alpha into a copy of the image, the exporter composes it into a new metallic-roughness PNG
    (255, roughness, 255) named after the copy, and the image itself becomes KHR_materials_specular's colour texture. One
    material per factor, each on its own image (the importer caches the roughness per image): factors either side of a
    byte's rounding edge, 1, absent, 0 (no roughness image), over 1; grey, RGB, palette and JPEG images; one image shared
    at one factor; a name with an extension; a name the copies collide with; a non-white specular factor. Four more images
    are shared at TWO factors (2026-12-27, a War Thunder S-100): the cache is on the image, so the first material that
    bakes a copy decides the roughness of both - in either order, and with a factor of 0 (which bakes none) before and
    after the other. A fifth pair's two meshes use each other's material, so the higher material index is met first:
    "first" is the order the importer makes the materials (the nodes by index, depth first, a mesh's materials as it is
    first used), not the materials' own order. The .gltf twin reads its image from a file: the roughness is named after
    the file's stem."""
    import base64
    jpeg = base64.b64decode("/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAAMCAgICAgMCAgIDAwMDBAYEBAQEBAgGBgUGCQgKCgkICQkKDA8MCgsOCwkJDRENDg8QEBEQCgwSExIQEw8QEBD/yQALCAABAAEBAREA/8wABgAQEAX/2gAIAQEAAD8A0s8g/9k=")
    f32 = lambda x: struct.unpack("<f", struct.pack("<f", x))[0]
    factors = [None, 1.0, 0.0, 0.2, 0.11748543542989995, 0.5, 0.999, 1e-6, 1.5]
    for k in (0, 1, 63, 127, 128, 200, 254):
        v = (k + 0.5) / 255.0
        factors += [1 - v, f32(1 - v), 1 - v + 1e-9, 1 - v - 1e-9]
    specs = [dict(fac=fac, colour=2, name=None, share=None, spec=[0.05, 0.05, 0.05] if i % 3 == 0 else [1, 1, 1]) for i, fac in enumerate(factors)]
    specs += [dict(fac=0.3, colour=2, name="foo.png", share=None, spec=[1, 1, 1]), dict(fac=0.3, colour=0, name="grey", share=None, spec=[0.5, 1, 1]),
              dict(fac=0.6, colour=3, name=None, share=None, spec=[1, 1, 1]), dict(fac=0.4, colour="jpeg", name=None, share=None, spec=[1, 1, 1]),
              dict(fac=0.4, colour=2, name=None, share="A", spec=[1, 1, 1]), dict(fac=0.4, colour=2, name=None, share="A", spec=[1, 1, 1]),
              dict(fac=0.4, colour=2, name="Image_0", share=None, spec=[1, 1, 1])]
    # The specular-glossiness importer replaces the metallic-roughness importer, so these extensions never wire
    # sockets. A C# export used to add clearcoat anyway, or needlessly fall back for the others (PR #364 review).
    ignored_extensions = [
        ("KHR_materials_clearcoat", {"clearcoatFactor": 0.7, "clearcoatRoughnessFactor": 0.2}),
        ("KHR_materials_clearcoat", {"clearcoatTexture": {"index": 0}}),
        ("KHR_materials_transmission", {"transmissionFactor": 0.3, "transmissionTexture": {"index": 0}}),
        ("KHR_materials_volume", {"thicknessFactor": 0.4}),
        ("KHR_materials_sheen", {"sheenColorFactor": [0.2, 0.3, 0.4]}),
        ("KHR_materials_anisotropy", {"anisotropyStrength": 0.6}),
    ]
    specs += [dict(fac=0.3, colour=2, name=None, share=None, spec=[1, 1, 1], ignored={ext: value})
              for ext, value in ignored_extensions]
    # one image at two factors (appended, so every earlier material keeps its index and its image)
    for share, pair in (("B", (0.2, 0.4)), ("C", (0.4, 0.2)), ("D", (0.0, 0.4)), ("E", (0.4, 0.0)), ("F", (0.4, 0.2))):
        specs += [dict(fac=fac, colour=2, name=None, share=share, spec=[1, 1, 1]) for fac in pair]
    b = Buf()
    p = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    uv = b.accessor([(0, 0), (1, 0), (0, 1)], "f", "VEC2", minmax=False)
    images, textures, mats, meshes, nodes, shared = [], [], [], [], [], {}
    for i, s in enumerate(specs):
        if s["share"] in shared:
            t = shared[s["share"]]
        else:
            data = jpeg if s["colour"] == "jpeg" else png_typed(3 + i % 3, 2 + i % 2, s["colour"], i)
            im = {"mimeType": "image/jpeg" if s["colour"] == "jpeg" else "image/png", "bufferView": b.blob(data)}
            if s["name"]:
                im["name"] = s["name"]
            images.append(im); textures.append({"source": len(images) - 1, "sampler": 0}); t = len(textures) - 1
            if s["share"]:
                shared[s["share"]] = t
        sg = {"diffuseFactor": [1, 1, 1, 1], "specularFactor": s["spec"], "specularGlossinessTexture": {"index": t}}
        if s["fac"] is not None:
            sg["glossinessFactor"] = s["fac"]
        mats.append({"name": "SG%02d" % i, "extensions": {"KHR_materials_pbrSpecularGlossiness": sg, **s.get("ignored", {})}})
        meshes.append({"primitives": [{"attributes": {"POSITION": p, "TEXCOORD_0": uv}, "material": i}]})
        nodes.append({"name": "N%02d" % i, "mesh": i, "translation": [2.0 * i, 0, 0]})
    # the last pair (F): its two meshes use each other's material, so the node met first carries the 0.2 material though
    # that has the higher index - by index the roughness would be 0.4's, by the importer's order it is 0.2's. (The roots
    # are taken by node index, imp/vnode.py: the scene's own list does not order them.)
    meshes[-2]["primitives"][0]["material"], meshes[-1]["primitives"][0]["material"] = len(mats) - 1, len(mats) - 2
    # The last pair also uses two texture indices with different filters on the same image.
    textures.append({"source": textures[shared["F"]]["source"], "sampler": 1})
    mats[-1]["extensions"]["KHR_materials_pbrSpecularGlossiness"]["specularGlossinessTexture"]["index"] = len(textures) - 1
    samplers = [{"magFilter": 9729, "minFilter": 9987}, {"magFilter": 9728, "minFilter": 9984}]
    root = base("export_spec_gloss_texture", extensionsUsed=["KHR_materials_pbrSpecularGlossiness"] + sorted({ext for ext, _ in ignored_extensions}), materials=mats, meshes=meshes, nodes=nodes,
                images=images, textures=textures, samplers=samplers, scenes=[{"nodes": list(range(len(nodes)))}], scene=0)
    write_glb(os.path.join(out, "export_spec_gloss_texture.glb"), root, b)
    # the .gltf twin: one material, its image a file
    with open(os.path.join(out, "spec_gloss_rough.png"), "wb") as f:
        f.write(png_typed(4, 4, 2, 99))
    b = Buf()
    p = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    uv = b.accessor([(0, 0), (1, 0), (0, 1)], "f", "VEC2", minmax=False)
    root = base("export_spec_gloss_file", extensionsUsed=["KHR_materials_pbrSpecularGlossiness"], images=[{"uri": "spec_gloss_rough.png"}], textures=[{"source": 0}],
                materials=[{"name": "file", "extensions": {"KHR_materials_pbrSpecularGlossiness": {"glossinessFactor": 0.35, "specularGlossinessTexture": {"index": 0}}}}],
                meshes=[{"primitives": [{"attributes": {"POSITION": p, "TEXCOORD_0": uv}, "material": 0}]}], nodes=[{"mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_gltf(os.path.join(out, "export_spec_gloss_file.gltf"), root, b, "export_spec_gloss_file.bin")


def fx_export_strip(out):
    """prep_model.py's STRIP (step 5 d, part 4d): every object whose name contains one of the substrings, ignoring case,
    goes with all its descendants, and the reduce's ratio is taken from what is left. One file, a strip list per line of
    `export_strip.glb.strip` beside it (the prep drill's Blender side runs each): a subtree under an empty, a match by
    case only, several substrings with spaces around them, a skinned mesh whose armature stays (its joints are still
    written, and so is its skin - on no node: tree.py get_unused_skins), the armature itself (its mesh goes with it), a
    list that matches nothing, and one that
    leaves no mesh at all (prep_model.py stops there). A second list, beside export_skin_bonechild.glb, strips the
    object that hangs from a bone - what is left is a file the prep can write."""
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(4, 4, 0.0, 0.0)
    plain = {"POSITION": b.accessor(pos, "f", "VEC3"), "NORMAL": b.accessor(nrm, "f", "VEC3", minmax=False)}
    i = b.accessor(idx, "H", "SCALAR")
    J, Wt = [], []
    for k in range(len(pos)):
        t = (k % 5) / 4.0
        J.append((0, 1, 0, 0)); Wt.append((1.0 - t, t, 0.0, 0.0))
    skinned = dict(plain, JOINTS_0=b.accessor(J, "H", "VEC4", minmax=False), WEIGHTS_0=b.accessor(Wt, "f", "VEC4", minmax=False))
    mats = [{"name": "paint", "pbrMetallicRoughness": {"baseColorFactor": [0.2, 0.4, 0.8, 1.0]}}, {"name": "steel", "pbrMetallicRoughness": {"baseColorFactor": [0.6, 0.6, 0.6, 1.0]}},
            {"name": "glass", "pbrMetallicRoughness": {"baseColorFactor": [0.8, 0.9, 1.0, 1.0]}}]
    meshes = [{"name": "hull", "primitives": [{"attributes": plain, "indices": i, "material": 0}]},
              {"name": "barrel", "primitives": [{"attributes": plain, "indices": i, "material": 1}]},
              {"name": "hatch", "primitives": [{"attributes": plain, "indices": i, "material": 2}]},
              {"name": "rotor", "primitives": [{"attributes": plain, "indices": i, "material": 1}]},
              {"name": "crew", "primitives": [{"attributes": skinned, "indices": i, "material": 0}]}]
    nodes = [{"name": "Vehicle", "children": [1, 2, 5, 6]},
             {"name": "Hull", "mesh": 0},
             {"name": "Turret", "translation": [0.0, 1.0, 0.0], "rotation": [0.0, 0.3826834, 0.0, 0.9238795], "children": [3, 4]},
             {"name": "Barrel", "mesh": 1, "translation": [0.0, 0.2, 1.0]},
             {"name": "Hatch", "mesh": 2, "translation": [0.0, 0.5, 0.0]},
             {"name": "ROTOR_main", "mesh": 3, "translation": [0.0, 2.0, 0.0]},
             {"name": "Crew", "translation": [2.0, 0.0, 0.0], "children": [7, 8]},
             {"name": "Pilot", "mesh": 4, "skin": 0},
             {"name": "Spine", "translation": [0.0, 0.1, 0.0], "children": [9]},
             {"name": "Head", "translation": [0.0, 1.0, 0.0]}]
    root = base("export_strip", materials=mats, meshes=meshes, nodes=nodes, skins=[{"name": "crew", "joints": [8, 9]}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "export_strip.glb"), root, b)
    with open(os.path.join(out, "export_strip.glb.strip"), "w", encoding="utf-8", newline="\n") as f:
        f.write("turret\n")                      # an empty: Barrel and Hatch go with it
        f.write("rotor\n")                       # ROTOR_main, by case only
        f.write(" hatch , Rotor \n")             # two substrings, spaces around them, one in another case
        f.write("pilot\n")                       # the skinned mesh: its armature, joints AND skin stay (a skin no node uses)
        f.write("crew\n")                        # the node above the joints (the armature, as Blender names it): Pilot goes with it
        f.write("no_such_part\n")                # nothing matches: the file as without a strip
        # Python's str.strip() takes the information separators U+001C..U+001F for white space and .NET's Trim() does not
        # (review of PR #132): around a name they must go, or the part stays in the model
        f.write("\x1fhatch\x1c\n")
        f.write("vehicle\n")                     # the root: nothing is left, prep_model.py stops
    # a skin NO node uses, with no strip at all: the importer makes its armature and bones, and the exporter writes the skin
    # all the same, after any skin a node uses (tree.py get_unused_skins)
    b2 = Buf()
    root = base("export_skin_unused", meshes=[{"name": "hull", "primitives": [{"attributes": {"POSITION": b2.accessor(pos, "f", "VEC3"), "NORMAL": b2.accessor(nrm, "f", "VEC3", minmax=False)}, "indices": b2.accessor(idx, "H", "SCALAR")}]}],
                nodes=[{"name": "Hull", "mesh": 0}, {"name": "Mast", "translation": [1.0, 0.0, 0.0], "children": [2]}, {"name": "Yard", "translation": [0.0, 1.0, 0.0], "children": [3]}, {"name": "Tip", "translation": [0.5, 0.0, 0.0]}],
                skins=[{"name": "rigging", "joints": [2, 3]}], scenes=[{"nodes": [0, 1]}], scene=0)
    write_glb(os.path.join(out, "export_skin_unused.glb"), root, b2)
    # the ORDER: an unused skin's armature first in the file, then one a mesh uses, then a second unused one - the used
    # skin is written first, the unused ones after it in the order their armatures enter the exporter's tree
    b3 = Buf()
    p3 = b3.accessor(pos, "f", "VEC3"); n3 = b3.accessor(nrm, "f", "VEC3", minmax=False); i3 = b3.accessor(idx, "H", "SCALAR")
    sk3 = {"POSITION": p3, "NORMAL": n3, "JOINTS_0": b3.accessor(J, "H", "VEC4", minmax=False), "WEIGHTS_0": b3.accessor(Wt, "f", "VEC4", minmax=False)}
    root = base("export_skin_unused_order", meshes=[{"name": "hull", "primitives": [{"attributes": {"POSITION": p3, "NORMAL": n3}, "indices": i3}]}, {"name": "crew", "primitives": [{"attributes": sk3, "indices": i3}]}],
                nodes=[{"name": "Zebra", "children": [1]}, {"name": "ZebraBone", "translation": [0.0, 1.0, 0.0]},
                       {"name": "Hull", "mesh": 0},
                       {"name": "Middle", "translation": [2.0, 0.0, 0.0], "children": [4, 5]}, {"name": "Pilot", "mesh": 1, "skin": 1}, {"name": "Spine", "translation": [0.0, 0.1, 0.0], "children": [6]}, {"name": "Head", "translation": [0.0, 1.0, 0.0]},
                       {"name": "Alpha", "translation": [4.0, 0.0, 0.0], "children": [8]}, {"name": "AlphaBone", "translation": [0.0, 0.5, 0.0]}],
                skins=[{"name": "zebra", "joints": [1]}, {"name": "crew", "joints": [5, 6]}, {"name": "alpha", "joints": [8]}], scenes=[{"nodes": [0, 2, 3, 7]}], scene=0)
    write_glb(os.path.join(out, "export_skin_unused_order.glb"), root, b3)
    # the object that hangs from a bone, stripped: the rest is a file the prep can write
    with open(os.path.join(out, "export_skin_bonechild.glb.strip"), "w", encoding="utf-8", newline="\n") as f:
        f.write("lamp\n")


def fx_export_factor_range(out):
    """Factors Blender does NOT clamp: metallic 2, roughness -1, an alpha of 1.5 and an unlit colour of 1.5 come back out
    of it as they went in (measured 2026-10-08, material by material, before this was a fixture) - and the Factory's
    converter refuses a file that has one, Blender's own included. BlenderPrep names such a file and leaves it to
    Blender; the prep drill runs the converter on Blender's output and requires it to fail, so the reason stays true."""
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(2, 2, 0.0, 0.0)
    p = b.accessor(pos, "f", "VEC3"); n = b.accessor(nrm, "f", "VEC3", minmax=False); i = b.accessor(idx, "H", "SCALAR")
    mats = [{"name": "metal_two", "pbrMetallicRoughness": {"metallicFactor": 2.0}},
            {"name": "rough_negative", "pbrMetallicRoughness": {"roughnessFactor": -1.0}},
            {"name": "alpha_over", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorFactor": [1.0, 1.0, 1.0, 1.5]}},
            {"name": "unlit_hot", "pbrMetallicRoughness": {"baseColorFactor": [1.5, 0.5, 0.5, 1.0]}, "extensions": {"KHR_materials_unlit": {}}}]
    root = base("export_factor_range", materials=mats, extensionsUsed=["KHR_materials_unlit"],
                meshes=[{"name": "part%d" % k, "primitives": [{"attributes": {"POSITION": p, "NORMAL": n}, "indices": i, "material": k}]} for k in range(len(mats))],
                nodes=[{"name": "Part%d" % k, "mesh": k, "translation": [1.5 * k, 0.0, 0.0]} for k in range(len(mats))],
                scenes=[{"nodes": list(range(len(mats)))}], scene=0)
    write_glb(os.path.join(out, "export_factor_range.glb"), root, b)


def fx_export_jpeg_alpha(out):
    """A JPEG base colour image on a BLEND material: the exporter writes an image whose alpha is read as PNG, so Blender
    decodes this one and encodes it again - bytes only Blender makes. BlenderPrep names the file and leaves it to
    Blender (measured on the Espana, 2026-10-08). The same image on an OPAQUE material passes through; real files hold that."""
    import base64
    jpeg = base64.b64decode("/9j/4AAQSkZJRgABAQEASABIAAD/2wBDAAMCAgICAgMCAgIDAwMDBAYEBAQEBAgGBgUGCQgKCgkICQkKDA8MCgsOCwkJDRENDg8QEBEQCgwSExIQEw8QEBD/yQALCAABAAEBAREA/8wABgAQEAX/2gAIAQEAAD8A0s8g/9k=")
    b = Buf()
    pos, nrm, uv0, _, _, idx = bent_grid(2, 2, 0.0, 0.0)
    root = base("export_jpeg_alpha", images=[{"bufferView": b.blob(jpeg), "mimeType": "image/jpeg", "name": "tiny"}], textures=[{"source": 0}],
                materials=[{"name": "glass_jpeg", "alphaMode": "BLEND", "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}}}],
                meshes=[{"name": "pane", "primitives": [{"attributes": {"POSITION": b.accessor(pos, "f", "VEC3"), "TEXCOORD_0": b.accessor(uv0, "f", "VEC2", minmax=False)}, "indices": b.accessor(idx, "H", "SCALAR"), "material": 0}]}],
                nodes=[{"name": "Pane", "mesh": 0}], scenes=[{"nodes": [0]}], scene=0)
    write_glb(os.path.join(out, "export_jpeg_alpha.glb"), root, b)


def fx_posed(out):
    """Blender's POSED STATE of an imported animation (replacing deploy_convert.py, part 1; tools/deploy_drill.sh): the
    branches of the importer's fcurves and of Blender's evaluation that the deploy sources do not reach, one node each.
    Times are in seconds; Blender keys them at time x 24.
      Slide   translation, LINEAR, keys at 30 per second - every whole frame but the first lies BETWEEN two keys
      Turn    rotation whose second key points away from the first (the importer negates it) and whose third does not
      Pulse   scale, STEP - held, never interpolated
      Matrix  a node given as a MATRIX, with an animated translation (the channel replaces the decomposed one)
      Equal   two keys at the SAME time (legal: times ascend, they need not climb) - they merge like any pair
      Twins   keys closer than 0.01 frame: a pair off a whole frame (the later key takes the earlier one's frame), a
              pair whose later key IS a whole frame (it keeps its own), and three in a row
      Twice   two translation channels on one node: Blender refuses the second
      Rider   an unanimated child of Slide
      Single  a sampler of one key
      Later   animated by the SECOND animation only: no action on it after import
      Morph   a mesh with a morph target whose WEIGHT is animated for a full second - longer than anything else here:
              the curve sits on the mesh's shape keys in the same action, moves no object, and stretches the action's
              frame range to 24 (deploy_convert.py takes its range from there; review of the posed state)
      Near    a key 0.00005 frame before frame 5 (a frame the dump samples now that Morph stretches the range to 24) and
              the next far off in value: Blender takes a key within 0.0001 of the frame for the frame's value and does
              not interpolate (planted: without the rule nothing failed before)
      Zero    the SIGN of a zero, on keys at frames the dump samples (0, 5, 8, 10, 13): glTF's z of 0 after one of 0.6
              (Blender's -y: the importer's identity corrections make +0 of the -0, and it is written over the -0.6);
              a key negated to run the short way whose zero meets a zero (not written: the property keeps its +0);
              and a negated key's zero after a value (written: -0). Only the two large deploy sources told these
              three apart before
    """
    b = Buf()
    tri = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    names = ["Slide", "Turn", "Pulse", "Matrix", "Equal", "Twins", "Twice", "Rider", "Single", "Later", "Near", "Morph", "Zero"]
    nodes = [{"name": n, "mesh": 0, "translation": [1.5 * i, 0.0, 0.0]} for i, n in enumerate(names)]
    nodes[11]["mesh"] = 1
    bulge = b.accessor([(0.0, 0.0, 0.5), (0.0, 0.0, 0.0), (0.0, 0.0, 0.0)], "f", "VEC3")
    nodes[0]["children"] = [7]; nodes[0]["rotation"] = [0.0, 0.3826834, 0.0, 0.9238795]; nodes[0]["scale"] = [1.5, 0.75, 1.25]
    nodes[3] = {"name": "Matrix", "mesh": 0, "matrix": [0.0, 0.0, -2.0, 0.0, 0.0, 1.5, 0.0, 0.0, 0.5, 0.0, 0.0, 0.0, 3.0, 1.0, -2.0, 1.0]}
    samplers, channels = [], []

    def chan(node, path, times, values, kind=None, interpolation=None):
        smp = {"input": b.accessor(times, "f", "SCALAR"), "output": b.accessor(values, "f", kind or ("VEC4" if path == "rotation" else "VEC3"), minmax=False)}
        if interpolation:
            smp["interpolation"] = interpolation
        samplers.append(smp); channels.append({"sampler": len(samplers) - 1, "target": {"node": node, "path": path}})

    chan(0, "translation", [k / 30.0 for k in range(7)], [(0.3 * k, 0.1 * k * k, -0.2 * k) for k in range(7)])
    chan(1, "rotation", [0.0, 0.1, 0.2, 0.3], [(0.0, 0.0, 0.0, 1.0), (0.0, -0.3826834, 0.0, -0.9238795), (0.0, 0.7071068, 0.0, 0.7071068), (0.5, 0.5, 0.5, 0.5)])
    chan(2, "scale", [0.0, 0.11, 0.21], [(1.0, 1.0, 1.0), (2.0, 0.5, 1.5), (0.25, 3.0, 1.0)], interpolation="STEP")
    chan(3, "translation", [0.0, 0.26], [(3.0, 1.0, -2.0), (4.0, 2.5, 0.5)])
    chan(4, "translation", [0.0, 0.1, 0.1, 0.2], [(0.0, 0.0, 0.0), (2.0, 1.0, 0.0), (1.0, 0.0, 3.0), (4.0, 0.0, 0.0)])
    # 0.1 s = frame 2.4 and 2.4+0.004 (a pair off a frame); 0.2496 s = frame 5.9904 before 0.25 s = frame 6 exactly;
    # then three keys within 0.01 frame of the first of them
    chan(5, "translation", [0.0, 0.1, 0.1 + 0.004 / 24.0, 0.2496, 0.25, 0.3, 0.3 + 0.004 / 24.0, 0.3 + 0.008 / 24.0, 0.4],
         [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (1.5, 0.5, 0.0), (2.0, 1.0, 0.0), (2.5, 1.0, 0.5), (3.0, 0.0, 0.0), (3.2, 0.2, 0.0), (3.4, 0.4, 0.0), (5.0, 0.0, 1.0)])
    chan(6, "translation", [0.0, 0.2], [(0.0, 0.0, 0.0), (0.0, 2.0, 0.0)])
    chan(6, "translation", [0.0, 0.2], [(9.0, 9.0, 9.0), (9.0, 9.0, 9.0)])
    chan(8, "translation", [0.15], [(7.0, 7.0, 7.0)])
    chan(12, "rotation", [0.0, 5.0 / 24.0, 8.0 / 24.0, 10.0 / 24.0, 13.0 / 24.0],
         [(0.0, 0.0, 0.0, 1.0), (0.0, 0.0, 0.6, 0.8), (0.0, 0.0, 0.0, 1.0), (0.6, 0.0, 0.0, -0.8), (0.0, 0.0, 0.0, -1.0)])
    chan(11, "weights", [0.0, 0.5, 1.0], [0.0, 1.0, 0.25], kind="SCALAR")
    chan(10, "translation", [0.0, 4.99995 / 24.0, 6.0 / 24.0, 0.3], [(0.0, 0.0, 0.0), (10.0, 1.0, -1.0), (1000.0, -500.0, 250.0), (0.0, 0.0, 0.0)])
    second = {"name": "Second", "samplers": [{"input": b.accessor([0.0, 0.5], "f", "SCALAR"), "output": b.accessor([(0.0, 0.0, 0.0), (0.0, 0.0, 5.0)], "f", "VEC3", minmax=False)}],
              "channels": [{"sampler": 0, "target": {"node": 9, "path": "translation"}}]}
    root = base("posed", meshes=[{"primitives": [{"attributes": {"POSITION": tri}}]}, {"primitives": [{"attributes": {"POSITION": tri}, "targets": [{"POSITION": bulge}]}], "weights": [0.0]}], nodes=nodes,
                scenes=[{"nodes": [i for i in range(len(nodes)) if i != 7]}], scene=0,
                animations=[{"name": "First", "samplers": samplers, "channels": channels}, second])
    write_glb(os.path.join(out, "posed.glb"), root, b)
    # a camera with a mesh below it, under an animated root: the importer turns the camera (and turns its children back),
    # which VehicleProbe.BlenderWorldMatrices does not model - the drill must skip both by name and still hold Root
    b = Buf()
    tri = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    root = base("posed_camera", meshes=[{"primitives": [{"attributes": {"POSITION": tri}}]}],
                nodes=[{"name": "Root", "mesh": 0, "children": [1]}, {"name": "Cam", "camera": 0, "translation": [0.0, 1.0, 0.0], "rotation": [0.0, 0.3826834, 0.0, 0.9238795], "children": [2]},
                       {"name": "Kid", "mesh": 0, "translation": [0.5, 0.0, 0.0]}],
                cameras=[{"type": "perspective", "perspective": {"yfov": 0.6, "znear": 0.1, "aspectRatio": 1.5}}], scenes=[{"nodes": [0]}], scene=0,
                animations=[{"name": "Move", "samplers": [{"input": b.accessor([0.0, 0.5], "f", "SCALAR"), "output": b.accessor([(0.0, 0.0, 0.0), (1.0, 2.0, 3.0)], "f", "VEC3", minmax=False)}],
                             "channels": [{"sampler": 0, "target": {"node": 0, "path": "translation"}}]}])
    write_glb(os.path.join(out, "posed_camera.glb"), root, b)
    # KHR_animation_pointer: a node's translation animated through a pointer - Blender moves the object, the reader carries
    # no such channel. The file must come out LEFT to Blender by name, never compared as if nothing moved
    b = Buf()
    tri = b.accessor([(0, 0, 0), (1, 0, 0), (0, 1, 0)], "f", "VEC3")
    root = base("posed_pointer", meshes=[{"primitives": [{"attributes": {"POSITION": tri}}]}], nodes=[{"name": "Pointed", "mesh": 0}],
                extensionsUsed=["KHR_animation_pointer"], scenes=[{"nodes": [0]}], scene=0,
                animations=[{"name": "Point", "samplers": [{"input": b.accessor([0.0, 0.5], "f", "SCALAR"), "output": b.accessor([(0.0, 0.0, 0.0), (1.0, 2.0, 3.0)], "f", "VEC3", minmax=False)}],
                             "channels": [{"sampler": 0, "target": {"path": "pointer", "extensions": {"KHR_animation_pointer": {"pointer": "/nodes/0/translation"}}}}]}])
    write_glb(os.path.join(out, "posed_pointer.glb"), root, b)
    # Both unsupported features together: the unread pointer extends the range beyond the cubic channel.
    # It must still be LEFT without comparing the incomplete action range or touched-object set.
    root["nodes"].append({"name": "Cubic", "mesh": 0})
    root["scenes"][0]["nodes"].append(1)
    anim = root["animations"][0]
    anim["samplers"].append({"input": b.accessor([0.0, 0.25], "f", "SCALAR"),
                             "output": b.accessor([(0.0, 0.0, 0.0), (0.0, 0.0, 0.0), (0.0, 0.0, 0.0),
                                                   (0.0, 0.0, 0.0), (1.0, 2.0, 3.0), (0.0, 0.0, 0.0)], "f", "VEC3", minmax=False),
                             "interpolation": "CUBICSPLINE"})
    anim["channels"].append({"sampler": 1, "target": {"node": 1, "path": "translation"}})
    root["asset"]["generator"] = "posed_pointer_cubic"
    write_glb(os.path.join(out, "posed_pointer_cubic.glb"), root, b)
    # objects under bones the animation moves (deploy_fixtures.bones: a bone turned, one moved and scaled unevenly, an
    # animated object under it with a child, riders) - the pose bones and what hangs from them, held by the posed drill
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "deploy-drill"))
    import deploy_fixtures
    deploy_fixtures.bones(out, "posed_bones")
    deploy_fixtures.frame1(out, "posed_frame1")     # the property's history starts at frame 1, where the import leaves it
    deploy_fixtures.nested(out, "posed_nested")     # an armature under another armature's bone


FIXTURES = [fx_two_targets, fx_normalized, fx_interleaved, fx_modes, fx_external, fx_cubic, fx_scenes, fx_materials, fx_skin8, fx_big, fx_names, fx_no_default_scene, fx_dropped, fx_mixed_skin, fx_skinless_joints, fx_clip_switch, fx_path_clip, fx_far_clip, fx_unicode_clip, fx_decimate_attrs, fx_decimate_limits, fx_export_layout, fx_export_skin, fx_export_skin_badweights, fx_export_skin_bonechild]


def main(out, prep=False, posed=False, materials=False):
    os.makedirs(out, exist_ok=True)
    if posed:   # for tools/deploy_drill.sh alone: a doubled channel and merged keys are not for the other drills
        fx_posed(out)
    # Blender drops the line mesh: its vertex bounds are only relevant to the prep export drill.
    # --materials: the material round trip's own fixtures (tools/deploy_drill.sh, part 8a-ii), NOT for the prep drill: the edge
    # fixture carries a specularFactor of 1.5, which the glTF importer tolerates and folds into the colour, while the
    # Factory's converter (SharpGLTF's validator) refuses it in the C# prep's written file, where the source material
    # passes through unchanged until the Factory writes BlenderMaterialExport's materials.
    # the edge fixture is the prep drill's again since the prep writes the port's materials (2026-10-11): its specularFactor of
    # 1.5 reaches the converter folded into the colour, as in Blender's file
    for fx in FIXTURES + ([fx_export_skin_lines, fx_export_bones, fx_export_review, fx_export_skin_twins, fx_export_flat_alpha, fx_export_jpeg_alpha, fx_export_factor_range, fx_export_strip, fx_export_material_edges] if prep else []) + ([fx_export_material_edges, fx_export_uri_mime, fx_export_material_review, fx_export_spec_gloss_texture] if materials else []):
        fx(out)
    for name in sorted(os.listdir(out)):
        if name.endswith((".glb", ".gltf")):
            print(os.path.join(out, name).replace("\\", "/"))


if __name__ == "__main__":
    main(sys.argv[1], prep="--prep" in sys.argv[2:], posed="--posed" in sys.argv[2:], materials="--materials" in sys.argv[2:])
