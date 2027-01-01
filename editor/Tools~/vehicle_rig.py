# vehicle_rig.py — "VEHICLEIZE" a STATIC vehicle model (2026-07-25): create the rigged, Spin-animated GLB that the
# animated bake path consumes (the hand-made Ehrhardt_Spin.glb recipe, automated — see Animated-Models.md).
#
# Two modes (argv after "--"):
#   probe <input>
#       Lists the model's mesh parts for the Vehicle Lab UI:  PART|name|verts|cx,cy,cz|sx,sy,sz
#   rig <input> <outGlb> <previewFbx> <wheelParts ;-sep> <turretParts ;-sep> <axis X|Y|Z|AUTO> <frames> <degrees>
#       Builds: armature (Root at origin; one bone per wheel part at its bbox center, tail along the AXLE axis so
#       spinning = local-Y rotation; a Turret bone per turret part), rigid full-weight skinning (wheel verts -> their
#       bone, turret verts -> Turret, everything else -> Root), and a LINEAR "Spin" action (frame 0 = rest identity,
#       frame N = <degrees> about each wheel's axle). Exports the GLB (+ a preview FBX for the Unity-side turntable).
#       AXLE AUTO = the axis of each wheel's SMALLEST bbox extent (a wheel is thin along its axle) — per wheel, so
#       mirrored side wheels resolve independently.
# Frame 0 deliberately equals the rest pose: `Spin[0..0]` is the motionless Idle (see Factory-Manual / Law 2 notes).
import bpy, bmesh, sys, math, time, os
_T0 = time.time()
def _fitted_cycle_count(clip_frames, requested_period):
    """Nearest positive whole-cycle count that keeps both ends of a shared action on the same pose."""
    return max(1, int(round(clip_frames / float(max(1, requested_period)))))

def _oar_recovery_metrics(min_xyz, max_xyz, beam_axis=1):
    """Scale-relative recovery tolerances plus the model-relative beam centre (on beam_axis: 1 = Y for a hull
    along X, 0 = X for a hull along Y).

    The fractions are CALIBRATED to the drill-validated Khalandion absolutes (oar-bank diagonal 10.8132:
    merge eps 0.085, min island span 0.15 recover exactly 64 oars — one bone per physical oar). A smaller
    eps fraction over-splits: 0.0051 measured 104 "oars" on the same model, ~40 of them a pole and blade
    pivoting about different oarlocks. Change these only against a recovered-count drill on a real bank.
    """
    diagonal = max(math.sqrt(sum((max_xyz[i] - min_xyz[i]) ** 2 for i in range(3))), 1e-6)
    return diagonal, 0.00786 * diagonal, 0.01387 * diagonal, 0.5 * (min_xyz[beam_axis] + max_xyz[beam_axis])

def _lap(label):
    global _T0
    now = time.time(); print("VEHICLE timing: %-12s %6.1fs" % (label, now - _T0)); _T0 = now
from mathutils import Vector, Quaternion, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
mode = argv[0]
inp = argv[1]

def imp(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    ext = path.lower().rsplit(".", 1)[-1]
    if ext in ("glb", "gltf"):
        bpy.ops.import_scene.gltf(filepath=path)
    elif ext == "fbx":
        bpy.ops.import_scene.fbx(filepath=path)
    elif ext == "obj":
        (bpy.ops.wm.obj_import if hasattr(bpy.ops.wm, "obj_import") else bpy.ops.import_scene.obj)(filepath=path)
    elif ext == "blend":
        bpy.ops.wm.open_mainfile(filepath=path)
    else:
        print("VEHICLE ERROR: unsupported extension .%s" % ext); sys.exit(1)
    # purge the Blender glTF importer's bone-shape placeholder (unskinned "Icosphere" mesh, not in the file
    # itself) — by SIGNATURE, so a real part that merely kept the default name survives to the probe list
    for _ico in [o for o in bpy.data.objects if o.type == 'MESH' and not o.vertex_groups and is_icosphere_artifact(o)]:
        print("VEHICLE purged glTF importer bone-shape artifact: %s" % _ico.name)
        bpy.data.objects.remove(_ico, do_unlink=True)

def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == 'MESH' and len(o.data.vertices) > 0]

def separate_loose(obj):
    """Separate the active, selected `obj` into its loose parts, its custom normals kept as they are (2026-12-21).

    bpy.ops.mesh.separate decodes a mesh's custom-normal shorts and encodes each new part's again through BMesh, and
    that encoder reads an array it never set where a corner fan's normals sum to zero (a zero-area face, two opposite
    faces: Blender's bmesh_mesh_normals.cc, `cur_lnors` and the fan's fallback to `r_lnos[lfan_pivot_index]`). So a
    source with such faces gave other normals - and through the glTF exporter's rounding and vertex dedup other rows,
    UVs and indices - on every run (HMS_Bellona.fbx: 5 runs, 5 different GLBs, review 8). Off the round trip, every
    corner keeps the shorts it was imported with: the shorts are parked in a plain corner attribute, which separate
    copies per corner, and put back on every part. Free (FLOAT3) custom normals are left on the old path.
    """
    me = obj.data
    cn = me.attributes.get("custom_normal")
    keep = cn is not None and cn.domain == 'CORNER' and cn.data_type == 'INT16_2D'
    if keep:
        import numpy as _np
        others = set(mesh_objects()) - {obj}
        v = _np.empty(len(me.loops) * 2, dtype=_np.int32); cn.data.foreach_get("value", v)
        parked = me.attributes.new("_haf_clnor", 'INT16_2D', 'CORNER')
        parked_name = parked.name  # Blender supplies a unique name if the source already has this attribute.
        parked.data.foreach_set("value", v)
        me.attributes.remove(me.attributes["custom_normal"])
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
    if keep:
        for o in mesh_objects():
            if o in others:
                continue
            t = o.data.attributes.get(parked_name)
            if t is None:
                continue
            v = _np.empty(len(o.data.loops) * 2, dtype=_np.int32); t.data.foreach_get("value", v)
            o.data.attributes.remove(t)
            o.data.attributes.new("custom_normal", 'INT16_2D', 'CORNER').data.foreach_set("value", v)

def world_bbox(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return (mn + mx) / 2.0, mx - mn

def _hull_length_axis(forced, meshes):
    """The hull's LENGTH axis (0 = X, 1 = Y) and why. ONE rule for everything that needs to know which way the
    hull runs - the wave rock's roll axis and the oars' banks (2026-12-23: the oars assumed X, so a galley
    modelled along Y got its oarlocks scattered along the hull and the oars flew): the Lab's 'Hull length
    axis' dial when it forces one, else the longer horizontal extent of the meshes' world boxes (X on a tie, and
    with no mesh at all). The rock passes every mesh; the oars pass the meshes that are not oars."""
    if forced in ("X", "Y"):
        return (0 if forced == "X" else 1), "forced " + forced
    _rmn = Vector((1e18, 1e18, 1e18)); _rmx = Vector((-1e18, -1e18, -1e18))
    for _ro in meshes:
        _rc, _rs = world_bbox(_ro)
        for _k in range(3):
            _rmn[_k] = min(_rmn[_k], _rc[_k] - _rs[_k] / 2.0)
            _rmx[_k] = max(_rmx[_k], _rc[_k] + _rs[_k] / 2.0)
    _span = _rmx - _rmn
    _i = 0 if _span.x >= _span.y else 1
    return _i, "auto (%s longer: %.2f vs %.2f)" % ("XYZ"[_i], max(_span.x, _span.y), min(_span.x, _span.y))

def _tread_runs_along_y(size_x, size_y, size_z, wheel_xs, wheel_ys):
    """A LIVE TREAD MUST RUN ALONG X (2026-12-26, the Sd.Kfz. 251/22: a half-track that imports with its hull along
    Y). The tread rig reads x as the way the band travels and y as its side, everywhere: on a band along Y it laid
    the path round the band's own cross-section (a loop of 2.45 on a 3.65 long track) and fanned the links out
    under the hull - and wrote that rig. True = the part's world box is longer along Y than along X and no shorter
    than it is high (a band on end is another fault, not named here), unless the tread's wheels are spread wider
    along X than along Y AND the part is as long along X as they are spread: both tracks of a short, wide hull in
    one part still run along X. A band of one side along Y is narrower than its hull's gauge, so two sprockets on
    one axle (spread across the hull, not along it) do not clear it; no wheel, or one, has no spread and leaves
    it to the box. The caller refuses such a tread by name; the cure is the Orientation dial."""
    if not (size_y > size_x and size_y >= size_z):
        return False
    if not wheel_xs:
        return True
    spread_x = max(wheel_xs) - min(wheel_xs)
    return not (spread_x > max(wheel_ys) - min(wheel_ys) and size_x >= spread_x)

# ---- PER-PART PLACEMENT (2026-09-20, user: "address the floating objects") ----
# The pipeline was measured clean end to end (Cutter 962/962 parts in place, Fuser 20/20 groups, probe 20/20),
# so a prop that floats or intersects is AUTHORED that way in the source. This is the hand-correction: the Lab
# passes `parttx=@<file>` with one line per placed part, name|ox,oy,oz|sx,sy,sz, in the model file's own axes
# and units (the same frame as the part list's centre/size and the second model's Offset). Applied right after
# the per-source split — in probe AND rig modes, so the preview shows what Generate will bake — and BEFORE the
# straightening rotation, so the numbers mean the same thing on both paths. Scale is about the part's own world
# bbox centre: a shrunk wheel stays where it is. Names split from the RIGHT (a name may contain '|'), the rule
# the Lab's own parser follows; the Lab writes the lines with VehicleLabRules.PartPlacementLine.
def part_placements():
    arg = next((a for a in argv if a.startswith("parttx=")), None)
    if not arg:
        return {}
    spec = arg[len("parttx="):]
    if spec.startswith("@"):
        with open(spec[1:], "r", encoding="utf-8") as f:
            lines = [l.rstrip("\n") for l in f]
    else:
        lines = spec.split(";")
    out = {}
    for line in lines:
        if not line.strip():
            continue
        try:
            name, off, scl = line.rsplit("|", 2)
            o = [float(x) for x in off.split(",")]
            s = [float(x) for x in scl.split(",")]
            if len(o) != 3 or len(s) != 3:
                raise ValueError("not a triple")
        except Exception:
            print("VEHICLE WARN: bad placement line ignored: %r" % line)
            continue
        if any(v <= 0.0 for v in s):
            print("VEHICLE WARN: placement for '%s' has a non-positive scale %s — using 1" % (name, s))
            s = [1.0, 1.0, 1.0]
        out[name] = (o, s)
    return out

def apply_part_placements(objs, tag):
    tx = part_placements()
    if not tx:
        return
    byname = {o.name: o for o in objs}
    for name, (off, scl) in tx.items():
        o = byname.get(name)
        if o is None:
            print("VEHICLE WARN: placement for '%s' skipped — no such part after the split (re-Probe, then place it again)" % name)
            continue
        # ONLY THIS PART MOVES (PR #74 review, two P2s): the probe keeps the import hierarchy until export, so a
        # parent's matrix_world change dragged its children along — a child at z=3 under a parent offset +2 showed
        # at z=5 in Probe while Generate, which detaches meshes first, left it at 3. Detach the placed part from its
        # parent AND every DIRECT child from it — helper empties included: a first cut detached mesh children only,
        # and Parent -> Empty -> Child still leaked (the same 5-vs-3) through the untouched empty. Each keeps its
        # world transform (a bare `.parent =` keeps LOCAL transforms and would throw root-borne placement away), so
        # the placement reaches exactly one row on both paths whatever the hierarchy was.
        for rel in [o] + list(o.children):
            mw = rel.matrix_world.copy(); rel.parent = None; rel.matrix_world = mw
        bpy.context.view_layer.update()
        c0, s0 = world_bbox(o)
        T = (Matrix.Translation(Vector(off)) @ Matrix.Translation(c0)
             @ Matrix.Diagonal((scl[0], scl[1], scl[2], 1.0)) @ Matrix.Translation(-c0))
        o.matrix_world = T @ o.matrix_world
        bpy.context.view_layer.update()
        c1, s1 = world_bbox(o)
        # the ALIGNMENT NUMBERS, as the merge prints them: dial with data, not eyeballs
        print("VEHICLE PLACED (%s): %s | offset (%s) scale (%s) | centre (%.3f,%.3f,%.3f) -> (%.3f,%.3f,%.3f) | size (%.3f,%.3f,%.3f) -> (%.3f,%.3f,%.3f)"
              % (tag, name, ",".join("%.3f" % v for v in off), ",".join("%.3f" % v for v in scl),
                 c0.x, c0.y, c0.z, c1.x, c1.y, c1.z, s0.x, s0.y, s0.z, s1.x, s1.y, s1.z))

def is_icosphere_artifact(o):
    """The glTF importer's bone-shape placeholder, identified by SIGNATURE, not name alone (PR #33 review
    finding 5: Blender authors keep default names, so a real ball/buoy named Icosphere.003 must survive to
    both the probe list and the rig). The placeholder is an untouched icosphere primitive: an icosphere
    vertex count (12/42/162/642 for subdivisions 0-3) and a sphere's near-equal local extents. A stretched
    or re-modelled part fails the test and is treated as geometry."""
    if not o.name.startswith(('Icosphere', 'B_Icosphere')):
        return False
    if len(o.data.vertices) not in (12, 42, 162, 642):
        return False
    _xs = [c[0] for c in o.bound_box]; _ys = [c[1] for c in o.bound_box]; _zs = [c[2] for c in o.bound_box]
    _ex = (max(_xs) - min(_xs), max(_ys) - min(_ys), max(_zs) - min(_zs))
    # 0.8, not 0.9 (measured): an icosphere primitive's bbox is NOT a cube — subdiv 1 measures extents
    # (1.79, 1.70, 2.00), ratio 0.85, and orientation shifts it — so 0.9 let authentic artifacts through.
    # A deliberately stretched ornament (the drill's 0.3-squashed disc: ratio 0.34) still fails by a mile;
    # an unmodified sphere-like REAL part is protected by its role marking, not by this ratio.
    return max(_ex) > 0 and min(_ex) > 0.8 * max(_ex)

def convert_renderables(scope, tag):
    """CURVE/SURFACE/FONT/META objects are renderable — the glTF exporter used to convert them at export, so
    the flatten deleting them as 'helpers' (PR #33 review finding 6) silently dropped visible geometry (a
    .blend ship's curve-object ropes/railings). Convert them to real meshes HERE instead: they join the part
    list, roles, reduce dials and budgets like anything else — strictly better than the old export-only
    conversion, which bypassed every measurement pass. In-place convert keeps names, transforms and
    parenting; a geometry-less curve (a pure path/control object) converts to an empty mesh and stays a
    helper by the len(vertices) > 0 rule everywhere else."""
    _conv = [o for o in scope if o.type in ('CURVE', 'SURFACE', 'FONT', 'META')]
    if not _conv:
        return
    bpy.ops.object.select_all(action='DESELECT')
    for _co in _conv:
        _co.select_set(True)
    bpy.context.view_layer.objects.active = _conv[0]
    _n_conv = len(_conv)
    bpy.ops.object.convert(target='MESH')
    # METABALLS collapse as a FAMILY: converting removes every member but the base, leaving dead StructRNA
    # references in _conv and the caller's list (external review P3, reproduced: a cube + two related
    # metaballs crashed the wire sweep with ReferenceError). Never touch _conv again — the operator leaves
    # exactly the SURVIVING converted objects selected, so iterate the selection; and prune the caller's
    # list of anything that died.
    def _alive(_ao):
        try:
            _ao.name; return True
        except ReferenceError:
            return False
    scope[:] = [o for o in scope if _alive(o)]
    _converted = [o for o in bpy.context.selected_objects if o.type == 'MESH']
    # an unbeveled curve converts to a face-less WIRE (verts+edges), not an empty mesh (measured: a plain
    # bezier -> 13 verts, 0 faces) — invisible in any render, but it would pollute the part list and weld
    # into the hull as dead weight. Drop the face-less results; real bevel/extrude geometry has faces.
    _wires = [o for o in _converted if len(o.data.polygons) == 0]
    for _wo in _wires:
        try:
            scope.remove(_wo)   # keep the CALLER's list free of dead references (the merge iterates it after)
        except ValueError:
            pass
        bpy.data.objects.remove(_wo, do_unlink=True)
    print("VEHICLE converted %d renderable non-mesh object(s) (curve/surface/text/metaball) to mesh%s%s"
          % (_n_conv, tag, ", %d face-less wire(s) dropped" % len(_wires) if _wires else ""))

def apply_brightness(scope, factor, tag):
    """Per-SOURCE albedo brightness (2026-09-13, the TOW launcher vs its tripod: 'the merged model should
    act like a whole unit rather than a patched model'). Adjusts ONLY the base-color channel — and, after
    the PR #34 review, NEVER edits a shared original in place:
      - a material also used OUTSIDE the scope is copied and the scope's slots re-pointed (review P1: two
        sources sharing a material would leak each other's dials);
      - a base-color image is COPIED, edited, and only the albedo-chain texture nodes re-pointed — the
        original stays pristine for any other user, including the SAME image feeding roughness/metallic
        (review P1's second repro: an albedo edit shifted roughness 0.60 -> 0.30);
      - a tint (mix-multiply) between texture and Base Color absorbs brightening FIRST (review P3: clipping
        the texture before the 0.2 tint made x4 produce 0.20 instead of 0.64) — the tint rises toward
        white and only the residual multiplies the pixels, per channel.
    Factor 1 = untouched; clamped to a sane range at the boundary."""
    factor = min(4.0, max(0.2, factor))
    if abs(factor - 1.0) < 1e-3:
        return
    _scope_meshes = [o for o in scope if getattr(o, "type", None) == 'MESH']
    _scope_set = set(_scope_meshes)
    # P1: materials shared with objects OUTSIDE the scope get a scope-private copy (Material.copy()
    # duplicates the node tree, so socket edits below cannot leak)
    _outside = set()
    for _ao in bpy.context.scene.objects:
        if _ao.type == 'MESH' and _ao not in _scope_set:
            for _sl in _ao.material_slots:
                if _sl.material:
                    _outside.add(_sl.material)
    _mat_copies = {}
    for _o in _scope_meshes:
        for _sl in _o.material_slots:
            if _sl.material and _sl.material in _outside:
                if _sl.material not in _mat_copies:
                    _mat_copies[_sl.material] = _sl.material.copy()
                _sl.material = _mat_copies[_sl.material]
    _mats = {sl.material for o in _scope_meshes for sl in o.material_slots if sl.material}
    # (image, residual) -> list of (texture node, destination input socket). Keyed by BOTH (review round 3,
    # P2): two materials sharing one atlas with DIFFERENT tints need different residuals — image-only keying
    # handed the second material the first one's multiplier. dest=None marks a deep-walk hit (re-point the
    # node itself; those chains are the WARN path).
    _img_jobs = {}
    def _job(img, node, dest, resid):
        _key = (img, tuple(round(r, 4) for r in resid))
        _img_jobs.setdefault(_key, [list(resid), []])[1].append((node, dest))
    _warn_chain = 0
    for _m in _mats:
        if not _m.use_nodes:
            _dc = _m.diffuse_color
            _m.diffuse_color = (min(1.0, _dc[0] * factor), min(1.0, _dc[1] * factor), min(1.0, _dc[2] * factor), _dc[3])
            continue
        for _n in _m.node_tree.nodes:
            if _n.type != 'BSDF_PRINCIPLED':
                continue
            _bc = _n.inputs.get('Base Color')
            if _bc is None:
                continue
            if not _bc.is_linked:
                _v = _bc.default_value
                _bc.default_value = (min(1.0, _v[0] * factor), min(1.0, _v[1] * factor), min(1.0, _v[2] * factor), _v[3])
                continue
            _src = _bc.links[0].from_node
            if _src.type == 'TEX_IMAGE' and _src.image is not None:
                _job(_src.image, _src, _bc, (factor, factor, factor))     # direct link: whole factor on pixels
                continue
            # the glTF importer's baseColorFactor shape: Mix set to MULTIPLY at full Factor, of a TINT color
            # and the texture. ONLY that configuration gets the tint-absorption shortcut (review round 3,
            # P3: an ADD mix treated as multiply produced 0.30 where 0.20 was right) — anything else falls
            # through to the deep walk below.
            if _src.type in ('MIX', 'MIX_RGB') and getattr(_src, 'blend_type', '') == 'MULTIPLY':
                _fsock = _src.inputs.get('Factor') or _src.inputs.get('Fac')
                _fullfac = _fsock is not None and not _fsock.is_linked and abs(float(_fsock.default_value) - 1.0) < 1e-3
                _color_ins = [i for i in _src.inputs if i.type == 'RGBA']
                _linked = [i for i in _color_ins if i.is_linked]
                _flat = [i for i in _color_ins if not i.is_linked]
                _teximg = None
                if _fullfac and len(_linked) == 1 and len(_flat) >= 1:
                    _ln = _linked[0].links[0].from_node
                    if _ln.type == 'TEX_IMAGE' and _ln.image is not None:
                        _teximg = _ln
                if _teximg is not None:
                    # Brighten the TINT first (it has headroom below white), pixels take only the residual.
                    _tin = _flat[0]
                    _t = _tin.default_value
                    _resid = [1.0, 1.0, 1.0]
                    _new = [_t[0], _t[1], _t[2], _t[3]]
                    for _c in range(3):
                        _want = _t[_c] * factor
                        _new[_c] = min(1.0, _want)
                        _resid[_c] = 1.0 if _new[_c] <= 0.0 else _want / _new[_c]
                    _tin.default_value = _new
                    _job(_teximg.image, _teximg, _linked[0], _resid)
                    continue
            # unsupported chain (add mixes, vertex colors, deep node math): REJECT rather than approximate
            # (review round 4: the old deep-walk fallback scaled only the textures, so tex 0.2 ADD 0.2 at
            # x0.5 produced 0.302 where 0.20 is right — a wrong result behind a warning is worse than no
            # result). The material keeps its authored look and the log names it.
            print("VEHICLE WARN: material '%s': Base Color comes from an unsupported node chain (%s) — brightness NOT applied to this material" % (_m.name, _src.type))
            _warn_chain += 1
    import numpy as _np
    _edited = 0
    for (_img, _rkey), (_resid, _entries) in _img_jobs.items():
        if _img.size[0] == 0 or _img.size[1] == 0:
            continue
        if all(abs(r - 1.0) < 1e-3 for r in _resid):
            continue   # the tint absorbed everything — pixels untouched, original stays shared
        # P1: edit a COPY and re-point only the albedo-chain nodes; the original keeps serving any
        # roughness/metallic users and the other source untouched. Read from the ORIGINAL, write into a
        # FRESH image — Image.copy() of a packed image can come up with a black pixel buffer (drilled: the
        # dual-use asset's base-color copy read all zeros), while foreach_get on the original is the
        # proven path from the in-place version.
        _px = _np.empty(_img.size[0] * _img.size[1] * 4, dtype=_np.float32)
        _img.pixels.foreach_get(_px)
        _copy = bpy.data.images.new(_img.name + "_bright", _img.size[0], _img.size[1], alpha=True)
        _copy.colorspace_settings.name = _img.colorspace_settings.name
        _pa = _px.reshape(-1, 4)
        _pa[:, 0] = _np.clip(_pa[:, 0] * _resid[0], 0.0, 1.0)
        _pa[:, 1] = _np.clip(_pa[:, 1] * _resid[1], 0.0, 1.0)
        _pa[:, 2] = _np.clip(_pa[:, 2] * _resid[2], 0.0, 1.0)
        _copy.pixels.foreach_set(_px)
        _copy.pack()   # the edited buffer, not the untouched source file, must be what the exporter writes
        for _nd, _dest in _entries:
            # ONE node can feed albedo AND roughness (review round 3, P1: re-pointing it changed both
            # channels). When the node's outputs serve more than our albedo link — or when we know the
            # exact destination socket — give the albedo path its own duplicate node and leave the
            # original untouched for its other consumers.
            _out_links = sum(len(_o.links) for _o in _nd.outputs)
            if _dest is not None and _out_links > 1:
                _tree = _dest.id_data
                _dup = _tree.nodes.new('ShaderNodeTexImage')
                _dup.image = _copy
                _dup.interpolation = _nd.interpolation; _dup.extension = _nd.extension; _dup.projection = _nd.projection
                _vecin = _nd.inputs.get('Vector')
                if _vecin is not None and _vecin.is_linked:
                    _tree.links.new(_vecin.links[0].from_socket, _dup.inputs['Vector'])
                _tree.links.new(_dup.outputs['Color'], _dest)   # a single-input socket: the new link replaces the old
            else:
                _nd.image = _copy
        _edited += 1
    print("VEHICLE brightness x%.2f%s: %d base-color image(s) copied+adjusted, %d material(s) adjusted%s"
          % (factor, tag, _edited, len(_mats) - _warn_chain, ", %d SKIPPED (unsupported chains, see warnings)" % _warn_chain if _warn_chain else ""))

# BRIGHTNESS (tagged like merge2 — probe and rig both need it so previews match the bake):
#   bright=<first model factor>|<second model factor>
_brarg = next((a for a in argv if a.startswith("bright=")), None)
_bright1 = _bright2 = 1.0
if _brarg:
    try:
        _b1s, _b2s = _brarg[len("bright="):].split("|")
        _bright1 = float(_b1s) if _b1s.strip() else 1.0
        _bright2 = float(_b2s) if _b2s.strip() else 1.0
    except ValueError:
        print("VEHICLE ERROR: malformed bright argument: %s" % _brarg); sys.exit(1)
# P2 (PR #34 review): the FBX previews reference EXTERNAL texture files, so packed brightness edits never
# reached them (measured: previews at 0.502 while the GLB was 0.251). When brightness is active, previews
# embed their textures so what the Lab shows is what the bake gets. Off otherwise — no size cost for the
# common case.
_embed_previews = {"path_mode": 'COPY', "embed_textures": True} if (abs(_bright1 - 1.0) > 1e-3 or abs(_bright2 - 1.0) > 1e-3) else {}

# FLAG FOLD (tagged, 2026-09-16 — the TOW tripod: "the tripod is upside down and not animating at all"):
#   flagfold=<degrees>|<frames>
# 0 degrees (or no tag) = the legacy naval strike (banners mirrored below the keel through Spin) — ships
# unchanged, byte-identical. A non-zero angle re-homes the Flag bone's hinge to the TOP of the flag geometry
# (where a tripod meets its launcher) and FOLDS by that angle: the Furl clip plays the fold over the frames
# (frame 0 deployed -> frame N folded), Spin holds the folded pose, and the deploy-pattern assignment
# (Idle stance Furl[0..0] · Pre-move Furl[0..N] · After-move Furl[N..0] · Movement Spin) makes the unit
# fold before moving and redeploy on arrival — the pivot-hold waits for a pre-move clip automatically.
# Negative degrees fold the other way (the hinge axis is the flag's larger horizontal extent).
_ffarg = next((a for a in argv if a.startswith("flagfold=")), None)
# FOLD MODE is the TAG'S PRESENCE, not the angle (field follow-up: "can you please also make it work at 0"):
# in fold mode, angle 0 means "no fold — the flag part simply STAYS DEPLOYED while moving", which is the
# natural reading of the dial. The naval strike is what happens when the tag is absent (ships' recipes carry
# no key, so they keep striking below the keel unchanged).
flag_fold_on = _ffarg is not None
flag_fold_deg = 0.0
flag_fold_frames = 12
if _ffarg:
    try:
        _ffd, _fff = _ffarg[len("flagfold="):].split("|")
        flag_fold_deg = max(-175.0, min(175.0, float(_ffd) if _ffd.strip() else 0.0))
        flag_fold_frames = max(1, int(float(_fff))) if _fff.strip() else 12
    except ValueError:
        print("VEHICLE ERROR: malformed flagfold argument: %s" % _ffarg); sys.exit(1)

imp(inp)
convert_renderables(list(bpy.context.scene.objects), "")
apply_brightness(list(bpy.context.scene.objects), _bright1, "")
_lap("import")

# ---- SECOND MODEL MERGE (2026-09-12, user: "combine 2 3d models and merge") ----
# A TAGGED argument, scanned rather than indexed: probe and rig BOTH need the merged scene, and one tag beats
# maintaining two positional layouts ('|' is illegal in Windows paths, so the split is safe):
#   merge2=<path>|ox,oy,oz|rx,ry,rz|sx,sy,sz        (a single number is still read as a uniform scale)
# The second file is imported into the SAME scene; its parts get a "B_" prefix (both sources typically name
# parts Object_N — roles, part files and recipes need unambiguous names) and the transform goes onto its
# top-level objects' matrix_world (downstream passes read world space; children follow the hierarchy).
def _merge2_scale(text):
    """The scale field of merge2= -> (sx, sy, sz, bad). PURE (Tests/test_vehicle_rig_math.py runs it without Blender).
    PER AXIS since 2026-09-21 (user: "what I meant by scale is Scale X, Scale Y, Scale Z"): a part borrowed from
    another model has to fit the new hull on each axis separately. A SINGLE number is the pre-change uniform form
    and still means that number on all three axes, so a stale Lab and a new script agree. Anything that is not a
    positive finite number becomes 1 and is reported in `bad`: zero collapses the model onto a plane, and a negative
    component MIRRORS it - every triangle's winding reverses and the bake renders it inside out."""
    raw = [t.strip() for t in (text or "").split(",")]
    if len(raw) == 1:
        raw = raw * 3
    if len(raw) != 3:
        raise ValueError("expected one number or three, got %d" % len(raw))
    out, bad = [], []
    for t in raw:
        try:
            v = float(t) if t else 1.0
        except ValueError:
            v = float("nan")
        if not (v > 0.0 and v != float("inf")):   # catches <= 0, inf and nan (nan fails every comparison)
            bad.append(t); v = 1.0
        out.append(v)
    return out[0], out[1], out[2], bad


_m2arg = next((a for a in argv if a.startswith("merge2=")), None)
if _m2arg:
    if mode == "rigfast":
        print("VEHICLE ERROR: a second model is not supported on the source-skeleton fast path — the merged pair needs the mesh path")
        sys.exit(1)
    try:
        _m2path, _m2off, _m2rot, _m2scl = _m2arg[len("merge2="):].split("|")
    except ValueError:
        print("VEHICLE ERROR: malformed merge2 argument: %s" % _m2arg); sys.exit(1)
    # EXISTENCE guard (PR #33 review): srcFile2 is a free-typed TextField — a typo'd path used to raise
    # RuntimeError OUTSIDE any _guard, so Blender exited with no VEHICLE ERROR line, the Lab read the run as
    # fine, and a probe wiped the part list (markings gone). Fail loudly instead.
    if not os.path.isfile(_m2path):
        print("VEHICLE ERROR: second model not found: %s" % _m2path); sys.exit(1)
    _ext2 = _m2path.lower().rsplit(".", 1)[-1]
    _before2 = set(bpy.data.objects)
    if _ext2 in ("glb", "gltf"):
        bpy.ops.import_scene.gltf(filepath=_m2path)
    elif _ext2 == "fbx":
        bpy.ops.import_scene.fbx(filepath=_m2path)
    elif _ext2 == "obj":
        (bpy.ops.wm.obj_import if hasattr(bpy.ops.wm, "obj_import") else bpy.ops.import_scene.obj)(filepath=_m2path)
    else:
        # .blend cannot merge — open_mainfile REPLACES the scene, silently discarding the first model
        print("VEHICLE ERROR: second model: unsupported extension .%s (glb/gltf/fbx/obj only)" % _ext2); sys.exit(1)
    _new2 = [o for o in bpy.data.objects if o not in _before2]
    convert_renderables(_new2, " (second model)")   # BEFORE the rename/helper classification — curves become B_ parts, not casualties
    apply_brightness(_new2, _bright2, " (second model)")   # per-source tone matching — the images sets are disjoint (different files)
    for _ico2 in [o for o in _new2 if o.type == 'MESH' and not o.vertex_groups and is_icosphere_artifact(o)]:
        print("VEHICLE purged glTF importer bone-shape artifact (second model): %s" % _ico2.name)
        _new2.remove(_ico2); bpy.data.objects.remove(_ico2, do_unlink=True)
    _o2v = [float(v) for v in _m2off.split(",")]
    _r2v = [math.radians(float(v)) for v in _m2rot.split(",")]
    try:
        _s2x, _s2y, _s2z, _s2bad = _merge2_scale(_m2scl)
    except ValueError as _e2:
        print("VEHICLE ERROR: malformed merge2 scale '%s' (%s)" % (_m2scl, _e2)); sys.exit(1)
    if _s2bad:
        # the FINAL boundary guard (review finding 7): whatever upstream formatting or hand-editing produced a
        # zero/negative/non-number component, refuse it here rather than collapse or mirror every B mesh.
        print("VEHICLE WARN: second-model scale component(s) %s not positive - using 1.0 there" % ", ".join(repr(t) for t in _s2bad))
    _T2 = (Matrix.Translation(Vector(_o2v))
           @ Matrix.Rotation(_r2v[2], 4, 'Z') @ Matrix.Rotation(_r2v[1], 4, 'Y') @ Matrix.Rotation(_r2v[0], 4, 'X')
           @ Matrix.Diagonal((_s2x, _s2y, _s2z, 1.0)))   # per axis, along B's OWN axes: scale, then rotate, then offset - never a shear
    # EXACT PLACEMENT (2026-09-21). The placement used to go onto the import's top-level objects' matrix_world. A
    # Blender object stores location/rotation/scale and CANNOT hold a shear, so that was only ever exact while the
    # scale was uniform (a uniform scale commutes with any rotation). Per axis it is not: a second model whose file
    # carries a rotated root - 30 degrees, say - needs "scale along the axes you see, then that rotation", which IS a
    # shear in the root's own frame, and the assignment silently decomposed it away. Drilled: a 4 x 1 box under a
    # 30-degree root, scale (2,1,1), measured 6.82 x 4.93 where 7.93 x 2.87 was asked (a 90-degree root, the
    # Sketchfab shape, happened to be exact - the axes only permute). So each B mesh's TARGET world matrix is taken
    # as a full 4x4 up front and baked into its vertices below, where a shear is just numbers.
    bpy.context.view_layer.update()
    _m2target = {_o2: _T2 @ _o2.matrix_world for _o2 in _new2 if _o2.type == 'MESH' and _o2.data.vertices}
    for _o2 in _new2:
        _o2.name = "B_" + _o2.name
    _m2meshes = [o for o in _new2 if o in _m2target]
    # FLATTEN B (field report 2026-09-12: "aligned in the probe step, not placed like that after generate"):
    # the rig path later reparents every mesh to the generated armature with a plain `.parent =`, which keeps
    # LOCAL transforms — so a B mesh whose placement lived on its import ROOT (deep Sketchfab hierarchies)
    # snapped back to its authored pose. Bake the world transform into each B mesh's own matrix and drop B's
    # helper objects (empties, source armatures — the rig builds its own). The probe preview always flattened
    # at export, which is exactly why the mismatch only appeared after Generate.
    for _o2 in _m2meshes:
        if _o2.data.users > 1:
            _o2.data = _o2.data.copy()   # instanced shards share mesh data; each instance has its own target matrix
        _o2.parent = None
        # shape_keys=True (PR #78 review, P2): Mesh.transform() moves the VERTICES only by default and leaves every
        # shape key where it was - and a mesh with shape keys is DISPLAYED from its keys, so a glTF morph target
        # (a rigged Sketchfab download often carries one) snapped the model back to its file position with the
        # matrix reset to identity below. Drilled: a cube at x=27 landed at the origin without this flag.
        _o2.data.transform(_m2target[_o2], shape_keys=True)
        if _m2target[_o2].determinant() < 0.0:
            _o2.data.flip_normals()      # a mirrored source node: what transform_apply does for a negative matrix
        _o2.matrix_world = Matrix.Identity(4)
    _m2helpers = [o for o in _new2 if o not in _m2meshes]
    for _o2 in _m2helpers:
        _new2.remove(_o2)
        bpy.data.objects.remove(_o2, do_unlink=True)
    if _m2helpers:
        print("VEHICLE MERGE: %d helper object(s) of the second model dropped (empties/armatures — placement baked into the meshes)" % len(_m2helpers))
    bpy.context.view_layer.update()
    _m2mn, _m2mx = None, None
    for _o2 in _m2meshes:
        _c2, _d2 = world_bbox(_o2)
        _lo2, _hi2 = _c2 - _d2 / 2.0, _c2 + _d2 / 2.0
        _m2mn = _lo2 if _m2mn is None else Vector((min(_m2mn.x, _lo2.x), min(_m2mn.y, _lo2.y), min(_m2mn.z, _lo2.z)))
        _m2mx = _hi2 if _m2mx is None else Vector((max(_m2mx.x, _hi2.x), max(_m2mx.y, _hi2.y), max(_m2mx.z, _hi2.z)))
    # the ALIGNMENT NUMBERS: both sources' world bboxes, so placement is dialed with data, not eyeballs
    print("VEHICLE MERGE: second model '%s' -> %d part(s) prefixed B_ | offset (%s) rot (%s) scale (%.5g, %.5g, %.5g)"
          % (_m2path.replace("\\", "/").rsplit("/", 1)[-1], len(_m2meshes), _m2off, _m2rot, _s2x, _s2y, _s2z))
    if _m2mn is not None:
        print("VEHICLE MERGE: B bbox min (%.2f, %.2f, %.2f) max (%.2f, %.2f, %.2f)"
              % (_m2mn.x, _m2mn.y, _m2mn.z, _m2mx.x, _m2mx.y, _m2mx.z))
    _lap("merge2")

# ---- BAKE GEOMETRY-PRODUCING MODIFIERS (2026-09-13, PR #33 review P2 — made honest) ----
# Array/Mirror/Solidify geometry never reached ANY output: the final glTF export runs with the exporter's
# default export_apply=False, the probe preview exports use_mesh_modifiers=False, and every measurement pass
# reads the BASE mesh — a .blend source built with such modifiers always shipped only its base geometry,
# silently (pre-existing, not a regression of the flatten). Bake them into the mesh data HERE, before probe
# and rig diverge, so part lists, previews, reduce tiers and the export all see the same finished geometry.
# ARMATURE modifiers are deliberately excluded — baking one would freeze the current pose into the verts;
# they are deform-only and the pipeline handles skinning itself. Only .blend sources can carry Blender
# modifiers, so every GLB/FBX/OBJ recipe skips this block entirely.
_bake_mods = [o for o in mesh_objects() if any(m.type != 'ARMATURE' for m in o.modifiers)]
if _bake_mods:
    _arm_hidden = []
    for _bo in _bake_mods:
        for _bm in _bo.modifiers:
            if _bm.type == 'ARMATURE' and _bm.show_viewport:
                _bm.show_viewport = False; _arm_hidden.append(_bm)
    _dgB = bpy.context.evaluated_depsgraph_get()   # fresh graph — sees the armature toggles
    for _bo in _bake_mods:
        _evB = _bo.evaluated_get(_dgB)
        _meB = bpy.data.meshes.new_from_object(_evB, preserve_all_data_layers=True, depsgraph=_dgB)
        _oldB = _bo.data
        _bo.data = _meB
        if _oldB.users == 0:
            bpy.data.meshes.remove(_oldB)
        for _bm in [m for m in _bo.modifiers if m.type != 'ARMATURE']:
            _bo.modifiers.remove(_bm)
        print("VEHICLE modifiers baked: '%s' -> %d vert(s)" % (_bo.name, len(_bo.data.vertices)))
    for _bm in _arm_hidden:
        _bm.show_viewport = True
    _lap("bake-mods")

# ---- rigged-source detection (the SKM fast path's foundation) ----
# A game-rip often ships FULLY skinned (SKM_ prefix): its artist skeleton has perfect axle pivots and extra
# weapon bones. Report each DEFORM bone with its weighted-vert count + bbox so the caller can offer bone-level
# marking instead of the shard flow. Computed on the ORIGINAL meshes, before any loose-split.
def rig_report():
    arms = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
    if not arms:
        return
    arm0 = arms[0]
    bone_names = {b.name for b in arm0.data.bones}
    stats = {}   # bone -> [count, min Vector, max Vector]
    total = weighted = 0
    for o in mesh_objects():
        gidx = {g.index: g.name for g in o.vertex_groups if g.name in bone_names}
        if not gidx:
            continue
        mw = o.matrix_world
        for v in o.data.vertices:
            total += 1
            best = None
            for g in v.groups:
                if g.group in gidx and g.weight > 0.5:
                    best = gidx[g.group]; break
            if best is None:
                continue
            weighted += 1
            p = mw @ v.co
            st = stats.get(best)
            if st is None:
                stats[best] = [1, p.copy(), p.copy()]
            else:
                st[0] += 1
                st[1].x = min(st[1].x, p.x); st[1].y = min(st[1].y, p.y); st[1].z = min(st[1].z, p.z)
                st[2].x = max(st[2].x, p.x); st[2].y = max(st[2].y, p.y); st[2].z = max(st[2].z, p.z)
    if not stats or total == 0 or weighted < total * 0.9:
        return   # partially/un-skinned: not fast-path material
    print("VEHICLE rigged source: armature '%s', %d bones carry weights, %d/%d verts weighted" % (arm0.name, len(stats), weighted, total))
    for bn, (cnt, mn, mx) in stats.items():
        c = (mn + mx) / 2.0; s = mx - mn
        print("RIGBONE|%s|%d|%.4f,%.4f,%.4f|%.4f,%.4f,%.4f" % (bn, cnt, c.x, c.y, c.z, s.x, s.y, s.z))

if mode == "probe":
    # posestart=1 (opt-in; the C# probe's parity drill passes it): put the scene in a DEFINED pose before measuring.
    # The glTF importer leaves every clip on an NLA track with the first one active and the scene on frame 1, so an
    # untouched import is a blend of all clips one frame in - a pose no file states (measured 2026-10-02: a part
    # moving 1 unit/s reads 0.0417 off its first key; three clips on one node read a scale of 1.018). Dropping the NLA
    # tracks and going to frame 0 gives the first clip at its start, the state the C# probe computes. It goes AFTER the
    # preview path (argv[2], which may be empty): in that slot it would be taken for the path.
    if "posestart=1" in argv:
        for _po in bpy.data.objects:
            if _po.animation_data is not None:
                for _pt in list(_po.animation_data.nla_tracks):
                    _po.animation_data.nla_tracks.remove(_pt)
        bpy.context.scene.frame_set(0)
        bpy.context.view_layer.update()
        print("VEHICLE note: probe posed at the first clip's start (posestart=1)")
    rig_report()
    _lap("rig_report")
    objs = mesh_objects()
    # PER-SOURCE split (PR #33 review P1, corroborated: `len(objs) == 1` counted the merged B_ meshes, so a
    # combined-mesh FIRST model stopped splitting the moment a second model was set — probe listed one giant
    # unmarkable part, and recipes saved against earlier split names died in rig's find()). Each source is
    # judged and split on its own; split names stay consistent between Probe and Generate because both run
    # the identical per-source rule.
    for _spfx in ("", "B_"):
        _sown = [o for o in objs if o.name.startswith("B_") == (_spfx == "B_")]
        if len(_sown) == 1:
            bpy.ops.object.select_all(action='DESELECT')
            bpy.context.view_layer.objects.active = _sown[0]
            _sown[0].select_set(True)
            separate_loose(_sown[0])
            objs = mesh_objects()
            print("VEHICLE note: single %smesh split into %d loose parts (names are synthetic)"
                  % ("second-model " if _spfx else "", len([o for o in objs if o.name.startswith("B_") == (_spfx == "B_")])))
    _lap("split")
    apply_part_placements(objs, "probe")   # so the preview shows what Generate will bake
    # ---- visibility classification: EXTERNAL vs INTERIOR ----
    # A part is EXTERNAL if any sampled surface point can shoot a straight "escape ray" to infinity without hitting
    # other geometry; a part blocked from every sample in every direction is INTERIOR (cockpit gear, engine guts) —
    # provably never visible, safe to strip for triangle budget. Directions: the vertex normal first (the likeliest
    # escape), then 14 fixed dirs (axes + cube diagonals). Up to 30 samples/part, early-out on the first escape.
    # PERF (2026-08-20): the rays go through ONE combined BVHTree of every part's world-space polygons, built once.
    # scene.ray_cast per ray walked all 3,350 objects each time — 31 s on the Ehrhardt; the BVH does it in 0.2 s
    # with the same verdicts (±3 parts of 3,350 at the eps boundary).
    from mathutils.bvhtree import BVHTree
    _dirs = [Vector(_v).normalized() for _v in ((1,0,0),(-1,0,0),(0,1,0),(0,-1,0),(0,0,1),(0,0,-1),
             (1,1,1),(1,1,-1),(1,-1,1),(1,-1,-1),(-1,1,1),(-1,1,-1),(-1,-1,1),(-1,-1,-1))]
    _bv = []; _bp = []; _base = 0
    _mx_ext = 0.0
    for _o in objs:
        _mw = _o.matrix_world
        _bv.extend([_mw @ _v.co for _v in _o.data.vertices])
        _bp.extend([tuple(_base + _i for _i in _p.vertices) for _p in _o.data.polygons])
        _base += len(_o.data.vertices)
        _c2, _s2 = world_bbox(_o)
        _mx_ext = max(_mx_ext, _s2.x, _s2.y, _s2.z)
    _bvh = BVHTree.FromPolygons(_bv, _bp)
    _eps = max(1e-4, _mx_ext * 1e-3)   # ray start offset so a point clears its own surface
    _vis = {}
    for _o in objs:
        _vs = _o.data.vertices
        _stp = max(1, len(_vs) // 30)
        _nm = _o.matrix_world.to_3x3()
        _seen = False
        for _i in range(0, len(_vs), _stp):
            _p = _o.matrix_world @ _vs[_i].co
            for _d in [(_nm @ _vs[_i].normal).normalized()] + _dirs:
                if _d.length < 0.5:
                    continue
                if _bvh.ray_cast(_p + _d * _eps, _d)[0] is None:
                    _seen = True; break
            if _seen:
                break
        _vis[_o.name] = 1 if _seen else 0
    print("VEHICLE visibility: %d external / %d interior part(s)" % (sum(_vis.values()), len(objs) - sum(_vis.values())))
    _lap("visibility")
    # ---- dominant bone per shard (rigged sources) — so the Lab can highlight a BONE row's shards WITHOUT the
    # preview carrying skin weights (the skinned preview export was the 84 s hog; see below). ----
    # ---- inside-out verdicts (2026-09-13 user request: "mark all objects the Fix inside-out would flip") ----
    # The SAME island scoring the Generate-time fix uses (average face-normal dot against the radial from the
    # hull's length axis; < -0.25 = provably interior-facing -> reversed), evaluated per part at probe time so
    # the Lab can mark rows before anyone generates. One stated approximation: the judgement axis is the WHOLE
    # model's (Generate re-judges each merged role mesh against its own axis — identical for the dominant Body
    # pool). Orientation is NOT an approximation any more (review P2: "re-Probe after straightening" promised a
    # correction that could never happen — the probe never saw modelRot, while Generate applies it BEFORE
    # classification; a 90-deg-yawed fixture probed 2 flips where Generate reversed 0): the Lab now passes its
    # current Orientation as `proberot=x,y,z`, applied here to the classification MATH ONLY (the preview FBX
    # stays in import orientation — every other filter and the turntable keep their frame). Role exclusions
    # (Sail/Oar/Flag/Rudder/Preserve are skipped by the fix) are the Lab's to apply — marks don't exist yet.
    _prarg = next((a for a in argv if a.startswith("proberot=")), None)
    _probe_rot = [0.0, 0.0, 0.0]
    if _prarg:
        try:
            _probe_rot = ([float(x) for x in _prarg[len("proberot="):].split(",")] + [0.0, 0.0, 0.0])[:3]
        except Exception:
            print("VEHICLE WARN: bad proberot argument '%s' — verdicts run in import orientation" % _prarg)
    _porient = (Matrix.Rotation(math.radians(_probe_rot[0]), 4, 'X') @
                Matrix.Rotation(math.radians(_probe_rot[1]), 4, 'Y') @
                Matrix.Rotation(math.radians(_probe_rot[2]), 4, 'Z'))   # same composition Generate straightens with
    _porient3 = _porient.to_3x3()
    _fa_pts = []
    for _o in objs:
        _mw0 = _porient @ _o.matrix_world
        _fstep0 = max(1, len(_o.data.vertices) // 2000)
        for _i0, _v0 in enumerate(_o.data.vertices):
            if _i0 % _fstep0 == 0:
                _fa_pts.append(_mw0 @ _v0.co)
    _flipn = {}
    if _fa_pts:
        _fcy_g = 0.5 * (min(_p.y for _p in _fa_pts) + max(_p.y for _p in _fa_pts))
        _fzs_g = sorted(_p.z for _p in _fa_pts); _fcz_g = _fzs_g[len(_fzs_g) // 4]
        for _o in objs:
            _fb = bmesh.new(); _fb.from_mesh(_o.data); _fb.normal_update()
            _fb.faces.ensure_lookup_table()
            _mw0 = _porient @ _o.matrix_world; _nm0 = _mw0.to_3x3()
            _seenf = set(); _nrev = 0
            for _f0 in _fb.faces:
                if _f0.index in _seenf:
                    continue
                _stackf = [_f0]; _seenf.add(_f0.index)
                _dsum = 0.0; _dn = 0
                while _stackf:
                    _fc = _stackf.pop()
                    _ctr2 = _mw0 @ _fc.calc_center_median()
                    _rad = Vector((0.0, _ctr2.y - _fcy_g, _ctr2.z - _fcz_g))
                    _wn = _nm0 @ _fc.normal
                    if _rad.length > 1e-6 and _wn.length > 1e-9:
                        _dsum += _wn.normalized().dot(_rad.normalized()); _dn += 1
                    for _e2 in _fc.edges:
                        for _lf in _e2.link_faces:
                            if _lf.index not in _seenf:
                                _seenf.add(_lf.index); _stackf.append(_lf)
                if _dn > 0 and (_dsum / _dn) < -0.25:
                    _nrev += 1
            _fb.free()
            _flipn[_o.name] = _nrev
        print("VEHICLE inside-out verdicts: %d part(s) hold interior-facing islands (the fix would reverse them)"
              % sum(1 for _n in _flipn.values() if _n > 0))
    _lap("flip-verdicts")
    _bone_names = set()
    for _a in [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']:
        _bone_names.update(b.name for b in _a.data.bones)
    _bone = {}
    for _o in objs:
        _g = {g.index: g.name for g in _o.vertex_groups if g.name in _bone_names}
        if not _g:
            continue
        _tally = {}
        for _v in _o.data.vertices:
            for _vg in _v.groups:
                if _vg.group in _g and _vg.weight > 0.0:
                    _tally[_g[_vg.group]] = _tally.get(_g[_vg.group], 0.0) + _vg.weight
        if _tally:
            _bone[_o.name] = max(_tally.items(), key=lambda kv: kv[1])[0]
    for o in objs:
        c, s = world_bbox(o)
        # 8th field (2026-09-13): islands the inside-out fix would reverse in this part (0 = keeps as authored)
        print("PART|%s|%d|%.4f,%.4f,%.4f|%.4f,%.4f,%.4f|%d|%s|%d" % (o.name, len(o.data.vertices), c.x, c.y, c.z, s.x, s.y, s.z, _vis.get(o.name, 1), _bone.get(o.name, ""), _flipn.get(o.name, 0)))
    # MATRIX rows (2026-10-03, the C# probe's parity drill): each part's matrix_world as this process holds it, row-major, 16
    # floats in their shortest round-trip form - the C# side composes the same float32 matrix and the drill compares bit for bit
    for o in objs:
        print("MATRIX|%s|%s" % (o.name, " ".join(repr(float(_mv)) for _mr in o.matrix_world for _mv in _mr)))
    # VERTEX rows: vertex 0 through the same arithmetic the visibility rays use - the world position and the normalized world normal
    for o in objs:
        if len(o.data.vertices):
            _v0 = o.data.vertices[0]; _p0 = o.matrix_world @ _v0.co; _n0 = (o.matrix_world.to_3x3() @ _v0.normal).normalized()
            print("VERTEX|%s|%s|%s" % (o.name, " ".join(repr(float(_c)) for _c in _p0), " ".join(repr(float(_c)) for _c in _n0)))
    print("VEHICLE parts listed"); sys.stdout.flush()   # sentinel + flush: Blender's C-level banner flushes AFTER Python's buffer and would otherwise glue onto the last PART line
    # optional argv[2]: export the SPLIT scene as a preview FBX so the Lab can show/zoom/highlight each part by name.
    # PERF (2026-08-20): exported UNSKINNED — plain meshes, world transforms baked, no armature. The FBX exporter
    # took 84 s to write 3,350 skinned objects (58 MB) and 1.9 s to write them as plain meshes (11 MB). The preview
    # only needs names + geometry; bone membership travels in the PART line above.
    if len(argv) > 2 and argv[2].strip():
        for _o in objs:
            _mw = _o.matrix_world.copy()
            _o.vertex_groups.clear()
            for _m in list(_o.modifiers):
                _o.modifiers.remove(_m)
            _o.parent = None
            _o.matrix_world = _mw
        for _a in [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']:
            bpy.data.objects.remove(_a, do_unlink=True)
        bpy.ops.export_scene.fbx(filepath=argv[2], object_types={'MESH'}, use_mesh_modifiers=False, add_leaf_bones=False, bake_anim=False, **_embed_previews)
        print("VEHICLE probe preview: %s" % argv[2])
        _lap("export")
    sys.exit(0)

# ---- rig mode ----
# The whole rig path runs inside a guard: Blender EXITS 0 even when a python script crashes (the documented baker
# trap), so an unhandled traceback must become a loud VEHICLE ERROR line the Lab can detect — the Lab additionally
# requires the final "VEHICLE RIG DONE" marker before believing anything.
import traceback as _tb
def _guard(fn):
    try:
        fn()
    except SystemExit:
        raise
    except Exception:
        print("VEHICLE ERROR: rig step crashed:")
        _tb.print_exc()
        sys.exit(1)

# THE BONE-INDEX WALL (review 2026-09-27): Amplitude's crowd-skinning vertex format breaks past bone INDEX 127 — NOT
# 256 (the T-62's turret+wheels at bones 128-140 vanished; the mech's wings at 222 flung). The armature object is one
# more entry on top, so 126 Blender bones is the budget with deploy_convert's margin. The Lab surfaces "*** WARNING"
# lines in its status box, so an over-budget rig is said out loud instead of spiking in-game.
_BONE_BUDGET = 126
def _rigid_link_budget(existing, removable, tracks, limit=126):
    """Per-track capacity after replacing the legacy carriers; count ALL other role bones."""
    return max(0, (limit - existing + removable) // tracks) if tracks > 0 else 0


def _bone_wall_check(_arm):
    _n = len(_arm.data.bones)
    if _n > _BONE_BUDGET:
        print("VEHICLE *** WARNING: %d bones — past the %d-bone budget (bone indices break past 127 in-game: the "
              "geometry on the last bones collapses or spikes). Lower Tread detail (the bones dial) or mark fewer "
              "separate parts." % (_n, _BONE_BUDGET))
    return _n

out_glb, preview_fbx = argv[2], argv[3]
def namelist(arg):
    # "@<path>" = read names from a file (one per line): a thorough marking session is hundreds of shards,
    # far past the ~32k Windows command-line limit.
    if arg.startswith("@"):
        with open(arg[1:], "r", encoding="utf-8") as f:
            return [l.strip() for l in f if l.strip()]
    return [n for n in arg.split(";") if n.strip()]
wheel_names = namelist(argv[4])
turret_names = namelist(argv[5])
ignore_names = set(namelist(argv[9])) if len(argv) > 9 and argv[9].strip() else set()   # parts to DELETE (unused option meshes etc.)
track_names = namelist(argv[10]) if len(argv) > 10 and argv[10].strip() else []          # tread loops: static, but each on its OWN bone
gun_names = namelist(argv[11]) if len(argv) > 11 and argv[11].strip() else []            # gun assembly: ONE Gun bone (muzzle/socket anchor), rides the Turret if present
# ROTOR / TAIL ROTOR (helicopters): unlike wheels, every part of one rotor fuses into ONE hub bone at the group's
# CENTROID (the mast) regardless of how far the blades spread — a rotor spins as a single disc, not per-blade.
rotor_names = namelist(argv[26]) if len(argv) > 26 and argv[26].strip() else []
tailrotor_names = namelist(argv[27]) if len(argv) > 27 and argv[27].strip() else []
tail_axis_arg = argv[28].upper() if len(argv) > 28 and argv[28].strip() else "AUTO"   # tail fan spins on a DIFFERENT axis than the main rotor; own override
# manual trim on the tail axle, degrees: yaw = swing about vertical, pitch = tilt up/down. Applied ON TOP of the
# auto/forced axle, so the user can dial the last few degrees by eye when the heuristic is close but not exact.
tail_yaw_adj = float(argv[29]) if len(argv) > 29 and argv[29].strip() else 0.0
tail_pitch_adj = float(argv[30]) if len(argv) > 30 and argv[30].strip() else 0.0
# TRAILS (argv[31..33], 2026-08-22): a split-trail gun's arms. Each marked part gets a bone HINGED at its body
# end, and a separate "Deploy" action swings them open about the vertical, mirrored per side — so the state
# machine can hold Deploy[N..N] as the deployed stance, play Deploy to unfold and Deploy[N..0] to fold, while
# `Spin` keeps the wheels rolling with the arms at their folded rest. ("Trail" is the artillery term: these are
# the arms of a SPLIT-TRAIL carriage, each ending in a spade. Not "legs" — that name is reserved for mech limbs.)
trail_names = namelist(argv[31]) if len(argv) > 31 and argv[31].strip() else []
trail_spread = float(argv[32]) if len(argv) > 32 and argv[32].strip() else 35.0
trail_frames = max(2, int(float(argv[33]))) if len(argv) > 33 and argv[33].strip() else 12
# GUN PIVOT (argv[34], 2026-08-22): where along the gun assembly its elevation bone sits — 0 = breech, 1 = muzzle,
# 0.5 = the bbox centre (the historical placement, and the default so existing rigs regenerate unchanged).
gun_pivot = min(1.0, max(0.0, float(argv[34]))) if len(argv) > 34 and argv[34].strip() else 0.5
# GUN DEPLOY ELEVATION (argv[35]): degrees the gun raises across the Deploy clip, on the same frames as the trail
# spread — a towed gun travels clamped level and only elevates once the trails are planted. 0 = leave it level.
gun_deploy_elev = float(argv[35]) if len(argv) > 35 and argv[35].strip() else 0.0
gun_axis = None                  # (trunnion, muzzle tip) in world space, filled when the Gun bone is built
# MUZZLE parts (argv[36]): a separately-modelled muzzle brake / flash hider. NO bone of its own — a brake is bolted
# to the tube, so it must elevate and recoil with it; these weld to the Gun bone exactly as the gun parts do. What
# marking them buys is a PRECISE muzzle tip, which pins the breech→muzzle span `gun_pivot` measures against and lets
# the rig report the exact fire origin instead of the gun bbox's far extreme.
muzzle_names = namelist(argv[36]) if len(argv) > 36 and argv[36].strip() else []
# CRADLE parts (argv[37]): the frame that HOLDS the tube — trunnions, recoil cylinders, the trough the barrel slides
# in. It welds to the Gun bone like the tube does, because cradle and tube elevate together about the trunnions; what
# it must NOT do is count toward the breech→muzzle span (a cradle stops well short of the muzzle) — and, once recoil
# exists, it is the part that STAYS while the barrel kicks back. That is the whole reason it is its own role.
cradle_names = namelist(argv[37]) if len(argv) > 37 and argv[37].strip() else []
# RECOIL (argv[38..39]): how far the tube kicks back, as a FRACTION OF ITS OWN LENGTH, and over how many frames.
# A fraction rather than absolute units so the dial means the same thing on any model at any scale. 0 = off, and
# off means the Barrel bone is never created — a gun that does not recoil costs no bone and regenerates unchanged.
recoil_dist = min(1.0, max(0.0, float(argv[38]))) if len(argv) > 38 and argv[38].strip() else 0.0
recoil_frames = max(3, int(float(argv[39]))) if len(argv) > 39 and argv[39].strip() else 16
# RECOIL LEAD-IN (argv[40]): frames of HELD deployed pose before the kick starts. The engine begins the attack clip
# when its own strike clock says so, and that clock is an estimate that can fire while the gun is still slewing —
# padding the front of the clip is the one part of the timing we control outright. 0 = kick immediately.
recoil_lead = max(0, int(float(argv[40]))) if len(argv) > 40 and argv[40].strip() else 0
# DOUBLE-SIDED (argv[41], opt-in): append reversed faces to every mesh before export so the Spin GLB is genuinely
# two-sided at the source (the fix runs just before export_scene.gltf below).
double_sided = len(argv) > 41 and argv[41].strip() == "1"
# ROWING (argv[42..45], opt-in): a galley oar bank. Each marked oar part is ONE merged mesh holding every oar across
# BOTH sides; the rig recovers each oar as its own bone at its oarlock (clustering, below) and bakes the stroke into
# `Spin` — a unison fore-aft sweep about the vertical plus a phase-locked dip (blades drop on the aft drive, lift on
# the recovery). One clip, keyed on the oar bones, so the oars row whenever the movement clip plays.
oar_names  = namelist(argv[42]) if len(argv) > 42 and argv[42].strip() else []
oar_sweep  = float(argv[43]) if len(argv) > 43 and argv[43].strip() else 24.0   # fore-aft stroke amplitude, degrees
oar_dip    = float(argv[44]) if len(argv) > 44 and argv[44].strip() else 18.0   # vertical dip amplitude, degrees
oar_frames = max(4, int(float(argv[45]))) if len(argv) > 45 and argv[45].strip() else 24
# FIX INSIDE-OUT FACES (argv[46], opt-in): some sources ship with their winding consistently inverted (the
# Khalandion's hull sides read see-through from outside while showing the far wall's interior). Reverse the islands
# that provably face the hull's interior, just before export — winding only: vertices, weights and UVs untouched.
fix_inside_out = len(argv) > 46 and argv[46].strip() == "1"
# BLADE ROLL (argv[47]): degrees each oar is spun about its own long axis in the REST geometry, for sources whose
# blades are modelled feathered (face parallel to the stroke — they knife through the water edge-on). 0 = untouched.
oar_blade_roll = float(argv[47]) if len(argv) > 47 and argv[47].strip() else 0.0
# SAIL parts (argv[48]): explicitly MARKED canvas — a role, not a heuristic (the auto-detection attempts broke on
# every next surface; the user's verdict: "instead of a complex algorithm, why not just mark it?"). All sail parts
# weld to ONE `Sail` bone: always exported double-sided (canvas must read from both tacks), kept out of the
# inside-out flip (authored winding is irrelevant once doubled), and HIDDEN AT IDLE — frame 0 of Spin translates
# the bone below the hull so `Spin[0..0]` (the Idle stance) shows no canvas; frames 1..N hold it raised. Configure
# Movement = Spin[1..N] and Keep bone translations ON downstream.
sail_names = namelist(argv[48]) if len(argv) > 48 and argv[48].strip() else []
# THE REDUCE DIALS' RANGE (2026-12-02): a WELD tier reads -100..95 - a NEGATIVE dial ADDS vertices and rounds the part (the ADD
# pass, above the tier loop); the four rope tiers (RIGGING, SHROUD, RAILING, CHAIN) read 0..95, a welded surface is what the ADD
# pass rounds and a rope has none. Not a number = 0, as min/max made of it before (max(-100.0, nan) would be -100).
# The floor is -100, at most twice the vertices (user, after trying the Barbaros: "considering the effect of -25 is huge, I
# think -100 should be the max smoothing setting"; it was -300 for an afternoon).
def _reduce_dial(pct, lo=-100.0):
    """A reduce dial as its tier reads it: lo..95 (lo = -100 where a negative dial adds vertices, 0 on a rope tier); nan = 0."""
    if pct != pct:
        return 0.0
    return min(95.0, max(lo, pct))
# RIGGING parts (argv[49..50]): marked rope/line geometry — dense tube meshes that are barely visible at game
# distance (the Khalandion's rigging alone is 65k verts). Decimated by a user-dialed PERCENTAGE right here at the
# source, before any rigging-dependent step, so the clustering, skinning, winding fix, previews and the bake all
# see the slimmed mesh. A role, not a heuristic — the user marks what deserves the axe.
rigging_names = namelist(argv[49]) if len(argv) > 49 and argv[49].strip() else []
rigging_reduce = min(95.0, max(0.0, float(argv[50]))) if len(argv) > 50 and argv[50].strip() else 0.0
# STRUCTURE parts (argv[51..52]): the second reduction tier — small-but-dense DETAIL geometry (railings, a carved
# bow figure: another 65k verts each on the Khalandion) that is more visible than rigging, so it gets its own,
# usually gentler, percentage dial. Same dissolve+collapse treatment, separate knob.
structure_names = namelist(argv[51]) if len(argv) > 51 and argv[51].strip() else []
structure_reduce = _reduce_dial(float(argv[52])) if len(argv) > 52 and argv[52].strip() else 0.0
# BODY reduction (argv[53..54]): the third tier — parts explicitly marked Body. Default 0 (untouched): the hull is
# the model's face and usually deserves the Factory's smarter global Reduce instead; this dial exists for sources
# whose reviewed body geometry is itself needlessly dense.
body_names = namelist(argv[53]) if len(argv) > 53 and argv[53].strip() else []
body_reduce = _reduce_dial(float(argv[54])) if len(argv) > 54 and argv[54].strip() else 0.0
# FLAG parts (argv[55]): banners/pennants — the OPPOSITE of sails (2026-09-05): they fly AT ANCHOR and are struck
# while the ship moves. One Flag bone, held flipped below the keel THROUGH the Spin clip (movement = hidden); the
# idle stance shows them at rest. Double-sided at export, artist winding kept.
flag_names = namelist(argv[55]) if len(argv) > 55 and argv[55].strip() else []
# RUDDER parts (argv[60]): the always-visible double-sided treatment flags USED to have (the two roles shared a
# file until flags learned to hide underway — a rudder must never vanish). No bone, no clip, welds to the body.
rudder_names = namelist(argv[60]) if len(argv) > 60 and argv[60].strip() else []
# OAR / SAIL reduction (argv[61..62]): the marked-role meshes can themselves be dense (the Khalandion's oars are
# three merged meshes holding all ~64 oars). Same dissolve+collapse tier as rigging/structure/body, and it runs in
# the same pre-armature pass — clustering, bone placement and skinning all land on the slim mesh. Islands survive
# decimation (collapse never bridges disconnected components), so the per-oar recovery is unaffected.
oar_reduce = _reduce_dial(float(argv[61])) if len(argv) > 61 and argv[61].strip() else 0.0
sail_reduce = _reduce_dial(float(argv[62])) if len(argv) > 62 and argv[62].strip() else 0.0
# PRESERVE parts (argv[63], 2026-09-06): shipped as authored — only their OWN reduce dial (argv[68], default 0
# = byte-identical) reaches them, the inside-out
# flip skips them, and NEITHER double-siding path touches them (global switch included). They weld to the body
# like Body parts but keep their OWN mesh through the join so the export passes can identify them by name.
preserve_names = namelist(argv[63]) if len(argv) > 63 and argv[63].strip() else []
# RUDDER reduction (argv[64], 2026-09-06): the sixth tier — rudders are double-sided at export (every kept vertex
# ships twice), so a dense one pays double. Same dissolve+collapse pass, before doubling. 0 = untouched.
rudder_reduce = _reduce_dial(float(argv[64])) if len(argv) > 64 and argv[64].strip() else 0.0
# WHEEL reduction (argv[65], 2026-09-06): the seventh tier — CAD-style wheels (bolted rims, spoked hubs) can be
# absurdly dense for something that mostly reads as a spinning disc. Runs in the same pre-armature pass, so the
# proximity clustering and the axle inference (thinnest bbox extent — bbox survives decimation) see the slim mesh.
wheel_reduce = _reduce_dial(float(argv[65])) if len(argv) > 65 and argv[65].strip() else 0.0
# FLIP parts (argv[66..67], 2026-09-08, the Triconter deck/aft-underside): winding reversed ONCE at export,
# applied ON TOP of the inside-out fix — pure XOR by user design ("a part that flips due to inside-out would
# not flip if it's also marked Flip"): the fix's wrong flip and the marked flip cancel back to the authored
# winding, while with the fix off (or on a part the fix leaves alone) the mark alone reverses a part authored
# inside-out. Reduced like Body by their own dial; global double-siding applies (doubling makes winding moot).
# Own mesh through the join so the post-pass can find them by name.
flip_names = namelist(argv[66]) if len(argv) > 66 and argv[66].strip() else []
flip_reduce = _reduce_dial(float(argv[67])) if len(argv) > 67 and argv[67].strip() else 0.0
# PRESERVE reduction (argv[68], 2026-09-08): Preserve's byte-identical promise gains ONE opt-in mutation — its
# own reduce dial, 0 by default (and for every recipe saved before the dial existed). Every other exemption
# (no winding fix, no doubling) is unconditional as before.
preserve_reduce = _reduce_dial(float(argv[68])) if len(argv) > 68 and argv[68].strip() else 0.0
# DETAIL parts (argv[69..70], 2026-09-08): a plain reduction tier of its own — ornament/trim geometry that
# wants a dial between Structure and Body. Welds to the hull like Body; no exemptions, no special handling.
detail_names = namelist(argv[69]) if len(argv) > 69 and argv[69].strip() else []
detail_reduce = _reduce_dial(float(argv[70])) if len(argv) > 70 and argv[70].strip() else 0.0
# DEFAULT REDUCE (tagged arg, 2026-09-19, user: "add Default reduce"): the catch-all tier — every part still
# marked Default (nothing chosen for it) cut by one dial, like Body. Tagged, not positional: the positional block
# ends at argv[75] and a tag keeps an older Lab and a newer script (and the reverse) working unchanged. Parsed
# HERE, after namelist() exists: the first version sat with the other tags above and called namelist before its
# definition — a NameError the except swallowed, so the dial never ran and a 208,000-triangle rig failed the bake
# while Verify had projected 156,000 (user 2026-09-19: "I clearly have a model with less vertices yet the same
# error"). A malformed tag is a hard error now, like the other tags: never a silent skip of a reduce dial.
#   defaultreduce=@<names file>|<percent>
default_names = []
default_reduce = 0.0
_dfarg = next((a for a in argv if a.startswith("defaultreduce=")), None)
if _dfarg:
    try:
        _dfnames, _dfpct = _dfarg[len("defaultreduce="):].rsplit("|", 1)
        default_names = namelist(_dfnames) if _dfnames.strip() else []
        default_reduce = _reduce_dial(float(_dfpct))
    except Exception as _e:
        print("VEHICLE ERROR: malformed defaultreduce argument: %s (%s)" % (_dfarg, _e)); sys.exit(1)
# SHROUD (2026-09-21, user request): the STANDING rigging - shrouds, stays, ratlines - as a tier of its own. Same
# soup pass as RIGGING (no weld: dissolve + collapse, ropes thin to lines), its own percentage because ratlines are
# the densest geometry on a sailing ship and want a harder cut than the running rigging. Deliberately NOT in the
# rigging_on_sail set below: a shroud holds the mast up, so it stays standing while the canvas gathers. Tagged like
# defaultreduce= (the positional block is full). Sent at every dial setting since PR #89 (percent 0 when the dial is
# off): the names must reach _role_marked below, or a marked part still called Icosphere is purged as an artifact.
#   shroudreduce=@<names file>|<percent>
shroud_names = []
shroud_reduce = 0.0
_sharg = next((a for a in argv if a.startswith("shroudreduce=")), None)
if _sharg:
    try:
        _shnames, _shpct = _sharg[len("shroudreduce="):].rsplit("|", 1)
        shroud_names = namelist(_shnames) if _shnames.strip() else []
        shroud_reduce = min(95.0, max(0.0, float(_shpct)))
    except Exception as _e:
        print("VEHICLE ERROR: malformed shroudreduce argument: %s (%s)" % (_sharg, _e)); sys.exit(1)
# GUN (2026-09-25, user: "add Gun part type as a reducable group"): the barrel assembly as a reduce tier of its own.
# A WELD tier like Wheel/Body (the tube is solid geometry, not rope soup), on the gun_names the Lab already sends
# positionally at argv[11] - so the tag carries the percent alone. Runs in the tier loop, BEFORE the Gun bone is
# measured from those parts, so breech, muzzle tip and recoil span come from the reduced tube. Absent while the
# dial is 0; malformed = hard error, like the other tags.
#   gunreduce=<percent>
def _tagged_reduce_pct(argv, tag):
    """The percent of a percent-only reduce tag ("<tag>=<percent>"), clamped to -100..95 (_reduce_dial); 0.0 when the tag is absent.
    Raises ValueError for a value that is not a finite number (the caller makes that a VEHICLE ERROR)."""
    _arg = next((a for a in argv if a.startswith(tag + "=")), None)
    if _arg is None:
        return 0.0
    _pct = float(_arg[len(tag) + 1:])
    if _pct != _pct or _pct in (float("inf"), float("-inf")):
        raise ValueError("not a finite percent: %r" % _arg)
    return _reduce_dial(_pct)
try:
    gun_reduce = _tagged_reduce_pct(argv, "gunreduce")
except Exception as _e:
    print("VEHICLE ERROR: malformed gunreduce argument: %s" % _e); sys.exit(1)
# TURRET (2026-10-16, user: "could you add a turret reduce slider"): the turret parts as a WELD tier of their own,
# exactly as GUN - solid geometry, the names already sent positionally at argv[5], so the tag carries the percent
# alone. Runs in the tier loop before the Turret bone is measured, so its pivot comes from the reduced mesh.
#   turretreduce=<percent>
try:
    turret_reduce = _tagged_reduce_pct(argv, "turretreduce")
except Exception as _e:
    print("VEHICLE ERROR: malformed turretreduce argument: %s" % _e); sys.exit(1)
# WINDOW (2026-09-25, user: "add the reducable part type Window"): glazing - portholes, bridge windows, windshields -
# as a WELD tier of its own (a pane is a sheet, not rope soup). Its parts travel nowhere else, so the tag carries the
# names file like shroudreduce=, sent at every dial setting so the names reach _role_marked (review of PR #89: at 0 %
# an empty list let the artifact purge delete a marked Icosphere-named pane). Malformed = hard error, like the other tags.
#   windowreduce=@<names file>|<percent>
def _tagged_names_pct(argv, tag):
    """A "<tag>=<names>|<percent>" reduce tag: (names text, percent clamped -100..95 by _reduce_dial - a rope tier's caller
    lifts it to 0), or ("", 0.0) when the tag is absent.
    The names text is what precedes the LAST '|' (a part name may hold one), for the caller's namelist(). Raises
    ValueError when the '|' is missing or the percent is not a finite number (the caller makes that a VEHICLE ERROR)."""
    _arg = next((a for a in argv if a.startswith(tag + "=")), None)
    if _arg is None:
        return "", 0.0
    _rest = _arg[len(tag) + 1:]
    if "|" not in _rest:
        raise ValueError("no '|' between the names and the percent: %r" % _arg)
    _names, _pct_text = _rest.rsplit("|", 1)
    _pct = float(_pct_text)
    if _pct != _pct or _pct in (float("inf"), float("-inf")):
        raise ValueError("not a finite percent: %r" % _arg)
    return _names, _reduce_dial(_pct)
try:
    _wnames, window_reduce = _tagged_names_pct(argv, "windowreduce")
    window_names = namelist(_wnames) if _wnames.strip() else []
except Exception as _e:
    print("VEHICLE ERROR: malformed windowreduce argument: %s" % _e); sys.exit(1)
# RAILING (2026-11-12, user: "add Railing as a new reducible classification"): deck railings, stanchions, guard wires and
# ladders - thin posts and lines by the hundred, each its own tiny island. A SOUP tier like RIGGING and SHROUD (a welded
# island bottoms out at its minimum topology; the soup pass thins it to the dial), with its own percentage. Never on the
# Sail bone. Its parts travel nowhere else, so the tag carries the names file, sent at every dial setting like windowreduce=.
#   railingreduce=@<names file>|<percent>
try:
    _rlnames, railing_reduce = _tagged_names_pct(argv, "railingreduce")
    railing_reduce = max(0.0, railing_reduce)   # a rope tier: no ADD pass
    railing_names = namelist(_rlnames) if _rlnames.strip() else []
except Exception as _e:
    print("VEHICLE ERROR: malformed railingreduce argument: %s" % _e); sys.exit(1)
# CHAIN (2026-11-25, user: "add an additional Reduce group called Chains"): anchor chains and chain cables - links by
# the hundred, each its own tiny closed island, which read as one thin line at game distance. A SOUP tier like RIGGING,
# SHROUD and RAILING (a welded link bottoms out at its minimum topology; the soup pass thins it to the dial), with its
# own percentage, right after RAILING. Never on the Sail bone. The tag carries the names file and is sent only when a
# part is marked, like twosided= below, so an unmarked recipe's argument line is unchanged.
#   chainreduce=@<names file>|<percent>
try:
    _chnames, chain_reduce = _tagged_names_pct(argv, "chainreduce")
    chain_reduce = max(0.0, chain_reduce)   # a rope tier: no ADD pass
    chain_names = namelist(_chnames) if _chnames.strip() else []
except Exception as _e:
    print("VEHICLE ERROR: malformed chainreduce argument: %s" % _e); sys.exit(1)
# DECK (2026-11-27, user: "could you add one additional Reduce group called Deck"): the decks - a few large flat faces
# the eye reads at once. A WELD tier like BODY (weld within each material, then the collapse) with its own percentage,
# right after BODY, so a deck keeps its big faces while the hull takes a harder cut (the Saleg's Revenge: at BODY 65 %
# its deck lost a wedge once the Model Fuser had left out the deck part's hidden faces). The tag carries the names
# file and is sent only when a part is marked, like chainreduce= above, so an unmarked recipe's argument line is unchanged.
#   deckreduce=@<names file>|<percent>
try:
    _dknames, deck_reduce = _tagged_names_pct(argv, "deckreduce")
    deck_names = namelist(_dknames) if _dknames.strip() else []
except Exception as _e:
    print("VEHICLE ERROR: malformed deckreduce argument: %s" % _e); sys.exit(1)
# SECONDARIES (2026-12-03, user: "create an extra reduce group called secondaries"): the secondary armament - casemate
# guns, small mounts and their shields, dense solid geometry that reads as a few shapes at game distance. A WELD tier
# like TURRET and GUN (weld within each material, then the collapse) with its own percentage, right after GUN. The
# parts stay rigid with the hull: no bone of their own. The tag carries the names file and is sent only when a part is
# marked, like deckreduce= above, so an unmarked recipe's argument line is unchanged.
#   secondariesreduce=@<names file>|<percent>
try:
    _scnames, secondaries_reduce = _tagged_names_pct(argv, "secondariesreduce")
    secondaries_names = namelist(_scnames) if _scnames.strip() else []
except Exception as _e:
    print("VEHICLE ERROR: malformed secondariesreduce argument: %s" % _e); sys.exit(1)
# CATERPILLAR (2026-12-24, user: "could you make the catapilar a reducable group"): the tread parts' own dial. The names
# travel positionally at argv[10], so the tag carries the percent alone, like gunreduce=; it is absent while the dial is 0.
# What it cuts depends on what the tread becomes:
#   Static tracks  - the parts are rigid hull geometry: a WELD tier like WHEEL, in the tier loop (CATERPILLAR);
#   Rigid links    - every link of the loop is a copy of ONE template link, so the dial cuts that template, laid flat,
#                    before it is copied (_reduce_link below). The band itself is never cut: its vertex pattern is what
#                    the link pitch and the belt path are measured from, so the dial changes the link and never the motion;
#   the conveyor   - not applied: its band is re-cut to short edges so it can bend, which would undo the dial. Said in the log.
# Reduce only: left of 0 the dial stays at 0 (no ADD pass - a link is a plate, and its ends must stay on the cell's ends).
#   caterpillarreduce=<percent>
try:
    caterpillar_reduce = max(0.0, _tagged_reduce_pct(argv, "caterpillarreduce"))
except Exception as _e:
    print("VEHICLE ERROR: malformed caterpillarreduce argument: %s" % _e); sys.exit(1)
# TWO-SIDED (tagged, 2026-11-14, user: "the double walling should be applied discriminately"): parts that mix closed
# solids with single sheets in ONE welded mesh (a conning tower: thick walls, periscope tubes, and a wall that is one
# sheet). Sail/Flag/Rudder double EVERY face and inset the copy by a fraction of the whole model, which fattens or
# shreds the thin closed parts. This role doubles, at export, only the faces whose BACK can be seen (the pass
# is _two_sided_pass below). The tag carries the names file and is sent only when a part is marked, so an unmarked
# recipe's argument line is unchanged.
#   twosided=@<names file>
_tsarg = next((a for a in argv if a.startswith("twosided=")), None)
twosided_names = namelist(_tsarg[9:]) if _tsarg is not None and _tsarg[9:].strip() else []
# Selecting Default for the pass does not explicitly mark its parts. Keep the artifact purge in charge of them.
_ts_unmarked_arg = next((a for a in argv if a.startswith("twosidedunmarked=")), None)
_ts_unmarked_spec = _ts_unmarked_arg[len("twosidedunmarked="):] if _ts_unmarked_arg is not None else ""
twosided_unmarked = set(namelist(_ts_unmarked_spec)) if _ts_unmarked_spec.strip() else set()
# SECONDARY WHEELS (tagged, 2026-12-06, user: "an extra group called secondary wheel, which rotate like a wheel but are
# ignored for the track"): wheels beside a tread that the tread must never wrap - the Mk I heavy tank's steering tail
# wheels a metre behind its tracks, a half-track's front wheels before them. As the rearmost (or frontmost) wheel on its
# side such a wheel became the tread's idler (or sprocket): the belt path was built round it and the loop came out
# 1.5 units too long on the Mk I. They are wheels in everything else - one bone per cluster, the spin, the rolling-contact
# speed, the wheel reduce dial -, so their names join wheel_names here; a cluster made of them alone is flagged and left
# out of every tread's wheels (_tread_wheels, including the static-tracks carriers). The tag carries the names file and is
# sent only when a part is marked, so an unmarked recipe's argument line is unchanged.
#   secwheels=@<names file>
_swarg = next((a for a in argv if a.startswith("secwheels=")), None)
secwheel_names = []
if _swarg is not None and _swarg[10:].strip():
    _seen_wheels = set(wheel_names)
    for _n in namelist(_swarg[10:]):   # a part already listed as Wheel keeps its tread eligibility
        if _n in _seen_wheels:
            continue
        _seen_wheels.add(_n)
        wheel_names.append(_n)
        secwheel_names.append(_n)
# BANNERS (tagged, 2026-12-15, user: "split up the flag group into flag and vaandel", then: "instead of vaandel, we
# should call it Banner and it should always use the Team Primary Color"): the Flag role's second kind. A ship flies a
# flag (the ensign at the stern) and banners (the streamers at the mastheads), and the bake treats the two differently -
# a banner always takes the owner's first colour, a flag is to carry the nation's own flag. A banner is a flag in the
# doubling at export and in what the inside-out fix leaves alone, so its names join flag_names here. Told apart by the
# BONE alone: a banner part rides "Banner", a bone that is never keyed, and so becomes a mesh of its own (Mesh_Banner)
# that the bake finds by its joint. The tag carries the names file and is sent only when a part is marked, so an
# unmarked recipe's argument line is unchanged.
#   banners=@<names file>
# WHERE THE BANNER BONE HANGS (2026-12-26, user: "a checkbox (in the Vehicle Lab Deploy section) that will explicitly
# hide the banner while moving, meaning by default it will always show at the same location"). Until then the Banner
# bone was always a child of the Flag bone, so a banner was struck below the keel (or folded) through the whole
# movement clip like a flag. Now that is the tagged argument
#   bannerhide=on
# Absent - the default, and every recipe saved before - the Banner bone is a child of the BODY bone with a head of its
# own and no key in any clip: the banners stay where the model has them, at idle and while moving, and take no part in
# the Flag bone's box, hinge, strike or fold (banners alone make no Flag bone and no flag keys at all). With the tag
# the banners ride the Flag bone as before: in its box and hinge, struck or folded with the flags.
banner_hide = any(a.strip() == "bannerhide=on" for a in argv)
# KEEP THE TEXTURE IN PLACE (2027-01-01, tagged arg, the Lab's Vertices control): the C# Generate cuts the named tiers with a
# collapse of its own (editor/TextureReduce.cs) that weighs the texture's slide and carries the file's normals. Blender's
# DECIMATE modifier has no such cost, so this script says that it cuts as it always did.
#   reducetexture=bodies,deck   (the groups whose "texture" box is ticked)
if any(a.strip().startswith("reducetexture=") and a.strip() != "reducetexture=" for a in argv):
    print("VEHICLE *** WARNING: a reduce dial's 'texture' box is not available on the Blender backend - the reduce dials cut with "
          "Blender's own collapse, which can skew a detailed texture. Pick the C# Generate backend for it.")
_bnarg = next((a for a in argv if a.startswith("banners=")), None)
banner_names = []
if _bnarg is not None and _bnarg[8:].strip():
    _seen_flags = set(flag_names)
    for _n in namelist(_bnarg[8:]):   # a part already listed as Flag stays a flag
        if _n in _seen_flags:
            continue
        _seen_flags.add(_n)
        flag_names.append(_n)
        banner_names.append(_n)
# SAIL IDLE FOLD (argv[71], 2026-09-09, vanilla-parity request): "1" = at idle the canvas FOLDS at the yard
# (visible bundled sail, like the vanilla triaconter's brailed-up cloth) instead of the 180-degree strike below
# the keel. ROTATION-ONLY by construction: the canvas is band-skinned to a Sail->SailF1->SailF2 chain and the
# Furl stance zigzags the fold bones about the yard axis — no scale or translation curves (the engine does not
# play per-bone scale faithfully, deploy_convert's AW101 finding, and rotation stances are the pipeline's
# proven currency). Rigging still rides the root Sail bone, so ropes stay standing while the cloth gathers.
sail_fold = len(argv) > 71 and argv[71].strip() == "1"
# FOLD FRAMES / ANGLE (argv[72..73], 2026-09-09 follow-up: "moving too fast, in a single frame"): the fold is
# still a stance if assigned as Furl[N..N], but with real frames the state machine can PLAY it — the trails'
# Deploy pattern: Idle stance Furl[N..N], Pre-move Furl[N..0] (canvas lets out as the ship gets under way),
# After-move Furl[0..N] (gathers on arrival). Angle: how far each fold bone zigzags — smaller = a looser,
# taller bundle. The legacy strike keeps its 1-frame snap (it happens out of sight below the keel).
sail_fold_frames = max(1, int(float(argv[72]))) if len(argv) > 72 and argv[72].strip() else 12
# CURL, not pleat (2026-09-09 second field pass: "fold more how an open hand thumb and fingers close"): the
# angle is the TOTAL curl the canvas rolls through, split equally over the three fold joints, ALL bending the
# same way — fingers closing onto the palm (the top band). At 270 (default) the joints bend 90 each and the
# canvas's foot lands exactly at the beam, curled against the yard like a brailed roll.
sail_fold_angle = min(360.0, max(30.0, float(argv[73]))) if len(argv) > 73 and argv[73].strip() else 270.0
# CURL DIRECTION (argv[74], 2026-09-09: "it moves the opposite direction, I want to move it backwards"): which
# side of the sail plane the roll tucks toward depends on the source model's facing, so it cannot be derived —
# "1" mirrors the curl. Same fix as the blade-roll saga: the mirror of R(a, th) is R(a, -th).
sail_fold_flip = len(argv) > 74 and argv[74].strip() == "1"
# SAG (argv[75], 2026-09-09: "fold thinner where gravity exists and not behave like in space"; second pass
# "curl 180 + sag 0.5 should halve the horizontal width"): 0..1 DRAPE, not extra curl (the first model LERPed
# the joints toward 170 deg — measured verdict: "it's just curling more"). Gravity pulls every cloth segment
# toward hanging vertical: accumulate the segments' angles from straight-down, squash the horizontal
# component by (1-sag)^2, re-derive the per-joint deltas (all rotations share the yard axis, so angles
# compose as scalars). Segment lengths are rigid, so the squash renormalizes — (1-s)^2 makes sag 0.5 land at
# ~half the horizontal spread, and sag 1 hangs the fold flat. Motion still closes like a hand.
sail_fold_sag = min(1.0, max(0.0, float(argv[75]))) if len(argv) > 75 and argv[75].strip() else 0.0
# OAR LIFT (argv[56]): a CONSTANT tilt about the dip axis, re-centring the whole stroke — the knob the dip sign
# cannot be (±dip is the same oscillation, phase-flipped; the blades visit the same depths either way). A source
# whose oars are modelled raked steeply into the water (the Khalandion: "at -30 they almost go vertically") rides
# too deep at ANY dip; positive lift tilts every oar up toward horizontal and the dip oscillates around that.
oar_lift = float(argv[56]) if len(argv) > 56 and argv[56].strip() else 0.0
# OAR RAKE (argv[57]): the horizontal twin of LIFT — a CONSTANT fore/aft rotation about the oarlock re-centring
# the sweep arc. A source whose oars are modelled raked far aft (the Khalandion: ~50 deg) swings "48 back, nothing
# forward" at ANY sweep, because the arc is symmetric about that modelled rake; rake shifts the whole arc toward
# the bow. Same sign convention as Sweep (bow-direction dependent — flip if it goes the wrong way).
oar_rake = float(argv[57]) if len(argv) > 57 and argv[57].strip() else 0.0
# OAR PIVOT (argv[58]): where the oarlock sits ALONG each oar, as a percentage of its inboard->outboard extent.
# 0 = at the handle (the whole oar swings), 100 = at the blade. 30 was the hardcoded value through the whole
# build; the dial exists because the fulcrum position changes how much oar shows outboard and how the stroke arcs.
oar_pivot = min(95.0, max(0.0, float(argv[58]))) if len(argv) > 58 and argv[58].strip() else 30.0
# OAR LENGTH (argv[59]): stretch each oar along its own fitted axis ABOUT THE OARLOCK, percent of the modelled
# length (100 = untouched). The pivot stays planted at the hull; the blade reaches further out and down. Pure
# axial scale — blade width and pole thickness are untouched.
oar_length = min(300.0, max(25.0, float(argv[59]))) if len(argv) > 59 and argv[59].strip() else 100.0
recoil_bone = None               # set to "RecoilArm" when the split actually happens — the bone the clip ROTATES
recoil_geom = None               # (pivot, axis, bore_dir, slide, R, tube centre) for the arc that fakes the slide
# Residual tilt the arc leaves on the tube. The slide is faked by swinging the barrel on a long arm, so some pitch
# is unavoidable; 3 deg is small enough to read as a straight slide and large enough to keep R finite (a pivot at
# infinity collapses the bone chain through float32 cancellation — the documented 1e9 sentinel bug).
RECOIL_PITCH_DEG = 3.0
deployed_pose = {}               # bone -> quaternion at the END of Deploy: the pose a firing gun must be holding
deployed_world = {}              # bone -> that same lift as a WORLD-space rotation about the bone's head (the breech clearance measures in world space)
gun_bore = None                  # (breech, muzzle) — the full tube, the basis for the recoil fraction
axis_arg = argv[6].upper()
frames = max(2, int(argv[7]))
degrees = float(argv[8])
# tread advance in QUARTER-LINK cells per loop (user speed dial): 4 = one full link (syncs the sprocket),
# 3 = near-syncs the road wheels (their symmetry snap runs them slower), 2 = half speed (strong half-link
# restart grid). Clamped 1..8.
tread_adv_cells = max(1, min(8, int(float(argv[12])))) if len(argv) > 12 and argv[12].strip() else 3
# road-wheel/roller speed multiplier over the automatic belt-continuity speed (user eye-tuning dial).
# At exactly 1.0 speeds snap to each wheel's spoke-symmetry grid (invisible restarts); any other value is
# applied RAW so the dial always visibly responds (restart pops accepted while tuning).
road_speed_mul = max(0.1, min(4.0, float(argv[13]))) if len(argv) > 13 and argv[13].strip() else 1.0
# rear-idler speed multiplier over the user's Spin degrees (x1.0 = exactly the drive sprocket's speed)
idler_speed_mul = max(0.1, min(4.0, float(argv[14]))) if len(argv) > 14 and argv[14].strip() else 1.0
# tread cells PER LINK (the BONES dial): 4 = quarter-link (smoothest wraps, most bones), 2 = half-link,
# 1 = one bone per molded link, 0.5 = one bone per TWO links, 0.25 = one per FOUR (coarsest — for finely
# molded tracks like the Bradley's 0.186 pitch, where even one-per-link is 75 bones a side).
tread_cells_per_link = max(0.25, min(4.0, float(argv[15]))) if len(argv) > 15 and argv[15].strip() else 4.0
# 1 = rig the tread loops STATIC (rigid with the hull, no link bones, no conveyor — the isolation switch:
# wheels still spin, the tracks just don't run). Geometry stays visible.
tracks_static = len(argv) > 16 and argv[16].strip() == "1"
# TREAD MODE (tagged, 2026-11-10): "treadmode=links" = the RIGID-LINK tread beside the hybrid conveyor (absent = the
# conveyor, as before). Learned from the T-62, whose track works in the game: its links are SEPARATE pieces, one bone
# each, travelling a full circuit. Measured on the Jagdpanzer, the conveyor's cells are rigid per VERTEX but the faces
# between two cells are shared (about 2,900 edges per track join two bones; up to 420 stretch over 10% of a link per
# frame) and the 15-frame loop snaps back onto a band that is not perfectly periodic. In links mode the band is CUT
# between links (every face belongs to one link, the boundary edges are split), every link owns a bone (no shuttles),
# and the clip runs one full circuit, so every link ends where it began and nothing snaps.
tread_links = (not tracks_static) and any(a.strip() == "treadmode=links" for a in argv)
# TREAD PACE (tagged, 2026-12-07): "treadpace=wheels" = the rigid links run at the rim speed of the drive wheel at the
# dialed Spin degrees (absent = the speed dial's quarter links per spin cycle, as before). Reported on a T-28 with the
# dial at its top: "the tracks even at highest speed are moving at a snail pace" - the dial counts quarter MOLDED links
# (0.40 a cycle on that tank's 0.202 link) while its sprocket's rim travels 5.2 in the same cycle.
tread_follow_wheels = tread_links and any(a.strip() == "treadpace=wheels" for a in argv)
# LINK COUNT (tagged, 2026-12-25): "treadlinks=<n>" = each track is cut into n rigid links, whatever the band measures
# (absent or 0 = the measured link, as before). A half-track's tracks were smooth bands with the links only PAINTED on:
# nothing to measure ("link pitch: 0.000"), so Rigid links fell back to the carriers, whose band sagged under the road
# wheels mid-loop. The pitch search below also reads lengths of 0.04 .. 0.5 only - a model in metres; that one was 138
# units long. A count has no unit, and it is the number the bone wall counts in. It is the whole argument after strip(),
# one to three digits, as treadmode= is matched whole: anything else is not this argument.
def _tread_link_count(_argv):
    for _a in _argv:
        _t = _a.strip()
        if _t.startswith("treadlinks="):
            _d = _t[len("treadlinks="):]
            if 1 <= len(_d) <= 3 and all(_c in "0123456789" for _c in _d):
                return int(_d)
    return 0
tread_link_count = _tread_link_count(argv) if tread_links else 0
# WHEEL CENTRE (tagged, 2026-11-23): "wheelcentre=area" = each wheel bone sits at its cluster's SURFACE CENTROID across
# the axle instead of the anchor's box centre (absent = the box centre, as before). The H.L. Hunley's three-bladed
# screw, marked Wheel, spun about a point 0.072 off its shaft - more than the hub's radius of 0.067: the box of a
# shape with an ODD number of blades is not centred on its axis (one blade points up, two point down and out). The
# area-weighted centroid of a shape that maps onto itself under a turn about its axle lies ON that axle whatever the
# blade count, and does not depend on how finely the surface is cut into faces (measured on the Hunley: 0.006 off).
# Only the bone's pivot moves: the clustering, the axle direction, the rolling-contact radius and the tread's wheel
# geometry keep reading the box. What reads the BONE follows it: the tread's wrap bones (copies of wheel bones) and the
# spoke-symmetry snap of a ground wheel's or idler's degrees (_wheel_symmetry measures the rim about the bone's head).
# The centroid is per CLUSTER and the clustering is unchanged: a propeller cut into separate blades is one wheel per
# blade (the biggest part anchors, the other blades' boxes lie outside its reach) - fuse it into one part first.
wheel_centre_area = any(a.strip() == "wheelcentre=area" for a in argv)
# WHEEL GROUPING (tagged, 2026-12-14): "wheelgroup=part" = every part marked Wheel is a wheel of its own, on its own bone
# at its own box centre (absent = the parts group by distance, as before). The grouping below takes a part into the
# first hub whose anchor centre lies within 3/4 of the anchor's LARGEST extent - right for a wheel in shards, whose
# largest extent is its diameter. A battering ram's two axles, each fused with both its wheels into one part, are 180
# long and 52 across and stand closer together than 135: both went to ONE bone at the rear axle and the front pair
# orbited it. A reach measured across the axle instead would part a saved recipe's screw, cut lengthwise into two halves
# that must stay one wheel (0.006 across, their centres 0.0056 apart), so which parts are one wheel is a choice the
# Lab's user makes, not a measurement. Such a part is long ALONG its axle, so AUTO (the thinnest extent) reads its axle
# wrong: the axis is forced, and under the tag a forced axle also says what the wheel's DIAMETER is - the part's largest
# extent ACROSS that axle, where it is the largest extent of all otherwise (cl["m"]: the order of the bones, the
# rolling-contact radius, the tread's wheel geometry). Two axles of 180 and 150 with the same 52 wheels turn at the same
# speed; read by their lengths the shorter turned 1.2 times as fast. On AUTO, and without the tag, every part reads as
# before. Rotors keep their own grouping.
wheel_group_part = any(a.strip() == "wheelgroup=part" for a in argv)
# ROLL-BACK (tagged, 2026-12-28, user: "the unit need to move in game backwards and forward again like a real gun"):
# "rollback=<permille>|<frames>" = when the gun fires, the WHOLE carriage rolls back by <permille>/1000 of the tube's
# length and forward again to where it stood, over <frames> frames of the Recoil clip, the wheels on the ground turning by
# the distance. A source animation of a WW1 anti-tank gun rolls its gun back at the shot - 20 units of its 52, the wheels
# half a turn - and leaves it there; here it comes home, as a unit on its tile must. The barrel's recoil (argv[38]) only
# slides the tube on its carriage.
# A bone's own translation does not render in the game (the RecoilArm's reason), so the travel is an ARC as the barrel's
# slide is: a hidden arm bone far below the carriage, turned by distance / radius, carries a second body bone that every
# other bone and the body's own mesh hang from. The whole model tilts by ROLL_PITCH_DEG at the far end of the travel,
# muzzle up. Both numbers are whole: the permille one to four digits, the frames one to three, the whole argument after
# strip() - anything else is not this argument, as treadlinks= is matched. Absent (every recipe before) = no bone, no key.
ROLL_PITCH_DEG = 2.0
def _roll_back_arg(_argv):
    for _a in _argv:
        _t = _a.strip()
        if _t.startswith("rollback="):
            _p = _t[len("rollback="):].split("|")
            if (len(_p) == 2 and 1 <= len(_p[0]) <= 4 and 1 <= len(_p[1]) <= 3
                    and all(_c in "0123456789" for _c in _p[0] + _p[1])):
                return int(_p[0]), int(_p[1])
    return 0, 0
roll_permille, roll_frames = _roll_back_arg(argv)
roll_on = roll_permille > 0 and roll_frames >= 4   # four frames: one back, one forward and a key between them
# THE ROLE'S DOUBLING, SWITCHED OFF (tagged, 2026-12-18, user: "sometimes the sails are already double sided so there
# should be an ability to untick the double sided checkbox so it won't get an extra layer wasting quads and vertices"):
# "saildouble=off" = the Sail canvas ships AS AUTHORED, "rudderdouble=off" = the Rudder parts do. The export's doubling
# leaves such a mesh out - under the global Double-sided switch too, as it leaves the oars, and for the same reason: both
# sides are in the source already, and a second pair of layers costs the vertices again and shimmers. Everything else the
# roles do stays: the Sail bone, the Furl stance and the fold; a rudder's own mesh, kept out of the inside-out fix.
# Absent = doubled, as every recipe before. Flags and banners have no such tag. Rigging riding the Sail bone is a mesh of
# its own and was never under the canvas rule: unchanged (single-sided by its role, doubled by the global switch).
sail_double = not any(a.strip() == "saildouble=off" for a in argv)
rudder_double = not any(a.strip() == "rudderdouble=off" for a in argv)
def _role_doubled(name, groups, sail, rudder, flag_mesh):
    # The join key identifies flags and banners even when a part also marked Sail only has fold-band groups.
    return (not name.startswith("Mesh___rigsail__")
            and (flag_mesh or "Flag" in groups or "Banner" in groups or (sail and "Sail" in groups)
                 or (rudder and name.startswith("Mesh___rud__"))))
# WAVE ROCK (argv[17] amplitude in degrees, argv[18] cycle length in frames; canoe finding 2026-07-31): a slow
# idle sway for FLOATING units. Authored on a dedicated "Hull" bone (child of Root, carrying every part that
# would otherwise skin to Root) so the engine's root anchor stays identity. Rotation-only by construction —
# no keepTranslations needed, and it obeys the bind==frame0 contract (both endpoints are identity).
# Roll about the LONGITUDINAL axis (X, the rig's forward) at the cycle frequency; pitch about Y at DOUBLE the
# frequency and 40% of the amplitude — a figure-8 that reads as riding swells rather than a metronome.
rock_deg = max(0.0, min(45.0, float(argv[17]))) if len(argv) > 17 and argv[17].strip() else 0.0
rock_frames = max(0, int(float(argv[18]))) if len(argv) > 18 and argv[18].strip() else 0
if rock_deg > 0.0 and rock_frames <= 0:
    rock_frames = frames
rock_on = rock_deg > 0.0 and rock_frames >= 2
# Which axis is the hull's LENGTH (= the roll axis; pitch is the other horizontal one). "AUTO" picks the longer
# horizontal extent, which is a boat's length. Not inferable from the wheel Axle-axis knob: that describes a
# wheel's thinness, and a hull has no wheels. Vehicles built here run along X, but a glTF authored Y-up lands
# with its length on Blender's Y (the dug-out canoe) — hence the override.
rock_axis_arg = argv[19].strip().upper() if len(argv) > 19 and argv[19].strip() else "AUTO"
# Heading OFFSET from that base axis, in degrees, about the vertical — for a hull that isn't axis-aligned, or to
# angle the swell so the vessel takes it on the quarter rather than square on the beam. 0 = the base axis exactly.
rock_heading = float(argv[20]) if len(argv) > 20 and argv[20].strip() else 0.0
# The two swings are fully INDEPENDENT (2026-07-31, user request): each has its own amplitude in DEGREES and its
# own whole number of cycles per clip. Ratios/multipliers coupled them and made the result hard to predict — this
# is just two sine waves, stated plainly. Cycle counts are integers so the clip always loops without a pop.
rock_pitch_deg = max(0.0, min(45.0, float(argv[21]))) if len(argv) > 21 and argv[21].strip() else 2.4
rock_pitch_cycles = max(1, int(float(argv[22]))) if len(argv) > 22 and argv[22].strip() else 1
rock_roll_cycles = max(1, int(float(argv[25]))) if len(argv) > 25 and argv[25].strip() else 1
# re-decide now that BOTH amplitudes are known: a pitch-only rock (roll 0) is legitimate
if rock_pitch_deg > 0.0 and rock_frames <= 0:
    rock_frames = frames
rock_on = (rock_deg > 0.0 or rock_pitch_deg > 0.0) and rock_frames >= 2
# PHASE between roll and pitch, degrees. At EQUAL speed (freq 1) this is what keeps the motion two-dimensional:
# in phase (0) the two swings stay in lockstep and the hull just tilts along one fixed diagonal — visually a single
# axis again. At 90 the hull traces an ELLIPSE, both axes moving at the same rate, which is the natural buoy-like
# bob. Frame 0 is then a slightly heeled pose rather than dead level; the loop still closes exactly (t=0 and t=1
# evaluate identically) and the bake's rest-normalize adopts frame 0 as the rest, so the contract still holds.
rock_pitch_phase = float(argv[24]) if len(argv) > 24 and argv[24].strip() else 90.0
# MODEL ORIENTATION (argv[23] "rx,ry,rz" degrees): straighten a source that imports crooked, on its side or
# facing the wrong way. Applied to the DATA before anything measures the model, so every downstream inference
# reads the corrected pose — wheel axle axes, tread side/front detection, and the rock's auto hull-length axis.
# Distinct from the Factory's Rotation knob, which turns the finished bake; this makes the RIG itself straight.
model_rot = [0.0, 0.0, 0.0]
if len(argv) > 23 and argv[23].strip():
    try:
        _mr = [float(v) for v in argv[23].split(",")]
        model_rot = (_mr + [0.0, 0.0, 0.0])[:3]
    except ValueError:
        print("VEHICLE WARN: bad orientation arg '%s' — ignoring" % argv[23])
had_static_tracks = False   # remembers this IS a tracked vehicle even though the tread pipeline is skipped
caterpillar_static_names = []   # the static tread parts, for their reduce tier (CATERPILLAR): track_names is emptied here
if tracks_static and track_names:
    print("VEHICLE tracks STATIC (isolation): %d tread part(s) rigged rigid to Root, no link bones" % len(track_names))
    caterpillar_static_names = list(track_names)
    track_names = []
    had_static_tracks = True
elif caterpillar_reduce > 0.5 and track_names and not tread_links:
    print("VEHICLE CATERPILLAR: the reduce dial (%.0f%%) is not applied to a conveyor tread - its band is re-cut to short edges so it can bend. Pick Rigid links or Static tracks to cut the tread."
          % caterpillar_reduce)

# ---- rigfast mode: the SKM fast path ----
# The source already carries an artist skeleton with full weights (see rig_report) — REUSE it: author the Spin
# action directly on the named source bones and keep skinning/pivots/weapon bones untouched. Per bone, the spin
# axis is the LOCAL basis axis closest to the world axle direction, SIGNED so every wheel turns the same world
# way (artist rigs mirror left/right bones — an unsigned shared channel would counter-rotate one side).
if mode == "rigfast":
    if any(a.startswith("parttx=") for a in argv):
        print("VEHICLE WARN: per-part placement is a mesh-path feature — the source-skeleton fast path spins bones and leaves the meshes as authored; disable the fast path to apply it")
    if oar_names:
        print("VEHICLE ERROR: Oar recovery needs mesh parts; disable the source-skeleton fast path and probe the merged oar meshes")
        sys.exit(1)
    # Review finding 9 (2026-09-07): the fast path spins WHEEL bones only — rotor/tail-rotor lists and wave
    # rock were parsed but silently ignored, so Generate printed RIG DONE and nothing moved. Reject loudly,
    # like the oar guard above; the Vehicle Lab gates the same combinations before ever calling this.
    if rotor_names or tailrotor_names:
        print("VEHICLE ERROR: Rotor / Tail rotor roles are ignored by the source-skeleton fast path — mark the spinning source BONE as Wheel (fast-path bones spin about their own axis), or disable the fast path to rig the mesh parts")
        sys.exit(1)
    if rock_on:
        print("VEHICLE ERROR: Wave rock is not supported on the source-skeleton fast path — disable the fast path to rig the mesh with a rocking hull")
        sys.exit(1)
    if flip_names:
        print("VEHICLE ERROR: Flip (winding surgery) is not supported on the source-skeleton fast path — rigfast exports the source geometry as-is; disable the fast path to flip mesh parts")
        sys.exit(1)
    if twosided_names:
        print("VEHICLE ERROR: Two-sided needs mesh parts — disable the source-skeleton fast path to repair the marked faces")
        sys.exit(1)
    if sail_fold:
        print("VEHICLE ERROR: Fold sail at idle needs the generated Sail fold chain (new bones + band skinning) — the source-skeleton fast path keeps the artist skeleton; disable the fast path or the fold option")
        sys.exit(1)
    def _fast():
        global objs
        arms = [o for o in bpy.context.scene.objects if o.type == 'ARMATURE']
        if not arms:
            print("VEHICLE ERROR: rigfast requested but the source has no armature"); sys.exit(1)
        arm = arms[0]
        objs = mesh_objects()
        ref = {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}.get(axis_arg, Vector((0, 1, 0)))
        arm.animation_data_create()
        act = bpy.data.actions.new("Spin")
        arm.animation_data.action = act
        try:
            if getattr(act, "slots", None):
                arm.animation_data.action_slot = act.slots[0]
        except Exception:
            pass
        bpy.context.scene.frame_start = 0
        bpy.context.scene.frame_end = frames
        spun = {}
        for bn in wheel_names:
            db, pb = arm.data.bones.get(bn), arm.pose.bones.get(bn)
            if db is None or pb is None:
                print("VEHICLE ERROR: spin bone '%s' not found. Bones: %s" % (bn, [b.name for b in arm.data.bones])); sys.exit(1)
            m3 = (arm.matrix_world @ db.matrix_local).to_3x3()
            best_i, best_d = 0, 0.0
            for i in range(3):
                v = Vector((0.0, 0.0, 0.0)); v[i] = 1.0
                d = (m3 @ v).normalized().dot(ref)
                if abs(d) > abs(best_d):
                    best_i, best_d = i, d
            sign = 1.0 if best_d >= 0 else -1.0
            pb.rotation_mode = 'XYZ'
            bpy.context.scene.frame_set(0)
            pb.rotation_euler = (0, 0, 0)
            pb.keyframe_insert("rotation_euler", frame=0)
            eul = [0.0, 0.0, 0.0]; eul[best_i] = math.radians(degrees) * sign
            bpy.context.scene.frame_set(frames)
            pb.rotation_euler = tuple(eul)
            pb.keyframe_insert("rotation_euler", frame=frames)
            spun[bn] = ("+" if sign > 0 else "-") + "XYZ"[best_i]
        try:
            fcs = list(act.fcurves)
        except AttributeError:
            fcs = [fc for layer in act.layers for strip in layer.strips for cb in strip.channelbags for fc in cb.fcurves]
        for fc in fcs:
            for kp in fc.keyframe_points:
                kp.interpolation = 'LINEAR'
        # strip helper objects (empties etc.); a kept child of a removed parent must keep its WORLD transform
        keep = set(objs); keep.add(arm)
        for o in keep:
            if o.parent is not None and o.parent not in keep:
                mw = o.matrix_world.copy(); o.parent = None; o.matrix_world = mw
        for o in list(bpy.data.objects):
            if o not in keep:
                bpy.data.objects.remove(o, do_unlink=True)
        _bone_wall_check(arm)   # rigfast keeps the artist skeleton and exits before the mesh path's final check
        bpy.ops.export_scene.gltf(filepath=out_glb, export_animations=True)
        if preview_fbx:
            bpy.ops.export_scene.fbx(filepath=preview_fbx, add_leaf_bones=False, bake_anim=True, **_embed_previews)
        print("VEHICLE RIG DONE: FAST PATH — %d source bone(s) spun %s on the artist skeleton (%d bones, weights untouched), Spin 0..%d %.0f deg -> %s"
              % (len(wheel_names), spun, len(arm.data.bones), frames, degrees, out_glb))
    _guard(_fast)
    sys.exit(0)

# ---- FLATTEN THE SCENE (2026-09-12, the TOW launcher: horizontal in the probe, 90 deg off after Generate) ----
# The mesh path builds its OWN rig, so source armatures/empties only carry PLACEMENT — and a raw Sketchfab
# glTF parents every mesh under a root that holds the importer's Y-up -> Z-up +90 X. The skinning loop later
# reparents each mesh to the generated armature with a bare `.parent =`, which keeps LOCAL transforms and
# silently discards that root's contribution; the probe preview flattens at export (world kept), which is why
# the mismatch only ever showed after Generate. Every earlier mesh-path model was a flat Workshop split
# (local == world), so the hole stayed invisible. Flatten HERE, once, for BOTH models: bake world transforms
# into every mesh, clear source skinning (its armature goes), and drop the non-mesh helpers — the straighten
# below then applies to every mesh uniformly instead of only parent-less ones.
# A MARKED part is never garbage by definition — any role reference protects it from the artifact purge
# (PR #33 review finding 5: probe lists a real part named Icosphere.003, the user marks it, and Generate
# must not then delete it and hard-exit find()). ignore_names is deliberately absent: Ignore means delete.
_role_marked = set()
for _rl in (wheel_names, turret_names, track_names, caterpillar_static_names, gun_names, rotor_names, tailrotor_names, trail_names,
            muzzle_names, cradle_names, oar_names, sail_names, rigging_names, structure_names, body_names,
            flag_names, rudder_names, preserve_names, flip_names, detail_names, shroud_names, window_names, railing_names,
            chain_names, deck_names, secondaries_names):
    _role_marked.update(_rl)
_role_marked.update(n for n in twosided_names if n not in twosided_unmarked)
for _fo in mesh_objects():
    # the import-time Icosphere purge is conservative (skips skinned ones); on THIS path all skinning is
    # about to be cleared anyway, so a bone-shape placeholder with vertex groups is equally garbage — the
    # TOW drill shipped one as a floating 2 m sphere in the output before this line existed. B_ prefix and
    # the geometry SIGNATURE are both checked (PR #33 review): renamed second-model placeholders must not
    # escape, and a real part that kept the default name must not die.
    if is_icosphere_artifact(_fo) and _fo.name not in _role_marked:
        print("VEHICLE flatten: purged glTF importer bone-shape artifact: %s" % _fo.name)
        bpy.data.objects.remove(_fo, do_unlink=True)
        continue
    _fmw = _fo.matrix_world.copy()
    _fo.vertex_groups.clear()
    for _fm in list(_fo.modifiers):
        _fo.modifiers.remove(_fm)
    _fo.parent = None
    _fo.matrix_world = _fmw
_fhelpers = [o for o in bpy.context.scene.objects
             if o.type != 'MESH' or not o.data.vertices]   # + zero-vert husks (an empty curve after convert_renderables)
for _fo in _fhelpers:
    bpy.data.objects.remove(_fo, do_unlink=True)
if _fhelpers:
    print("VEHICLE flatten: %d non-mesh helper(s) dropped (empties/armatures/lights — placement baked into the meshes)" % len(_fhelpers))
bpy.context.view_layer.update()

objs = mesh_objects()
# PER-SOURCE split, mirroring the probe's rule exactly (PR #33 review P1 + follow-up P2): the old
# `len(objs) == 1` counted merged B_ meshes, and the old `wheel_names or turret_names` gate meant a STATIC
# merge (external repro: Ignore on a probe-split name deleted zero parts, yet Generate reported success)
# rigged unsplit whenever no spinner was marked — while EVERY role list can reference the probe's synthetic
# split names. The rule is now identical to the probe's, unconditionally: split names always match.
for _spfx9 in ("", "B_"):
    _sown9 = [o for o in objs if o.name.startswith("B_") == (_spfx9 == "B_")]
    if len(_sown9) == 1:
        bpy.ops.object.select_all(action='DESELECT')
        bpy.context.view_layer.objects.active = _sown9[0]
        _sown9[0].select_set(True)
        separate_loose(_sown9[0])
        objs = mesh_objects()

apply_part_placements(objs, "rig")   # same point as the probe: after the split, before straightening

# Ignore-marked parts are DELETED from the output — Sketchfab "options" models stack alternative versions of
# the same part (four skirt sets on the Jagdpanzer); rendering them all is z-fighting soup.
if ignore_names:
    _rem = [o for o in objs if o.name in ignore_names]
    objs = [o for o in objs if o.name not in ignore_names]   # filter BEFORE removing — removed objects are dead references
    for _o in _rem:
        bpy.data.objects.remove(_o, do_unlink=True)
    print("VEHICLE ignored: %d part(s) deleted from the output" % len(_rem))

# STRAIGHTEN (before anything measures the model): rotate every parent-less object in world space; the
# transform_apply below then bakes it into the vertex data, so the rig is built on the corrected pose.
if any(abs(v) > 1e-6 for v in model_rot):
    # ORDER: yaw Z first, THEN pitch Y, THEN roll X (Rx@Ry@Rz, world axes). The old Rz@Ry@Rx made pitch/roll
    # act about the model's carried pre-yaw axes — on a model that needs yaw to face the grid (the helicopter's
    # diagonal import), Roll X / Pitch Y then pulled DIAGONALLY. With yaw applied first, pitch and roll always
    # act about the world/screen horizontals on the model as the user currently sees it.
    _orient = (Matrix.Rotation(math.radians(model_rot[0]), 4, 'X') @
               Matrix.Rotation(math.radians(model_rot[1]), 4, 'Y') @
               Matrix.Rotation(math.radians(model_rot[2]), 4, 'Z'))
    for _oo in bpy.context.scene.objects:
        if _oo.parent is None:
            _oo.matrix_world = _orient @ _oo.matrix_world
    bpy.context.view_layer.update()
    print("VEHICLE orientation: straightened by (%.1f, %.1f, %.1f) deg before rigging" % tuple(model_rot))

# clean object transforms so bbox centers/axes are honest model-space.
# transform_apply REFUSES multi-user mesh data (instanced shards are common in game-rip FBX) — make every mesh
# single-user first, or the operator raises and (Blender exiting 0 regardless) the whole rig silently dies.
def _apply_transforms():
    for o in objs:
        if o.data.users > 1:
            o.data = o.data.copy()
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
_guard(_apply_transforms)

def find(name):
    for o in objs:
        if o.name == name:
            return o
    print("VEHICLE ERROR: part '%s' not found. Parts: %s" % (name, [o.name for o in objs])); sys.exit(1)

def find_opt(name):
    """Like find(), but a missing part returns None instead of aborting the run. For the marked-ROLE loops
    (reduce tiers, sail, flag, rudder, oar) that warn and skip a stale name — a re-exported source can rename
    parts out from under a saved recipe, and losing one rope must not kill the whole Generate. The structural
    roles (wheels, tracks, guns) keep the hard-exit find(): a missing wheel IS a broken rig."""
    for o in objs:
        if o.name == name:
            return o
    return None

def axle_axis(s):
    if axis_arg in ("X", "Y", "Z"):
        return {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}[axis_arg]
    # AUTO: a wheel is THIN along its axle -> smallest extent
    return [Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))][min(range(3), key=lambda i: s[i])]

# ---- SOURCE-SIDE reduction tiers: RIGGING/STRUCTURE/BODY (argv[49..54]) + OAR/SAIL (argv[61..62]) ----
# Runs BEFORE the wheel clustering below and the armature build, so cluster/axle inference, bone placement,
# skinning, the winding fix, doubling and the export ALL see the reduced mesh (review round 4: this block used
# to sit after the clustering, so the "clustering reads the slim mesh" contract in the tooltips was false). Two passes per part: LIMITED DISSOLVE first (tube/extruded geometry is massively redundant
# along straight runs — a plain ratio collapse bottomed out at a 68% cut on the Khalandion's ropes because
# thousands of tiny disconnected islands each keep minimum topology), then COLLAPSE toward the dial's target
# measured against the ORIGINAL count, so the percentage means what it says or better. The print carries all
# three numbers so a too-aggressive dial is loud, not silent.
#
# WELD FIRST (2026-09-19, the SS Romanic's hull: "it keeps getting large gaps in the hull — can't you improve the
# reduction to prevent holes?"). A GLB carries a vertex per UV seam and per hard edge, and the importer keeps them
# apart, so a fused hull arrives as a triangle soup: 68,000 of its 73,000 vertices sat on a "boundary". The
# collapse then moved each side of every seam on its own and the seams opened into cracks (and small fittings —
# ventilator cowls — were ground to slivers, each triangle collapsing alone). Every tier but RIGGING now welds
# coincident vertices (1e-5 of the part's size: skins 2 cm apart stay apart) and marks edges over 40° sharp
# before the collapse, and the dial's percentage is of the WELDED count. Measured (holes from the beam, 0.3 m
# cells, hull at 50 %): unreduced 9/108, the old pass 50/99, welded 9/108 — none added; the Teutonic's hull the
# same. RIGGING keeps the soup pass below: welded rope segments bottom out at each island's minimum topology
# (58,000 triangles where the dial asked for 6,000) while the soup collapse thins them to the dial — the "lines
# at game distance" the tier is for. The dissolve is not run on a welded surface: at 5° it joins a hull's
# curvature into long slivers and tore the bow and stern (holes 44/329 at the same dial).
#
# Limited dissolve's face-join is QUADRATIC in coplanar-region size: game rips triangulate big flat panels
# into one huge region, and on the OceanLiner a 23k-vert deckhouse took 39 SECONDS to dissolve while a curvier
# 65k-vert hull took 3s (the whole Generate ran 73s, 71s of it in this one op). Big parts therefore dissolve in
# spatial chunks: BSP-split the faces at the centroid median until every cell holds <= _DISSOLVE_CHUNK_FACES,
# then dissolve only cell-INTERIOR edges/verts, cell by cell — linear cost, same panels flattened. The cell
# seams keep a thin line of extra verts across flat regions; the collapse pass right below eats them whenever
# the dial asks for more. Parts at or under the cap skip the chunking and keep the exact single-call behavior.
_DISSOLVE_CHUNK_FACES = 4000
def _dissolve_limited(_rb, _angle_deg):
    if len(_rb.faces) <= _DISSOLVE_CHUNK_FACES:
        bmesh.ops.dissolve_limit(_rb, angle_limit=math.radians(_angle_deg), use_dissolve_boundaries=False,
                                 verts=list(_rb.verts), edges=list(_rb.edges))
        return
    _cells = [[(_f, _f.calc_center_median()) for _f in _rb.faces]]
    _leaves = []
    while _cells:
        _cell = _cells.pop()
        if len(_cell) <= _DISSOLVE_CHUNK_FACES:
            _leaves.append(_cell); continue
        _spans = [max(_c[_i] for _, _c in _cell) - min(_c[_i] for _, _c in _cell) for _i in range(3)]
        _ax = _spans.index(max(_spans))
        _cell.sort(key=lambda _fc: _fc[1][_ax])
        _mid = len(_cell) // 2
        _cells.append(_cell[:_mid]); _cells.append(_cell[_mid:])
    _fid = {}
    for _li, _leaf in enumerate(_leaves):
        for _f, _ in _leaf:
            _fid[_f] = _li
    # gather every cell's interior edges/verts BEFORE any dissolve runs: each cell's op deletes only elements
    # interior to that cell, so the references collected here for later cells stay valid throughout.
    # IN INDEX ORDER, NOT SET ORDER (2026-10-12): a limited dissolve is greedy over the order it is handed, and a
    # Python set of BMesh elements iterates by object address - a different order in every Blender process. The
    # Bake Tests' Lab goldens recorded three different dissolve counts for the same part in three runs (the
    # Khalandion's Object_12_Part_002: 2252, 2239, 2236 verts dissolved; the Wespe's shroud likewise); six headless
    # runs of this helper alone gave 2254/2258/2249 unsorted and 2261 three times sorted. Indices are refreshed first:
    # a bmesh that went through an earlier op can hold stale ones, and a stale tie would hand the order back to the set.
    _rb.verts.index_update(); _rb.edges.index_update()
    _jobs = []
    for _li, _leaf in enumerate(_leaves):
        _es = set(); _vs = set()
        for _f, _ in _leaf:
            for _e in _f.edges:
                _lf = _e.link_faces
                if len(_lf) == 2 and _fid.get(_lf[0]) == _li and _fid.get(_lf[1]) == _li:
                    _es.add(_e)
            for _v in _f.verts:
                if all(_fid.get(_vf) == _li for _vf in _v.link_faces):
                    _vs.add(_v)
        _jobs.append((sorted(_es, key=lambda _e: _e.index), sorted(_vs, key=lambda _v: _v.index)))
    # run a cell even when it has NO interior edges: a disconnected single-face island (decal/panel shards)
    # has no edge with two linked faces, but its collinear rim verts still dissolve in the VERT phase —
    # skipping those cells left every such island at full density (review P2, reproduced: 4,100 lone
    # rectangles kept all 24,600 verts where the global call cut to 16,400).
    for _es, _vs in _jobs:
        if _es or _vs:
            bmesh.ops.dissolve_limit(_rb, angle_limit=math.radians(_angle_deg), use_dissolve_boundaries=False,
                                     verts=_vs, edges=_es)

# ---- the ADD pass: a WELD tier at a NEGATIVE dial (2026-12-02, user: "this model was pre optimized and I think they reduced
# vertices too much which especially on the turrets looks awkward ... I would like a method to do the opposite of reduce and set
# a negative value to add vertices that smooth the object"). The Barbaros' gunhouses are domes of eight flat panels, 573 welded
# vertices each. A dial of -50 gives a part up to 50 % more vertices and spends them where they round it most:
#   1. every coincident vertex is welded - across materials too: nothing here slides a vertex over a material border, and a
#      border left open would be rounded from each side apart;
#   2. up to _ADD_PASSES passes split edges at a ROUNDED midpoint until the dial's count is reached. The original vertices never
#      move (a model reduced by somebody else has its vertices ON the surface it was cut from; a scheme that averages them would
#      shrink the part). The midpoint of an edge of a SMOOTH surface lies on the cubic through its two ends that leaves each end
#      inside the surface there: the normal of the vertex's fan of faces, weighted by face area times corner angle - the angle so
#      that the two triangles of a quad count as the one corner they are, the area so that a large flat panel stays flat beside a
#      small rounded one. The midpoint of a HARD edge - folded more than 65 degrees (a hexagonal mast is 60 and is rounded; a
#      box is 90 and is not), an open border, or shared by more than two faces - follows the outline the hard edges draw through
#      its two ends, and a corner of that outline stays a corner;
#   3. a pass takes the edges whose midpoint moves furthest, down to a quarter of its largest move (so the coarsest panels are
#      cut twice before a nearly flat one is cut once), and with each of them the edges that share a vertex with it, down to
#      half the threshold, and theirs in turn: a ring is rounded whole or not at all (a threshold alone left one strip of a
#      dome's lip straight between two rounded ones - a dent - and would round three sides of an eight-sided funnel when the
#      dial has three vertices left). The threshold is the lowest one whose selection still fits what the dial has left; an edge whose midpoint would
#      move less than 1e-4 of the part's size is never cut, so a flat part gains nothing however low the dial.
#      "Down to half" is the first choice, not the only one: on a small regular part it makes one group of the whole part (a
#      clean dome of 33 vertices at -100 got 8 of its 33, an ellipsoid of 41 none). When no such group fits AND a quarter
#      or more of what the dial asked is still unspent, the pass tries again with the neighbours within 25 %, then within
#      10 % - never alone: the edges of one ring differ in the last bit only and still go together. With less than a quarter
#      left the part is left as it is. The narrower groups are a fallback, not the rule: used from the start on the
#      Barbaros' gunhouses at -50, they drew a faint crease along the dome's foot that the first grouping does not.
# The cut is bmesh.ops.subdivide_edges (one cut, the new vertex moved afterwards; UVs and colours are blended at the middle),
# then BEAUTY triangulation. Edges are marked sharp by the same 65 degrees and every face smooth; the file's custom normals are
# dropped - they describe the flat panels. Measured on the Barbaros (2026-12-02, textured renders before/after): the facets
# are gone from the gunhouse at -10 (172 vertices) and it reads as a dome at -25; all 19 parts at -100 take about 14 s of
# Python, and the renders show no tear and no smeared texture.
# PLAIN ARITHMETIC ONLY in _add_angle and _add_plan: + - * / and math.sqrt on Python floats, in a fixed order, no libm call
# whose last bit could differ - BlenderVehicleRig.AddPass repeats them to the bit (docs/Decisions.md: the script and its C# port
# land together), and a vertex that differs in its last bit fails the parity drill.
_ADD_COS = 0.42261826174069944      # cos(65 degrees): an edge folded more than this stays hard
_ADD_TOL = 1e-4                     # of the part's largest extent: a midpoint that moves less is not worth a vertex
_ADD_BAND = 0.25                    # a pass spends only on edges within a quarter of its largest move ...
_ADD_WEAK = (0.5, 0.75, 0.9)        # ... and takes the edges at their ends down to half the threshold with them - or, when
                                    # no such group fits and the pass may relax, down to 75 %, then 90 %
_ADD_PASSES = 8
def _add_angle(s, c):
    """The angle of the vector (c, s), s >= 0, in [0, pi]: a polynomial arctangent (Abramowitz and Stegun 4.4.49; the tests
    hold it within 1e-7 of atan2).
    Not math.atan2: the C# port must reach the same bits, and a weight needs no more."""
    ac = -c if c < 0.0 else c
    if s <= 0.0:
        return 0.0 if c >= 0.0 else 3.141592653589793
    if s <= ac:
        t = s / ac
    else:
        t = ac / s
    z = t * t
    p = 0.0028662257
    p = p * z + -0.0161657367
    p = p * z + 0.0429096138
    p = p * z + -0.0752896400
    p = p * z + 0.1065626393
    p = p * z + -0.1420889944
    p = p * z + 0.1999355085
    p = p * z + -0.3333314528
    p = p * z + 1.0
    a = t * p
    if s > ac:
        a = 1.5707963267948966 - a
    return a if c >= 0.0 else 3.141592653589793 - a
def _add_plan(P, FV, EV, EF, smooth, first, budget, tol, relax=False):
    """One pass of the ADD pass on a mesh of triangles, as plain lists: P the vertices' (x, y, z); FV each face's three
    vertices in corner order; EV each edge's two vertices; EF each edge's faces; smooth each edge's smooth flag
    (read on every pass but the first, which decides it); relax lets the pass group the neighbours more narrowly when its
    first grouping does not fit the budget. Returns (hard, take, mid, need): on the first pass the hard verdict of
    every edge with two faces (None elsewhere), else None; the edges to cut in ascending order; by edge the new vertex;
    and, when there are edges to round but no group of them fits the budget, the size of the smallest group this pass
    could have taken (0 otherwise)."""
    nf = len(FV); ne = len(EV)
    FN = []
    for vs in FV:
        p0 = P[vs[0]]; p1 = P[vs[1]]; p2 = P[vs[2]]
        ax = p1[0] - p0[0]; ay = p1[1] - p0[1]; az = p1[2] - p0[2]
        bx = p2[0] - p0[0]; by = p2[1] - p0[1]; bz = p2[2] - p0[2]
        nx = ay * bz - az * by; ny = az * bx - ax * bz; nz = ax * by - ay * bx
        ln = math.sqrt(nx * nx + ny * ny + nz * nz)
        if ln > 0.0:
            inv = 1.0 / ln
            FN.append((nx * inv, ny * inv, nz * inv))
        else:
            FN.append(None)
    crease = [True] * ne
    hard = [None] * ne if first else None
    for ei in range(ne):
        fs = EF[ei]
        if len(fs) != 2:
            continue
        if first:
            n1 = FN[fs[0]]; n2 = FN[fs[1]]
            crease[ei] = n1 is None or n2 is None or (n1[0] * n2[0] + n1[1] * n2[1] + n1[2] * n2[2]) < _ADD_COS
            hard[ei] = crease[ei]
        else:
            crease[ei] = not smooth[ei]
    # the fans: a vertex's corners joined across its smooth edges; the lowest corner of a fan names it
    parent = list(range(3 * nf))
    def find(x):
        r = x
        while parent[r] != r:
            r = parent[r]
        while parent[x] != r:
            nxt = parent[x]; parent[x] = r; x = nxt
        return r
    def corner(fi, vi):
        vs = FV[fi]
        return 3 * fi + (0 if vs[0] == vi else 1 if vs[1] == vi else 2)
    for ei in range(ne):
        if crease[ei]:
            continue
        f1 = EF[ei][0]; f2 = EF[ei][1]
        for vi in EV[ei]:
            a = find(corner(f1, vi)); b = find(corner(f2, vi))
            if a < b: parent[b] = a
            elif b < a: parent[a] = b
    acc = [None] * (3 * nf)
    for fi in range(nf):
        if FN[fi] is None:
            continue
        vs = FV[fi]
        for k in range(3):
            p0 = P[vs[k]]; p1 = P[vs[(k + 1) % 3]]; p2 = P[vs[(k + 2) % 3]]
            ax = p1[0] - p0[0]; ay = p1[1] - p0[1]; az = p1[2] - p0[2]
            bx = p2[0] - p0[0]; by = p2[1] - p0[1]; bz = p2[2] - p0[2]
            nx = ay * bz - az * by; ny = az * bx - ax * bz; nz = ax * by - ay * bx
            w = _add_angle(math.sqrt(nx * nx + ny * ny + nz * nz), ax * bx + ay * by + az * bz)
            r = find(3 * fi + k)
            o = acc[r]
            if o is None:
                acc[r] = [nx * w, ny * w, nz * w]
            else:
                o[0] += nx * w; o[1] += ny * w; o[2] += nz * w
    def fan_normal(fi, vi):
        o = acc[find(corner(fi, vi))]
        if o is None:
            return None
        ln = math.sqrt(o[0] * o[0] + o[1] * o[1] + o[2] * o[2])
        if not ln > 0.0:
            return None
        inv = 1.0 / ln
        return (o[0] * inv, o[1] * inv, o[2] * inv)
    # the hard edges at each vertex, in edge order (an edge without a face is no outline)
    cre_at = [None] * len(P)
    for ei in range(ne):
        if crease[ei] and EF[ei]:
            for vi in EV[ei]:
                if cre_at[vi] is None: cre_at[vi] = [ei]
                else: cre_at[vi].append(ei)
    def straightness(a, ei, ej):
        # the cosine of the turn at a from edge ej into edge ei: 1 = straight on
        b = EV[ei][1] if EV[ei][0] == a else EV[ei][0]
        c = EV[ej][1] if EV[ej][0] == a else EV[ej][0]
        dx = P[b][0] - P[a][0]; dy = P[b][1] - P[a][1]; dz = P[b][2] - P[a][2]
        ux = P[a][0] - P[c][0]; uy = P[a][1] - P[c][1]; uz = P[a][2] - P[c][2]
        den = math.sqrt(dx * dx + dy * dy + dz * dz) * math.sqrt(ux * ux + uy * uy + uz * uz)
        if not den > 0.0:
            return -2.0
        return (dx * ux + dy * uy + dz * uz) / den
    def partner(a, ei):
        # the hard edge that carries ei on through a: each the other's straightest, and within the hard-edge angle
        lst = cre_at[a]
        best = -1; bs = -2.0
        for ej in lst:
            if ej == ei: continue
            s = straightness(a, ei, ej)
            if s > bs: bs = s; best = ej
        if best < 0 or bs < _ADD_COS:
            return -1
        for ek in lst:
            if ek == best or ek == ei: continue
            s = straightness(a, best, ek)
            if s > bs or (s == bs and ek < ei):
                return -1
        return best
    def crease_tangent(ei, a, b, dx, dy, dz, L):
        ej = partner(a, ei)
        if ej < 0:
            return (dx, dy, dz)
        c = EV[ej][1] if EV[ej][0] == a else EV[ej][0]
        tx = P[b][0] - P[c][0]; ty = P[b][1] - P[c][1]; tz = P[b][2] - P[c][2]
        lt = math.sqrt(tx * tx + ty * ty + tz * tz)
        if not lt > 0.0:
            return (dx, dy, dz)
        k = L / lt
        return (tx * k, ty * k, tz * k)
    def surface_tangent(n, dx, dy, dz, L):
        if n is None:
            return (dx, dy, dz)
        dn = dx * n[0] + dy * n[1] + dz * n[2]
        tx = dx - n[0] * dn; ty = dy - n[1] * dn; tz = dz - n[2] * dn
        lt = math.sqrt(tx * tx + ty * ty + tz * tz)
        if not lt > 1e-6 * L:
            return (dx, dy, dz)
        k = L / lt
        return (tx * k, ty * k, tz * k)
    dev = [0.0] * ne; mid = [None] * ne; cand = []
    for ei in range(ne):
        if not EF[ei]:
            continue
        a = EV[ei][0]; b = EV[ei][1]
        dx = P[b][0] - P[a][0]; dy = P[b][1] - P[a][1]; dz = P[b][2] - P[a][2]
        L = math.sqrt(dx * dx + dy * dy + dz * dz)
        if not L > 0.0:
            continue
        if crease[ei]:
            ta = crease_tangent(ei, a, b, dx, dy, dz, L)
            tb = crease_tangent(ei, b, a, -dx, -dy, -dz, L)
            tb = (-tb[0], -tb[1], -tb[2])
        else:
            f1 = EF[ei][0]
            ta = surface_tangent(fan_normal(f1, a), dx, dy, dz, L)
            tb = surface_tangent(fan_normal(f1, b), dx, dy, dz, L)
        ox = (ta[0] - tb[0]) * 0.125; oy = (ta[1] - tb[1]) * 0.125; oz = (ta[2] - tb[2]) * 0.125
        dv = math.sqrt(ox * ox + oy * oy + oz * oz)
        if dv > tol:
            dev[ei] = dv
            mid[ei] = ((P[a][0] + P[b][0]) * 0.5 + ox, (P[a][1] + P[b][1]) * 0.5 + oy, (P[a][2] + P[b][2]) * 0.5 + oz)
            cand.append(ei)
    if not cand:
        return hard, [], mid, 0
    cand.sort(key=lambda ei: (-dev[ei], ei))
    lowest = dev[cand[0]] * _ADD_BAND
    levels = [dev[ei] for ei in cand if dev[ei] >= lowest]
    at = [[] for _ in P]                    # the candidates at each vertex
    for ei in cand:
        at[EV[ei][0]].append(ei); at[EV[ei][1]].append(ei)
    def select(tau, share):
        weak = tau * share
        sel = set(ei for ei in cand if dev[ei] >= tau)
        stack = list(sel)
        while stack:
            ei = stack.pop()
            for vi in EV[ei]:
                for ej in at[vi]:
                    if ej not in sel and dev[ej] >= weak:
                        sel.add(ej); stack.append(ej)
        return sel
    best = None
    for share in (_ADD_WEAK if relax else _ADD_WEAK[:1]):
        lo = 0; hi = len(levels) - 1
        while lo <= hi:                     # the lowest threshold whose selection still fits the budget
            m = (lo + hi) // 2
            sel = select(levels[m], share)
            if len(sel) <= budget:
                best = sel; lo = m + 1
            else:
                hi = m - 1
        if best:
            break
    if not best:                            # the smallest step: the top edge with its narrowest group
        return hard, [], mid, len(select(levels[0], (_ADD_WEAK if relax else _ADD_WEAK[:1])[-1]))
    return hard, sorted(best), mid, 0
def _add_pass(me, first, budget, tol, relax):
    """One pass on a mesh of triangles: the plan, the cut, the new vertices moved, the triangulation. Returns the vertices added
    and, when none were, the size of the smallest step that did not fit (0: nothing to round)."""
    bm = bmesh.new(); bm.from_mesh(me)
    bm.verts.ensure_lookup_table(); bm.edges.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    hard, take, mid, need = _add_plan([(v.co[0], v.co[1], v.co[2]) for v in bm.verts],
                                [[l.vert.index for l in f.loops] for f in bm.faces],
                                [(e.verts[0].index, e.verts[1].index) for e in bm.edges], [[f.index for f in e.link_faces] for e in bm.edges],
                                [e.smooth for e in bm.edges], first, budget, tol, relax)
    if hard is not None:
        for ei, h in enumerate(hard):
            if h is not None:
                bm.edges[ei].smooth = not h
    if take:
        n0 = len(bm.verts)
        # the operator makes its new vertices in EDGE order whatever order it is handed (measured: a shuffled list gave the
        # same order) - take is ascending, so new vertex n0 + i belongs to take[i]
        bmesh.ops.subdivide_edges(bm, edges=[bm.edges[ei] for ei in take], cuts=1, use_grid_fill=True)
        bm.verts.ensure_lookup_table()
        if len(bm.verts) != n0 + len(take):
            raise RuntimeError("add pass: %d new vertices for %d edges" % (len(bm.verts) - n0, len(take)))
        for i, ei in enumerate(take):
            bm.verts[n0 + i].co = mid[ei]
        bm.normal_update()              # the triangulation projects an n-gon along its normal: the moved vertices' one
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
    if take or hard is not None:
        bm.to_mesh(me)
    bm.free()
    return len(take), need
# Track coincident faces through the weld so an unrelated face collapsing cannot trigger the warning.
def _coincident_faces(faces):
    first_faces = {}
    coincident = set()
    for face in faces:
        key = frozenset(tuple(v.co) for v in face.verts)
        if key in first_faces:
            coincident.add(first_faces[key])
            coincident.add(face)
        else:
            first_faces[key] = face
    return coincident

def _track_coincident_faces(bm):
    # Adding a face layer can invalidate Python references to faces, so create it before collecting them.
    # Welded faces keep their custom data when rebuilt. Remove the temporary layer before writing the mesh.
    layer = bm.faces.layers.int.new("haf_weld_face")
    faces = _coincident_faces(bm.faces)
    for index, face in enumerate(faces, 1):
        face[layer] = index
    return layer, len(faces)

def _removed_coincident_faces(bm, tracked):
    layer, count = tracked
    if layer is None:
        return 0
    remaining = {face[layer] for face in bm.faces if face[layer]}
    bm.faces.layers.int.remove(layer)
    return count - len(remaining)

def _add_vertices(o, pct, watch_weld):
    """Return welded count, final count, target, smallest unmet rounding step, and removed coincident faces."""
    me = o.data
    dim = max(o.dimensions) or 1.0
    if "custom_normal" in me.attributes:    # the file's normals describe the flat panels: gone before anything is welded
        me.attributes.remove(me.attributes["custom_normal"])
    bm = bmesh.new(); bm.from_mesh(me)
    tracked = _track_coincident_faces(bm) if watch_weld else (None, 0)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=dim * 1e-5)
    lost = _removed_coincident_faces(bm, tracked)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bm.to_mesh(me); bm.free()
    v0 = len(me.vertices)
    target = int(v0 * (1.0 - pct / 100.0))
    first = True; need = 0
    for _ in range(_ADD_PASSES):
        if not first and len(me.vertices) >= target:
            break
        # the first pass always runs: it marks the hard edges, and every face is smooth below - a part too small for
        # its dial to add one vertex (target == v0) must still keep its edges hard
        left = max(0, target - len(me.vertices))
        added, need = _add_pass(me, first, left, dim * _ADD_TOL, 4 * left >= target - v0)   # relax while a quarter of the dial is unspent
        first = False
        if added == 0:
            break
    for p in me.polygons:
        p.use_smooth = True
    return v0, len(me.vertices), target, (need if len(me.vertices) == v0 else 0), lost
def _add_dial_for(v0, need):
    """The first whole dial (1..100, to be read as negative) whose target leaves room for `need` more vertices than v0 - by
    the tier's own target formula - or 0 when even -100, the dial's end, does not."""
    for p in range(1, 101):
        if int(v0 * (1.0 - (-p) / 100.0)) - v0 >= need:
            return p
    return 0
_lap("prep")
# BATCHED DECIMATE (2026-09-13, the RMS Teutonic — 1,435 BODY shards, reduce 67s of a 76s Generate):
# per-part `bpy.ops.object.modifier_apply` is a full operator round-trip PLUS a depsgraph sync against the
# whole scene, EVERY part — ~45 ms x 1,435. The ops calls are gone from the loop entirely: each over-target
# part just GETS its DECIMATE modifier (plain API, no sync), and after the per-part pass ONE depsgraph
# evaluation applies them all in a single parallel C pass; the evaluated meshes are copied back with
# `meshes.new_from_object(preserve_all_data_layers=True)` (UVs and materials survive — the atlas depends on
# them). Same modifier, same ratio, same result as modifier_apply — measured identical counts, minus the 67s.
_by_name = {}
for _o in objs:
    _by_name.setdefault(_o.name, _o)   # first wins, matching find_opt's linear-scan order
for _rlabel, _rnames, _rpct in (("DEFAULT", default_names, default_reduce), ("RIGGING", rigging_names, rigging_reduce), ("SHROUD", shroud_names, shroud_reduce), ("RAILING", railing_names, railing_reduce), ("CHAIN", chain_names, chain_reduce), ("STRUCTURE", structure_names, structure_reduce), ("BODY", body_names, body_reduce), ("DECK", deck_names, deck_reduce), ("OAR", oar_names, oar_reduce), ("SAIL", sail_names, sail_reduce), ("RUDDER", rudder_names, rudder_reduce), ("WHEEL", wheel_names, wheel_reduce), ("CATERPILLAR", caterpillar_static_names, caterpillar_reduce), ("TURRET", turret_names, turret_reduce), ("GUN", gun_names, gun_reduce), ("SECONDARIES", secondaries_names, secondaries_reduce), ("WINDOW", window_names, window_reduce), ("FLIP", flip_names, flip_reduce), ("PRESERVE", preserve_names, preserve_reduce), ("DETAIL", detail_names, detail_reduce)):
    _weld = _rlabel not in ("RIGGING", "SHROUD", "RAILING", "CHAIN")   # all four are rope/post/link soup: no weld, dissolve + collapse on the raw mesh
    _add = _weld and _rpct < -0.5   # a negative dial on a weld tier: the ADD pass above (the rope tiers' dials stop at 0)
    if not _rnames or (_rpct <= 0.5 and not _add):
        continue
    try:
        bpy.ops.object.mode_set(mode='OBJECT')
    except Exception:
        pass
    _weld_watch = (_rlabel == "SAIL" and not sail_double) or (_rlabel == "RUDDER" and not rudder_double)
    _weld_lost = {}
    _rr_v0 = 0; _rr_v1 = 0; _rr_n = 0
    _rows = []      # (obj_or_None, v0, vmid, target, final_v1_or_None) — printed after the batch, in marking order
    _needs = []     # an ADD tier: per row, the smallest step a part's dial was too small for (0: it added, or had nothing to round)
    for _rn in _rnames:
        _ro2 = _by_name.get(_rn)
        if _ro2 is None:
            print("VEHICLE WARN: %s part '%s' not found — skipped" % (_rlabel.lower(), _rn)); continue
        _vraw = len(_ro2.data.vertices)
        if _add:
            _v0, _v1, _target, _need, _lost = _add_vertices(_ro2, _rpct, _weld_watch)
            if _lost:
                _weld_lost[_rn] = _weld_lost.get(_rn, 0) + _lost
            _rows.append((None, _v0, _v1, _target, _v1, _vraw, _weld)); _needs.append(_need); continue
        _rb = bmesh.new(); _rb.from_mesh(_ro2.data)
        if _weld:
            _dim = max(_ro2.dimensions) or 1.0
            _tracked = _track_coincident_faces(_rb) if _weld_watch else (None, 0)
            # Weld WITHIN each material only. A ripped hull paints its plating, boot-topping stripe and portholes as
            # per-face materials with point UVs; a weld across a material border lets the collapse slide a vertex
            # from a black plate into the gold stripe for free (the surface is flat there, the quadric sees no
            # error) and the stripe smeared over the whole side. A border left as a mesh boundary gets the
            # decimate's boundary quadric instead and stays on its line. A vertex the source already shares
            # across materials is left as it is. Measured on the Romanic hull at 65 %: texture identical to the
            # source, beam holes 109 vs 108 unreduced; the all-position weld gave the smear (PR #64 follow-up).
            _bym = {}
            for _v in _rb.verts:
                _ls = _v.link_loops
                if not _ls:
                    continue
                _m0 = _ls[0].face.material_index
                if all(_l.face.material_index == _m0 for _l in _ls[1:]):
                    _bym.setdefault(_m0, []).append(_v)
            for _vs in _bym.values():
                bmesh.ops.remove_doubles(_rb, verts=_vs, dist=_dim * 1e-5)
            _lost = _removed_coincident_faces(_rb, _tracked)
            if _lost:
                _weld_lost[_rn] = _weld_lost.get(_rn, 0) + _lost
            for _e in _rb.edges:   # hard edges survive the weld as sharp edges: the export splits normals there again
                if len(_e.link_faces) == 2:
                    _fa = _e.calc_face_angle(None)
                    if _fa is not None and _fa > math.radians(40.0):
                        _e.smooth = False
        else:
            _dissolve_limited(_rb, 5.0)
        # TRIANGULATE immediately: the dissolve leaves long, often non-planar/concave n-gons, and Unity's FBX
        # importer DISCARDS self-intersecting polygons on import (a wall of warnings + holes in the preview).
        # Blender's ear-clipping handles these fine; no n-gon ever reaches an exporter. Adds no vertices.
        bmesh.ops.triangulate(_rb, faces=list(_rb.faces))
        _rb.to_mesh(_ro2.data); _rb.free()
        if _weld:
            for _p in _ro2.data.polygons:
                _p.use_smooth = True   # smooth across the welded seams, hard at the sharp edges marked above
        _vmid = len(_ro2.data.vertices)
        _v0 = _vmid if _weld else _vraw   # the dial's base: real vertices once welded, the raw count on the soup pass
        _target = max(8, int(_v0 * (1.0 - _rpct / 100.0)))
        if _vmid > _target:
            _dm2 = _ro2.modifiers.new("HAFReduce", 'DECIMATE')
            _dm2.ratio = max(0.02, float(_target) / float(_vmid))
            _rows.append((_ro2, _v0, _vmid, _target, None, _vraw, _weld))
        else:
            _rows.append((None, _v0, _vmid, _target, _vmid, _vraw, _weld))
    if any(_r[0] is not None for _r in _rows):
        _deps = bpy.context.evaluated_depsgraph_get()   # the ONE evaluation — every pending decimate at once
        for _ri in range(len(_rows)):
            _ro2, _v0, _vmid, _target, _v1, _vraw, _weld = _rows[_ri]
            if _ro2 is None:
                continue
            _ev = _ro2.evaluated_get(_deps)
            _me2 = bpy.data.meshes.new_from_object(_ev, preserve_all_data_layers=True, depsgraph=_deps)
            _old = _ro2.data
            _ro2.data = _me2
            _ro2.modifiers.clear()
            bpy.data.meshes.remove(_old)
            _rows[_ri] = (_ro2, _v0, _vmid, _target, len(_me2.vertices), _vraw, _weld)
    _rnames_ok = [n for n in _rnames if _by_name.get(n) is not None]
    for _ri, ((_ro2, _v0, _vmid, _target, _v1, _vraw, _weld), _rn) in enumerate(zip(_rows, _rnames_ok)):
        _rr_v0 += _v0; _rr_v1 += _v1; _rr_n += 1
        if _add:
            # what happened, in the part's own line: a dial that added nothing says why, and what the next step needs
            if _v1 > _v0:
                _how = "vertices added"
            elif _needs[_ri] > 0:
                _dial = _add_dial_for(_v0, _needs[_ri])
                _how = "none added: the smallest step is %d vertices, %s" % (_needs[_ri], ("a dial of -%d%%" % _dial) if _dial else "more than the dial's -100% gives")
            else:
                _how = "none added: nothing to round"
            print("VEHICLE %s '%s': %d -> %d verts (welded from %d raw; dial %.0f%% = target %d; %s)"
                  % (_rlabel, _rn, _v0, _v1, _vraw, _rpct, _target, _how))
        elif _weld:
            print("VEHICLE %s '%s': %d -> %d verts (welded from %d raw; dial %.0f%% = target %d)"
                  % (_rlabel, _rn, _v0, _v1, _vraw, _rpct, _target))
        else:
            print("VEHICLE %s '%s': %d -> %d verts (dissolve pass: %d; dial %.0f%% = target %d)"
                  % (_rlabel, _rn, _v0, _v1, _vmid, _rpct, _target))
    if _rr_n and _add:
        print("VEHICLE %s: %d part(s) smoothed, %d -> %d verts total (%.0f%% added)"
              % (_rlabel, _rr_n, _rr_v0, _rr_v1, 100.0 * (float(_rr_v1) / max(1, _rr_v0) - 1.0)))
    elif _rr_n:
        print("VEHICLE %s: %d part(s) reduced, %d -> %d verts total (%.0f%% cut)"
              % (_rlabel, _rr_n, _rr_v0, _rr_v1, 100.0 * (1.0 - float(_rr_v1) / max(1, _rr_v0))))
    for _wn in dict.fromkeys(_rnames_ok) if _weld_lost else ():
        _lost = _weld_lost.get(_wn, 0)
        if not _lost:
            continue
        _tag = "saildouble=off" if _rlabel == "SAIL" else "rudderdouble=off"
        print(f"VEHICLE *** WARNING: {_rlabel} '{_wn}': the reduce dial's weld removed {_lost} face(s) that lay exactly on another face. "
              f"If those faces formed a back side, it may be missing. The {_rlabel.capitalize()} row's 2-sided box is unticked ({_tag}). "
              "Check both sides of the part after Generate. To avoid a missing back side, tick the box, or set the dial to 0.")
_lap("reduce")

# ---- wheel clustering ----
# A wheel is usually MANY shards (tire, rim, spokes, bolts...). Bones must NOT be per-shard: a spoke spinning
# about its own bbox center pinwheels in place and the wheel shreds. Cluster the wheel parts by proximity —
# the BIGGEST part of each cluster (the tire) anchors the hub: its bbox center is the axle point, its
# thinnest extent the axle direction — and every member shard skins to that ONE bone, so spokes revolve
# around the hub like spokes. (Off-center shards are safe to mark Wheel because of this.)
wheel_info = []
_wg_across = [i for i in range(3) if "XYZ"[i] != axis_arg] if (wheel_group_part and axis_arg in ("X", "Y", "Z")) else None
for wn in wheel_names:
    c, s = world_bbox(find(wn))
    # the wheel's diameter: its largest extent - under wheelgroup=part with a forced axle, its largest extent ACROSS that axle
    wheel_info.append((max(s) if _wg_across is None else max(s[_i] for _i in _wg_across), c, s, wn))
wheel_info.sort(key=lambda t: -t[0])   # biggest first, so anchors are tires, not bolts
clusters = []
for m, c, s, wn in wheel_info:
    home = None
    if wheel_group_part:   # wheelgroup=part: no part joins another's hub (a name listed twice is still one part, one wheel)
        for cl in clusters:
            if cl["names"][0] == wn:
                home = cl; break
    else:
        for cl in clusters:
            if (c - cl["c"]).length <= 0.75 * cl["m"]:   # within 3/4 of the anchor's diameter = same hub
                home = cl; break
    if home is None:
        clusters.append({"m": m, "c": c, "s": s, "names": [wn]})
    else:
        home["names"].append(wn)
if wheel_group_part and clusters:
    print("VEHICLE wheel grouping: every part its own wheel - %d wheel(s)" % len(clusters))
# a wheel made of Secondary wheel parts alone carries no tread (see secwheels= above); one shard of another role in its
# cluster keeps it a tread's wheel
if secwheel_names:
    _sw_set = set(secwheel_names)
    for cl in clusters:
        cl["offtrack"] = all(n in _sw_set for n in cl["names"])
    print("VEHICLE secondary wheels: %d of %d wheel(s) spin but carry no tread: %s"
          % (sum(1 for cl in clusters if cl["offtrack"]), len(clusters), ", ".join(cl["names"][0] for cl in clusters if cl["offtrack"])))

# ROTOR / TAIL ROTOR: each group fuses to ONE hub bone at its COMBINED-bbox centre (the mast), NOT by proximity —
# a rotor's blades are far apart but must revolve as one disc. Axle = the group's thinnest combined extent, which is
# the vertical mast for a flat main rotor and the lateral axis for a tail-rotor disc (so AUTO axle is correct for both).
def _pca_min_axis(pts):
    # the smallest-variance direction of a point cloud = a flat disc's NORMAL (or a cylinder's axis). numpy required.
    import numpy as np
    P = np.array([[p[0], p[1], p[2]] for p in pts], dtype=float); P = P - P.mean(0)
    _, vec = np.linalg.eigh(np.cov(P.T))
    return Vector((float(vec[0, 0]), float(vec[1, 0]), float(vec[2, 0]))).normalized()
for grp, is_tail in ((rotor_names, False), (tailrotor_names, True)):
    if not grp:
        continue
    boxes = [world_bbox(find(n)) for n in grp]
    centers = [c for c, s in boxes]
    mean = sum(centers, Vector((0, 0, 0))) / len(centers)
    override = tail_axis_arg if is_tail else axis_arg
    if is_tail:
        # TAIL: PIVOT = the fan blades' centroid (the fan centre — user-confirmed correct). AXLE (user's hint): the fan
        # spins about the boom, ALIGNED WITH THE CENTRE OF THE HELICOPTER — so aim the axle from the fan centre straight
        # at the whole model's centre (the body). Robust and unambiguous; no noisy plane-fit on the boxy blades.
        hub_c = mean
        # The duct RING around the fan lies in the vertical plane running ALONG the boom; the spin axis is 90° to that
        # ring (user's correction — "toward the centre" pointed the axle ALONG the boom, parallel to the ring, exactly
        # 90° off). So: boom direction (fan centre -> body centre), flattened to horizontal, rotated 90° about vertical.
        model_c = sum((world_bbox(o)[0] for o in objs), Vector((0, 0, 0))) / max(1, len(objs))
        _d = model_c - mean
        _dxy = Vector((_d.x, _d.y, 0.0))
        auto_axle = Vector((0, 0, 1)).cross(_dxy).normalized() if _dxy.length > 1e-6 else Vector((0, 1, 0))
        axle_src = "90 deg to the boom ring (lateral)"
    else:
        # MAIN: the hub (Cylinder09) is a clean disc, so use ITS pole-to-pole axis: PIVOT = hub centre, AXLE = the hub
        # cylinder's own symmetry axis from its vertices (tilts with the mast if it's "Earth-tilted").
        hub_name = min(grp, key=lambda n: (world_bbox(find(n))[0] - mean).length)
        hub_obj = find(hub_name)
        hub_c = world_bbox(hub_obj)[0]
        try:
            auto_axle = _pca_min_axis([hub_obj.matrix_world @ v.co for v in hub_obj.data.vertices])
            axle_src = "hub pole-to-pole"
        except Exception:
            var = [sum((c[i] - mean[i]) ** 2 for c in centers) for i in range(3)]
            auto_axle = [Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))][min(range(3), key=lambda i: var[i])]
            axle_src = "least-spread (numpy missing)"
    if override in ("X", "Y", "Z"):
        axle = {"X": Vector((1, 0, 0)), "Y": Vector((0, 1, 0)), "Z": Vector((0, 0, 1))}[override]
        axle_src = "forced " + override
    else:
        axle = auto_axle
    # TAIL TRIM: user-dialled yaw (about vertical) then pitch (about the horizontal axis perpendicular to the axle),
    # rotating the axle itself. Lets the last few degrees be set by eye when the heuristic is close but not exact.
    if is_tail and (abs(tail_yaw_adj) > 1e-6 or abs(tail_pitch_adj) > 1e-6):
        axle = axle.copy()
        axle.rotate(Quaternion(Vector((0.0, 0.0, 1.0)), math.radians(tail_yaw_adj)))
        _pax = Vector((0.0, 0.0, 1.0)).cross(axle)
        if _pax.length > 1e-6:
            axle.rotate(Quaternion(_pax.normalized(), math.radians(tail_pitch_adj)))
        axle.normalize()
        axle_src += " + trim yaw %.1f pitch %.1f" % (tail_yaw_adj, tail_pitch_adj)
    mn = Vector(tuple(min(c[i] - s[i] / 2 for c, s in boxes) for i in range(3)))
    mx = Vector(tuple(max(c[i] + s[i] / 2 for c, s in boxes) for i in range(3)))
    gs = mx - mn
    clusters.append({"m": max(gs), "c": hub_c, "s": gs, "axle": axle, "names": list(grp), "is_rotor": True, "is_tail": is_tail})
    print("VEHICLE %s rotor: %d part(s), pivot (%.2f,%.2f,%.2f), axle (%.3f,%.3f,%.3f) [%s]"
          % ("tail" if is_tail else "main", len(grp), hub_c.x, hub_c.y, hub_c.z, axle.x, axle.y, axle.z, axle_src))
    print("VEHICLE rotor hub: %d part(s) -> bone at hub (%.2f,%.2f,%.2f), axle=%s (least-spread of centres)" % (len(grp), hub_c.x, hub_c.y, hub_c.z, tuple(axle)))

def _area_centroid(names):
    # The area-weighted centroid of the named parts' surfaces in world space, as three Python floats; None when the
    # surface has no area (or a non-finite one). Use Blender's loop triangles, as the exporter does, so concave faces
    # count only the area inside their boundary. The C# port uses the same tessellation and double sums.
    _sa = 0.0; _sx = 0.0; _sy = 0.0; _sz = 0.0
    _seen = set()
    for _n in names:
        if _n in _seen:     # a part listed twice is ONE surface (review 2026-11-23: it weighed double and moved the pivot)
            continue
        _seen.add(_n)
        _o = find(_n)
        _mw = _o.matrix_world
        _pts = [_mw @ _v.co for _v in _o.data.vertices]
        _o.data.calc_loop_triangles()
        for _tri in _o.data.loop_triangles:
            _ia, _ib, _ic = _tri.vertices
            _a, _b, _c = _pts[_ia], _pts[_ib], _pts[_ic]
            _ax, _ay, _az = _a.x, _a.y, _a.z
            _bx, _by, _bz = _b.x, _b.y, _b.z
            _cx, _cy, _cz = _c.x, _c.y, _c.z
            _ux = _bx - _ax; _uy = _by - _ay; _uz = _bz - _az
            _vx = _cx - _ax; _vy = _cy - _ay; _vz = _cz - _az
            _nx = _uy * _vz - _uz * _vy
            _ny = _uz * _vx - _ux * _vz
            _nz = _ux * _vy - _uy * _vx
            _w = math.sqrt(_nx * _nx + _ny * _ny + _nz * _nz)   # twice the triangle's area: the factor cancels
            _sa = _sa + _w
            _sx = _sx + _w * (_ax + _bx + _cx)
            _sy = _sy + _w * (_ay + _by + _cy)
            _sz = _sz + _w * (_az + _bz + _cz)
    if not (_sa > 0.0) or math.isinf(_sa):
        return None
    return (_sx / (3.0 * _sa), _sy / (3.0 * _sa), _sz / (3.0 * _sa))

# armature: Root at origin + ONE bone per wheel cluster (tail along the axle => local Y IS the axle) + Turret
arm_data = bpy.data.armatures.new("VehicleRig")
arm = bpy.data.objects.new("VehicleRig", arm_data)
bpy.context.scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb_root = arm_data.edit_bones.new("Root")
eb_root.head = (0, 0, 0); eb_root.tail = (0, 0.25, 0)
# WAVE ROCK: everything that would hang off Root hangs off Hull instead, and Hull carries the sway — so the
# whole vessel (body, wheels, turret, gun, tracks) rocks as one rigid unit while Root stays identity.
# Named to sort AFTER Root alphabetically (Amplitude needs parents-first ordering).
if rock_on:
    eb_hull = arm_data.edit_bones.new("RootHull")
    eb_hull.head = (0, 0, 0); eb_hull.tail = (0, 0.2, 0)
    eb_hull.parent = eb_root
    eb_body = eb_hull
    body_bone = "RootHull"
else:
    eb_body = eb_root
    body_bone = "Root"
bone_of = {}
wheel_axes = {}
cluster_bones = []
for i, cl in enumerate(clusters):
    ax = cl["axle"] if "axle" in cl else axle_axis(cl["s"])   # rotors carry a precomputed disc-normal axle; wheels infer it
    eb = arm_data.edit_bones.new("Wheel_%02d" % i)
    eb.head = cl["c"]
    if cl.get("is_rotor") and cl.get("is_tail"):
        # TAIL FAN (donor-clip contract, [DonorAxis]-measured 2026-08-04): the donor's tail channel spins about
        # LOCAL X, so orient this bone's frame with X = the fan's (canted) axle: bone direction (local Y) = the
        # in-disc direction closest to world-up, roll set so Z completes the right-handed frame (X = Y x Z = axle).
        # The plugin's rebase preserves LEAF rest orientations (ancestors flatten to identity), so this frame
        # survives into the game and CONJUGATES the donor's X-spin into the fan's real ring.
        _ax = ax.normalized()
        _yb = Vector((0, 0, 1)) - _ax * _ax.z
        if _yb.length < 1e-3:
            _yb = Vector((0, 1, 0)) - _ax * _ax.y
        _yb.normalize()
        _zb = _ax.cross(_yb).normalized()
        eb.tail = cl["c"] + _yb * max(0.05, max(cl["s"]) * 0.25)
        eb.align_roll(_zb)
    else:
        # wheels AND the MAIN rotor: tail along the axle => local Y IS the axle. The donor's main-rotor channel
        # spins about LOCAL Y ([DonorAxis]), so with the leaf rest preserved the spin lands on the mast axis even
        # when the mast is not perfectly vertical — the lean wobble dies at the source.
        # MAIN-ROTOR SIGN: the donor's Y-spin renders CLOCKWISE from above on a +axle bone; real (American)
        # helicopters turn COUNTER-clockwise, so the main-rotor bone takes the NEGATED axle — flips the donor
        # spin (and the own-clip spin with it). Statics unaffected (binds compensate). Wheels keep +axle.
        _dirn = -1.0 if cl.get("is_rotor") else 1.0
        _wpiv = cl["c"]
        if wheel_centre_area and not cl.get("is_rotor"):
            # WHEEL CENTRE = area: the pivot leaves the box centre for the cluster's surface centroid, ACROSS the axle
            # only - along the axle the box centre stays (a turn about the axle does not care where on it the bone sits).
            _wac = _area_centroid(cl["names"])
            if _wac is None:
                # "*** WARNING": the shape the Lab's status box surfaces - a setting that silently did nothing is the line to read
                print("VEHICLE *** WARNING: wheel centre: Wheel_%02d has no surface area - the box centre kept" % i)
            else:
                _wpiv = Vector(tuple(cl["c"][_k] if ax[_k] != 0.0 else _wac[_k] for _k in range(3)))
                print("VEHICLE wheel centre: Wheel_%02d at its surface centroid (%.3f,%.3f,%.3f), %.3f from the box centre"
                      % (i, _wpiv.x, _wpiv.y, _wpiv.z, (_wpiv - cl["c"]).length))
                eb.head = _wpiv
        eb.tail = _wpiv + ax * _dirn * max(0.05, max(cl["s"]) * 0.25)
    eb.parent = eb_body
    cluster_bones.append(eb.name)
    wheel_axes[eb.name] = tuple(ax)
    for wn in cl["names"]:
        bone_of[wn] = eb.name
# ONE Turret bone shared by every turret part (dome plates, gun shield, barrel...) so the whole assembly is a
# single unit — for future rotation and as the muzzle-socket anchor — placed at the parts' combined bbox center.
def _combined_bbox(names):
    boxes = [world_bbox(find(n)) for n in names]
    mn = Vector(tuple(min(c[i] - s[i] / 2 for c, s in boxes) for i in range(3)))
    mx = Vector(tuple(max(c[i] + s[i] / 2 for c, s in boxes) for i in range(3)))
    return (mn + mx) / 2.0, mx - mn
eb_turret = None
if turret_names:
    tc, ts = _combined_bbox(turret_names)
    eb = arm_data.edit_bones.new("Turret")
    eb.head = tc
    eb.tail = tc + Vector((0, 0, max(0.05, max(ts) * 0.25)))
    eb.parent = eb_body
    eb_turret = eb
    for tn in turret_names:
        bone_of[tn] = "Turret"

# ONE Gun bone for the whole gun assembly (barrel, mantlet, mount) — the natural muzzleBone/socket anchor.
# Parented to the Turret when there is one (the gun must ride the aiming turret); casemate guns (Jagdpanzer)
# hang off Root.
if gun_names or muzzle_names or cradle_names:
    # THE TUBE vs THE WHOLE ASSEMBLY. Everything here welds to the one Gun bone, because everything here elevates
    # together about the trunnions — but the breech→muzzle span `gun_pivot` slides along is a property of the TUBE
    # alone. A cradle stops well short of the muzzle (26 units short on the M114), so folding it into the span would
    # shrink it and make the fraction lie about where along the barrel the trunnion sits.
    tube_names = gun_names + [m for m in muzzle_names if m not in gun_names]        # barrel + its brake
    gun_names = tube_names + [c for c in cradle_names if c not in tube_names]       # ...+ the cradle: one bone
    gc, gs = _combined_bbox(gun_names)
    # GUN PIVOT (2026-08-22): the runtime elevation (gunElevMax) rotates this bone about ITS OWN ORIGIN, so where
    # the head sits IS the trunnion. At the middle the tube see-saws and the breech swings down through the
    # carriage (measured on the M114: 76-unit tube, breech 38 units behind the centre, ~16 units of dip at 25°).
    # `gun_pivot` slides the head along the TUBE's breech->muzzle span: 0 = the breech end, 1 = the muzzle,
    # 0.5 = halfway along the tube.
    # The M114's trunnion measures ~0.4. Only the head moves; the tail stays as it was, so a rig that already
    # dials muzzleOffset/socketBones against this bone keeps its frame.
    _gpts = []
    for _gn2 in (tube_names or gun_names):        # span from the TUBE; fall back if only a cradle was marked
        _go = find(_gn2)
        if _go is not None:
            _gpts += [_go.matrix_world @ _v.co for _v in _go.data.vertices]
    if len(_gpts) >= 4:
        _gmn = Vector(tuple(min(p[i] for p in _gpts) for i in range(3)))
        _gmx = Vector(tuple(max(p[i] for p in _gpts) for i in range(3)))
        _glong = max(range(3), key=lambda i: _gmx[i] - _gmn[i])
        _breech = max(_gpts, key=lambda p: p[_glong])     # the assembly's two ends along its own length
        _muzzle = min(_gpts, key=lambda p: p[_glong])
        # which end is the BREECH? the one nearer the carriage — a barrel points away from its own mount
        if (_muzzle - eb_body.head).length < (_breech - eb_body.head).length:
            _breech, _muzzle = _muzzle, _breech
        # A MARKED BRAKE PINS THE TIP EXACTLY. Without one the muzzle end is the gun bbox's far extreme, which a
        # wide brake or a bracket hanging off the front skews; with one it is the marked geometry's farthest point
        # from the breech — no inference. This is the fire origin, and it is what `gun_pivot` measures against.
        if muzzle_names:
            _mpts = []
            for _mn2 in muzzle_names:
                _mo = find(_mn2)
                if _mo is not None:
                    _mpts += [_mo.matrix_world @ _v.co for _v in _mo.data.vertices]
            if _mpts:
                _muzzle = max(_mpts, key=lambda p: (p - _breech).length)
                print("VEHICLE MUZZLE %d part(s) -> tip=(%.2f, %.2f, %.2f) (welded to the Gun bone: a brake elevates and recoils with the tube)"
                      % (len(muzzle_names), _muzzle.x, _muzzle.y, _muzzle.z))
        # ONE MEANING FOR THE DIAL (2026-09-26, second review of PR #92). This used to skip the slide at exactly 0.5
        # and leave the head at the WHOLE ASSEMBLY's bbox centre — a different point as soon as a cradle hangs behind
        # the tube — so the one value the Animation Lab's pivot preview could not reproduce was the default one. A gun
        # still at 0.5 is an untuned gun by definition; regenerating it moves the trunnion from the assembly's centre
        # to the tube's midpoint, which is what the dial has always claimed 0.5 means at both of its other ends.
        gc = _breech + (_muzzle - _breech) * gun_pivot
        gun_axis = (gc.copy(), _muzzle.copy())            # (trunnion, muzzle tip) — the deploy elevation needs both
        gun_bore = (_breech.copy(), _muzzle.copy())       # the WHOLE tube: what "fraction of tube length" measures
        print("VEHICLE gun pivot %.2f -> head=(%.2f, %.2f, %.2f) (breech (%.2f, %.2f, %.2f) .. muzzle (%.2f, %.2f, %.2f))"
              % (gun_pivot, gc.x, gc.y, gc.z, _breech.x, _breech.y, _breech.z, _muzzle.x, _muzzle.y, _muzzle.z))
        # THE FIRE ORIGIN, gun-bone-local — what HAF's `muzzleOffset` dial wants, in SOURCE units. The Animation
        # Lab's comment describes finding this by iterate-value-then-relaunch; with a brake marked it is measured.
        # Scale it by the bake's `size` before pasting: this is the raw model's scale, not the baked one.
        _off = _muzzle - gc
        print("VEHICLE MUZZLE fire origin (gun-local, SOURCE units — scale by the bake's size): %.3f, %.3f, %.3f"
              % (_off.x, _off.y, _off.z))
        if cradle_names:
            print("VEHICLE CRADLE %d part(s) welded to the Gun bone (elevates with the tube; excluded from the "
                  "breech->muzzle span, and it is what will STAY when the barrel recoils)" % len(cradle_names))
        # THE SPAN, PUBLISHED FOR THE ANIMATION LAB'S PIVOT PREVIEW (2026-09-26, review of PR #92). The editor used
        # to re-derive this from the vertices skinned to the Gun bone, which is a DIFFERENT set and a different rule:
        # the cradle welds to the bone but is deliberately out of the span, a marked brake pins the tip instead of
        # the bbox extreme, with recoil the tube moves to the Barrel bone entirely, and at exactly 0.5 the head stays
        # at the assembly's bbox centre rather than the span's midpoint. So the number the editor advised could not
        # be dialled. It reads this line instead. BONE-LOCAL source units: this rigger's bones rest at identity, so
        # bone-local is world minus the head, which survives the bake up to its uniform scale. `extent` is the whole
        # assembly's span along the same direction - the editor measures that on the baked rig and the ratio IS the
        # bake's scale, so it never has to know it.
        _asm = []
        for _an in gun_names:
            _ao = find(_an)
            if _ao is not None:
                _asm += [_ao.matrix_world @ _v.co for _v in _ao.data.vertices]
        _bl = _breech - gc
        _ml = _muzzle - gc
        if (_ml - _bl).length > 1e-9 and _asm:
            _dn = (_ml - _bl).normalized()
            _pr = [(p - gc).dot(_dn) for p in _asm]
            print("VEHICLE GUNSPAN bone=Gun breech=%.6f,%.6f,%.6f muzzle=%.6f,%.6f,%.6f extent=%.6f"
                  % (_bl.x, _bl.y, _bl.z, _ml.x, _ml.y, _ml.z, max(_pr) - min(_pr)))
    eb = arm_data.edit_bones.new("Gun")
    eb.head = gc
    eb.tail = gc + Vector((0, 0, max(0.05, max(gs) * 0.25)))
    eb.parent = eb_turret if eb_turret is not None else eb_body
    eb_gun = eb
    for gn in gun_names:
        bone_of[gn] = "Gun"
    # THE BARREL SPLITS OFF — but only when recoil is asked for. Elevation wants tube and cradle on ONE bone (they
    # rotate together about the trunnions); recoil wants them apart (the tube slides, the cradle stays). Rather than
    # always pay a bone for a motion most guns never use, the split is conditional: with recoil off this block does
    # nothing and the rig is exactly what it was, so every gun already baked regenerates unchanged.
    # IDENTITY REST, DELIBERATELY. The tempting rig is a bone pointing down the bore, so recoil is -Y in bone space —
    # but a non-identity rest rotation is mangled by the skeleton bake (measured: an FBX local T of (21.096,0,0)
    # came back as (-0.00932,0,-0.00466)), which is why every bone this rigger makes is axis-aligned. So Barrel is
    # axis-aligned too and recoils by a LOCAL TRANSLATION along the bore direction taken in the rest frame. Because
    # rests are identity, bone-local == world at rest; because Barrel is a CHILD of Gun, that same local vector
    # rotates with the elevation, so the tube always slides along its own bore and never through the cradle.
    if recoil_dist > 0.0 and tube_names:
        _tc, _ts = _combined_bbox(tube_names)
        # THE RECOIL ARM (2026-08-22, in-game measured). A bone's OWN local translation does not render: the engine
        # keeps every bone at its bind position and plays only orientations through the hierarchy (Law 5). Measured
        # end-to-end on the first attempt — the clip baked the slide correctly, and the engine's own GetPoseTRS
        # decoded it correctly (`SLID 0,3 (0,0,-0.001)->(-0.001,-0.013,-0.301)`, matching the authored frame 8 to
        # three decimals) — and the barrel still did not move on screen. What DOES render is a position derived from
        # an ANCESTOR's rotation, because that is rebuilt by forward kinematics.
        # So the slide is faked as a long shallow arc: a hidden pivot placed far off the bore, with the Barrel
        # hanging under it. Rotating the arm by theta = dist/R swings the tube R*theta along its own bore — a
        # near-straight slide — while tilting it only theta. Same trick deploy_convert uses, and the reason its
        # howitzer visibly slides in-game while this one did not.
        # the bore from gun_bore (breech -> muzzle), NOT from gun_axis (trunnion -> muzzle): at a pivot of 1.0 the trunnion
        # IS the muzzle and that difference is a float32 residue - +Y on a fixture, exactly zero on the Wespe's coordinates,
        # which sat the arm on the Barrel with no arc (found 2026-10-16 porting d3; fixed 2026-11-07)
        _bore_d = (gun_bore[1] - gun_bore[0]).normalized() if gun_bore is not None else Vector((0.0, -1.0, 0.0))
        _slide = (gun_bore[1] - gun_bore[0]).length * recoil_dist if gun_bore is not None else 1.0
    # a tube whose marked points coincide has no span: no bore, a zero radius, and stage 4 died dividing by it
    # (ZeroDivisionError, found 2026-10-16; fixed 2026-11-07). Said out loud instead; the gun keeps its elevation.
    if recoil_dist > 0.0 and tube_names and _slide <= 0.0:
        print("VEHICLE RECOIL *** WARNING: the tube's breech and muzzle coincide (a zero span) — no recoil arm and no Recoil "
              "clip; mark tube parts that have a length")
    elif recoil_dist > 0.0 and tube_names:
        _R = _slide / math.tan(math.radians(RECOIL_PITCH_DEG))     # radius for the chosen residual tilt
        _axis = _bore_d.cross(Vector((0.0, 0.0, 1.0)))
        if _axis.length < 1e-4:
            _axis = _bore_d.cross(Vector((0.0, 1.0, 0.0)))
        _axis.normalize()                                          # arc axis: perpendicular to the bore
        _off = _axis.cross(_bore_d).normalized()                   # offset direction: perpendicular to both
        _pivot = _tc + _off * _R
        eb = arm_data.edit_bones.new("RecoilArm")
        eb.head = _pivot
        eb.tail = _pivot + Vector((0, 0, max(0.05, max(_ts) * 0.25)))
        eb.parent = eb_gun                                         # rides the elevation, like the tube it carries
        eb_recoil_arm = eb
        recoil_geom = (_pivot.copy(), _axis.copy(), _bore_d.copy(), _slide, _R, _tc.copy())   # the tube centre travels with it
        print("VEHICLE RECOIL ARM: pivot (%.2f, %.2f, %.2f), R=%.1f for a %.2f-unit slide (residual tilt %.1f deg) "
              "— a bone's own translation does not render; an ancestor's rotation does"
              % (_pivot.x, _pivot.y, _pivot.z, _R, _slide, RECOIL_PITCH_DEG))
        eb = arm_data.edit_bones.new("Barrel")
        eb.head = _tc
        eb.tail = _tc + Vector((0, 0, max(0.05, max(_ts) * 0.25)))
        eb.parent = eb_recoil_arm
        for gn in tube_names:
            bone_of[gn] = "Barrel"      # the tube (and its brake) ride Barrel; the cradle stays on Gun
        recoil_bone = "RecoilArm"   # the clip ROTATES the arm; Barrel only carries the tube geometry
        print("VEHICLE BARREL bone split off for recoil: %d tube part(s) slide, %d cradle part(s) stay"
              % (len(tube_names), len(cradle_names)))

# ROLL-BACK: where the arm's pivot goes, now that the tube is measured. The carriage rolls AWAY from the muzzle, level:
# the tube's own direction (muzzle -> breech) laid flat. The distance is a fraction of the tube's length, as the barrel's
# recoil is. The pivot sits straight below the ANCHOR - the middle of the wheels' centres, or the gun's trunnion on a rig
# without wheels - by the arc's radius, so the anchor travels the asked distance (and sinks by R (1 - cos), 1.7% of it)
# and the model tilts about it. The arm keeps its parent's rest orientation (its tail along +Y, as Root's and the body
# bone's): a bone at a quarter turn from its parent makes the game's clip encoder store rest as a small turn about no
# axis (rest^-1 . rest is 0.99999994 in float32, the first code above zero), and on an arm this long that is a
# visible offset of the whole model.
roll_geom = None                 # (pivot, axis, back direction, distance, radius, anchor) once the arm is placed
if roll_on:
    if gun_bore is None:
        print("VEHICLE ROLLBACK *** WARNING: no gun tube to roll back from (mark the barrel Gun) — no roll-back")
    else:
        _rbv = gun_bore[0] - gun_bore[1]                       # muzzle -> breech
        _rtube = _rbv.length
        _rdir = Vector((_rbv.x, _rbv.y, 0.0))
        # under a fifth of the tube along the ground (a tube raised past 78 degrees) is no direction to roll in: the breech
        # and the muzzle are single extreme vertices, which on an upright tube may lie on opposite sides of its rim
        if _rtube <= 0.0 or _rdir.length < 0.2 * _rtube:
            print("VEHICLE ROLLBACK *** WARNING: the tube has no length along the ground (it points straight up, or its "
                  "breech and muzzle coincide) — no roll-back")
        else:
            _rdir.normalize()
            _rdist = _rtube * (roll_permille / 1000.0)
            _rrad = _rdist / math.tan(math.radians(ROLL_PITCH_DEG))
            _raxis = _rdir.cross(Vector((0.0, 0.0, 1.0)))
            _raxis.normalize()
            _rwheels = [cl for cl in clusters if not cl.get("is_rotor")]
            if _rwheels:
                _ranchor = Vector((sum(cl["c"][0] for cl in _rwheels) / len(_rwheels),
                                   sum(cl["c"][1] for cl in _rwheels) / len(_rwheels),
                                   sum(cl["c"][2] for cl in _rwheels) / len(_rwheels)))
            else:
                _ranchor = gun_axis[0].copy()
            _rpivot = Vector((_ranchor.x, _ranchor.y, _ranchor.z - _rrad))
            # Insert the arm above the existing body children only after validating the tube.
            _rchildren = list(eb_body.children)
            eb_roll_arm = arm_data.edit_bones.new("RootRoll")
            eb_roll_arm.head = _rpivot
            eb_roll_arm.tail = _rpivot + Vector((0.0, 1.0, 0.0))
            eb_roll_arm.parent = eb_body
            eb_body = arm_data.edit_bones.new("RootRollBody")
            eb_body.head = (0, 0, 0); eb_body.tail = (0, 0.2, 0)
            eb_body.parent = eb_roll_arm
            body_bone = "RootRollBody"
            for _rchild in _rchildren:
                _rchild.parent = eb_body
            roll_geom = (_rpivot.copy(), _raxis.copy(), _rdir.copy(), _rdist, _rrad, _ranchor.copy())
            print("VEHICLE ROLLBACK ARM: pivot (%.2f, %.2f, %.2f), R=%.1f for a %.2f-unit roll (%.3f of a %.1f-unit tube, "
                  "residual tilt %.1f deg) below %s (%.2f, %.2f, %.2f) — the carriage and every bone on it hang from it"
                  % (_rpivot.x, _rpivot.y, _rpivot.z, _rrad, _rdist, roll_permille / 1000.0, _rtube, ROLL_PITCH_DEG,
                     "the wheels' middle" if _rwheels else "the gun's trunnion", _ranchor.x, _ranchor.y, _ranchor.z))

# TRAIL bones — one per arm, HINGED at the body end (not the bbox centre, which is what wheels use): a trail
# swings about where it meets the carriage. The hinge is picked geometrically as the arm's extreme END nearest
# the body bone, so it works whichever way a source points its arms. The bone runs down the arm to its spade,
# which makes the arm's own direction its local Y — the same convention the wheels use, and one that survives
# the bake (a bone's X/Z can be re-derived downstream; its head->tail direction cannot).
trail_bones = []   # (bone name, hinge world pos, spade world pos)
for _ti, _tn in enumerate(trail_names):
    _to = find(_tn)
    if _to is None:
        print("VEHICLE WARN: trail part '%s' not found — skipped" % _tn)
        continue
    _pts = [_to.matrix_world @ _v.co for _v in _to.data.vertices]
    if len(_pts) < 4:
        continue
    # the arm's long axis, then its two ends along it; the end NEAREST the body is the hinge
    _mn = Vector(tuple(min(p[i] for p in _pts) for i in range(3)))
    _mx = Vector(tuple(max(p[i] for p in _pts) for i in range(3)))
    _long = max(range(3), key=lambda i: _mx[i] - _mn[i])
    _end_lo = min(_pts, key=lambda p: p[_long])
    _end_hi = max(_pts, key=lambda p: p[_long])
    _ref = eb_body.head
    _hinge, _spade = (_end_lo, _end_hi) if (_end_lo - _ref).length <= (_end_hi - _ref).length else (_end_hi, _end_lo)
    _dir = (_spade - _hinge)
    if _dir.length < 1e-5:
        continue
    eb = arm_data.edit_bones.new("Trail_%02d" % _ti)
    eb.head = _hinge
    eb.tail = _hinge + _dir.normalized() * max(_dir.length * 0.5, 0.05)
    eb.parent = eb_body
    bone_of[_tn] = eb.name
    trail_bones.append((eb.name, _hinge.copy(), _spade.copy()))
    print("VEHICLE trail '%s' -> %s hinge=(%.2f, %.2f, %.2f) spade=(%.2f, %.2f, %.2f)"
          % (_tn, eb.name, _hinge.x, _hinge.y, _hinge.z, _spade.x, _spade.y, _spade.z))
# Track bones — TREADIZE v2 (2026-07-26, user-designed surfaces): a tread loop is FOUR motion regions, each on
# its own carrier: the FRONT/REAR wrap arcs skin to the SPROCKET/IDLER wheel bones (they rotate with the wheel —
# wrapping is free and spokes never penetrate), the BOTTOM run rides a bone translating backward and the TOP run
# one translating forward. All four advance one link-pitch per Spin loop and snap together at the restart — the
# vanilla pair/impair recipe in full. Use SMALL Spin degrees (~one sprocket tooth, 30°) so the advance ≈ one
# link pitch. Requires the animated bake with `Keep bone translations` ON (conversion path).
track_infos = []   # (partName, sideBotBone, sideTopBone, frontCluster, rearCluster)
# THE TREAD'S OWN WHEELS: this side's wheels, the Secondary wheels left out (secwheels= above; 2026-12-06, the Mk I's
# tail wheels were its idlers); no wheel on this side keeps every tread wheel, as before. Kept per track and read again
# by the skinning below (_track_cls).
_track_cls = {}
_tread_wheels = [cl for cl in clusters if not cl.get("offtrack")]
_tread_drive_d = max((cl["m"] for cl in _tread_wheels), default=0.0)
for i, tn in enumerate(track_names):
    o = find(tn)
    if not _tread_wheels and any(cl.get("offtrack") for cl in clusters):
        _why = "Moving treads need a Wheel cluster. Mark the tread's wheels as Wheel or enable Static tracks."
        print("VEHICLE ERROR: " + _why)
        raise RuntimeError(_why)
    c, s = world_bbox(o)
    # the band along Y: refused by name (_tread_runs_along_y) - what follows reads x as its travel and y as its side
    if _tread_runs_along_y(s.x, s.y, s.z, [cl["c"].x for cl in _tread_wheels], [cl["c"].y for cl in _tread_wheels]):
        _why = ("Track '%s' runs along Y. Moving treads need the hull along X. "
                "Adjust Orientation to align the hull with X, or enable Static tracks.") % tn
        print("VEHICLE ERROR: " + _why)
        raise RuntimeError(_why)
    side = "L" if c.y >= 0 else "R"
    # this track's wheel clusters -> frontmost = sprocket, rearmost = idler (wrap carriers)
    side_cls = [cl for cl in _tread_wheels if (cl["c"].y >= 0) == (c.y >= 0)] or _tread_wheels
    _track_cls[tn] = side_cls
    front_cl = max(side_cls, key=lambda cl: cl["c"].x) if side_cls else None
    rear_cl = min(side_cls, key=lambda cl: cl["c"].x) if side_cls else None
    names = []
    for suffix in ("Bot", "Top", "RampF", "RampR", "RampRT"):
        eb = arm_data.edit_bones.new("Track_%02d_%s_%s" % (i, side, suffix))
        eb.head = c
        eb.tail = c + Vector((0, 0, max(0.05, max(s) * 0.25)))
        eb.parent = eb_body
        names.append(eb.name)
    # DEDICATED wrap bones co-located with the sprocket/idler (copied head/tail/roll = same axle axis).
    # The tread system runs its OWN smaller quantum than the visible wheels (fold-finder verdict: at 60 deg
    # the 0.42 advance exceeded the front ramp's ~0.34 span — ramp verts overshot their slope and folded the
    # panel inside-out). Wheels keep the user's spoke-symmetric degrees; wraps+shuttles run degrees/3.
    # The FIRST/LAST ROAD WHEEL get wrap bones too (user field finding: the ramp bends AROUND the first road
    # wheel — a straight ramp translation must cut into it; give it the sprocket treatment).
    low_cls = [cl for cl in side_cls if cl["c"].z <= c.z and cl is not front_cl and cl is not rear_cl]
    roadF_cl = max(low_cls, key=lambda cl: cl["c"].x) if low_cls else front_cl
    roadR_cl = min(low_cls, key=lambda cl: cl["c"].x) if low_cls else rear_cl
    for suffix, wcl in (("WrapF", front_cl), ("WrapR", rear_cl), ("WrapGF", roadF_cl), ("WrapGR", roadR_cl)):
        eb = arm_data.edit_bones.new("Track_%02d_%s_%s" % (i, side, suffix))
        if wcl is not None:
            wb = arm_data.edit_bones[cluster_bones[clusters.index(wcl)]]
            eb.head = wb.head.copy(); eb.tail = wb.tail.copy(); eb.roll = wb.roll
        else:
            eb.head = c; eb.tail = c + Vector((0, 0, max(0.05, max(s) * 0.25)))
        eb.parent = eb_body
        names.append(eb.name)
    track_infos.append((tn, names, front_cl, rear_cl, c.copy(), roadF_cl, roadR_cl))

_lap("cluster + armature")
# ---- SAIL bone: every marked sail part welds to ONE bone so the canvas lowers/raises as a unit ----
sail_found = []
sail_top_z = 0.0
sail_fold_cuts = []                        # fold-line z cuts (descending), set with the Sail bone when sail_fold is on
sail_fold_yard = Vector((1.0, 0.0, 0.0))   # fold hinge axis (the yard direction), ditto
if sail_names:
    for _sn in sail_names:
        _so = find_opt(_sn)
        if _so is None:
            print("VEHICLE WARN: sail part '%s' not found — skipped" % _sn); continue
        sail_found.append(_so.name); bone_of[_so.name] = "Sail"
    if sail_found:
        _scorners = [bpy.data.objects[_n].matrix_world @ Vector(_c) for _n in sail_found for _c in bpy.data.objects[_n].bound_box]
        _smn = Vector((min(p.x for p in _scorners), min(p.y for p in _scorners), min(p.z for p in _scorners)))
        _smx = Vector((max(p.x for p in _scorners), max(p.y for p in _scorners), max(p.z for p in _scorners)))
        sail_top_z = _smx.z
        # The bone head sits at the KEEL LINE, not the sail foot: the Furl stance is a 180-degree FLIP about this
        # head (rotation — the pipeline's native, Deploy-proven currency; translation stances fought the converter's
        # rest-fold/strip and shipped misplaced), and a flip about the keel puts the mirrored canvas entirely BELOW
        # the hull — underwater in-game — with nothing peeking out beside the hull sides.
        _skeel = min((bpy.data.objects[_n2].matrix_world @ Vector(_c2)).z
                     for _n2 in [o.name for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.vertices]
                     for _c2 in bpy.data.objects[_n2].bound_box)
        _sebn = arm_data.edit_bones.new("Sail")
        _sebn.head = Vector((0.5 * (_smn.x + _smx.x), 0.5 * (_smn.y + _smx.y), _skeel - 0.05))
        _sebn.tail = _sebn.head + Vector((0.0, 0.0, max(0.3, 0.25 * (_smx.z - _smn.z))))
        _sebn.parent = eb_body
        if sail_fold:
            # FOLD chain: three child bones whose heads sit ON the fold lines (1/4, 2/4, 3/4 down from the
            # yard), at the sail bbox's horizontal centre. The Furl stance zigzags them +/-/+ so the cloth
            # gathers as an accordion pleat — and the band count is EVEN by design (parity, 2026-09-09 field
            # feedback "the underside of the sail should fold to the top of the beam"): with four bands the
            # segment orientations run down/up/down/UP, so the canvas's bottom edge finishes its last fold
            # pointing up and lands AT the yard, not a band below it. The yard axis (fold hinge) is the
            # sail's LARGER horizontal extent; stored with the band z-cuts for the skinning pass below.
            _sh = max(1e-6, _smx.z - _smn.z)
            sail_fold_cuts = [_smx.z - _sh * _q / 4.0 for _q in (1, 2, 3)]
            sail_fold_yard = Vector((1.0, 0.0, 0.0)) if (_smx.x - _smn.x) >= (_smx.y - _smn.y) else Vector((0.0, 1.0, 0.0))
            _scx, _scy = 0.5 * (_smn.x + _smx.x), 0.5 * (_smn.y + _smx.y)
            _sfprev = _sebn
            for _fi, _fz in enumerate(sail_fold_cuts):
                _sf = arm_data.edit_bones.new("SailF%d" % (_fi + 1))
                _sf.head = Vector((_scx, _scy, _fz))
                _sf.tail = _sf.head + Vector((0.0, 0.0, -max(0.1, 0.25 * _sh / 4.0)))
                _sf.parent = _sfprev
                _sfprev = _sf
        print("VEHICLE SAIL: %d part(s) on one Sail bone%s (%s at export; %s by the 'Furl' clip)"
              % (len(sail_found), " + SailF1..F3 fold chain" if sail_fold else "",
                 "double-sided" if sail_double else "not doubled (saildouble=off)",
                 "FOLDED at the yard" if sail_fold else "struck/raised"))

# ---- RIGGING rides the SAIL bone (2026-09-08 user request: "they will move away like sails except they are
# one sided"): halyards, sheets and stays belong to the canvas — struck below the keel WITH it at idle,
# raised underway — but ropes are ordinary single-sided geometry, so they join their OWN mesh (never
# Mesh_Sail, which the export doubles). Without marked sails there is no Sail bone and no Furl stance:
# rigging then stays welded to the body exactly as before. ----
rigging_on_sail = set()
if sail_found and rigging_names:
    for _rg8 in rigging_names:
        _rgo8 = find_opt(_rg8)
        if _rgo8 is None:
            continue   # the reduce tier already warns once per stale rigging name
        bone_of[_rgo8.name] = "Sail"
        rigging_on_sail.add(_rgo8.name)
    if rigging_on_sail:
        print("VEHICLE RIGGING: %d part(s) ride the Sail bone — struck/raised with the canvas, SINGLE-sided (own mesh, never doubled with Mesh_Sail)" % len(rigging_on_sail))

# ---- TWO-SIDED parts: resolved to a name set, like rudders - own mesh through the join (the export pass finds them by
# name, the inside-out fix and the global doubling leave them alone), skinned to the body ----
twosided_by_name = set()
for _fn3t in twosided_names:
    _fo3t = find_opt(_fn3t)
    if _fo3t is None:
        print("VEHICLE WARN: two-sided part '%s' not found — skipped" % _fn3t); continue
    twosided_by_name.add(_fo3t.name)
if twosided_by_name:
    print("VEHICLE TWO-SIDED: %d part(s) — a face whose back shows is doubled at export, every other face left" % len(twosided_by_name))

# ---- RUDDER parts: resolved to a name set — they keep their own mesh through the join (identity is needed at
# export for the double-siding, and at the flip pass for the exclusion), skinned to the body like Body parts ----
rudder_by_name = set()
for _fn3 in rudder_names:
    _fo3 = find_opt(_fn3)
    if _fo3 is None:
        print("VEHICLE WARN: rudder part '%s' not found — skipped" % _fn3); continue
    rudder_by_name.add(_fo3.name)
if rudder_by_name:
    print("VEHICLE RUDDER: %d part(s) — %s, always visible, authored winding kept"
          % (len(rudder_by_name), "double-sided at export" if rudder_double else "not doubled at export (rudderdouble=off)"))

# ---- PRESERVE parts: resolved to a name set — own mesh through the join, exempt from every mutating pass ----
preserve_by_name = set()
for _pn9 in preserve_names:
    _po9 = find_opt(_pn9)
    if _po9 is None:
        print("VEHICLE WARN: preserve part '%s' not found — skipped" % _pn9); continue
    preserve_by_name.add(_po9.name)
if preserve_by_name:
    print("VEHICLE PRESERVE: %d part(s) — no winding fix, no doubling%s" % (len(preserve_by_name),
          ("; reduced by dial %.0f%%" % preserve_reduce) if preserve_reduce > 0.5 else ("; through the ADD pass at dial %.0f%%" % preserve_reduce) if preserve_reduce < -0.5 else "; shipped byte-identical (reduce dial 0)"))

# ---- FLIP parts: resolved to a name set — own mesh through the join so the unconditional post-reversal can
# find them by name; everything else treats them like Body (reduced by their dial, global doubling applies).
# They stay IN the inside-out pass's pool: the compose is a pure XOR (fix flips + mark flips = authored). ----
flip_by_name = set()
for _sn9 in flip_names:
    _so9 = find_opt(_sn9)
    if _so9 is None:
        print("VEHICLE WARN: flip part '%s' not found — skipped" % _sn9); continue
    flip_by_name.add(_so9.name)
if flip_by_name:
    print("VEHICLE FLIP: %d part(s) — winding reversed once at export (XOR with the inside-out fix)" % len(flip_by_name))

# ---- FLAG bone: every marked flag welds to ONE bone so the flags can be struck as a unit (hidden underway) ----
flag_found = []
banner_found = []   # the flag parts that ride the Banner bone (banners=), a subset of flag_found
flag_riders = []    # the parts the Flag bone carries through its strike or fold: the flags, and the banners under bannerhide=on
if flag_names:
    _banner_set = set(banner_names)
    for _gn in flag_names:
        _go = find_opt(_gn)
        if _go is None:
            print("VEHICLE WARN: flag part '%s' not found — skipped" % _gn); continue
        flag_found.append(_go.name); bone_of[_go.name] = "Flag"
        if _gn in _banner_set:
            banner_found.append(_go.name); bone_of[_go.name] = "Banner"
    # a banner that is always shown (no bannerhide=on) is no rider: it stays out of the Flag bone's box, hinge and keys
    _banner_found_set = set(banner_found)
    flag_riders = list(flag_found) if banner_hide else [_n for _n in flag_found if _n not in _banner_found_set]
    if flag_riders:
        _gcorners = [bpy.data.objects[_n].matrix_world @ Vector(_c) for _n in flag_riders for _c in bpy.data.objects[_n].bound_box]
        _gmn = Vector((min(p.x for p in _gcorners), min(p.y for p in _gcorners), min(p.z for p in _gcorners)))
        _gmx = Vector((max(p.x for p in _gcorners), max(p.y for p in _gcorners), max(p.z for p in _gcorners)))
        _gkeel = min((bpy.data.objects[_n2].matrix_world @ Vector(_c2)).z
                     for _n2 in [o.name for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.vertices]
                     for _c2 in bpy.data.objects[_n2].bound_box)
        _gebn = arm_data.edit_bones.new("Flag")
        if flag_fold_on:
            # FOLD mode: the hinge sits at the TOP of the flag geometry (a tripod folds where it meets its
            # launcher), and the fold axis is the flag's larger horizontal extent — stored for the clip keys.
            _gebn.head = Vector((0.5 * (_gmn.x + _gmx.x), 0.5 * (_gmn.y + _gmx.y), _gmx.z))
            flag_fold_axis = Vector((1.0, 0.0, 0.0)) if (_gmx.x - _gmn.x) >= (_gmx.y - _gmn.y) else Vector((0.0, 1.0, 0.0))
        else:
            _gebn.head = Vector((0.5 * (_gmn.x + _gmx.x), 0.5 * (_gmn.y + _gmx.y), _gkeel - 0.05))
        _gebn.tail = _gebn.head + Vector((0.0, 0.0, max(0.3, 0.25 * (_gmx.z - _gmn.z))))
        _gebn.parent = eb_body
        print("VEHICLE FLAG: %d part(s) on one Flag bone — %s; double-sided at export"
              % (len(flag_riders),
                 ("FOLDS %.0f deg at the top hinge over %d frame(s) (deployed at idle, folded underway)" % (flag_fold_deg, flag_fold_frames))
                 if flag_fold_on else "flies at anchor, struck below the keel through Spin (the opposite of sails)"))
    if banner_found and banner_hide:
        # HIDDEN WHILE MOVING (bannerhide=on): the Banner bone has the Flag bone's own head and tail and is its child,
        # never keyed - a banner folds, strikes and flies with the flags; the bone only names its faces for the bake
        _bebn = arm_data.edit_bones.new("Banner")
        _bebn.head = _gebn.head.copy(); _bebn.tail = _gebn.tail.copy()
        _bebn.parent = _gebn
        print("VEHICLE BANNER: %d of them on the Banner bone, a child of the Flag bone — the same motion, a mesh of its own" % len(banner_found))
    elif banner_found:
        # ALWAYS SHOWN (the default): a child of the body bone, its head under the middle of the banners' own box, the
        # tail up by the flags' rule. No clip keys it and no keyed bone is above it but the body's own, so a banner
        # stays where the model has it, at idle and while moving (it rocks with the hull, as every body part does).
        _bcorners = [bpy.data.objects[_n].matrix_world @ Vector(_c) for _n in banner_found for _c in bpy.data.objects[_n].bound_box]
        _bmn = Vector((min(p.x for p in _bcorners), min(p.y for p in _bcorners), min(p.z for p in _bcorners)))
        _bmx = Vector((max(p.x for p in _bcorners), max(p.y for p in _bcorners), max(p.z for p in _bcorners)))
        _bebn = arm_data.edit_bones.new("Banner")
        _bebn.head = Vector((0.5 * (_bmn.x + _bmx.x), 0.5 * (_bmn.y + _bmx.y), _bmn.z))
        _bebn.tail = _bebn.head + Vector((0.0, 0.0, max(0.3, 0.25 * (_bmx.z - _bmn.z))))
        _bebn.parent = eb_body
        print("VEHICLE BANNER: %d part(s) on the Banner bone, a child of the body bone — always shown, keyed in no clip (bannerhide=on strikes or folds them with the flags); a mesh of its own, double-sided at export" % len(banner_found))

# ---- OAR bones (galley rowing): one merged oar mesh -> one bone per physical oar ----
# The marked oar parts (poles + blades, each mesh spanning BOTH banks) are split into individual oars by projecting
# every connected island onto the plane PERPENDICULAR to the common pole direction — where each oar collapses to a
# point — then single-linkage clustering. Naive distance clustering fails: poles converge at the oarlocks and fan to
# the blades, so within-oar spans dwarf the inter-oar gap. Each oar gets a bone at its oarlock (~30% out from the
# handle) parented to the body; every vertex of that oar skins 100% to it (rigid). Both banks handled; side = sign of
# the beam coordinate. Proven headless on the Khalandion (64 oars).
# THE BEAM AXIS FOLLOWS THE HULL (2026-12-23, the Galliot: "the oars start to fly in the air"). This block read Y as
# the beam - true only for a hull along X. The Galliot runs along Y: both banks' poles then lay ALONG the assumed
# hull ("modelled oar rake 90"), the "banks" were its bow and stern halves, and every oarlock was snapped to a
# vertex somewhere along the hull (beam distance 0.06 .. 5.36). The hull's length axis is now _hull_length_axis -
# the wave rock's rule, here over the parts that are not oars (no such part: X, as before) - and the beam is the
# other horizontal axis: _obi (_ob is the tread code's, further down), with the +1 bank on its _obs side. A hull
# along Y is the hull along X turned +90 degrees about Z (x, y) -> (-y, x): its +1 bank is the -X side, so the
# same dials row it the same way. For a hull along X every expression below is the one it was (_obi 1, _obs +1).
oar_by_name = set()
oar_skin = {}       # oar-part object name -> {vertex_index: bone name}
oar_bake = []       # (bone name, pivot world, side(+1/-1), dip-axis world) for the Rowing keyframes
if oar_names:
    def _oar_islands(_o):
        _me = _o.data; _bm = bmesh.new(); _bm.from_mesh(_me); _bm.verts.ensure_lookup_table()
        _seen = set(); _out = []
        for _v in _bm.verts:
            if _v.index in _seen:
                continue
            _stack = [_v]; _seen.add(_v.index); _idx = []
            while _stack:
                _x = _stack.pop(); _idx.append(_x.index)
                for _e in _x.link_edges:
                    _w = _e.other_vert(_x)
                    if _w.index not in _seen:
                        _seen.add(_w.index); _stack.append(_w)
            _wc = [_o.matrix_world @ _me.vertices[_i].co for _i in _idx]
            _out.append((_idx, _wc, sum(_wc, Vector((0, 0, 0))) / len(_wc)))
        _bm.free(); return _out
    def _oar_pc1(_pts):
        _m = sum(_pts, Vector((0, 0, 0))) / len(_pts)
        _cov = [[0.0] * 3 for _ in range(3)]
        for _p in _pts:
            _d = _p - _m
            for _a in range(3):
                for _b in range(3):
                    _cov[_a][_b] += _d[_a] * _d[_b]
        # the start vector turns with the hull: an island whose scatter is the same along every axis (a lone ring: a small
        # cube) keeps the start's DIRECTION as its "axis", points of no scatter at all return the start as it is, and a
        # hull along Y is the hull along X turned a quarter turn - (1, 0.3, 0.1) turned is (-0.3, 1, 0.1)
        _v = Vector((1.0, 0.3, 0.1)) if _obi == 1 else Vector((-0.3, 1.0, 0.1))
        for _ in range(40):
            _nv = Vector((sum(_cov[0][_k] * _v[_k] for _k in range(3)),
                          sum(_cov[1][_k] * _v[_k] for _k in range(3)),
                          sum(_cov[2][_k] * _v[_k] for _k in range(3))))
            if _nv.length == 0:
                break
            _nv.normalize(); _v = _nv
        return _v
    _oar_objs = []
    for _on in oar_names:
        _oo = find_opt(_on)
        if _oo is None:
            print("VEHICLE WARN: oar part '%s' not found — skipped" % _on); continue
        oar_by_name.add(_oo.name); oar_skin[_oo.name] = {}; _oar_objs.append(_oo)
    _isl = {_oo.name: _oar_islands(_oo) for _oo in _oar_objs}   # compute connectivity once
    _objbyname = {_oo.name: _oo for _oo in _oar_objs}
    # All recovery tolerances are fractions of the marked geometry's own diagonal. The previous fixed world-unit
    # values worked only at the validation model's import scale: centimetre/metre variants either recovered zero
    # oars or merged a whole bank. The centreline is likewise geometry-derived; imported models need not sit at Y=0.
    _oar_points = [_p for _oo in _oar_objs for _idx, _wc, _ctr in _isl[_oo.name] for _p in _wc]
    if _oar_points:
        _omn = Vector((min(_p.x for _p in _oar_points), min(_p.y for _p in _oar_points), min(_p.z for _p in _oar_points)))
        _omx = Vector((max(_p.x for _p in _oar_points), max(_p.y for _p in _oar_points), max(_p.z for _p in _oar_points)))
        # measured WITHOUT the oar parts: run-out oars make a short boat wider than it is long (a rowing boat; the
        # drill's fx_r_oars_roll: a hull 4.00 long, 6.51 across with its oars), and the box would then name the beam as the length
        _hull_i, _hull_why = _hull_length_axis(rock_axis_arg, [_ho for _ho in objs if _ho.name not in oar_by_name])
        _obi = 1 - _hull_i; _obs = 1.0 if _obi == 1 else -1.0
        if _obi == 0:
            print("VEHICLE ROWING hull: runs along Y - %s - so the banks are split along X" % _hull_why)
        _oscale, _OAR_EPS, _OAR_MIN_SPAN, _oar_beam_mid = _oar_recovery_metrics(tuple(_omn), tuple(_omx), _obi)
        print("VEHICLE ROWING recovery scale: diagonal %.4f, merge eps %.5f, min span %.5f, beam centre %s %.4f"
              % (_oscale, _OAR_EPS, _OAR_MIN_SPAN, "XY"[_obi], _oar_beam_mid))
    else:
        _OAR_EPS = 1e-6; _OAR_MIN_SPAN = 1e-6; _oar_beam_mid = 0.0; _obi = 1; _obs = 1.0
    def _oar_on_plus_bank(_c):
        # the +1 bank: at or beyond the beam centre on the bank's side of it
        return (_c[_obi] >= _oar_beam_mid) if _obs > 0 else (_c[_obi] <= _oar_beam_mid)
    _hull_dir = Vector((1, 0, 0)) if _obi == 1 else Vector((0, 1, 0))
    _oid = 0
    for _side in (1, -1):
        # common pole direction from each island's own PC1 (within-oar — not the row spread, which points along the hull)
        _dp = Vector((0, 0, 0)); _ref = None
        for _oo in _oar_objs:
            for _idx, _wc, _ctr in _isl[_oo.name]:
                if _oar_on_plus_bank(_ctr) != (_side > 0):
                    continue
                _pv = _oar_pc1(_wc); _m = sum(_wc, Vector((0, 0, 0))) / len(_wc)
                _span = max((_p - _m).dot(_pv) for _p in _wc) - min((_p - _m).dot(_pv) for _p in _wc)
                if _span < _OAR_MIN_SPAN:
                    continue
                if _ref is None:
                    _ref = _pv
                if _pv.dot(_ref) < 0:
                    _pv = -_pv
                _dp += _pv * _span
        if _dp.length < 1e-6:
            continue
        _dp.normalize()
        # CALIBRATION PRINT (2026-09-05): the sweep/rake are centred on THIS modelled rake — surface the number so
        # the Rake dial isn't guesswork ("the oars still don't move 24 degrees forward": the arc was symmetric
        # about a rake the user couldn't see). Rake ~= this value centres the stroke on the perpendicular.
        _rakedeg = math.degrees(math.atan2(abs(_dp[1 - _obi]), abs(_dp[_obi]))) if (abs(_dp.x) + abs(_dp.y)) > 1e-6 else 0.0
        print("VEHICLE ROWING side %+d: modelled oar rake %.0f deg off the perpendicular — Rake ~%.0f (sign per bow) centres the stroke on the beam line"
              % (_side, _rakedeg, _rakedeg))
        _tmp = Vector((0, 0, 1)) if abs(_dp.z) < 0.9 else _hull_dir
        _e1 = _dp.cross(_tmp).normalized(); _e2 = _dp.cross(_e1).normalized()
        _items = []   # (objname, idx, wc, (u, v)) for every island on this side
        for _oo in _oar_objs:
            for _idx, _wc, _ctr in _isl[_oo.name]:
                if _oar_on_plus_bank(_ctr) != (_side > 0):
                    continue
                _items.append((_oo.name, _idx, _wc, (_ctr.dot(_e1), _ctr.dot(_e2))))
        _n = len(_items)
        if _n == 0:
            continue
        _parent = list(range(_n)); _grid = {}
        def _find(_a, _parent=_parent):
            while _parent[_a] != _a:
                _parent[_a] = _parent[_parent[_a]]; _a = _parent[_a]
            return _a
        for _i, _it in enumerate(_items):
            _grid.setdefault((int(_it[3][0] / _OAR_EPS), int(_it[3][1] / _OAR_EPS)), []).append(_i)
        for _i, _it in enumerate(_items):
            _gx, _gy = int(_it[3][0] / _OAR_EPS), int(_it[3][1] / _OAR_EPS)
            for _dx in (-1, 0, 1):
                for _dy in (-1, 0, 1):
                    for _j in _grid.get((_gx + _dx, _gy + _dy), []):
                        if _j > _i and math.hypot(_it[3][0] - _items[_j][3][0], _it[3][1] - _items[_j][3][1]) <= _OAR_EPS:
                            _ra, _rb = _find(_i), _find(_j)
                            if _ra != _rb:
                                _parent[_ra] = _rb
        _labels = {}
        for _i in range(_n):
            _labels.setdefault(_find(_i), []).append(_i)
        for _root, _mem in _labels.items():
            _bn = "Oar_%03d" % _oid; _oid += 1
            _allwc = []
            for _i in _mem:
                _onm, _idx, _wc, _ = _items[_i]
                for _vi in _idx:
                    oar_skin[_onm][_vi] = _bn
                _allwc += _wc
            # BLADE ROLL (argv[47]): spin the whole oar about its OWN long axis. Some sources model the blades
            # feathered — the flat face parallel to the stroke — so they knife through the water edge-on instead of
            # scooping (the Khalandion needs 90). Rolling the ENTIRE oar leaves the cylindrical pole visually
            # unchanged and turns only the blade face, with no seam at the blade root. Applied to the REST geometry
            # before the pivot is measured, so the bone and the whole stroke carry the corrected face.
            if abs(oar_blade_roll) > 0.01:
                _rax = _oar_pc1(_allwc)
                # MIRROR-CORRECT roll (Triconter drill 2026-09-09, superseding the first canonicalization —
                # which was measured wrong: same-sign rolls about mirrored axes are NOT mirror images). Two
                # ingredients: (1) the axis is outboard-canonical, killing PC1's arbitrary sign; (2) the ANGLE
                # carries the side sign — rotation conjugation says the mirror of R(axis, +t) is
                # R(mirrored axis, -t), so port must roll the OPPOSITE angle about its outboard axis for the
                # two banks' blades to be true mirror images (equal tilt from vertical, measured).
                _rsgn = 1.0 if _side > 0 else -1.0
                if _rax[_obi] * (_rsgn * _obs) < 0:
                    _rax = -_rax
                _rc = sum(_allwc, Vector((0, 0, 0))) / len(_allwc)
                _RQ = Quaternion(_rax, math.radians(oar_blade_roll) * _rsgn)
                for _i in _mem:
                    _onm, _idx, _wc, _ = _items[_i]
                    _oo2 = _objbyname[_onm]; _minv = _oo2.matrix_world.inverted()
                    for _k, _vi in enumerate(_idx):
                        _wc[_k] = _rc + _RQ @ (_wc[_k] - _rc)
                        _oo2.data.vertices[_vi].co = _minv @ _wc[_k]
                _allwc = []
                for _i in _mem:
                    _allwc += _items[_i][2]
            _ys = [abs(_p[_obi] - _oar_beam_mid) for _p in _allwc]; _yg = min(_ys) + (oar_pivot / 100.0) * (max(_ys) - min(_ys))
            _d = _oar_pc1(_allwc)
            # OUTBOARD FIRST (Triconter drill 2026-09-08): PC1's sign is ARBITRARY, and the dip axis below is
            # derived from the direction's horizontal — computing it before this flip left _dax following the
            # raw sign, so a bank whose raw PC1s converged INBOARD got its dip/lift axis mirrored the wrong
            # way: the measured port bank rode a full 2x lift (48 deg) below starboard, blades pointing at the
            # seabed, while sweep (side-signed independently) stayed correct. The Khalandion happened to
            # converge outboard on both banks, which is why "dip mirrors per bank" held there.
            _sgn = 1.0 if _side > 0 else -1.0
            if _d[_obi] * (_sgn * _obs) < 0:
                _d = -_d                                                  # point the axis OUTBOARD on this side
            _h = Vector((_d.x, _d.y, 0.0))
            # an exactly vertical oar has no horizontal direction: it dips about the beam, so "outboard" is read along
            # the hull's length - X, or Y for a hull along Y
            _h = _h.normalized() if _h.length > 1e-6 else _hull_dir
            _dax = Vector((-_h.y, _h.x, 0.0)).normalized()               # dip axis: horizontal, perp to the OUTBOARD oar direction — mirrors per bank by construction
            # PIVOT: ANALYTIC, on the oar's own fitted axis at the dialed beam-distance — NOT snapped to a vertex.
            # The snap version jumped across gaps in the geometry (many oars have no verts near an inboard target),
            # parking the fulcrum at the pole's end no matter the dial ("Pivot % has no effect"). The axis crossing
            # exists whether or not a vertex does; a fulcrum slightly off the mesh is a perfectly good oarlock.
            _mctr = sum(_allwc, Vector((0, 0, 0))) / len(_allwc)
            _yt = _oar_beam_mid + (_sgn * _obs) * _yg                     # target absolute beam coordinate
            if abs(_d[_obi]) > 1e-5:
                _piv = _mctr + _d * ((_yt - _mctr[_obi]) / _d[_obi])
            else:                                                         # degenerate (oar parallel to hull): old snap
                _piv = min(_allwc, key=lambda _p: abs(abs(_p[_obi] - _oar_beam_mid) - _yg))
            # LENGTH (argv[59]): stretch the oar along its axis about the oarlock — the pivot stays planted, the
            # blade reaches further. Applied to the REST geometry so skinning, previews and the bake all see it.
            if abs(oar_length - 100.0) > 0.1:
                _lsc = oar_length / 100.0
                for _i in _mem:
                    _onm, _idx, _wc, _ = _items[_i]
                    _oo2 = _objbyname[_onm]; _minv = _oo2.matrix_world.inverted()
                    for _k, _vi in enumerate(_idx):
                        _wc[_k] = _wc[_k] + _d * ((_wc[_k] - _piv).dot(_d) * (_lsc - 1.0))
                        _oo2.data.vertices[_vi].co = _minv @ _wc[_k]
            _eb = arm_data.edit_bones.new(_bn)
            _eb.head = _piv; _eb.tail = _piv + _d * 0.6; _eb.parent = eb_body
            oar_bake.append((_bn, _piv.copy(), float(_side), _dax))
    if oar_bake:
        # PIVOT DIAGNOSTIC (2026-09-05, "Pivot % has no effect"): the dial targets a beam-distance along each
        # oar's [min..max] span — surface where the pivots actually landed so a snap-to-the-end bug is visible.
        _pvy = [abs(_p2[_obi] - _oar_beam_mid) for _b2, _p2, _s2, _d2 in oar_bake]
        print("VEHICLE ROWING pivots: chosen beam-distance mean %.3f, range [%.3f .. %.3f] (dial %.0f%%)"
              % (sum(_pvy) / len(_pvy), min(_pvy), max(_pvy), oar_pivot))
    print("VEHICLE ROWING: recovered %d oar(s) from %d part(s) into individual bones" % (len(oar_bake), len(_oar_objs)))

bpy.ops.object.mode_set(mode='OBJECT')

# rigid skinning: each part full-weight on its bone (wheels/turret) or Root (body). TREAD parts skin
# PER-VERTEX into four regions: beyond the sprocket/idler centers -> that WHEEL's bone (the wrap arcs rotate
# with the wheel — no spoke penetration, wrapping for free), else top half -> Top bone, bottom half -> Bot bone.
_track_by_name = {t[0]: t for t in track_infos}
_tread_dirs = {}   # part -> (frontRampFlowDir, rearRampFlowDir) for degrees>0, filled at skinning
_band_rot = {}     # wrap bone -> radius the tread band rides at (for conveyor-pace rotation keying)
_link_pitch = {}   # part -> measured track-link pitch (conveyor advance = one pitch -> invisible restart)
_link_fund = {}    # part -> physical link length (autocorrelation fundamental) for rigid link cells
_band0 = {}        # part -> the band before the subdivision (bmesh), rigid links only: their template is cut from it
_link_jobs = {}    # part -> path-instanced rigid-link job (cells, ring path, rest transforms)


def _reduce_link(bo, keep, lv, owner, pct):
    """THE CATERPILLAR DIAL ON RIGID LINKS (2026-12-24): the template link - the faces `keep` of the band `bo`, each vertex
    at its path coordinates `lv` (along the path from the cell's centre in x, the band's own y, above the path in z: the link
    laid flat) - cut as a weld tier cuts a part: triangulated, coincident vertices welded within each material, the edges
    folded over 40 degrees marked sharp, every face smooth, then the DECIMATE modifier at the dial's ratio. Returns the new
    mesh (the caller removes it) and (raw, welded, target, final) vertex counts.
    The modifier is evaluated in a scene of its own: evaluated_depsgraph_get() on the working scene would evaluate every
    object there, in the middle of the skinning - here nothing but the link is touched (measured: a main-scene object's
    stale bound_box stays stale across this evaluation)."""
    bo.verts.index_update(); bo.faces.index_update()
    tb = bo.copy()                          # the same vertices, edges and faces in the same order
    tb.verts.index_update(); tb.faces.index_update()
    tb.verts.ensure_lookup_table()
    kf = set(f.index for f in keep)
    for v, (ds, hv) in lv.items():
        tv = tb.verts[v.index]
        tv.co.x = ds; tv.co.z = hv
    # the link alone: its faces, their edges and their vertices, in the band's order
    bmesh.ops.delete(tb, geom=[f for f in tb.faces if f.index not in kf], context='FACES_ONLY')
    bmesh.ops.delete(tb, geom=[v for v in tb.verts if not v.link_faces], context='VERTS')
    bmesh.ops.delete(tb, geom=[e for e in tb.edges if not e.link_faces], context='EDGES')
    me = bpy.data.meshes.new("HAFTreadLink")
    for m in owner.data.materials:
        me.materials.append(m)
    tb.to_mesh(me); tb.free()
    vraw = len(me.vertices)
    dim = max((max(v.co[k] for v in me.vertices) - min(v.co[k] for v in me.vertices)) for k in range(3)) or 1.0
    rb = bmesh.new(); rb.from_mesh(me)
    # TRIANGLES FIRST: the cut at the cell's ends leaves quads and five-sided faces, and the weld below is the weld tiers' -
    # theirs always meets triangles (the importer makes nothing else), where the triangulation after it has nothing to do
    bmesh.ops.triangulate(rb, faces=list(rb.faces))
    bym = {}
    for v in rb.verts:                      # weld WITHIN each material only, as the weld tiers do
        ls = v.link_loops
        if not ls:
            continue
        m0 = ls[0].face.material_index
        if all(l.face.material_index == m0 for l in ls[1:]):
            bym.setdefault(m0, []).append(v)
    for vs in bym.values():
        bmesh.ops.remove_doubles(rb, verts=vs, dist=dim * 1e-5)
    for e in rb.edges:
        if len(e.link_faces) == 2:
            fa = e.calc_face_angle(None)
            if fa is not None and fa > math.radians(40.0):
                e.smooth = False
    rb.to_mesh(me); rb.free()
    for p in me.polygons:
        p.use_smooth = True
    vmid = len(me.vertices)
    target = max(8, int(vmid * (1.0 - pct / 100.0)))
    if vmid > target:
        ob = bpy.data.objects.new("HAFTreadLink", me)
        sc = bpy.data.scenes.new("HAFTreadLink")
        sc.collection.objects.link(ob)
        dm = ob.modifiers.new("HAFReduce", 'DECIMATE')
        dm.ratio = max(0.02, float(target) / float(vmid))
        sc.view_layers[0].update()          # this scene's own depsgraph: the link and nothing else
        dg = sc.view_layers[0].depsgraph
        out = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        bpy.data.objects.remove(ob, do_unlink=True)
        bpy.data.scenes.remove(sc)
        bpy.data.meshes.remove(me)
        me = out
    return me, vraw, vmid, target, len(me.vertices)


def _tread_circuit_cycles(length, pace, wheel_pace):
    pace = max(1e-6, pace)
    cycles = length / pace
    if cycles <= 1.0:
        return 1
    rounded = round(cycles)
    if not wheel_pace:
        return rounded
    fewer = math.floor(cycles)
    more = fewer + 1
    # Compare speed errors directly. Adjacent cycle counts are not evenly spaced in speed.
    fast_error = length / fewer - pace
    slow_error = pace - length / more
    return fewer if fast_error < slow_error else more if slow_error < fast_error else rounded


if tread_links:
    # All role bones exist now. Only the actual legacy carriers will be removed when
    # link jobs are installed; wheels alone omit trails, recoil, oars, sails, etc.
    _carrier_names = {name for info in track_infos for name in info[1] if arm_data.bones.get(name) is not None}
    _rigid_budget = _rigid_link_budget(len(arm_data.bones), len(_carrier_names), len(track_infos), _BONE_BUDGET)
for o in objs:
    if o.name in oar_by_name:
        # OARS skin PER-VERTEX into their individual oar bones (like treads, one mesh -> many bones)
        for g in list(o.vertex_groups):
            o.vertex_groups.remove(g)
        _obygrp = {}
        for _vi, _bn in oar_skin.get(o.name, {}).items():
            _obygrp.setdefault(_bn, []).append(_vi)
        for _bn, _vis in _obygrp.items():
            o.vertex_groups.new(name=_bn).add(_vis, 1.0, 'REPLACE')
        md = o.modifiers.new("Armature", 'ARMATURE'); md.object = arm
        o.parent = arm
        continue
    if o.name in _track_by_name:
        _tn, _tnames, _fcl, _rcl, _tc, _rfcl, _rrcl = _track_by_name[o.name]
        _botb, _topb, _rampfb, _ramprb, _ramprtb, _wrapfb, _wraprb, _wrapgfb, _wrapgrb = _tnames
        for g in list(o.vertex_groups):
            o.vertex_groups.remove(g)
        # SUBDIVIDE long tread edges first (tear-finder verdict on the low-poly Jagdpanzer tread: one edge
        # spanned ~70 deg of idler wrap arc, so wrap/shuttle boundaries jumped across a single edge no matter
        # where they were placed). Midpoint cuts are shape-preserving; target edge <= ~1/3 wrap radius so the
        # blend annulus actually contains vertices.
        # MEASURE THE LINK PITCH before subdividing (midpoint verts would pollute the period): the tread teeth
        # repeat along the bottom run — circular autocorrelation of vert x's finds the period. The conveyor
        # advance is then set to EXACTLY one link pitch, so the loop-restart snap maps the pattern onto itself
        # (the vanilla recipe) instead of jerking by a fraction of a link.
        _zs = [_v.co.z for _v in o.data.vertices]
        _xs_all = [_v.co.x for _v in o.data.vertices]
        _zlo, _zhi = min(_zs), max(_zs)
        _xlo, _xhi = min(_xs_all), max(_xs_all)
        _xspan = _xhi - _xlo
        _xs = [_v.co.x for _v in o.data.vertices
               if _v.co.z < _zlo + 0.12 * (_zhi - _zlo)
               and _xlo + 0.25 * _xspan < _v.co.x < _xhi - 0.25 * _xspan]
        _pitch, _fund, _best = 0.0, 0.0, 0.0
        if len(_xs) >= 24:
            _best, _scores = 0.0, []
            _pc = 0.04
            while _pc <= 0.5:
                _sr = sum(math.cos(2 * math.pi * _x / _pc) for _x in _xs)
                _si = sum(math.sin(2 * math.pi * _x / _pc) for _x in _xs)
                _R = math.sqrt(_sr * _sr + _si * _si) / len(_xs)
                _scores.append((_pc, _R))
                _best = max(_best, _R)
                _pc += 0.002
            # take the SMALLEST period still scoring near the max: sub-harmonics of the link (cleat+gap
            # features) map the pattern almost onto itself at a fraction of the motion — the Jagdpanzer's
            # 0.512 link has a near-perfect 0.256 half-repeat (R=0.976), which halves the loop deformation
            # vs full-pitch while keeping the restart invisible
            if _best > 0.3:
                _cands = [_pc for _pc, _R in _scores if _R >= 0.95 * _best]
                if _cands:
                    _pitch = min(_cands)
                # the FUNDAMENTAL (largest strong period) = the physical link length, used to cut the mesh
                # into rigid link cells; the advance uses the smallest sub-grid (least motion) instead
                for _pc, _R in reversed(_scores):
                    if _R >= 0.85 * _best:
                        _fund = _pc
                        break
        _link_pitch[_tn] = _pitch
        _link_fund[_tn] = _fund
        print("VEHICLE tread '%s' link pitch: %.3f, physical link %.3f (from %d bottom-run verts)"
              % (o.name, _pitch, _fund, len(_xs)))
        import bmesh
        _wrap_rs = [(_c["m"] * 0.5) for _c in (_fcl, _rcl) if _c is not None and _c.get("m", 0.0) > 1e-6]
        _thr = max(0.06, 0.35 * min(_wrap_rs)) if _wrap_rs else 0.15
        _nv0 = len(o.data.vertices)
        if tread_links and (_fund > 0.03 or tread_link_count > 0):
            # the band as modelled: rigid links cut their template from it (below); the subdivided band only measures
            _band0[o.name] = bmesh.new(); _band0[o.name].from_mesh(o.data)
        _bm = bmesh.new(); _bm.from_mesh(o.data)
        for _pass in range(3):
            _long = [e for e in _bm.edges if (e.verts[0].co - e.verts[1].co).length > _thr]
            if not _long:
                break
            bmesh.ops.subdivide_edges(_bm, edges=_long, cuts=1, use_grid_fill=True)
        _bm.to_mesh(o.data); _bm.free()
        print("VEHICLE tread '%s' subdivided: %d -> %d verts (edge target %.3f)"
              % (o.name, _nv0, len(o.data.vertices), _thr))
        # v4 (field-tuned): SIX regions with boundaries at the wheel TANGENT points, where surface velocities
        # naturally match — sprocket/idler wraps rotate with those wheels; the DIAGONAL RAMPS between them and
        # the first/last ROAD wheel slide along their own slope; top/bottom straights shuttle horizontally.
        # (v3's every-wheel carriers created shear boundaries mid-run — reverted.)
        _side_cls = _track_cls[_tn]
        # wrap arcs ride the DEDICATED wrap bones (small tread quantum), never the visible wheel bones
        _sprb = _wrapfb if _fcl is not None else _botb
        _idlb = _wraprb if _rcl is not None else _botb
        # first/last road wheel: the SAME clusters the wrap bones were created against (stored at bone time)
        _roadF, _roadR = _rfcl, _rrcl
        # flow directions for degrees>0 (bottom runs backward): front ramp = sprocket -> first road wheel,
        # rear ramp = last road wheel -> idler (continuing the backward+up circulation). RIM-TO-RIM, not
        # center-to-center (fold-finder: center-based dirs made the front ramp flow 39 deg downhill when the
        # tread's actual slope — sprocket bottom rim to road-wheel ground rim — is ~24 deg; the spurious
        # vertical component stepped/folded the ramp<->bottom seam).
        def _rim_dir(_a, _b, _asign, _bsign):
            # direction from wheel _a's rim to wheel _b's rim (+1 = top rim, -1 = bottom rim), y flattened
            _az = _a["c"].z + _asign * _a["m"] * 0.5
            _bz = _b["c"].z + _bsign * _b["m"] * 0.5
            _v = Vector((_b["c"].x - _a["c"].x, 0.0, _bz - _az))
            return _v.normalized() if _v.length > 1e-6 else Vector((-1, 0, 0))
        _fdir = (_rim_dir(_fcl, _roadF, -1, -1) if (_fcl and _roadF and _roadF is not _fcl) else Vector((-1, 0, 0)))
        _rdir = (_rim_dir(_roadR, _rcl, -1, -1) if (_rcl and _roadR and _roadR is not _rcl) else Vector((-1, 0, 0)))
        # UPPER-REAR slope (field finding: "the track runs off at the upper back"): from the idler UP-FORWARD to
        # the rearmost return roller — part of the TOP circulation (flows forward), not the rear ramp's backward.
        _high_cls = [cl for cl in _side_cls if cl["c"].z > _tc.z and cl is not _fcl and cl is not _rcl]
        _rollR = min(_high_cls, key=lambda cl: cl["c"].x) if _high_cls else None
        _rtdir = (_rim_dir(_rcl, _rollR, 1, 1) if (_rcl and _rollR) else Vector((1, 0, 0)))
        _tread_dirs[_tn] = (_fdir, _rdir, _rtdir)
        _names = {_botb, _topb, _rampfb, _ramprb, _ramprtb, _sprb, _idlb, _wrapgfb, _wrapgrb}
        # SORTED: a set's iteration order follows Python's randomized string hash, so the group indices (and every
        # vertex's group order) changed from run to run (found sizing the d6 port, 2026-10-17; fixed 2026-11-06)
        _vgs = {n: o.vertex_groups.new(name=n) for n in sorted(_names)}
        _spr_c, _spr_r = (_fcl["c"], _fcl["m"] * 0.5) if _fcl else (Vector((1e9,) * 3), 0.0)
        _idl_c, _idl_r = (_rcl["c"], _rcl["m"] * 0.5) if _rcl else (Vector((1e9,) * 3), 0.0)

        # SELF-CALIBRATED wrap band (the idler crumple, seen in renders): the capture radii were expressed in
        # WHEEL radii, assuming the tread hugs the rim like it hugs the sprocket teeth — but the Jagdpanzer
        # idler is a small wheel with the track standing ~1.7 r off its rim, so most of its real wrap arc never
        # got wheel weight and was shredded between shuttle regions. Measure the tread's OWN radial band in the
        # wheel's pure-wrap sector (front half for the sprocket, rear half for the idler) and capture to that.
        def _wrap_band(_wc, _r0, _sgn):
            if _r0 <= 0.0:
                return (0.0, 0.0)
            _ds = []
            for _v in o.data.vertices:
                _p = Vector(_v.co)
                if _sgn * (_p.x - _wc.x) < 0.3 * _r0:
                    continue   # only the unambiguous wrap half — nothing else lives there
                if _p.z < _wc.z - _r0 * 2.2 or _p.z > _wc.z + _r0 * 2.2:
                    continue
                _d = (_p - _wc).length
                if _d < 2.4 * _r0:
                    _ds.append(_d)
            if len(_ds) < 8:
                return (_r0 * 1.15, _r0 * 1.4, _r0 * 1.1)
            _ds.sort()
            _lo = _ds[int(0.05 * (len(_ds) - 1))]   # inner face of the tread band
            _hi = _ds[int(0.95 * (len(_ds) - 1))]   # outer face of the tread band
            return (_hi * 1.02, _hi * 1.02 + 0.4 * _r0, 0.5 * (_lo + _hi))
        _full_f, _fade_f, _rot_f = _wrap_band(_spr_c, _spr_r, 1.0)
        _full_r, _fade_r, _rot_r = _wrap_band(_idl_c, _idl_r, -1.0)

        # road-wheel bend bands: measured DIRECTLY UNDER the wheel (its wrap is the bottom contact arc where
        # the ramp folds around it; the side-sector sampler would sweep up the ramp and overestimate)
        def _under_band(_cl):
            if _cl is None or _cl is _fcl or _cl is _rcl:
                return (Vector((1e9,) * 3), 0.0, 0.0, 0.0, 0.0)
            _c = _cl["c"]; _r = _cl["m"] * 0.5
            _ds = []
            for _v in o.data.vertices:
                _p = Vector(_v.co)
                if abs(_p.x - _c.x) < 0.6 * _r and _p.z < _c.z:
                    _d = (_p - _c).length
                    if _d < 2.4 * _r:
                        _ds.append(_d)
            if len(_ds) < 8:
                return (_c, _r, _r * 1.15, _r * 1.5, _r * 1.1)
            _ds.sort()
            _lo = _ds[int(0.05 * (len(_ds) - 1))]
            _hi = _ds[int(0.95 * (len(_ds) - 1))]
            # fade width must span MULTIPLE mesh edges (0.3 r was narrower than one edge — the blend corridor
            # between this wheel and the idler was jumped entirely by a single edge: 1.00<->1.00 seam)
            return (_c, _r, _hi * 1.02, _hi * 1.02 + 0.7 * _r, 0.5 * (_lo + _hi))
        _rf_c, _rf_r, _full_gf, _fade_gf, _rot_gf = _under_band(_roadF)
        _rr_c, _rr_r, _full_gr, _fade_gr, _rot_gr = _under_band(_roadR)
        # the advance this loop will use (pitch-matched when plausible) — exit fades must complete one
        # advance-length UPSTREAM of the exit tangent, or rotating verts get carried PAST the exit during
        # the loop (the tread visibly drooped BELOW the front road wheel and slacked off the idler top)
        _pm = _link_pitch.get(_tn, 0.0)
        _adv_est = _pm if 0.04 <= _pm <= 0.3 else math.pi * max(cl["m"] for cl in _tread_wheels) * (abs(degrees) / 3.0) / 360.0
        # speed match must use the radius the TREAD RIDES AT (the measured band), not the wheel rim — road
        # wheels/idler stand well off their rims, so rim-based rotation ran the wrap 20-60% faster than the
        # conveyor. Stored per wrap bone for the keying pass.
        _band_rot[_wrapfb] = _rot_f
        _band_rot[_wraprb] = _rot_r
        _band_rot[_wrapgfb] = _rot_gf
        _band_rot[_wrapgrb] = _rot_gr
        print("VEHICLE tread '%s' wrap bands: sprocket %.2f/%.2f (r=%.2f), idler %.2f/%.2f (r=%.2f), roadF %.2f/%.2f (r=%.2f), roadR %.2f/%.2f (r=%.2f)"
              % (o.name, _full_f, _fade_f, _spr_r, _full_r, _fade_r, _idl_r,
                 _full_gf, _fade_gf, _rf_r, _full_gr, _fade_gr, _rr_r))

        def _shuttle_region(_p):
            # RampF = ONLY the descending front ramp, BELOW the sprocket center (tear-finder verdict: the old
            # condition also swallowed the TOP RUN's front end, flowing it down-back against the sprocket's
            # forward top — 0.43-unit tears). Above the sprocket center the front column belongs to Top.
            if (_roadF is not None and _p.x > _roadF["c"].x and _p.z > _roadF["c"].z
                    and (_fcl is None or _p.z < _fcl["c"].z)):
                return _rampfb
            if _roadR is not None and _p.x < _roadR["c"].x and _rcl is not None and _p.z > _rcl["c"].z:
                return _ramprtb   # upper-rear slope: above the IDLER's center — flows forward with the top run
            if _roadR is not None and _p.x < _roadR["c"].x and _p.z > _roadR["c"].z:
                return _ramprb
            return _topb if _p.z > _tc.z else _botb

        # BLENDED boundaries (field finding: the rear kinked where wrap met ramp): inside the wheel radius =
        # full wheel; an annulus out to 1.6 r fades wheel -> shuttle linearly, so the wrap-to-run transition
        # interpolates smoothly instead of folding at a hard cut (real-rig smooth skinning, minimal form).
        _stats = {}
        _wmap = [dict() for _ in range(len(o.data.vertices))]
        for _v in o.data.vertices:   # transforms were applied — local == world
            _p = Vector(_v.co)
            _caps = []
            for _wc, _d0, _r0, _wb, _sd, _full, _fade, _road in (
                    (_spr_c, (_p - _spr_c).length, _spr_r, _sprb, 1.0, _full_f, _fade_f, False),
                    (_idl_c, (_p - _idl_c).length, _idl_r, _idlb, -1.0, _full_r, _fade_r, False),
                    (_rf_c, (_p - _rf_c).length, _rf_r, _wrapgfb, 1.0, _full_gf, _fade_gf, True),
                    (_rr_c, (_p - _rr_c).length, _rr_r, _wrapgrb, -1.0, _full_gr, _fade_gr, True)):
                if _r0 <= 0.0 or _full <= 0.0:
                    continue
                # tread that merely PASSES UNDER a raised wrap wheel is straight-run material, not wrap — radial
                # capture alone grabbed it and rotated it into a tear. A wheel only carries verts at wrap
                # height: above its band's lower edge minus a small margin. FEATHERED over 0.2 r (a binary cut
                # landed mid-tread-thickness under the sprocket: bottom face Bot 1.00, top face wheel 1.00 —
                # crisp tear between the tread's own faces).
                _hz = (_p.z - (_wc.z - _fade)) / (0.2 * _r0)
                if _hz <= 0.0:
                    continue
                _fh = min(1.0, _hz)
                _fa = _fh
                if _road:
                    # road-wheel bend: wrap only the BOTTOM contact arc — fade out above axle height where the
                    # tread is ramp/straight-run material
                    if _p.z > _wc.z + 0.4 * _r0:
                        continue
                    if _p.z > _wc.z:
                        _fa *= 1.0 - (_p.z - _wc.z) / (0.4 * _r0)
                    # ...and only on the wheel's BEND side (toward its ramp). FLOW-AWARE exit (user: "make the
                    # track tighter"): the front road wheel RELEASES tread at bottom-dead-center — a vert still
                    # wheel-weighted there gets rotated PAST BDC and dips BELOW the ground line (the droop under
                    # the wheels). Hard-cut at BDC, ramp the weight in over one advance-length upstream so every
                    # vert has handed off to Bot by the time the loop carries it to the exit. The rear road
                    # wheel's BDC is an ENTRY (flow runs backward into its bend) — no dip there, same gate is
                    # safe.
                    _s = _sd * (_p.x - _wc.x)
                    if _s <= 0.0:
                        continue
                    if _s < _adv_est:
                        _fa *= _s / _adv_est
                    if _fa <= 0.0:
                        continue
                elif _p.z > _wc.z:
                    # ANGULAR feather (tear-finder: the idler kept grabbing its upper-FRONT quadrant — tread
                    # that has already exited the wrap toward the return roller — and rotated it forward-DOWN
                    # against RampRT's forward-up flow). The wrap tops out at the sprocket's FRONT half / the
                    # idler's REAR half; only ABOVE center (below, both sides legitimately hold the bottom/ramp
                    # tangents). Fade over 0.5 r rather than hard-cut — a binary gate left 1.00<->1.00 crisp
                    # boundaries that tore. The IDLER's top boundary is an EXIT (its top surface moves forward,
                    # INTO the feather) — retreat its margin one advance-length upstream so verts hand off
                    # before the loop carries them past (the slack off the idler top). The sprocket's top
                    # boundary is an ENTRY (surface moves forward, AWAY from its rear feather) — full margin.
                    _mrg = 0.35 * _r0 if _sd > 0 else max(-0.4 * _r0, 0.35 * _r0 - _adv_est)
                    _ex = -(_sd * (_p.x - _wc.x)) - _mrg
                    if _ex > 0.0:
                        _fa *= 1.0 - _ex / (0.5 * _r0)
                        if _fa <= 0.0:
                            continue
                # the tread's wrap ARC must be FULL wheel weight or the rotating wheel penetrates it (the v6
                # regression). Full out to the MEASURED band's outer face, then fade into the shuttle region.
                _w = None
                if _d0 <= _full:
                    _w = _fa
                elif _d0 <= _fade:
                    # WHEEL-BIASED fade (v8: penetration at the bottom wrap): a linear rotation/translation blend
                    # takes the CHORD and dips INSIDE the wheel rim — quadratic falloff keeps blend verts hugging
                    # the arc longer (a slight outward bulge reads fine; an inward dip through the rim does not).
                    _t = (_d0 - _full) / max(1e-6, _fade - _full)
                    _w = (1.0 - _t * _t) * _fa
                if _w is not None and _w > 0.001:
                    _caps.append((_wb, _w))
            # COMBINE overlapping wheel claims instead of first-wins (tear-finder: the idler and the rear road
            # wheel both fully claimed adjacent verts in their overlap corridor — two different rotations met
            # at a hard 1.00<->1.00 handoff). Both are speed-matched, so an LBS average transitions smoothly
            # along the corridor; any weight left over goes to the shuttle region.
            if not _caps:
                _pairs = [(_shuttle_region(_p), 1.0)]
            else:
                _tot = sum(_w for _, _w in _caps)
                if _tot >= 0.999:
                    _pairs = [(_b, _w / _tot) for _b, _w in _caps]
                else:
                    _pairs = _caps + [(_shuttle_region(_p), 1.0 - _tot)]
            _wmap[_v.index] = {_gn: _w for _gn, _w in _pairs if _w > 0.001}
        # LAPLACIAN WEIGHT SMOOTHING — one gentle pass to iron capture noise before the cells lock in
        _nbr = [[] for _ in range(len(o.data.vertices))]
        for _e in o.data.edges:
            _a, _b = _e.vertices
            _nbr[_a].append(_b); _nbr[_b].append(_a)
        for _it in range(1):
            _new = []
            for _vi in range(len(_wmap)):
                if not _nbr[_vi]:
                    _new.append(_wmap[_vi]); continue
                _acc = {}
                for _g, _w in _wmap[_vi].items():
                    _acc[_g] = _acc.get(_g, 0.0) + 0.5 * _w
                _sh = 0.5 / len(_nbr[_vi])
                for _nb in _nbr[_vi]:
                    for _g, _w in _wmap[_nb].items():
                        _acc[_g] = _acc.get(_g, 0.0) + _sh * _w
                _tt = sum(_acc.values()) or 1.0
                _new.append({_g: _w / _tt for _g, _w in _acc.items() if _w / _tt > 0.005})
            _wmap = _new
        # LINK-RIGID CELLS (user verdict: continuous-band deformation reads as a LOOSE track no matter how
        # smooth). Real (and vanilla) tracks are RIGID LINKS articulating at pins: cut the loop into
        # link-length cells along its path and give every vert in a cell the cell's AVERAGE weights — each
        # molded link then moves rigidly (tight), and all deformation concentrates into the recessed gaps
        # between cleats where a real track hinges anyway.
        _fund_p = _link_fund.get(_tn, 0.0)
        _counted = tread_link_count > 0   # treadlinks=: the loop is that many links long, measured pitch or none
        if _fund_p > 0.03 or _counted:
            import bisect as _bs
            # BELT-AROUND-PULLEYS path (link-probe verdict: the theta-around-centroid parameterization merges
            # distinct path sections at the CONCAVE rear — a radial ray crosses the band twice near the raised
            # idler — scattering links). We know every wheel center AND the tread-band radius at each; the true
            # path is the classic belt construction: CCW-ordered circles joined by external tangents + wrap
            # arcs. Exact straights, exact arcs, immune to concavity.
            _sto = max(0.03, (_rot_r - _idl_r) if (_idl_r > 0.0 and _rot_r > _idl_r) else 0.08)
            _circ = []
            _circ_kind = []   # per circle: 0 = a carrier (kept), 1 = a top roller, 2 = a road wheel (the reflex test below may leave out 1 and 2)
            if _fcl is not None and _rot_f > 0.02:
                _circ.append((_spr_c.x, _spr_c.z, _rot_f)); _circ_kind.append(0)
            for _cl2 in sorted(_high_cls, key=lambda _c2: -_c2["c"].x):   # top rollers, front -> rear
                _circ.append((_cl2["c"].x, _cl2["c"].z, _cl2["m"] * 0.5 + _sto)); _circ_kind.append(1)
            if _rcl is not None and _rot_r > 0.02:
                _circ.append((_idl_c.x, _idl_c.z, _rot_r)); _circ_kind.append(0)
            if _rr_r > 0.0 and _rot_gr > 0.02:
                _circ.append((_rr_c.x, _rr_c.z, _rot_gr)); _circ_kind.append(2)
            if _rf_r > 0.0 and _rot_gf > 0.02:
                _circ.append((_rf_c.x, _rf_c.z, _rot_gf)); _circ_kind.append(2)
            _ncr = len(_circ)
            while True:
                _norms = []
                for _i in range(_ncr):
                    _x1, _z1, _r1 = _circ[_i]; _x2, _z2, _r2 = _circ[(_i + 1) % _ncr]
                    _dxb, _dzb = _x2 - _x1, _z2 - _z1
                    _db = math.hypot(_dxb, _dzb) or 1e-9
                    _exb, _ezb = _dxb / _db, _dzb / _db
                    _cpb = max(-1.0, min(1.0, (_r1 - _r2) / _db))
                    _spb = math.sqrt(1.0 - _cpb * _cpb)
                    # unit normal to the external tangent, pointing outward (right of CCW travel)
                    _norms.append((_exb * _cpb + _ezb * _spb, _ezb * _cpb - _exb * _spb))
                # A TOP ROLLER THE BELT CANNOT BEAR ON (2026-12-07, a T-28: "something weird going on at some of the
                # wheels"): a roller under the line between its neighbours' tops asks the belt for a bend the other way,
                # and the arc below, which only turns one way, answers with all but a full turn - a loop of links round
                # the roller. Such a roller is left out of the belt, the one with the longest turn first (leaving it out
                # moves its neighbours' lines); the band's own centre line, which the path is pulled onto further down,
                # still dips to it. A road wheel that does not reach the band's line is the same case from below (review,
                # 2026-12-08: a small wheel under the track's centre made the same loop); the two carriers are never left out.
                _reflex = -1; _reflex_sweep = math.pi
                for _i in range(_ncr if _ncr > 2 else 0):
                    if _circ_kind[_i] == 0:
                        continue
                    _na = _norms[(_i - 1) % _ncr]; _nd = _norms[_i]
                    _a0b = math.atan2(_na[1], _na[0]); _a1b = math.atan2(_nd[1], _nd[0])
                    while _a1b < _a0b - 1e-9:
                        _a1b += 2 * math.pi
                    if _a1b - _a0b > _reflex_sweep:
                        _reflex = _i; _reflex_sweep = _a1b - _a0b
                if _reflex < 0:
                    break
                if _circ_kind[_reflex] == 1:
                    print("VEHICLE tread '%s' top roller at x=%.2f lies under the belt's line between its neighbours: the path passes over it (no wrap round it)"
                          % (o.name, _circ[_reflex][0]))
                else:
                    print("VEHICLE tread '%s' road wheel at x=%.2f does not reach the belt's line between its neighbours: the path passes under it (no wrap round it)"
                          % (o.name, _circ[_reflex][0]))
                del _circ[_reflex]; del _circ_kind[_reflex]; _ncr = len(_circ)
            _raw = []
            _arc_ranges_raw = []   # (s_start, s_end) of each wheel-wrap ARC in raw path length (v2 hybrid)
            _cum = [0.0]

            def _rawadd(_p):
                if _raw:
                    _cum.append(_cum[-1] + (_p - _raw[-1]).length)
                _raw.append(_p)
            for _i in range(_ncr):
                _xc, _zc, _rc2 = _circ[_i]
                _na = _norms[(_i - 1) % _ncr]   # arrival normal
                _nd = _norms[_i]                # departure normal
                _a0b = math.atan2(_na[1], _na[0])
                _a1b = math.atan2(_nd[1], _nd[0])
                while _a1b < _a0b - 1e-9:
                    _a1b += 2 * math.pi
                _steps = max(1, int((_a1b - _a0b) * _rc2 / 0.02))
                _arc_s0 = None
                for _k in range(_steps):
                    _ab = _a0b + (_a1b - _a0b) * _k / _steps
                    _rawadd(Vector((_xc + _rc2 * math.cos(_ab), 0.0, _zc + _rc2 * math.sin(_ab))))
                    if _arc_s0 is None:
                        _arc_s0 = _cum[-1]   # AFTER the first sample: the preceding segment jump stays OUTSIDE the arc range
                _rawadd(Vector((_xc + _rc2 * _nd[0], 0.0, _zc + _rc2 * _nd[1])))
                _arc_ranges_raw.append((_arc_s0, _cum[-1]))
            _SP = [0.0]
            for _k in range(len(_raw)):
                _SP.append(_SP[-1] + (_raw[(_k + 1) % len(_raw)] - _raw[_k]).length)
            _LP = _SP[-1]
            # uniform arc-length resample (no smoothing needed — the belt is already exact)
            _M = 512
            _pts = []
            for _m in range(_M):
                _sT = _m / _M * _LP
                _k = min(len(_raw) - 1, max(0, _bs.bisect_right(_SP, _sT) - 1))
                _seg = _SP[_k + 1] - _SP[_k]
                _fr = ((_sT - _SP[_k]) / _seg) if _seg > 1e-9 else 0.0
                _pts.append(_raw[_k].lerp(_raw[(_k + 1) % len(_raw)], _fr))
            _S = [0.0] * (_M + 1)
            for _i in range(_M):
                _S[_i + 1] = _S[_i] + (_pts[(_i + 1) % _M] - _pts[_i]).length
            _L = _S[_M]
            if _counted:
                # said, with what the band measures: a count over a molded link is a choice, and the log should show it
                print("VEHICLE tread '%s' RIGID LINKS count: %d link(s) asked by 'Links per track'; the measured link %s"
                      % (o.name, tread_link_count, ("is %.3f" % _fund_p) if _fund_p > 0.03 else "was not found"))
                # the link the count makes, on the belt round the wheels: a loop has at least 4 links and at most what the bone
                # wall leaves (the smoothing window below reads this length)
                _fund_p = _L / max(4, min(tread_link_count, _rigid_budget))
            # QUARTER-LINK cells: wraps around wheels render as polygons with one facet per cell — full-link
            # cells made the sprocket wrap read chunky, half-link was better, quarter-link (user request) makes
            # the wrap facets ~15 deg. Straight runs are unaffected (rigid transport shows no cell boundaries
            # on a straight). The conveyor advances CELLS_PER_LINK cells per loop = one full link, keeping
            # speed and exact restart. NOTE the bone budget (_BONE_BUDGET, the index-127 wall): quarter-link cells
            # were 216 link bones on the pre-hybrid Jagdpanzer; the v2 hybrid below bones only the wrap arcs, and
            # link mode DELETES the unused legacy tread bones (18).
            _CPL = tread_cells_per_link   # cells per link — the Lab's "Tread detail" bones dial (links mode: the length of a rigid link, clamped to the bone wall below)

            def _project(_ptsP, _SP2):
                # per-vert path parameter: nearest path sample (XZ plane)
                _out = []
                for _v in o.data.vertices:
                    _vx, _vz = _v.co[0], _v.co[2]
                    _bd, _bm = 1e18, 0
                    for _m in range(len(_ptsP)):
                        _pp = _ptsP[_m]
                        _dd = (_pp.x - _vx) * (_pp.x - _vx) + (_pp.z - _vz) * (_pp.z - _vz)
                        if _dd < _bd:
                            _bd, _bm = _dd, _m
                    _out.append(_SP2[_bm])
                return _out
            _s_of = _project(_pts, _S)
            # REFIT the path through the MESH'S OWN CENTERLINE (user: "make the track tighter"): the analytic
            # belt is idealized — real standoffs and top-run SAG deviate from it, and wherever they do the
            # links drift off the modeled line mid-loop and snap back at restart (reads as slack). The belt's
            # nearest-point projection is a concavity-safe parameterization, so refit: per-s-bin centroids of
            # the tread verts = the artist's actual line (sag included), lightly smoothed, then re-project.
            _cbx = [0.0] * _M; _cbz = [0.0] * _M; _cbc = [0] * _M
            for _vi, _v in enumerate(o.data.vertices):
                _bi = min(_M - 1, int(_s_of[_vi] / _L * _M))
                _cbx[_bi] += _v.co[0]; _cbz[_bi] += _v.co[2]; _cbc[_bi] += 1
            _ctr_pts = []
            for _i in range(_M):
                if _cbc[_i]:
                    _ctr_pts.append(Vector((_cbx[_i] / _cbc[_i], 0.0, _cbz[_i] / _cbc[_i])))
                else:
                    _ctr_pts.append(None)
            if _counted:
                # A COUNTED TREAD'S CENTRE LINE IS THE MIDDLE OF THE BAND'S THICKNESS (2026-12-25), not the vertices' mean. The
                # mean follows whichever vertices a sample happens to hold: on a band with few of them - the half-track's two
                # smooth layers, an inner band and an outer pad - one stretch of samples holds inner vertices and the next
                # outer ones, and the centre line wanders by centimetres over a few links (the links' chords over its flat
                # ground run tilted by up to 0.11; no window removes that without flattening a belly that IS curved - a
                # window of an eighth of the loop levelled the half-track and cut the Mark I's links in half). The middle of
                # the thickness does not depend on how many vertices a layer has: per sample the lowest and the highest
                # vertex above the belt, taken over the samples within the band's longest edge each side (so every edge of
                # the band has a vertex in the window), and the point half way between them. On the half-track the
                # template's fitted slope is -0.002 and -0.003, at 138 units and re-exported in metres alike, and the top
                # and bottom runs render as straight bands. A sample with no vertex in its window is filled from its neighbours below.
                def _nrm_at(_m):
                    _tp = _pts[(_m + 1) % _M] - _pts[(_m - 1) % _M]
                    _tp = _tp.normalized() if _tp.length > 1e-9 else Vector((1, 0, 0))
                    return Vector((-_tp.z, 0.0, _tp.x))
                _nrm = [_nrm_at(_m) for _m in range(_M)]
                # STRAYS ARE CLIPPED FIRST (the second review, 2026-12-25): a lowest and a highest vertex have no tolerance - one
                # small triangle 0.2 inside the loop over the ground run moved the line by half its distance and the template
                # was "levelled" by a slope of 0.12 it did not have. A height below the band's fifth percentile or above its
                # ninety-fifth, taken over all the tread's vertices, counts as that percentile: a few vertices off the band
                # move nothing, and the two surfaces of a band each hold far more than a twentieth of its vertices. (Geometry
                # that is no track but holds many vertices - a mudguard fused into the part - still moves it, as it moves
                # the mean: that is the marking's to fix.)
                _hof = []
                for _vi, _v in enumerate(o.data.vertices):
                    _bi = min(_M - 1, int(_s_of[_vi] / _L * _M))
                    _hof.append(Vector((_v.co[0] - _pts[_bi].x, 0.0, _v.co[2] - _pts[_bi].z)).dot(_nrm[_bi]))
                _srt = sorted(_hof); _clip = int(0.05 * (len(_srt) - 1))
                _qlo = _srt[_clip] + 0.0; _qhi = _srt[len(_srt) - 1 - _clip] + 0.0   # + 0.0: a zero is +0 whichever of equal zeros the sort put there
                _hlo = [None] * _M; _hhi = [None] * _M
                for _vi in range(len(_hof)):
                    _bi = min(_M - 1, int(_s_of[_vi] / _L * _M))
                    _h = min(max(_hof[_vi], _qlo), _qhi)
                    if _hlo[_bi] is None or _h < _hlo[_bi]:
                        _hlo[_bi] = _h
                    if _hhi[_bi] is None or _h > _hhi[_bi]:
                        _hhi[_bi] = _h
                _wn = max((o.data.vertices[_e.vertices[0]].co - o.data.vertices[_e.vertices[1]].co).length for _e in o.data.edges)
                _kw = min(_M, int(_wn / (_L / _M)) + 1)
                _ctr_pts = []
                for _m in range(_M):
                    _lo = _hi = None
                    for _k in range(-_kw, _kw + 1):
                        _b = (_m + _k) % _M
                        if _hlo[_b] is None:
                            continue
                        if _lo is None or _hlo[_b] < _lo:
                            _lo = _hlo[_b]
                        if _hi is None or _hhi[_b] > _hi:
                            _hi = _hhi[_b]
                    _ctr_pts.append(None if _lo is None else _pts[_m] + _nrm[_m] * (0.5 * (_lo + _hi)))
            for _i in range(_M):   # fill gaps from circular neighbors
                if _ctr_pts[_i] is None:
                    _j = 1
                    while _ctr_pts[(_i + _j) % _M] is None:
                        _j += 1
                    _k2 = 1
                    while _ctr_pts[(_i - _k2) % _M] is None:
                        _k2 += 1
                    _pa, _pb = _ctr_pts[(_i - _k2) % _M], _ctr_pts[(_i + _j) % _M]
                    _ctr_pts[_i] = _pa.lerp(_pb, _k2 / (_k2 + _j))
            # DELTA formulation (narrow smoothing of the raw centerline crumpled the wraps — the per-bin
            # centroids wiggle at cleat frequency): keep the belt's EXACT arc geometry and add only the
            # WIDE-smoothed deviation of the mesh centerline from it. Sag/standoff corrections are long
            # wavelength and survive; cleat noise cancels inside the window (~one full link).
            _delta = [_ctr_pts[_m] - _pts[_m] for _m in range(_M)]
            _hw2 = max(4, int(round(_fund_p / (_L / _M))))   # one link of samples each side
            _dsm = [sum((_delta[(_m + _k) % _M] for _k in range(-_hw2, _hw2 + 1)), Vector((0, 0, 0))) / (2 * _hw2 + 1.0)
                    for _m in range(_M)]
            _pts = [_pts[_m] + _dsm[_m] for _m in range(_M)]
            _S = [0.0] * (_M + 1)
            for _i in range(_M):
                _S[_i + 1] = _S[_i] + (_pts[(_i + 1) % _M] - _pts[_i]).length
            _L = _S[_M]
            _s_of = _project(_pts, _S)
            _NC = max(8, int(round(_L / (_fund_p / _CPL))))
            # CELL-EXPLOSION CLAMP (the Bradley incident: its finely-molded links at detail 2 exploded to 278
            # bones, and the rig let it happen silently). This caps CELLS, not bones: the v2 hybrid below gives
            # bones only to the wrap-arc cells plus one shuttle per straight run, about a third of the cells. The
            # real limit is the bone-INDEX wall at 127 (see _BONE_BUDGET), checked on the finished armature —
            # which says when a rig is over it, rather than coarsening every tread that already fits.
            _non_link = len(cluster_bones) + 1 + (1 if turret_names else 0) + (1 if gun_names else 0)
            _link_budget = max(8, (240 - _non_link) // max(1, len(track_names)))
            _nl = _kph = 0
            if tread_links:
                # every cell is a bone here: the budget is the bone-index wall itself. The loop is _nl MOLDED links
                # long (the pattern's period: a copy of one link fits every place on the loop only at that length);
                # the detail dial asks for up to that many cells per link, the wall says how many fit.
                _link_budget = _rigid_budget
                if _link_budget < 4:
                    _error = "rigid links need at least 4 bones per track; the %d-bone budget leaves %d. Mark fewer separate animated parts." % (_BONE_BUDGET, _link_budget)
                    print("VEHICLE ERROR: " + _error)
                    raise RuntimeError(_error)
                _nl = max(4, tread_link_count if _counted else int(round(_L / _fund_p)))
                if _nl > _link_budget:
                    if _counted:
                        print("VEHICLE *** WARNING: tread '%s' RIGID LINKS count: the bone limit reduces %d requested links to %d per track."
                              % (o.name, _nl, _link_budget))
                    else:
                        print("VEHICLE *** WARNING: tread '%s' has %d links, the bone wall leaves %d per track - links are merged (%d bones), the molded pattern will not repeat exactly"
                              % (o.name, _nl, _link_budget, _link_budget))
                    _nl = _link_budget
                if _counted:
                    _fund_p = _L / _nl
                _kph = max(1, min(int(round(_CPL)), _link_budget // _nl))
                _NC = _nl * _kph
            if _NC > _link_budget:
                print("VEHICLE tread '%s' CELL CLAMP: %d cells -> %d (%d wheels+aux leave %d cells/track) — cells grow accordingly; lower Tread detail to regain smoothness headroom"
                      % (o.name, _NC, _link_budget, len(cluster_bones), _link_budget))
                _NC = _link_budget
            _cellL = _L / _NC
            # cut PHASE: try offsets and keep the one crossed by the fewest edges, so hinge cuts land in the
            # cleat GAPS instead of through cleats (the gamedev.tv seam lesson, applied to cells)
            _edges_ab = [(_e.vertices[0], _e.vertices[1]) for _e in o.data.edges]
            _best_off, _best_cross = 0.0, None
            for _k in range(24):
                _off = _k / 24.0 * _cellL
                _cross = 0
                for _a, _b in _edges_ab:
                    if int(((_s_of[_a] + _off) % _L) / _cellL) != int(((_s_of[_b] + _off) % _L) / _cellL):
                        _cross += 1
                if _best_cross is None or _cross < _best_cross:
                    _best_off, _best_cross = _off, _cross
            _cell_of = [min(_NC - 1, int(((_s_of[_vi] + _best_off) % _L) / _cellL)) for _vi in range(len(_wmap))]
            if tread_links:
                # PATH-INSTANCED LINKS, the T-62's shape made from one band. Three findings shaped this (2026-11-10,
                # each a render of the Jagdpanzer running a full circuit):
                #   1. faces shared by two cells stretch - a link must be its own piece of mesh;
                #   2. a band modelled in place has every link pre-bent to where it sits - a piece of the sprocket's arc
                #      stays an arc on the ground - so a link must be FLAT, laid on the chord between its two pins;
                #   3. the source band has stretches with next to no geometry (hidden under the side skirts), and a full
                #      circuit carries them into view - so every link must be a COPY of one complete link.
                # So: the loop is _nl molded links long; one complete, straight link of the ground run is the TEMPLATE
                # (its _kph cells, when the bone wall leaves room for more than one bone per link); every link of the
                # loop is a copy of it, each vertex keeping its distance ALONG the path from its cell's centre and its
                # height ABOVE the path, laid out on its cell's chord. The original band's faces are then removed.
                import bmesh as _bml
                _bm = _bml.new(); _bm.from_mesh(o.data)   # the subdivided band: measures (cells, the template link, its slope)
                _bo = _band0.pop(o.name)                  # the band as modelled: the template is CUT from it
                _hl = 0.5 * _cellL

                def _pe(_sq):
                    _sq = _sq % _L
                    _b = min(_M - 1, max(0, _bs.bisect_right(_S, _sq) - 1)); _b2 = (_b + 1) % _M
                    _sg = _S[_b + 1] - _S[_b]
                    _fq = ((_sq - _S[_b]) / _sg) if _sg > 1e-9 else 0.0
                    return _pts[_b].lerp(_pts[_b2], _fq)

                def _s_at(_x, _z):
                    _bd, _bmi = 1e18, 0
                    for _m in range(_M):
                        _pp = _pts[_m]
                        _dd = (_pp.x - _x) * (_pp.x - _x) + (_pp.z - _z) * (_pp.z - _z)
                        if _dd < _bd:
                            _bd, _bmi = _dd, _m
                    return _S[_bmi]
                _frame_of = {}
                for _ci in range(_NC):
                    _sc0 = ((_ci + 0.5) * _cellL - _best_off) % _L
                    _pa, _pb = _pe(_sc0 - _hl), _pe(_sc0 + _hl)
                    _chord = (_pb - _pa).length
                    _dc = (_pb - _pa); _dc = _dc.normalized() if _dc.length > 1e-9 else Vector((1, 0, 0))
                    _frame_of[_ci] = (_sc0, (_pa + _pb) * 0.5, _dc, Vector((-_dc.z, 0.0, _dc.x)), _chord)
                _faces_of = {}
                for _f in _bm.faces:
                    _c = _f.calc_center_median()
                    _faces_of.setdefault(min(_NC - 1, int(((_s_at(_c.x, _c.z) + _best_off) % _L) / _cellL)), []).append(_f)
                # the template link: complete (the most faces, within a tenth), straight (its cells' chords as long as
                # the cells: no arc under them) and lowest (the ground run, where the artist modelled what is seen)
                _nfl = [sum(len(_faces_of.get(_j * _kph + _q, ())) for _q in range(_kph)) for _j in range(_nl)]
                _cand = [_j for _j in range(_nl) if _nfl[_j] >= 0.9 * max(_nfl)
                         and all(abs(_frame_of[_j * _kph + _q][4] - _cellL) <= 0.005 * _cellL for _q in range(_kph))]
                if not _cand:
                    _cand = [_j for _j in range(_nl) if _nfl[_j] >= 0.9 * max(_nfl)]
                _tj = min(_cand, key=lambda _j: (sum(_frame_of[_j * _kph + _q][1].z for _q in range(_kph)), _j))
                if _counted:
                    # A COUNTED TREAD'S TEMPLATE (2026-12-25): "the most faces" finds the complete link of a molded band. A
                    # band cut by a count need not have links at all, and on the half-track's smooth band the densest cell
                    # was the one where the rear ramp meets the idler (its template came out 9 degrees tilted). There the
                    # template comes from the middle of the GROUND RUN.
                    #   The run is read off the PATH: the longest stretch of neighbouring links in the lowest tenth of the
                    # loop's height (the first such stretch when two are as long). Not off the faces: on a band with few
                    # of them a link shorter than a face holds no face CENTRE, and a run of links "with faces" broke into
                    # fragments that ended on a wheel (review, 2026-12-25: from 32 links up on a smooth test band).
                    #   What a link holds is read off what the band COVERS along the path. Every face covers the path's
                    # samples from the first to the last its vertices project to (across the loop's seam when they lie
                    # more than half the loop apart), and it REACHES every cell those samples lie in. A link is WHOLE when
                    # the band covers every sample of its cells - so a link beside a gap in the band, covered in part, is
                    # not (second review: such a link was taken as template, a quarter of a link, where whole ones lay on
                    # the same run). The template is the whole link of the run nearest its middle (the low tenth takes in
                    # the first links of each wrap: the middle is the place furthest from both); when the run holds no
                    # whole link, its nearest link with some coverage in every cell.
                    _scell = [min(_NC - 1, int(((_S[_m] + _best_off) % _L) / _cellL)) for _m in range(_M)]
                    _cov = [False] * _M
                    _reach = {}
                    for _f in _bm.faces:
                        _ss = sorted(_s_of[_v.index] for _v in _f.verts)
                        if _ss[-1] - _ss[0] > 0.5 * _L:   # across the loop's seam: up to the last sample, and on from the first
                            _m0 = _bs.bisect_left(_S, min(_sv for _sv in _ss if _sv > 0.5 * _L))
                            _m1 = _bs.bisect_right(_S, max(_sv for _sv in _ss if _sv <= 0.5 * _L))
                            _span = list(range(_m0, _M)) + list(range(0, min(_m1, _M)))
                        else:
                            _span = range(_bs.bisect_left(_S, _ss[0]), min(_bs.bisect_right(_S, _ss[-1]), _M))
                        _last = -1
                        for _m in _span:
                            _cov[_m] = True
                            if _scell[_m] != _last:
                                _last = _scell[_m]
                                _reach.setdefault(_last, []).append(_f)
                    _n_in = [0] * _NC; _n_cov = [0] * _NC
                    for _m in range(_M):
                        _n_in[_scell[_m]] += 1
                        if _cov[_m]:
                            _n_cov[_scell[_m]] += 1
                    _whole = [all(_n_in[_j * _kph + _q] > 0 and _n_cov[_j * _kph + _q] == _n_in[_j * _kph + _q] for _q in range(_kph)) for _j in range(_nl)]
                    _covered = [all(_n_cov[_j * _kph + _q] > 0 for _q in range(_kph)) for _j in range(_nl)]
                    _zs = [sum(_frame_of[_j * _kph + _q][1].z for _q in range(_kph)) for _j in range(_nl)]
                    _zlo, _zhi = min(_zs), max(_zs)
                    _low = [_zs[_j] <= _zlo + 0.1 * (_zhi - _zlo) for _j in range(_nl)]
                    _run_n, _run_0 = (_nl, 0) if all(_low) else (0, 0)
                    for _j in range(_nl):
                        if _run_n == _nl or not _low[_j] or _low[(_j - 1) % _nl]:
                            continue
                        _n = 1
                        while _low[(_j + _n) % _nl]:
                            _n += 1
                        if _n > _run_n:
                            _run_n, _run_0 = _n, _j
                    _im = (_run_n - 1) // 2
                    _zone = [_i for _i in range(_run_n) if _whole[(_run_0 + _i) % _nl]]
                    if not _zone:
                        _zone = [_i for _i in range(_run_n) if _covered[(_run_0 + _i) % _nl]]
                    if _zone:
                        _tj = (_run_0 + min(_zone, key=lambda _i: (abs(_i - _im), _i))) % _nl
                    elif not _covered[_tj]:
                        # The measured fallback can also have an empty cell. Look for a usable link elsewhere on the loop.
                        _tj = min((_j for _j in range(_nl) if _covered[_j]),
                                  key=lambda _j: (not _whole[_j], _zs[_j], _j), default=-1)
                _nf0, _nv0 = len(_bo.faces), len(_bo.verts)
                _vcell = {}
                # THE CATERPILLAR DIAL (2026-12-24): the template link is cut (_reduce_link) and its copies are gathered in a
                # mesh of their own, one append per link; the band stays as it is for the next cell's cut
                _cat_on = caterpillar_reduce > 0.5
                _bn = _bml.new() if _cat_on else None
                _bn_cells = []

                for _q in range(_kph if _tj >= 0 else 0):
                    _tc = _tj * _kph + _q
                    # A CLEAN CELL (2026-12-06, the Mk I heavy tank: a flat band with painted plates came out as tiles with
                    # gaps between them, ragged ends and a 4-degree tilt). The faces whose CENTRE lies in the cell do not fill
                    # it: a face across a cell end sticks out past one end and is missing at the other, so neighbouring
                    # copies neither meet nor match - on molded links the cut lands in the gaps between links and hides it.
                    # So the template takes its cell's faces AND its neighbours', keeps every face reaching inside the cell,
                    # and below pulls each vertex back to the cell's two ends: every copy spans the cell exactly.
                    _src = [_f for _cq in ((_tc - 1) % _NC, _tc, (_tc + 1) % _NC) for _f in _faces_of.get(_cq, [])]
                    if _counted:
                        # a counted link can be shorter than the band's faces: none need have its centre in this cell or the
                        # next ones. The faces that reach the cell, as counted above
                        _src = list(_reach.get(_tc, []))
                    if not _src:
                        continue
                    _sc0, _, _, _, _ = _frame_of[_tc]
                    # Restrict projection to the nearby path so a vertex cannot jump to the opposite run.
                    _near0 = [_m for _m in range(_M) if abs(((_S[_m] - _sc0 + 0.5 * _L) % _L) - 0.5 * _L) <= 2.5 * _cellL]   # the neighbours' vertices too
                    # the template cell's vertices in path coordinates: along the path from the cell's centre, above it
                    def _plocal(_v):
                        _bd, _bmi = 1e18, 0
                        for _m in _near0:
                            _pp = _pts[_m]
                            _dd = (_pp.x - _v.co.x) * (_pp.x - _v.co.x) + (_pp.z - _v.co.z) * (_pp.z - _v.co.z)
                            if _dd < _bd:
                                _bd, _bmi = _dd, _m
                        _tp = _pts[(_bmi + 1) % _M] - _pts[(_bmi - 1) % _M]
                        _tp = _tp.normalized() if _tp.length > 1e-9 else Vector((1, 0, 0))
                        _rel = Vector((_v.co.x - _pts[_bmi].x, 0.0, _v.co.z - _pts[_bmi].z))
                        _ds = ((_S[_bmi] + _rel.dot(_tp) - _sc0 + 0.5 * _L) % _L) - 0.5 * _L
                        return (_ds, _rel.dot(Vector((-_tp.z, 0.0, _tp.x))))
                    _local = {}
                    for _f in _src:
                        for _v in _f.verts:
                            if _v in _local:
                                continue
                            _local[_v] = _plocal(_v)
                    # A neighbouring face can span the whole cell with every vertex outside it.
                    _own = set(_faces_of.get(_tc, []))
                    def _reaches_cell(_f):
                        _along = [_local[_v][0] for _v in _f.verts]
                        return min(_along) < _hl and max(_along) > -_hl
                    _src = [_f for _f in _src if _f in _own or _reaches_cell(_f)]
                    if not _src:
                        continue
                    _kept = set(_src)
                    _local = {_v: _dh for _v, _dh in _local.items() if any(_f in _kept for _f in _v.link_faces)}
                    # LEVEL: the band's own slope against the path, fitted over the vertices inside the cell, is taken out
                    # (a template whose surface rose 4 degrees along the smoothed path laid every copy 4 degrees tilted)
                    _ins = [_dh for _dh in _local.values() if abs(_dh[0]) <= _hl]
                    _slope = 0.0
                    # a counted tread levels by its own template, below, and until then takes the band as level: fitted here, the
                    # slope also skews the height limit that says which faces are this run's (the half-track's one side came out
                    # with 52 faces a link where the other had 26)
                    if _ins and not _counted:
                        _mds = sum(_d for _d, _h in _ins) / len(_ins); _mhv = sum(_h for _d, _h in _ins) / len(_ins)
                        _sxx = sum((_d - _mds) * (_d - _mds) for _d, _h in _ins)
                        _slope = sum((_d - _mds) * (_h - _mhv) for _d, _h in _ins) / _sxx if _sxx > 1e-12 else 0.0
                    # the band's height range over the cell, levelled: what lies past it (plus a quarter cell) is another run
                    _hlim = max(abs(_hv - _slope * _ds) for _ds, _hv in _local.values()) + 0.25 * _cellL
                    # A LEAN LINK (2026-12-07, the Mk I's 312-triangle band became 42 links of 1,728 triangles): the subdivided
                    # band above exists to MEASURE; the template is cut from the band as modelled. Each end of the cell is the
                    # plane through the path's point there, square to the path: every face crossing it is split exactly on it
                    # (UVs and colours blended at the cut) and the pieces between the two planes are the link. Its vertices
                    # take the path coordinates as above (the band straightened along a curved belly); the cut ones sit on
                    # the ends exactly, so the copies meet end to end.
                    _ends = []
                    for _k in (1, -1):
                        _sq = (_sc0 + _k * _hl) % _L
                        _b = min(_M - 1, max(0, _bs.bisect_right(_S, _sq) - 1)); _b2 = (_b + 1) % _M
                        _tq = _pts[_b2] - _pts[_b]
                        _tq = _tq.normalized() if _tq.length > 1e-9 else Vector((1, 0, 0))
                        _ends.append((_k, _pe(_sc0 + _k * _hl), _tq))

                    def _side(_v, _end):   # (past the end: > 0, height above the path at the end)
                        _k, _p, _t = _end
                        _rx, _rz = _v.co.x - _p.x, _v.co.z - _p.z
                        return (_k * (_rx * _t.x + _rz * _t.z), _rz * _t.x - _rx * _t.z)
                    _endl = {}
                    _ncut = 0
                    def _crosses(_a, _b):
                        return (_a > 1e-5 and _b < -1e-5) or (_a < -1e-5 and _b > 1e-5)

                    for _end in _ends:
                        _sd = {_v: _side(_v, _end) for _v in _bo.verts if _v not in _vcell}
                        _on = set()
                        _slope_at_end = _slope * _end[0] * _hl
                        for _v, (_o, _h) in _sd.items():
                            if abs(_o) <= 1e-5 and abs(_h - _slope_at_end) <= _hlim:
                                _on.add(_v); _endl[_v] = (_end[0] * _hl, _h)
                        # Triangulate only faces with multiple crossings before cutting the diagonals too.
                        _complex_faces = []
                        for _f in _bo.faces:
                            if len(_f.verts) < 4 or _f.verts[0] not in _sd:
                                continue
                            _sides = [_sd[_l.vert][0] for _l in _f.loops]
                            if max(_sides) <= 1e-5 or min(_sides) >= -1e-5:
                                continue
                            _contacts = sum(abs(_a) <= 1e-5 or _crosses(_a, _sides[(_i + 1) % len(_sides)]) for _i, _a in enumerate(_sides))
                            if _contacts > 2:
                                _f.normal_update()
                                _complex_faces.append(_f)
                        if _complex_faces:
                            _bml.ops.triangulate(_bo, faces=_complex_faces, quad_method='BEAUTY', ngon_method='BEAUTY')
                        for _e in list(_bo.edges):
                            _va, _vb = _e.verts[0], _e.verts[1]
                            if _va not in _sd or _vb not in _sd:
                                continue
                            _oa, _ha = _sd[_va]
                            _ob, _hb = _sd[_vb]
                            if not _crosses(_oa, _ob):
                                continue
                            _t = _oa / (_oa - _ob)
                            _hc = _ha + (_hb - _ha) * _t
                            if abs(_hc - _slope_at_end) > _hlim:
                                continue
                            _ne, _nvx = _bml.utils.edge_split(_e, _va, _t)
                            _on.add(_nvx); _endl[_nvx] = (_end[0] * _hl, _hc); _ncut += 1
                        for _f in list(_bo.faces):
                            _lo = [_l for _l in _f.loops if _l.vert in _on]
                            if len(_lo) == 2 and _lo[0].link_loop_next is not _lo[1] and _lo[0].link_loop_prev is not _lo[1]:
                                _bml.utils.face_split(_f, _lo[0].vert, _lo[1].vert)
                    _lb = {}
                    for _v in _bo.verts:
                        if _v in _vcell or _side(_v, _ends[0])[0] > 1e-5 or _side(_v, _ends[1])[0] > 1e-5:
                            continue
                        _lb[_v] = _endl[_v] if _v in _endl else _plocal(_v)
                    _keep = [_f for _f in _bo.faces if all(_v in _lb and abs(_lb[_v][1] - _slope * _lb[_v][0]) <= _hlim for _v in _f.verts)]
                    if _counted and _keep:
                        # LEVEL BY THE LINK ITSELF (2026-12-25): the fit above reads the SUBDIVIDED band's vertices in the cell,
                        # each placed by the path's direction between two neighbouring samples. On a band with few vertices -
                        # the half-track's two smooth layers - that is noise: twenty variants of one model gave slopes of
                        # -0.57 to +0.49 on a flat ground run, and every link came out tilted by it. A counted tread fits the
                        # slope on the template's own vertices instead - the cut ones lie on the cell's two ends exactly, the
                        # same edges at both - and takes that out.
                        _tvs = {}
                        for _f in _keep:
                            for _v in _f.verts:
                                if _v not in _tvs:
                                    _tvs[_v] = _lb[_v]
                        _fit = list(_tvs.values())
                        _mds = sum(_d for _d, _h in _fit) / len(_fit); _mhv = sum(_h for _d, _h in _fit) / len(_fit)
                        _sxx = sum((_d - _mds) * (_d - _mds) for _d, _h in _fit)
                        _slope = sum((_d - _mds) * (_h - _mhv) for _d, _h in _fit) / _sxx if _sxx > 1e-12 else 0.0
                    print("VEHICLE tread '%s' rigid template cell %d: %d face(s) cut from the band at the cell's ends (%d edge(s) cut), slope %.4f levelled"
                          % (o.name, _tc, len(_keep), _ncut, _slope))
                    if not _keep:
                        continue
                    _lv = {}
                    for _f in _keep:
                        for _v in _f.verts:
                            _d, _h = _lb[_v]
                            _lv[_v] = (max(-_hl, min(_hl, _d)), _h - _slope * _d)
                    if _cat_on:
                        _rme, _rraw, _rmid, _rtarget, _rv1 = _reduce_link(_bo, _keep, _lv, o, caterpillar_reduce)
                        print("VEHICLE CATERPILLAR '%s' link cell %d: %d -> %d verts (welded from %d raw; dial %.0f%% = target %d)"
                              % (o.name, _tc, _rmid, _rv1, _rraw, caterpillar_reduce, _rtarget))
                        for _j in range(_nl):
                            _ci = _j * _kph + _q
                            _n0 = len(_bn.verts)
                            _bn.from_mesh(_rme)                 # appends: the copy's vertices are the last ones
                            _bn.verts.ensure_lookup_table()
                            _, _mid, _dc, _nc, _ = _frame_of[_ci]
                            for _vi in range(_n0, len(_bn.verts)):
                                _nv = _bn.verts[_vi]
                                # the collapse may not carry a vertex past the cell's ends: every copy spans its cell exactly
                                _ds, _hv = max(-_hl, min(_hl, _nv.co.x)), _nv.co.z
                                _new = _mid + _dc * _ds + _nc * _hv
                                _nv.co.x, _nv.co.z = _new.x, _new.z
                                _bn_cells.append(_ci)
                        bpy.data.meshes.remove(_rme)
                        continue
                    # Copy before later cell cuts can change these face loops.
                    for _j in range(_nl):
                        _ci = _j * _kph + _q
                        _dup = _bml.ops.duplicate(_bo, geom=_keep)
                        _vm = _dup["vert_map"]
                        _, _mid, _dc, _nc, _ = _frame_of[_ci]
                        for _v, (_ds, _hv) in _lv.items():
                            _nv = _vm[_v]
                            _new = _mid + _dc * _ds + _nc * _hv
                            _nv.co.x, _nv.co.z = _new.x, _new.z
                            _vcell[_nv] = _ci
                _instanced_cells = _bn_cells if _cat_on else _vcell.values()
                if not _instanced_cells or (_counted and len(set(_instanced_cells)) != _NC):
                    _problem = "an incomplete" if _counted else "an empty"
                    _error = "tread '%s' has %s rigid-link template. Check the band geometry, lower Tread detail, or use Conveyor." % (o.name, _problem)
                    print("VEHICLE ERROR: " + _error)
                    raise RuntimeError(_error)
                if _cat_on:
                    _cell_of = _bn_cells
                    _bn.normal_update()
                    _nf1, _nv1 = len(_bn.faces), len(_bn.verts)
                    _bn.to_mesh(o.data); _bn.free(); _bo.free(); _bm.free()
                else:
                    _bml.ops.delete(_bo, geom=[_v for _v in _bo.verts if _v not in _vcell], context='VERTS')
                    _bo.verts.ensure_lookup_table(); _bo.verts.index_update()
                    _cell_of = [_vcell[_v] for _v in _bo.verts]
                    _bo.normal_update()
                    _nf1, _nv1 = len(_bo.faces), len(_bo.verts)
                    _bo.to_mesh(o.data); _bo.free(); _bm.free()
                _cn = o.data.attributes.get("custom_normal")   # the source's custom normals describe the bent band
                if _cn is not None:
                    o.data.attributes.remove(_cn)
                o.data.update()
                print("VEHICLE tread '%s' RIGID LINKS instanced: %d link(s) x %d cell(s), each a copy of link %d; the band as modelled %d -> %d verts, %d -> %d faces"
                      % (o.name, _nl, _kph, _tj, _nv0, _nv1, _nf0, _nf1))
            # HYBRID LINK/SHUTTLE SPLIT (treadize v2, the user's "smart chains" design): on a STRAIGHT segment
            # every link moves identically, so ONE translating shuttle bone carries the whole run — per-link
            # bones only on the wheel-wrap ARCS plus a one-advance TRANSITION margin on each side (so links
            # hand over at the tangent points, where a wrap link's velocity equals the run direction). Cuts
            # the bone count ~3x at equal wrap smoothness.
            _arc_rngs = [((_a * _L / _LP), (_b * _L / _LP)) for _a, _b in _arc_ranges_raw]
            # tiny arcs (a return roller the belt merely grazes — span under one cell) ride the straights:
            # per-link treatment there wastes bones and needlessly fragments the shuttle runs
            _arc_rngs = [_r for _r in _arc_rngs if _r[1] - _r[0] >= _cellL]
            _margin = tread_adv_cells * _cellL

            def _in_arcs(_sq):
                for _a0r, _a1r in _arc_rngs:
                    _lo2, _hi2 = _a0r - _margin, _a1r + _margin
                    _sw = _sq
                    if _lo2 < 0 and _sw > _L + _lo2:
                        _sw -= _L
                    if _hi2 > _L and _sw < _hi2 - _L:
                        _sw += _L
                    if _lo2 <= _sw <= _hi2:
                        return True
                return False
            _link_cells, _shuttle_cells = [], []
            for _ci in sorted(set(_cell_of)):
                _sc = ((_ci + 0.5) * _cellL - _best_off) % _L
                (_link_cells if (tread_links or _in_arcs(_sc)) else _shuttle_cells).append(_ci)
            # group shuttle cells into contiguous RUNS (each run = one straight stretch = one bone); cells of
            # one run share a single translation, so contiguity in cell index is the right grouping (arc cells
            # break the sequence). Handle the wrap-around join (last..first).
            _runs = []
            for _ci in _shuttle_cells:
                if _runs and _ci == _runs[-1][-1] + 1:
                    _runs[-1].append(_ci)
                else:
                    _runs.append([_ci])
            if len(_runs) > 1 and _runs[0][0] == 0 and _runs[-1][-1] == _NC - 1:
                _runs[0] = _runs[-1] + _runs[0]; _runs.pop()
            # PATH-INSTANCED RIGID LINKS (the industry recipe the user's modeling guide points at — curve/path
            # instancing — translated to bakeable skeletal form): every link cell gets its OWN BONE, keyed every
            # frame to ride the measured ring path. No skin blending at all: each molded link is transported
            # rigidly, the tread hugs the path by construction, and advance = exactly one cell period so the
            # loop restart maps link-onto-link.
            # the belt's advance per spin cycle: the speed dial's quarter links, or the drive wheel's rim travel (treadpace=wheels)
            _tread_pace = tread_adv_cells * _fund_p / 4.0
            # the wheels' pace is taken from THIS tread's carriers, the wheels that keep the dialed degrees - not from the largest
            # cluster of the vehicle, which can be a part marked Rotor on the roof (review, 2026-12-08)
            _pace_d = max(_fcl["m"] if _fcl is not None else 0.0, _rcl["m"] if _rcl is not None else 0.0)
            if not (_pace_d > 0.0):
                _pace_d = _tread_drive_d
            _wheel_pace = math.pi * _pace_d * (abs(degrees) / 360.0) if tread_follow_wheels else 0.0
            if _wheel_pace > 0.0:
                _tread_pace = max(_wheel_pace, _fund_p / 4.0)
            # In dial mode a counted loop is exactly _nl links, so half-cycle rounding is independent of the model's units.
            _circuit_cycles = (round(4.0 * _nl / tread_adv_cells) if _counted and _wheel_pace <= 0.0
                               else _tread_circuit_cycles(_L, _tread_pace, _wheel_pace > 0.0))
            _link_jobs[_tn] = {
                "prefix": _botb[:-3], "NC": _NC, "cellL": _cellL, "L": _L, "S": _S, "pts": _pts,
                # ONLY cells that actually own vertices get bones (the side-skirt-hidden tread stretch has NO
                # modeled geometry -> its cells were ZERO-WEIGHT bones, silently dropped between Blender and
                # the Amplitude bake -> every bone index above the drop shifted -> the in-game scramble/spikes)
                "cells": _link_cells,          # per-link bones: wrap arcs + transition margin only (v2 hybrid)
                "runs": _runs,                 # straight runs: one shuttle bone each, cells listed per run
                "off": _best_off, "cell_of": _cell_of, "obj": o.name, "cpl": _CPL,
                # advance in CELLS per loop (CLI-tweakable). 4 (= one link) synced the SPROCKET but visibly
                # outran the eight ROAD WHEELS, whose symmetry snap (105.6 -> 90 deg) puts their rims at
                # ~0.37/loop (user field report: "the belt should go slightly slower"). Default 3 = 0.373
                # near-syncs the road wheels — the dominant visual — restarting on the quarter-link cleat grid.
                # links mode: the whole loop in a whole number of spin cycles, each advancing about what the conveyor's
                # speed dial asks (quarter links of the MOLDED link per cycle), so the wheels' roll still matches the belt
                # - or, under treadpace=wheels, what the drive wheel's rim travels in a cycle at the dialed Spin degrees,
                # never slower than the dial's first step (_tread_pace above)
                "pace": _tread_pace,   # the advance per spin cycle that was asked, before the fit to whole cycles
                "circuit_cycles": _circuit_cycles,
                "adv_cells": ((_L / _circuit_cycles) / _cellL) if tread_links else tread_adv_cells,
                "aux": list(_tnames),   # legacy carrier bones — unused in link mode, deleted to fit the bone cap
                "s_rest": [((_ci + 0.5) * _cellL - _best_off) % _L for _ci in range(_NC)],
            }
            if tread_links:
                print("VEHICLE tread '%s' RIGID LINKS: %d link bones, one per link, no shuttles (link %.3f, loop %.2f, cut phase %.3f)"
                      % (o.name, len(_link_cells), _cellL, _L, _best_off))
                if _wheel_pace > 0.0:
                    print("VEHICLE tread '%s' RIGID LINKS pace: the wheels' (drive d=%.2f at %.1f deg: %.3f per spin cycle)"
                          % (o.name, _pace_d, degrees, _wheel_pace))
            else:
                print("VEHICLE tread '%s' HYBRID v2: %d link bones on wraps + %d shuttle run(s) covering %d cells (cell %.3f, loop %.2f, cut phase %.3f)"
                      % (o.name, len(_link_cells), len(_runs), len(_shuttle_cells), _cellL, _L, _best_off))
        if _tn not in _link_jobs:
            for _vi, _ws in enumerate(_wmap):
                for _gn, _w in _ws.items():
                    _vgs[_gn].add([_vi], _w, 'REPLACE')
                    _stats[_gn] = _stats.get(_gn, 0) + 1
            _byg = {k: [0] * v for k, v in _stats.items()}   # counts only, for the report line
            print("VEHICLE tread '%s' skinned (carrier blend fallback): %s" % (o.name, ", ".join("%s=%d" % (g, len(ix)) for g, ix in sorted(_byg.items()))))
            if tread_links and _rigid_budget >= 4:
                # rigid links were asked and this band has no link to measure: said, with the setting that cuts it all the same
                # (not where the bone wall leaves a track fewer than the 4 links a loop needs: a count would end in that error)
                print("VEHICLE tread '%s': no measurable link pitch, so Rigid links did not rebuild it - the band rides the carriers. Set 'Links per track' to cut it into that many links (the bone wall leaves %d per track)."
                      % (o.name, _rigid_budget))
            if tread_links and caterpillar_reduce > 0.5:
                # rigid links were asked, but this band has no link pitch to cut a link by: it keeps its own mesh on the carriers,
                # and with it every vertex - said, so the dial is never silently without effect
                print("VEHICLE CATERPILLAR '%s': the reduce dial (%.0f%%) is not applied - this tread has no measurable link pitch, so it is not rebuilt from one link and keeps its band on the carriers"
                      % (o.name, caterpillar_reduce))
        md = o.modifiers.new("Armature", 'ARMATURE'); md.object = arm
        o.parent = arm
        continue
    bname = bone_of.get(o.name, body_bone)
    for g in list(o.vertex_groups):
        o.vertex_groups.remove(g)
    if sail_fold and o.name in sail_found:
        # CANVAS bands for the fold (rigging on the Sail bone is NOT banded — ropes stay standing): each vertex
        # goes 100% to the bone owning its height band, hard cuts at the fold lines — folds ARE creases.
        _bandnames = ["Sail", "SailF1", "SailF2", "SailF3"]
        _bandvis = {_bn: [] for _bn in _bandnames}
        for _v in o.data.vertices:
            _wz = (o.matrix_world @ _v.co).z
            _bi = sum(1 for _cz in sail_fold_cuts if _wz < _cz)   # 0 above the first cut .. 3 below the last
            _bandvis[_bandnames[_bi]].append(_v.index)
        for _bn9, _vis9 in _bandvis.items():
            if _vis9:
                o.vertex_groups.new(name=_bn9).add(_vis9, 1.0, 'REPLACE')
        print("VEHICLE SAIL fold bands '%s': %s vert(s)"
              % (o.name, " ".join("%s=%d" % (_bn, len(_bandvis[_bn])) for _bn in _bandnames)))
    else:
        vg = o.vertex_groups.new(name=bname)
        vg.add(list(range(len(o.data.vertices))), 1.0, 'REPLACE')
    md = o.modifiers.new("Armature", 'ARMATURE'); md.object = arm
    o.parent = arm

_lap("role bones (edit mode)")
# ---- path-instanced link bones (deferred: cells were only known after tread analysis) ----
import bisect
from mathutils import Matrix


def _path_eval(_job, _s):
    _S, _pts, _L = _job["S"], _job["pts"], _job["L"]
    _s = _s % _L
    _b = min(len(_pts) - 1, max(0, bisect.bisect_right(_S, _s) - 1))
    _b2 = (_b + 1) % len(_pts)
    _seg = _S[_b + 1] - _S[_b]
    _f = ((_s - _S[_b]) / _seg) if _seg > 1e-9 else 0.0
    _p = _pts[_b].lerp(_pts[_b2], _f)
    _t = _pts[_b2] - _pts[_b]
    if _t.length < 1e-9:
        _t = _pts[(_b2 + 1) % len(_pts)] - _pts[_b]
    return _p, _t.normalized()


if _link_jobs:
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for _tn, _job in _link_jobs.items():
        # the legacy carrier bones carry no weights in link mode — delete them (quarter-link cells need the
        # bone budget: indices break past 127, see _BONE_BUDGET)
        for _an in _job["aux"]:
            _ab = arm_data.edit_bones.get(_an)
            if _ab is not None:
                arm_data.edit_bones.remove(_ab)
        for _ci in _job["cells"]:   # only vert-owning cells — a zero-weight bone gets DROPPED downstream, shifting every index above it
            eb = arm_data.edit_bones.new("%sL%02d" % (_job["prefix"], _ci))
            _P0, _ = _path_eval(_job, _job["s_rest"][_ci])
            eb.head = _P0
            eb.tail = _P0 + Vector((0, 0, 0.1))
            eb.parent = arm_data.edit_bones[body_bone]
        # v2 hybrid: ONE shuttle bone per straight run, at the run's midpoint cell
        for _ri, _run in enumerate(_job["runs"]):
            eb = arm_data.edit_bones.new("%sS%02d" % (_job["prefix"], _ri))
            _P0, _ = _path_eval(_job, _job["s_rest"][_run[len(_run) // 2]])
            eb.head = _P0
            eb.tail = _P0 + Vector((0, 0, 0.1))
            eb.parent = arm_data.edit_bones[body_bone]
    bpy.ops.object.mode_set(mode='OBJECT')
    print("VEHICLE armature: %d bones total (budget %d: bone indices break past 127)" % (len(arm_data.bones), _BONE_BUDGET))
    for _tn, _job in _link_jobs.items():
        _o = bpy.data.objects[_job["obj"]]
        for _g in list(_o.vertex_groups):   # carrier groups stayed empty in link mode — drop them
            _o.vertex_groups.remove(_g)
        _run_of = {}
        for _ri, _run in enumerate(_job["runs"]):
            for _ci in _run:
                _run_of[_ci] = _ri
        _by_bone = {}
        for _vi, _ci in enumerate(_job["cell_of"]):
            _bn = ("%sS%02d" % (_job["prefix"], _run_of[_ci])) if _ci in _run_of else ("%sL%02d" % (_job["prefix"], _ci))
            _by_bone.setdefault(_bn, []).append(_vi)
        for _bn, _vis in _by_bone.items():
            _vg = _o.vertex_groups.new(name=_bn)
            _vg.add(_vis, 1.0, 'REPLACE')
    print("VEHICLE hybrid bones: %s" % ", ".join("%s links x%d + shuttles x%d" % (_j["prefix"], len(_j["cells"]), len(_j["runs"])) for _j in _link_jobs.values()))

_lap("skinning")
# ---- join shards per bone ----
# 3,350 tiny objects make every downstream step crawl (the animated bake's Blender sub-process TIMED OUT on
# the un-joined file). Rigid skinning is per-part anyway, so after weights are assigned the rig needs at most
# ONE mesh per bone: hull -> one, each wheel -> one, turret -> one. Vertex groups merge by name on join, the
# active object's armature modifier and parenting survive.
_two_on_barrel = set()   # the two-sided meshes on the Barrel bone, by object name (filled by the join)
_flag_meshes = set()     # joined Flag and Banner meshes, even if renamed or skinned to sail fold bands
_on_turret = set()       # the two-sided meshes on the Turret bone, by object name (filled by the join)
def _join_per_bone():
    global objs
    groups = {}
    for o in objs:
        # tread parts are multi-bone-skinned (four regions) — each stays its OWN mesh, never merged
        # oars, like treads, are multi-bone-skinned — give each its OWN key so it is never merged into one bone.
        # RUDDERS keep their own mesh too: they skin to the body like Body parts, but the export doubling and the
        # inside-out exclusion need to find them after the join. (Flags need no key: bone_of routes them to the
        # Flag bone, so they merge into Mesh_Flag on their own - and the banners to the Banner bone, into Mesh_Banner.)
        if o.name in oar_by_name:
            _k = "__oar__" + o.name
        elif o.name in rudder_by_name:
            _k = "__rud__" + o.name
        elif o.name in twosided_by_name:
            _k = "__two__" + o.name   # TWO-SIDED: own mesh, found by name at export
        elif o.name in preserve_by_name:
            _k = "__keep__" + o.name   # PRESERVE: own mesh, so the flip and doubling passes can exempt it by name
        elif o.name in flip_by_name:
            _k = "__flip__" + o.name   # FLIP: own mesh, so the post-reversal can find it by name
        elif o.name in rigging_on_sail:
            _k = "__rigsail__"   # RIGGING on the Sail bone: ONE mesh of its own — never merged into Mesh_Sail, which the export doubles
        else:
            _k = ("__track__" + o.name) if o.name in _track_by_name else bone_of.get(o.name, body_bone)
        groups.setdefault(_k, []).append(o)
    joined = []
    for bname, members in groups.items():
        bpy.ops.object.select_all(action='DESELECT')
        for m in members:
            m.select_set(True)
        bpy.context.view_layer.objects.active = members[0]
        if len(members) > 1:
            bpy.ops.object.join()
        m0 = bpy.context.view_layer.objects.active
        m0.name = "Mesh_" + bname
        if bname in ("Flag", "Banner"):
            _flag_meshes.add(m0.name)
        # a TWO-SIDED tube part (the Gun group's box, 2026-12-03) rides the Barrel bone as a mesh of its own: the
        # breech clearance below counts it with Mesh_Barrel, by the name it was given here
        if bname.startswith("__two__") and bone_of.get(bname[7:]) == "Barrel":
            _two_on_barrel.add(m0.name)
        # a TWO-SIDED part on the Turret bone (the Turret group's 2-sided box) - for the TURRET FLOOR at export. The
        # plain Mesh_Turret gets none: the floor comes with that box (user 2026-12-04: "the turret floor should only
        # be applied when the option 2 walled is enabled ... the 2 sided checkbox, otherwise it would not make sense")
        if bname.startswith("__two__") and bone_of.get(bname[7:]) == "Turret":
            _on_turret.add(m0.name)
        joined.append(m0)
    objs = joined
    print("VEHICLE join: %d mesh(es), one per bone" % len(objs))
_guard(_join_per_bone)

# the LINEAR "Spin" action: frame 0 = rest identity, frame N = <degrees> about each wheel's local Y (the axle)
arm.animation_data_create()
act = bpy.data.actions.new("Spin")
arm.animation_data.action = act
try:
    if getattr(act, "slots", None):
        arm.animation_data.action_slot = act.slots[0]   # Blender 5.x slotted actions
except Exception:
    pass
bpy.context.scene.frame_start = 0
# The action must cover the slowest requested subsystem, while every faster subsystem completes an INTEGER number
# of cycles across that shared range. Otherwise Blender holds its last key until the action ends (the original
# 24-frame rowing + 120-frame wave combination rowed once, froze for 96 frames, then snapped on loop restart).
_motion_periods = [frames]
if rock_on:
    _motion_periods.append(rock_frames)
if oar_bake:
    _motion_periods.append(oar_frames)
if tread_links and _link_jobs:
    # the whole loop in a whole number of spin cycles: every link travels its loop and is back at its own place on the
    # last frame (the T-62's full circuit) - no restart onto a neighbour's place
    _motion_periods.append(frames * max(_j9["circuit_cycles"] for _j9 in _link_jobs.values()))
_clip_frames = max(_motion_periods)
def _fitted_repeats(_period):
    return _fitted_cycle_count(_clip_frames, _period)
def _link_advance(_job, _repeats):
    """A rigid-link belt's advance per spin cycle as the clip keys it, and the whole circuits it makes over the clip.
    Every link must be back at its own place on the last frame, so the belt runs a WHOLE number of circuits: the number
    nearest the pace that was asked, one at least and one per spin cycle at most. One circuit is the clip of a tread alone
    (the clip is then as long as its circuit); more when something else made the clip longer - a wave rock of 120 frames
    over a 45-frame circuit ran the belt at 38 % of the wheels' pace (review, 2026-12-08) - or a second, longer track did."""
    _R = max(1, _repeats)
    _cx = _R * _job["pace"] / max(1e-9, _job["L"])
    _c = _R if _cx >= _R else (int(round(_cx)) if _cx > 1.0 else 1)
    return ((_job["L"] / _R) if _c == 1 else (_job["L"] * _c / _R)), _c


_spin_repeats = _fitted_repeats(frames)
_rock_repeats = _fitted_repeats(rock_frames) if rock_on else 0
_oar_repeats = _fitted_repeats(oar_frames) if oar_bake else 0
bpy.context.scene.frame_end = _clip_frames

# WAVE ROCK keys on the Hull bone: roll = A·sin(2πt) about X (longitudinal), pitch = 0.4A·sin(4πt) about Y.
# Both vanish at t=0 and t=1, so frame 0 IS the rest pose (bind==frame0) and the loop restart is seamless.
# Sampled densely (24 steps) because the pipeline keys LINEAR — a sparse sine would read as a triangle wave.
if rock_on:
    # roll about the hull's LENGTH axis; pitch (bow up/down) about the other horizontal axis
    _roll_i, _axis_why = _hull_length_axis(rock_axis_arg, objs)
    # Build the two swing axes as VECTORS (not euler components) so the heading offset can point them anywhere in
    # the horizontal plane: roll about the hull's length, pitch about the perpendicular. Composed as quaternions and
    # written back as euler, keeping the keying identical to the rest of the rig.
    _roll_ax = Vector((0.0, 0.0, 0.0)); _roll_ax[_roll_i] = 1.0
    if abs(rock_heading) > 1e-6:
        _roll_ax.rotate(Quaternion(Vector((0.0, 0.0, 1.0)), math.radians(rock_heading)))
    _pitch_ax = Vector((0.0, 0.0, 1.0)).cross(_roll_ax).normalized()
    _pb_hull = arm.pose.bones[body_bone]
    _pb_hull.rotation_mode = 'XYZ'
    # sample density scales with the pitch frequency — the fastest component needs the keys, and the pipeline
    # keys LINEAR (a sparse sine reads as a triangle wave)
    _steps = max(_clip_frames, 24 * _rock_repeats,
                 16 * max(rock_roll_cycles, rock_pitch_cycles) * _rock_repeats)  # keys enough for the FASTEST wave
    _roll_amp = math.radians(rock_deg)
    _pitch_amp = math.radians(rock_pitch_deg)
    _phase = math.radians(rock_pitch_phase)
    for _i in range(_steps + 1):
        _t = _i / float(_steps)
        _f = int(round(_t * _clip_frames))
        bpy.context.scene.frame_set(_f)
        _q = (Quaternion(_roll_ax, _roll_amp * math.sin(2.0 * math.pi * rock_roll_cycles * _rock_repeats * _t)) @
              Quaternion(_pitch_ax, _pitch_amp * math.sin(2.0 * math.pi * rock_pitch_cycles * _rock_repeats * _t + _phase)))
        _pb_hull.rotation_euler = _q.to_euler('XYZ')
        _pb_hull.keyframe_insert("rotation_euler", frame=_f)
    print("VEHICLE wave rock: roll %.1f deg x%d about (%.2f,%.2f,%.2f) | pitch %.1f deg x%d phase %.0f about (%.2f,%.2f,%.2f) | %d frames, %d keys on '%s' — %s%s"
          % (rock_deg, rock_roll_cycles, _roll_ax.x, _roll_ax.y, _roll_ax.z,
             rock_pitch_deg, rock_pitch_cycles, rock_pitch_phase, _pitch_ax.x, _pitch_ax.y, _pitch_ax.z,
             _clip_frames, _steps + 1, body_bone, _axis_why,
             (", heading %+.0f deg" % rock_heading) if abs(rock_heading) > 1e-6 else ""))


# ROWING stroke: bake the unison sweep + phase-locked dip onto every oar bone, INTO the Spin (movement) clip, as a
# seamless sine cycle (frame 0 == frame N, so the loop restart is invisible). Sampled densely because the pipeline
# keys LINEAR (a sparse sine reads as a triangle wave). Sweep is fore-aft about the world vertical through the oarlock;
# dip drops the blade on the aft drive and lifts it on the recovery. Both are mirrored per side (the sign carried from
# clustering) so port and starboard pull aft together. The bind pose is the armature rest (oars as modelled), so an
# offset at frame 0 is fine — the oars simply oscillate around their modelled rake.
if oar_bake:
    # Sweep is the TOTAL fore-aft arc, split evenly about the rest rake (user convention 2026-09-05: "a sweep of
    # 24 degrees should make the oars sweep 12 degrees forward and then 12 degrees backwards") — the amplitude
    # each way is half the dial. Dip stays a per-direction amplitude (blades drop A_d, lift A_d).
    # Sweep NEGATED (2026-09-05 sign flip, user request): the field-verified forward stroke needed a negative
    # dial while positive Rake already shifted toward the bow — so the sweep's sense flips here, making POSITIVE
    # the forward default and aligning the two dials' conventions. (Recipes saved before the flip must negate
    # their Sweep once.)
    _oaw = -math.radians(oar_sweep) * 0.5; _oad = math.radians(oar_dip); _oal = math.radians(oar_lift); _oark = math.radians(oar_rake)
    for _bn, _piv, _oside, _dax in oar_bake:
        _db = arm.data.bones.get(_bn); _pb = arm.pose.bones.get(_bn)
        if _db is None or _pb is None:
            continue
        _m3 = (arm.matrix_world @ _db.matrix_local).to_3x3()
        _lz = (_m3.inverted() @ Vector((0.0, 0.0, 1.0))).normalized()   # world vertical, in bone-local space
        _ld = (_m3.inverted() @ _dax).normalized()                      # dip axis, in bone-local space
        _pb.rotation_mode = 'QUATERNION'
        for _f in range(_clip_frames + 1):
            _t = _f / float(_clip_frames); _phi = 2.0 * math.pi * _oar_repeats * _t
            _ths = (_oark + _oaw * (-math.cos(_phi))) * _oside   # sweep about the RAKED stroke centre; per-side mirror
            # NO side factor on the dip: _dax already mirrors per bank (it follows the oar's own horizontal
            # direction), so adding the side sign double-mirrored it — one bank dipped while the other lifted
            # (the field report: "port and starboard are not in sync", seen end-on as a seesaw).
            # negative dip-term = blade UP (measured on the trajectory drill), so positive lift SUBTRACTS
            _thd = -_oal + _oad * math.sin(_phi)         # dip about the LIFTED stroke centre; both banks together
            _pb.rotation_quaternion = Quaternion(_lz, _ths) @ Quaternion(_ld, _thd)
            _pb.keyframe_insert('rotation_quaternion', frame=_f)
    try:
        _afcs = list(act.fcurves)
    except AttributeError:
        _afcs = [fc for l in act.layers for s in l.strips for cb in s.channelbags for fc in cb.fcurves]
    for _fc in _afcs:                                    # oar keys must interpolate LINEAR, like the rest of Spin
        if _fc.data_path.startswith('pose.bones["Oar_'):
            for _kp in _fc.keyframe_points:
                _kp.interpolation = 'LINEAR'
    print("VEHICLE ROWING clip: %d oars sweep %.0f deg total arc (%.0f each way of centre) + dip %.0f deg, lift %.0f deg, rake %.0f deg, pivot %.0f%%, length %.0f%%, %d cycle(s) over shared %d-frame 'Spin'"
          % (len(oar_bake), abs(oar_sweep), abs(oar_sweep) * 0.5, oar_dip, oar_lift, oar_rake, oar_pivot, oar_length, _oar_repeats, _clip_frames))

# SAIL on/off — its OWN `Furl` clip, used as a STANCE, never played. Three designs were rejected in the field:
# keying the hide inside Spin twitched the canvas at every loop restart; a 12-frame visible descent read wrong
# ("in reality it would not go down this way"); and even the 1-frame drop showed travel when the transition clip
# was PLAYED (After-move/Pre-move). The clip format carries only bone rotation+translation — no visibility, no
# alpha, no scale — so out-of-sight IS the only disappear it can express; the clean cut comes from never playing
# the move: Idle/reference = Spin[0..0] (defines the REST — never put Furl here: the conversion adopts the
# reference's frame 0 as the canonical rest, and a struck reference turns the whole bind upside-down), Idle
# stance (override) = Furl[1..1] (struck below the hull, the Deploy-stance mechanism), Movement = Spin (raised),
# After-move / Pre-move EMPTY — the state change swaps the pose in one tick. Rotation-only: Keep translations OFF.
# FOLD mode instead spans sail_fold_frames so the gather can be PLAYED (Pre-move Furl[N..0] / After-move
# Furl[0..N], the trails' Deploy pattern) — held as a stance via Furl[N..N] either way.
SAIL_FURL_FRAMES = sail_fold_frames if (sail_fold and sail_found) else 1
if (sail_found and arm.pose.bones.get("Sail") is not None) or (flag_riders and arm.pose.bones.get("Flag") is not None):
    # ROTATION, not translation (2026-09-05): the strike is a 180-degree flip of the Sail bone about the keel-line
    # head, mirroring the canvas below the hull. The translation version fought the converter — the rest-fold made
    # the struck pose the rest, the strip classified the raise as residue, and the kept-curve fix still shipped the
    # stance misplaced in BOTH clips (field: "sails visible on the idle clip too / not on the correct location").
    # Rotation stances are the pipeline's native currency, proven end-to-end by the trails' Deploy — and they need
    # no Keep-bone-translations at all.
    _furl = bpy.data.actions.new("Furl")
    arm.animation_data.action = _furl
    try:
        if getattr(_furl, "slots", None):
            arm.animation_data.action_slot = _furl.slots.new(id_type='OBJECT', name=arm.name)
    except Exception:
        pass
    if sail_found and arm.pose.bones.get("Sail") is not None:
        _pbS = arm.pose.bones["Sail"]; _dbS = arm.data.bones["Sail"]
        _m3S = (arm.matrix_world @ _dbS.matrix_local).to_3x3()
        _flipax = (_m3S.inverted() @ Vector((1.0, 0.0, 0.0))).normalized()   # hull-length axis, in bone-local space
        _pbS.rotation_mode = 'QUATERNION'
        _pbS.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
        _pbS.keyframe_insert('rotation_quaternion', frame=0)                 # raised — matches Spin's rest pose
        if sail_fold and arm.pose.bones.get("SailF1") is not None:
            # FOLD stance: the root Sail bone HOLDS (canvas stays at the yard, rigging stands) and the fold
            # chain CURLS about the yard axis — every joint bends the SAME way, the total split equally, like
            # fingers closing onto a palm (the user's image; also how a sail is actually brailed into a roll).
            # At the 270 default each joint bends 90: band1 swings horizontal, band2 climbs, band3 folds back
            # in — the canvas's foot lands at the beam, tucked against the top band, a C-shaped roll under the
            # yard. Linear interpolation curls all joints together, so the gather MOVES like a hand closing.
            _pbS.keyframe_insert('rotation_quaternion', frame=SAIL_FURL_FRAMES)   # root stays raised in the fold stance
            # DRAPE MATH: theta_k = segment k's angle from straight-down after the pure curl; squash its
            # horizontal component (sin) by (1-s)^2 and re-aim — atan2 renormalizes, the while-loops unwrap
            # back into theta's revolution (atan2 wraps at 180). Per-joint key = delta of consecutive
            # draped angles. s capped at 0.98: at exactly 1 a 90-degree segment hits atan2(0,0).
            _s98 = min(0.98, sail_fold_sag)
            _hsquash = (1.0 - _s98) ** 2
            _jbase = math.radians(sail_fold_angle / 3.0)
            _jdeltas = []; _thprev = 0.0
            for _jk in (1, 2, 3):
                _th = _jbase * _jk
                _thp = math.atan2(math.sin(_th) * _hsquash, math.cos(_th))
                while _thp < _th - math.pi:
                    _thp += 2.0 * math.pi
                while _thp > _th + math.pi:
                    _thp -= 2.0 * math.pi
                _jdeltas.append(_thp - _thprev); _thprev = _thp
            _fsign = (-1.0 if sail_fold_flip else 1.0)
            for _fbn, _folddeg in (("SailF1", _jdeltas[0] * _fsign), ("SailF2", _jdeltas[1] * _fsign), ("SailF3", _jdeltas[2] * _fsign)):
                _pbF = arm.pose.bones[_fbn]; _dbF = arm.data.bones[_fbn]
                _m3F = (arm.matrix_world @ _dbF.matrix_local).to_3x3()
                _foldax = (_m3F.inverted() @ sail_fold_yard).normalized()    # yard axis, in bone-local space
                _pbF.rotation_mode = 'QUATERNION'
                _pbF.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
                _pbF.keyframe_insert('rotation_quaternion', frame=0)         # spread — matches Spin's rest pose
                _pbF.rotation_quaternion = Quaternion(_foldax, _folddeg)   # flip sign already baked into the delta
                _pbF.keyframe_insert('rotation_quaternion', frame=SAIL_FURL_FRAMES)
                _pbF.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))  # leave the POSE spread for the later bakes
        else:
            _pbS.rotation_quaternion = Quaternion(_flipax, math.pi)
            _pbS.keyframe_insert('rotation_quaternion', frame=SAIL_FURL_FRAMES)  # struck — canvas mirrored below the keel
        _pbS.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))          # leave the POSE raised for the later bakes
    # FLAGS keyed EXPLICITLY at identity in Furl — flying at anchor. An unkeyed bone inherits whatever pose the
    # previous evaluation left (the preview sampling Spin first left the flag STRUCK; field report: "the flags
    # seem to be down when the sails are down"), and the conversion's snapshots share the hazard. Every stance
    # bone is keyed in BOTH clips so no consumer ever depends on leftover pose.
    if flag_riders and arm.pose.bones.get("Flag") is not None:
        _pbG2 = arm.pose.bones["Flag"]
        _pbG2.rotation_mode = 'QUATERNION'
        if flag_fold_on:
            # FOLD mode: the Furl clip PLAYS the fold — frame 0 deployed, frame N folded at the top hinge.
            # Assign Idle stance Furl[0..0], Pre-move Furl[0..N], After-move Furl[N..0], Movement Spin.
            _dbG2 = arm.data.bones["Flag"]
            _m3G2 = (arm.matrix_world @ _dbG2.matrix_local).to_3x3()
            _ffax = (_m3G2.inverted() @ flag_fold_axis).normalized()
            _pbG2.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
            _pbG2.keyframe_insert('rotation_quaternion', frame=0)            # deployed
            _pbG2.rotation_quaternion = Quaternion(_ffax, math.radians(flag_fold_deg))
            _pbG2.keyframe_insert('rotation_quaternion', frame=flag_fold_frames)   # folded
            _pbG2.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))     # leave the POSE deployed for later bakes
        else:
            _pbG2.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
            _pbG2.keyframe_insert('rotation_quaternion', frame=0)
            _pbG2.keyframe_insert('rotation_quaternion', frame=SAIL_FURL_FRAMES)
    try:
        _sfcs = list(_furl.fcurves)
    except AttributeError:
        _sfcs = [fc for l in _furl.layers for s in l.strips for cb in s.channelbags for fc in cb.fcurves]
    for _fc in _sfcs:
        for _kp in _fc.keyframe_points:
            _kp.interpolation = 'LINEAR'
    arm.animation_data.action = act                                      # 'Spin' stays the active action, as before
    # IDLE/REFERENCE IS Furl[0..0], NEVER Spin[0..0] (2026-09-12, the sky-floating TOW): the Animation Lab's
    # convert path bakes the reference clip's frame 0 as the model's REST pose, and Spin holds its strike/fold
    # pose on EVERY frame — using it as reference bakes the hidden pose into the rest skeleton, and grounding
    # then lifts the whole model by the struck part's depth. Furl frame 0 is always the deployed state. (Boats
    # dodged this only because they did not auto-ground; since 2026-09-20 every bake grounds, so the guidance is
    # not merely uniform — it is the only safe one, and rig_anim warns in the log when a lift looks like this.)
    if flag_fold_on and flag_riders and not sail_found:
        print("VEHICLE 'Furl' stance: flags FOLD %.0f deg at the top hinge over %d frame(s) — Idle/reference Furl[0..0] (deployed), Movement Spin (folded), Pre-move Furl[0..%d] (folds — the unit waits), After-move Furl[%d..0] (redeploys), Keep bone translations OFF"
              % (flag_fold_deg, flag_fold_frames, flag_fold_frames, flag_fold_frames))
    else:
        print("VEHICLE 'Furl' stance: %s — Idle/reference Furl[0..0] (deployed), %sMovement Spin, %s, Keep bone translations OFF"
              % ((("sails CURLED to the yard (hand-close roll, %d frame(s), %.0f deg total, sag %.2f)" % (SAIL_FURL_FRAMES, sail_fold_angle, sail_fold_sag) if sail_fold else "sails FLIPPED below the keel")
                  + (", flags keyed flying" if flag_riders else "")) if sail_found else "flags keyed flying (no sails)",
                 ("Idle stance (override) Furl[%d..%d] (furled at anchor), " % (SAIL_FURL_FRAMES, SAIL_FURL_FRAMES)) if sail_found else "",
                 ("Pre-move Furl[%d..0] / After-move Furl[0..%d] to PLAY the gather (or EMPTY for a one-tick swap)" % (SAIL_FURL_FRAMES, SAIL_FURL_FRAMES))
                 if (sail_fold and sail_found) else "After-move/Pre-move EMPTY"))

# SAIL held raised THROUGH Spin — explicit identity keys, the same stale-pose hazard in the other direction:
# sampling Furl then Spin would leave the canvas struck without them.
if sail_found and arm.pose.bones.get("Sail") is not None:
    for _sbn3 in (["Sail", "SailF1", "SailF2", "SailF3"] if sail_fold else ["Sail"]):
        _pbS3 = arm.pose.bones.get(_sbn3)
        if _pbS3 is None:
            continue
        _pbS3.rotation_mode = 'QUATERNION'
        _pbS3.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
        _pbS3.keyframe_insert('rotation_quaternion', frame=0)
        _pbS3.keyframe_insert('rotation_quaternion', frame=_clip_frames)

# FLAG strike THROUGH Spin — the opposite of the sails (2026-09-05): banners fly AT ANCHOR (the idle stance
# leaves the Flag bone at rest) and are held flipped below the keel for the entire movement clip. Constant
# rotation keys at the clip's ends; rotations are the pipeline's native currency, and the conversion's
# visual-keyed rebake keeps every clip faithful to its snapshot wherever the canonical rest lands.
if flag_riders and arm.pose.bones.get("Flag") is not None:
    _pbG = arm.pose.bones["Flag"]; _dbG = arm.data.bones["Flag"]
    _m3G = (arm.matrix_world @ _dbG.matrix_local).to_3x3()
    _pbG.rotation_mode = 'QUATERNION'
    if flag_fold_on:
        # FOLD mode: Spin holds the FOLDED pose (the tripod stays tucked while moving) — matching Furl's
        # final frame, so Pre-move Furl[0..N] hands off seamlessly into the movement clip.
        _gax = (_m3G.inverted() @ flag_fold_axis).normalized()
        _pbG.rotation_quaternion = Quaternion(_gax, math.radians(flag_fold_deg))
        _hold_desc = "held FOLDED (%.0f deg at the top hinge)" % flag_fold_deg
    else:
        _gflip = (_m3G.inverted() @ Vector((1.0, 0.0, 0.0))).normalized()    # hull-length axis, in bone-local space
        _pbG.rotation_quaternion = Quaternion(_gflip, math.pi)
        _hold_desc = "held below the keel"
    _pbG.keyframe_insert('rotation_quaternion', frame=0)
    _pbG.keyframe_insert('rotation_quaternion', frame=_clip_frames)
    _pbG.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))          # leave the POSE at rest for later bakes
    # ("banners" is this line's word since 2026-09-05, when the Flag role was the banners'; it stays where it stood, because a
    # Lab golden holds the whole log and a reworded line would fail every flag recipe's golden - what is held are the Flag
    # bone's riders. Beside banners that are ALWAYS SHOWN the old word is false - the line above it in the log says they stay -
    # so that one case names the flags, 2026-12-26: its recipes' goldens differ by the VEHICLE BANNER line already)
    _banners_stay = bool(banner_found) and not banner_hide
    print("VEHICLE FLAG clip: %s %s through Spin 0..%d — visible/deployed at idle only%s" % ("flags" if _banners_stay else "banners", _hold_desc, _clip_frames, " (the banners stay shown)" if _banners_stay else ""))


# ROLLING-CONTACT wheel speeds (user field report: the small road wheels looked draggy — "they should be
# turning faster compared to the big wheel"): every wheel rolls on the same tread/ground, so angular speed
# scales as 1/diameter. The LARGEST wheel (drive sprocket) keeps the user's <degrees> exactly. To keep the
# loop restart invisible on the faster wheels, each wheel's SPOKE SYMMETRY is detected from its own mesh
# (angular autocorrelation of rim verts around the axle) and its rotation snapped to the nearest multiple of
# its symmetry angle.
def _wheel_symmetry(_bname):
    _o2 = bpy.data.objects.get("Mesh_" + _bname)
    if _o2 is None or _o2.type != 'MESH' or not _o2.data.vertices:
        return 0
    _db2 = arm.data.bones[_bname]
    _ctr = (arm.matrix_world @ _db2.matrix_local).translation
    _ax = ((arm.matrix_world @ _db2.matrix_local).to_3x3() @ Vector((0, 1, 0))).normalized()
    _u = _ax.cross(Vector((0, 0, 1)))
    if _u.length < 1e-3:
        _u = _ax.cross(Vector((1, 0, 0)))
    _u.normalize()
    _w2 = _ax.cross(_u)
    _vs2 = _o2.data.vertices
    _stp = max(1, len(_vs2) // 1500)
    _pts2 = []
    _rmax = 0.0
    _tmp = []
    for _i2 in range(0, len(_vs2), _stp):
        _rel = (_o2.matrix_world @ _vs2[_i2].co) - _ctr
        _xr, _yr = _rel.dot(_u), _rel.dot(_w2)
        _rr = math.hypot(_xr, _yr)
        _rmax = max(_rmax, _rr)
        _tmp.append((math.atan2(_yr, _xr), _rr))
    _pts2 = [_t2 for _t2, _r2 in _tmp if _r2 > 0.45 * _rmax]
    if len(_pts2) < 24:
        return 0
    _bestn, _bestR = 0, 0.0
    _scoresn = []
    for _n in range(2, 25):
        _sr2 = sum(math.cos(_n * _t2) for _t2 in _pts2)
        _si2 = sum(math.sin(_n * _t2) for _t2 in _pts2)
        _Rn = math.hypot(_sr2, _si2) / len(_pts2)
        _scoresn.append((_n, _Rn))
        _bestR = max(_bestR, _Rn)
    if _bestR < 0.4:
        return 0
    # the FUNDAMENTAL symmetry = the smallest strong n (higher strong n's are its harmonics — rotating by
    # THEIR step does not map the pattern onto itself)
    for _n, _Rn in _scoresn:
        if _Rn >= 0.8 * _bestR:
            return _n
    return 0


_dd_ref = (_tread_drive_d if (track_infos or had_static_tracks) and _tread_drive_d > 1e-6
           else max((cl["m"] for cl in clusters), default=0.0))
# WRAP CARRIERS (sprocket + idler) are NOT ground-rollers: they carry the belt wrapping them at nearly the
# SAME band radius (the track stands far off the small idler's rim), so a wrap-driven wheel turns at the
# wrap's angular speed — near-identical for both. Rim-ratio scaling made the idler visibly outpace the
# sprocket (user field report: "front upper and back upper wheel don't turn at the same speed"). Both get
# the user's degrees; only true ground-rollers get rolling-contact scaling.
_wrap_carrier_idx = set()
_idler_idx = set()
for _ti3 in track_infos:
    for _cl3 in (_ti3[2], _ti3[3]):
        if _cl3 is not None and _cl3 in clusters:
            _wrap_carrier_idx.add(clusters.index(_cl3))
            if _cl3 is _ti3[3]:   # the REAR wrap carrier = the idler (user's per-wheel speed dial)
                _idler_idx.add(clusters.index(_cl3))
# reference surface speed for ground wheels/rollers: with a tread, the wheels visually roll AGAINST THE
# BELT — surface speed = the belt's advance per loop (BELT-CONTINUITY; the old drive-wheel rim ratio is
# only right for belt-less vehicles, where the shared surface is the ground).
_belt_adv = 0.0
_rigid_advances = {}
for _tn5, _j5 in _link_jobs.items():
    # what the ground wheels roll against: each belt's advance per spin cycle AS KEYED (rigid links: _link_advance - the job's
    # own figure only while the clip is that track's one circuit, which keeps every file from before 2026-12-08 as it was)
    _keyed5 = _j5["adv_cells"] * _j5["cellL"]
    if tread_links:
        _la5, _lc5 = _link_advance(_j5, _spin_repeats)
        if _lc5 != 1 or _j5["circuit_cycles"] != max(1, _spin_repeats):
            _keyed5 = _la5
        _rigid_advances[_tn5] = _keyed5
    _belt_adv = max(_belt_adv, _keyed5)


def _wheel_belt_advance(_cluster):
    _advance5, _nearest5 = _belt_adv, math.inf
    if len(_rigid_advances) < 2:
        return _advance5
    _centre5 = _cluster["c"]
    for _tn5, _, _, _, _tc5, _, _ in track_infos:
        if _tn5 not in _rigid_advances or not any(_wheel is _cluster for _wheel in _track_cls[_tn5]):
            continue
        _dx5, _dy5 = _centre5.x - _tc5.x, _centre5.y - _tc5.y
        _distance5 = _dx5 * _dx5 + _dy5 * _dy5
        if _distance5 >= _nearest5:
            continue
        _nearest5, _advance5 = _distance5, _rigid_advances[_tn5]
    return _advance5


# STATIC-TRACKS fallback (2026-07-27, the returning idler skip): with the tread pipeline skipped there are no
# track_infos, so the sprocket/idler were never classified — the idler fell into the rolling-contact branch,
# ran at drive-wheel speed and popped once per loop again. The classification is purely GEOMETRIC (frontmost/
# rearmost wheel cluster per side — same rule the tread path uses), so restore it belt-free. Gated to vehicles
# that actually HAVE (static) tracks: a wheeled car's front/rear wheels are ordinary rollers, not carriers.
if had_static_tracks and not _wrap_carrier_idx and clusters:
    for _side_pos in (True, False):
        _scls = [cl for cl in _tread_wheels if (cl["c"].y >= 0) == _side_pos]
        if not _scls:
            continue
        _fcl = max(_scls, key=lambda cl: cl["c"].x)
        _rcl = min(_scls, key=lambda cl: cl["c"].x)
        _wrap_carrier_idx.add(clusters.index(_fcl))
        _wrap_carrier_idx.add(clusters.index(_rcl))
        _idler_idx.add(clusters.index(_rcl))
    print("VEHICLE wrap carriers classified geometrically (static tracks): %d carrier(s), %d idler(s)"
          % (len(_wrap_carrier_idx), len(_idler_idx)))
_wheel_final_deg = {}
# GROUNDED TEST (2026-09-06, the Sikorsky's four propellers marked Wheel: "the second rotor is rotating twice as
# fast" — rolling-contact scaled it to 540 deg because its measured diameter was smaller): 1/diameter scaling is
# the physics of rolling on a shared GROUND, so it only applies to wheels whose cluster actually reaches the
# model's ground band (bottom within 15% of model height above the global minimum). Propellers and fans hang at
# wing height — they keep the dialed degrees, all spinning at the same rate, like the rotor exclusion below.
_gnd_pts = [(o.matrix_world @ Vector(_c9)) for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.vertices for _c9 in o.bound_box]
_gz_min = min(_p9.z for _p9 in _gnd_pts) if _gnd_pts else 0.0
_gz_h = (max(_p9.z for _p9 in _gnd_pts) - _gz_min) if _gnd_pts else 1.0
def _cluster_grounded(_ci9):
    _cc9 = clusters[_ci9].get("c")
    if _cc9 is None:
        return True
    # VERTICAL half-extent, not the largest dimension (review round 4): a wide flat cluster measured by its
    # max dimension "reached" metres below its real bottom and re-classified as grounded — the exact case
    # this test exists to exclude.
    _sz9 = clusters[_ci9].get("s")
    _half9 = 0.5 * (_sz9.z if hasattr(_sz9, "z") else clusters[_ci9].get("m", 0.0))
    return (_cc9.z - _half9) <= _gz_min + 0.15 * max(_gz_h, 1e-6)
_airborne = []
for _bi2, bname in enumerate(cluster_bones):
    _deg_i = degrees
    if _bi2 in _idler_idx:
        # AUTOMATIC pop-free idler speed (field-proven with the manual dial first, then automated at the
        # user's request): the idler's spoke ring only maps onto itself at multiples of its OWN symmetry
        # step — at the sprocket-matched speed it restarted mid-pattern and visibly jerked once per loop.
        # Target the sprocket's degrees, then ALWAYS snap to the idler's nearest grid point (Jagdpanzer:
        # 14-fold, 60 -> 51.4, ~14% slower — the quantization price of a jerk-free loop).
        _deg_i = degrees * idler_speed_mul
        _nsym = _wheel_symmetry(bname)
        if _nsym > 0:
            _stepd = 360.0 / _nsym
            _snap = round(_deg_i / _stepd) * _stepd
            if abs(_snap) < 1e-6:
                _snap = _stepd * (1.0 if _deg_i >= 0 else -1.0)
            print("VEHICLE idler %s: symmetry %d-fold (%.1f deg steps), auto pop-free %.1f deg (target %.1f)"
                  % (bname, _nsym, _stepd, _snap, _deg_i))
            _deg_i = _snap
    elif (_dd_ref > 1e-6 and _bi2 < len(clusters) and clusters[_bi2].get("m", 0.0) > 1e-6
            and _bi2 not in _wrap_carrier_idx and not clusters[_bi2].get("is_rotor")
            and not _cluster_grounded(_bi2)):
        # AIRBORNE wheel (a propeller/fan marked Wheel): rolling-contact does not apply — keep the dialed degrees.
        _airborne.append(bname)
    elif (_dd_ref > 1e-6 and _bi2 < len(clusters) and clusters[_bi2].get("m", 0.0) > 1e-6
            and _bi2 not in _wrap_carrier_idx and not clusters[_bi2].get("is_rotor")):
        # (ROTORS excluded: rolling-contact size-scaling makes a smaller wheel spin faster to match ground speed —
        #  right for wheels, wrong for a rotor. Rotors keep the base `degrees`, so main + tail spin at the SAME rate.)
        _r_i = clusters[_bi2]["m"] * 0.5
        _adv_i = _wheel_belt_advance(clusters[_bi2])
        if _adv_i > 1e-6:
            _deg_i = math.degrees(_adv_i / _r_i) * (1.0 if degrees >= 0 else -1.0)
        else:
            _deg_i = degrees * (_dd_ref / clusters[_bi2]["m"])
        _deg_i *= road_speed_mul
        if abs(road_speed_mul - 1.0) < 1e-6:   # snapping would eat small dial changes — only snap at x1.0
            _nsym = _wheel_symmetry(bname)
            if _nsym > 0:
                _stepd = 360.0 / _nsym
                _snap = round(_deg_i / _stepd) * _stepd
                if abs(_snap) < 1e-6:
                    _snap = _stepd * (1.0 if _deg_i >= 0 else -1.0)
                _deg_i = _snap
    _wheel_final_deg[bname] = _deg_i
for bname in cluster_bones:
    pb = arm.pose.bones[bname]
    _ci = int(bname.split("_")[1])
    if _ci < len(clusters) and clusters[_ci].get("is_rotor"):
        # ROTOR own-clip spin: the bone frame now embeds the axle (main: local Y = axle; tail: local X = axle,
        # matching the donor channels' axes), so spin about that LOCAL axis. Keyed EVERY frame — a start/end
        # quaternion pair slerps the short way and cannot represent >180 deg; per-frame keys are exact.
        _tot = math.radians(_wheel_final_deg.get(bname, degrees) * _spin_repeats)
        _lax = Vector((1, 0, 0)) if clusters[_ci].get("is_tail") else Vector((0, 1, 0))
        pb.rotation_mode = 'QUATERNION'
        for _f in range(_clip_frames + 1):
            bpy.context.scene.frame_set(_f)
            pb.rotation_quaternion = Quaternion(_lax, _tot * (_f / float(_clip_frames)))
            pb.keyframe_insert("rotation_quaternion", frame=_f)
        continue
    pb.rotation_mode = 'XYZ'
    bpy.context.scene.frame_set(0)
    pb.rotation_euler = (0, 0, 0)
    pb.keyframe_insert("rotation_euler", frame=0)
    bpy.context.scene.frame_set(_clip_frames)
    pb.rotation_euler = (0, math.radians(_wheel_final_deg.get(bname, degrees) * _spin_repeats), 0)   # local Y = the axle
    pb.keyframe_insert("rotation_euler", frame=_clip_frames)
if _wheel_final_deg:
    _chg = {b: d for b, d in _wheel_final_deg.items() if abs(d - degrees) > 0.5}
    if _chg:
        print("VEHICLE rolling-contact speeds (largest wheel keeps %.0f deg): %s"
              % (degrees, ", ".join("%s=%.1f" % (b, d) for b, d in sorted(_chg.items()))))
if _airborne:
    print("VEHICLE rolling-contact: %d wheel(s) above the ground band keep the dialed %.0f deg (propellers/fans do not roll): %s"
          % (len(_airborne), degrees, ", ".join(sorted(_airborne))))

# TREAD CONVEYOR v2: bottom run slides opposite the roll, top run WITH it, both by one drive-wheel surface
# distance per loop (the wrap arcs need no keys — they're skinned to the rotating sprocket/idler bones). Use
# small Spin degrees (~one sprocket tooth, 30°) so the advance ≈ one link pitch and the loop snap is invisible.
if track_infos and clusters:
    _drive_d = _tread_drive_d                                      # largest tread wheel = drive sprocket diameter
    # The tread system runs its OWN quantum, decoupled from the visible wheels (fold-finder verdict: the 60 deg
    # wheel quantum gave a 0.42 advance that OVERSHOT the ~0.34 front ramp — panels folded inside-out). Wheels
    # keep the user's spoke-symmetric <degrees>; wraps+shuttles run a third of it, so the advance stays inside
    # every ramp span and the loop-restart tread snap shrinks to ~a link pitch.
    _conv_deg = degrees / 3.0
    _advance = math.pi * _drive_d * (abs(_conv_deg) / 360.0)
    _flow = 1.0 if degrees >= 0 else -1.0                          # circulation sense follows the roll direction
    for _tn, _tnames, _fcl, _rcl, _tc, _rfcl, _rrcl in track_infos:
        _botb, _topb, _rampfb, _ramprb, _ramprtb, _wrapfb, _wraprb, _wrapgfb, _wrapgrb = _tnames
        if _tn in _link_jobs:
            # PATH-INSTANCED LINKS: key every link bone riding the ring path, one cell period per loop —
            # restart maps link-onto-link exactly. s increases CCW (bottom of the ring runs +X), so a
            # forward-rolling tread (degrees>0, bottom must run -X) advances with NEGATIVE s.
            _job = _link_jobs[_tn]
            _adv_link = -_job["adv_cells"] * _job["cellL"] * (1.0 if degrees >= 0 else -1.0)
            if tread_links:
                # whole circuits over the clip: _adv_link * _spin_repeats = _circuits loops exactly (_link_advance)
                _la_job, _circuits = _link_advance(_job, _spin_repeats)
                _adv_link = -_la_job * (1.0 if degrees >= 0 else -1.0)
                _qprev = {}
            _restM, _P0s, _t0s = {}, {}, {}
            for _ci in _job["cells"]:
                _bn = "%sL%02d" % (_job["prefix"], _ci)
                pb = arm.pose.bones[_bn]
                pb.rotation_mode = 'XYZ'
                _restM[_ci] = arm.data.bones[_bn].matrix_local.copy()
                _P0s[_ci], _t0s[_ci] = _path_eval(_job, _job["s_rest"][_ci])
            for _f in range(_clip_frames + 1):
                bpy.context.scene.frame_set(_f)
                for _ci in _job["cells"]:
                    _bn = "%sL%02d" % (_job["prefix"], _ci)
                    pb = arm.pose.bones[_bn]
                    _P1, _t1 = _path_eval(_job, _job["s_rest"][_ci] + _adv_link * _spin_repeats * _f / _clip_frames)
                    if tread_links:
                        # A CHAIN LINK SPANS ITS TWO PINS: the pins (half a link before and after its centre) ride the
                        # path, the link lies on the chord between them. Turning a link with the path's direction at its
                        # centre swung its ends out at every corner (the ramp onto the road wheels, the wraps: the first
                        # render); on the chord, neighbours meet at their shared pin on every frame.
                        # The turn is an ANGLE about the axle (the path lies in XZ), never the shortest arc between two
                        # directions (undefined at 180 degrees: a link turns all the way round), keyed as a quaternion
                        # that keeps its sign from frame to frame.
                        _h = 0.5 * _job["cellL"]
                        _s0 = _job["s_rest"][_ci]; _s1 = _s0 + _adv_link * _spin_repeats * _f / _clip_frames
                        _a0, _ = _path_eval(_job, _s0 - _h); _b0, _ = _path_eval(_job, _s0 + _h)
                        _a1, _ = _path_eval(_job, _s1 - _h); _b1, _ = _path_eval(_job, _s1 + _h)
                        _c0 = _b0 - _a0; _c1 = _b1 - _a1
                        _th = math.atan2(-_c1.z, _c1.x) - math.atan2(-_c0.z, _c0.x)
                        _M = Matrix.Translation((_a1 + _b1) * 0.5) @ Matrix.Rotation(_th, 4, 'Y') @ Matrix.Translation(-(_a0 + _b0) * 0.5)
                        pb.rotation_mode = 'QUATERNION'
                        pb.matrix = _M @ _restM[_ci]
                        _qn = pb.rotation_quaternion.copy()
                        if _ci in _qprev and _qprev[_ci].dot(_qn) < 0.0:
                            _qn.negate(); pb.rotation_quaternion = _qn
                        _qprev[_ci] = _qn
                        pb.keyframe_insert("location", frame=_f)
                        pb.keyframe_insert("rotation_quaternion", frame=_f)
                        continue
                    _q = _t0s[_ci].rotation_difference(_t1)
                    _M = Matrix.Translation(_P1) @ _q.to_matrix().to_4x4() @ Matrix.Translation(-_P0s[_ci])
                    pb.matrix = _M @ _restM[_ci]
                    pb.keyframe_insert("location", frame=_f)
                    pb.keyframe_insert("rotation_euler", frame=_f)
            # v2 shuttles: each straight run's bone translates by the SAME advance along the run direction
            # (linear keys; restart maps the molded pattern like every other carrier)
            for _ri, _run in enumerate(_job["runs"]):
                _bn = "%sS%02d" % (_job["prefix"], _ri)
                _smid = _job["s_rest"][_run[len(_run) // 2]]
                _Pm, _tm = _path_eval(_job, _smid)
                _world_vec = _tm * _adv_link
                pb = arm.pose.bones[_bn]
                db = arm.data.bones[_bn]
                _local = ((arm.matrix_world @ db.matrix_local).to_3x3().inverted() @ _world_vec)
                pb.rotation_mode = 'XYZ'
                bpy.context.scene.frame_set(0)
                pb.location = (0.0, 0.0, 0.0)
                pb.keyframe_insert("location", frame=0)
                bpy.context.scene.frame_set(_clip_frames)
                pb.location = _local * _spin_repeats
                pb.keyframe_insert("location", frame=_clip_frames)
            if tread_links:
                print("VEHICLE tread '%s' RIGID LINKS circuit: %d link bones, the whole loop %.2f%s in %d frames (%.3f per spin cycle)"
                      % (_tn, len(_job["cells"]), _job["L"], (" %d times" % _circuits) if _circuits > 1 else "", _clip_frames, abs(_adv_link)))
            else:
                print("VEHICLE tread '%s' HYBRID conveyor: %d link bones on wraps + %d shuttle(s), advance %.3f/loop"
                      % (_tn, len(_job["cells"]), len(_job["runs"]), abs(_adv_link)))
            continue
        # snap the advance to ONE MEASURED LINK PITCH when plausible — the loop restart then maps the tread
        # pattern onto itself (invisible), instead of jerking by a fraction of a link every loop
        _p_meas = _link_pitch.get(_tn, 0.0)
        _adv = _p_meas if 0.04 <= _p_meas <= 0.3 else _advance
        print("VEHICLE tread '%s' advance: %.3f/loop (%s)" % (_tn, _adv,
              "= measured link pitch" if _adv == _p_meas else "quantum fallback, pitch %.3f rejected" % _p_meas))
        # wrap bones rotate so the surface AT THE MEASURED TREAD-BAND RADIUS moves exactly one conveyor
        # advance per loop (rim-based speed match ran wraps 20-60% fast — road wheels/idler stand well off
        # their rims). theta = advance / band_radius.
        for _wbn, _wcl in ((_wrapfb, _fcl), (_wraprb, _rcl), (_wrapgfb, _rfcl), (_wrapgrb, _rrcl)):
            _R = _band_rot.get(_wbn, 0.0)
            if _R <= 1e-6:
                _d_own = _wcl["m"] if (_wcl is not None and _wcl.get("m", 0.0) > 1e-6) else _drive_d
                _R = _d_own * 0.5
            _theta = math.degrees(_adv / _R) * (1.0 if degrees >= 0 else -1.0)
            pb = arm.pose.bones[_wbn]
            pb.rotation_mode = 'XYZ'
            bpy.context.scene.frame_set(0)
            pb.rotation_euler = (0, 0, 0)
            pb.keyframe_insert("rotation_euler", frame=0)
            bpy.context.scene.frame_set(_clip_frames)
            pb.rotation_euler = (0, math.radians(_theta * _spin_repeats), 0)
            pb.keyframe_insert("rotation_euler", frame=_clip_frames)
        _fdir, _rdir, _rtdir = _tread_dirs.get(_tn, (Vector((-1, 0, 0)), Vector((-1, 0, 0)), Vector((1, 0, 0))))
        _moves = ((_botb, Vector((-1.0, 0.0, 0.0)) * _flow),       # bottom runs backward
                  (_topb, Vector((1.0, 0.0, 0.0)) * _flow),        # top runs forward
                  (_rampfb, _fdir * _flow),                        # front ramp: sprocket -> first road wheel
                  (_ramprb, _rdir * _flow),                        # rear ramp: last road wheel -> idler
                  (_ramprtb, _rtdir * _flow))                      # upper-rear: idler -> rearmost roller (forward)
        for _bname, _dir in _moves:
            pb = arm.pose.bones[_bname]
            db = arm.data.bones[_bname]
            _local = ((arm.matrix_world @ db.matrix_local).to_3x3().inverted() @ _dir).normalized() * _adv
            pb.rotation_mode = 'XYZ'
            bpy.context.scene.frame_set(0)
            pb.location = (0.0, 0.0, 0.0)
            pb.keyframe_insert("location", frame=0)
            bpy.context.scene.frame_set(_clip_frames)
            pb.location = _local * _spin_repeats
            pb.keyframe_insert("location", frame=_clip_frames)
    print("VEHICLE tread conveyor v5: %d tread(s), tread quantum %.1f deg (wheels %.1f), advance %.3f/loop (drive d=%.2f): wraps ride DEDICATED wrap bones, ramps slide their slope, straights shuttle"
          % (len(track_infos), _conv_deg, degrees, _advance, _drive_d))
# Blender 5.x REMOVED Action.fcurves (slotted/layered actions): curves live under layers->strips->channelbags.
try:
    _fcs = list(act.fcurves)
except AttributeError:
    _fcs = [fc for layer in act.layers for strip in layer.strips
            for cb in strip.channelbags for fc in cb.fcurves]
for fc in _fcs:
    for kp in fc.keyframe_points:
        kp.interpolation = 'LINEAR'

# Strip source-file leftovers before export: a game-rip FBX (SKM_ prefix = skeletal mesh) carries its OWN
# skeleton and helper objects (icospheres etc.). They ride into the export, spam weightless-vertex warnings
# on import, and a second armature can confuse the animated bake's rig conversion. Keep only our rig + the
# meshes we skinned.
keep = set(objs); keep.add(arm)
for o in list(bpy.data.objects):   # bpy.data, not scene.objects — helpers can lurk outside the scene collection
    if o not in keep:
        bpy.data.objects.remove(o, do_unlink=True)

# PURGE THE SOURCE'S OWN ACTIONS before export (canoe finding 2026-07-31): the raw model's take (the canoe's
# "Take 001") rides along into the GLB even though nothing here plays it — the meshes are skinned to OUR armature
# now. It then shows up in the Factory's clip picker beside 'Spin', and picking it bakes a model that never moves.
# The rig authors exactly one clip; anything else in the file is a leftover.
# THE DEPLOY CLIP — the trails swinging open, authored as its OWN action so the state machine can use it four
# ways: Deploy (unfold, after-move), Deploy[N..0] (fold, pre-move), Deploy[N..N] (the deployed stance) and
# Deploy as the Idle/reference clip — which Law 2 requires to be real motion, not a held frame.
# Each arm rotates about the WORLD VERTICAL at its own hinge. The direction is not assumed: it is CHOSEN by
# testing which way moves the spade AWAY from the model's centreline, so left and right open outward whatever
# way the source happens to face. Keyed as a quaternion about the exact local axis that maps to world up —
# arbitrary-axis local rotations are safe on THIS rig (every scale is 1 and the chain is clean); they are not on
# a deploy-converted one, which is why that route could never carry an authored motion (HAF Animation-Pitfalls).
#
# THE GUN RIDES THE DEPLOY CLIP TOO (2026-08-22). A towed gun travels with its tube clamped level over the closed
# trails and only comes up to firing elevation once the trails are planted — so the raise belongs in the SAME clip
# as the spread, on the same 0..N frames, and every use the state machine already makes of Deploy comes along free:
# unfold raises, Deploy[N..0] lowers it back onto the travel lock before the unit rolls, Deploy[N..N] holds it up as
# the deployed stance. This is what the hand-converted M114 did with deployReadyFrame — it just had no choice,
# because a converted rig cannot carry authored bone motion; here it is a deliberate 2-line key.
# It does NOT replace HAF's runtime gunElevMax: that writes a BoneRotation slot, a channel the clip pose never
# touches, so the two COMPOSE — the clip sets the base firing elevation, the runtime adds the per-shot,
# distance-proportional lift on top. Set both, and dial gunElevMax against the raised base, not against level.
if trail_bones and trail_spread > 0.01:
    _dep = bpy.data.actions.new("Deploy")
    arm.animation_data.action = _dep
    try:
        if getattr(_dep, "slots", None):
            arm.animation_data.action_slot = _dep.slots.new(id_type='OBJECT', name=arm.name)
    except Exception:
        pass
    # THE SIGN TEST AND ITS LIMIT (measured 2026-08-22, headless drill on the M114 at 13 yaw angles).
    # Each arm's swing direction is chosen by asking which way moves the spade FARTHER FROM x = 0. That is the
    # right question only while the model's mirror plane is the x = 0 plane — i.e. while the gun is square to an
    # axis, which is what the Orientation dials exist to achieve and what every shipped rig has.
    #   * verified correct on the M114 at yaw 0 / 90 / 180: the two trails get OPPOSITE signs and open to a ~102
    #     unit spread (they ship folded ~7 units apart).
    #   * verified WRONG at every yaw in between: both arms get the SAME sign and swing together, collapsing the
    #     spread to ~12 units. Off-axis the test stops measuring distance-from-the-centreline and starts measuring
    #     the arm's foreshortening in x.
    # Two rewrites were tried against that harness — referencing the other spade, and a centreline derived from
    # the hinge/spade centroids — and BOTH were worse, because off-axis the real fault is upstream: the arm's ends
    # come from the dominant AXIS-ALIGNED bbox extent (see the trail_bones loop), which mis-picks the ends of a
    # diagonal arm. Fixing the sign alone cannot fix that, so the axis assumption STAYS and is stated instead of
    # implied — plus the cross-check below, so a mis-rig is loud rather than silent.
    # (The old comment here claimed "the model is recentred on its own centreline before this point". Nothing in
    # this script recentres anything; the drill measured the rotated model's centre at x = -6.35.)
    _centre_x = 0.0
    _opened = {}
    _signs = []
    for _bn, _hinge, _spade in trail_bones:
        _db = arm.data.bones.get(_bn); _pb = arm.pose.bones.get(_bn)
        if _db is None or _pb is None:
            continue
        _up = Vector((0.0, 0.0, 1.0))
        _arm_v = _spade - _hinge
        _test = _arm_v.copy(); _test.rotate(Quaternion(_up, math.radians(5.0)))
        _sign = 1.0 if abs((_hinge + _test).x - _centre_x) > abs(_spade.x - _centre_x) else -1.0
        _m3 = (arm.matrix_world @ _db.matrix_local).to_3x3()
        _local_up = (_m3.inverted() @ _up).normalized()
        _pb.rotation_mode = 'QUATERNION'
        _pb.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
        _pb.keyframe_insert('rotation_quaternion', frame=0)
        _pb.rotation_quaternion = Quaternion(_local_up, math.radians(trail_spread) * _sign)
        _pb.keyframe_insert('rotation_quaternion', frame=trail_frames)
        deployed_pose[_bn] = _pb.rotation_quaternion.copy()   # the DEPLOYED pose, for clips that must hold it
        _opened[_bn] = ("out" if _sign > 0 else "in") + " %.0f deg" % trail_spread
        _signs.append(_sign)
    # ...and the GUN comes up on the same frames. Axis = the world horizontal perpendicular to the tube
    # (barrel × up), so it works whichever way the source model happens to face; the SIGN is chosen the same way
    # the trails choose theirs — by testing which direction actually lifts the muzzle — rather than assumed.
    if gun_deploy_elev != 0.0 and gun_axis is not None:
        _gb = arm.data.bones.get("Gun"); _gpb = arm.pose.bones.get("Gun")
        if _gb is not None and _gpb is not None:
            _trun, _mz = gun_axis
            # A muzzle pivot makes trunnion -> muzzle zero (or float32 residue). Choose the lift plane and sign
            # from the full bore, as recoil does; the trunnion remains the centre of the lift.
            _bar = (gun_bore[1] - gun_bore[0]) if gun_bore is not None else (_mz - _trun)
            _ax = _bar.cross(Vector((0.0, 0.0, 1.0)))
            if _ax.length < 1e-4:                     # a tube already pointing straight up has no elevation plane
                _ax = Vector((1.0, 0.0, 0.0))
            _ax.normalize()
            _t2 = _bar.copy(); _t2.rotate(Quaternion(_ax, math.radians(5.0)))
            _gsign = 1.0 if _t2.z > _bar.z else -1.0  # +ve gun_deploy_elev must always RAISE the muzzle
            _gm3 = (arm.matrix_world @ _gb.matrix_local).to_3x3()
            _glocal = (_gm3.inverted() @ _ax).normalized()
            _gpb.rotation_mode = 'QUATERNION'
            _gpb.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
            _gpb.keyframe_insert('rotation_quaternion', frame=0)
            _gpb.rotation_quaternion = Quaternion(_glocal, math.radians(abs(gun_deploy_elev)) * _gsign * (1.0 if gun_deploy_elev > 0 else -1.0))
            _gpb.keyframe_insert('rotation_quaternion', frame=trail_frames)
            deployed_pose["Gun"] = _gpb.rotation_quaternion.copy()
            deployed_world["Gun"] = Quaternion(_ax, math.radians(abs(gun_deploy_elev)) * _gsign * (1.0 if gun_deploy_elev > 0 else -1.0))   # the same lift about the world axis, for the clearance
            print("VEHICLE DEPLOY gun: elevate %.1f deg about world (%.2f, %.2f, %.2f) over 0..%d frames"
                  % (gun_deploy_elev, _ax.x, _ax.y, _ax.z, trail_frames))
        else:
            print("VEHICLE DEPLOY gun: SKIPPED — no Gun bone (mark the barrel parts as G to elevate on deploy)")
    try:
        _dfcs = list(_dep.fcurves)
    except AttributeError:
        _dfcs = [fc for l in _dep.layers for s in l.strips for cb in s.channelbags for fc in cb.fcurves]
    for _fc in _dfcs:
        for _kp in _fc.keyframe_points:
            _kp.interpolation = 'LINEAR'
    arm.animation_data.action = act        # 'Spin' stays the active action, as before
    print("VEHICLE DEPLOY clip: %d trail(s) %s over 0..%d frames" % (len(_opened), _opened, trail_frames))
    # CROSS-CHECK (2026-08-22): a split-trail carriage MIRRORS — two arms must swing opposite ways. Same-sign
    # means they swing together: one opens, the other sweeps inward through the carriage and its twin. Until now
    # nothing checked, so an off-axis model produced that silently and only a careful look at the turntable would
    # have caught it. Two trails is the mirrored case; three or more (an unusual carriage) are left alone.
    if len(_signs) == 2 and _signs[0] == _signs[1]:
        print("VEHICLE TRAIL *** WARNING: both trails were given the SAME swing direction (%s) — a split-trail "
              "carriage must MIRROR, so one of these is sweeping INWARD through the other. The sign test assumes "
              "the gun is square to an axis; straighten it with the Orientation dials (yaw to a multiple of 90) "
              "and re-generate, then check the Deploy clip on the turntable."
              % ("out" if _signs[0] > 0 else "in"))

# THE ROLL-BACK, keyed into the Recoil clip (the action that is active when this runs). The arm turns by distance / radius
# times a travel curve g, the wheels on the ground by distance / their radius times the same g, the way a wheel rolls
# that is pushed back. g, over the roll's frames n: back over the first 3/10 (fast at the shot, slowing as a carriage on the ground
# does: 1 - (1 - x)^2), held to 4/10, forward again over the rest (eased at both ends: x^2 (3 - 2x) run down). Every frame
# is keyed: a start and an end pair cannot carry the curve. The frame splits are whole-number arithmetic and g is products
# and sums of doubles only, so the C# port computes the same bits.
# ONE MORE FRAME AT REST after the last: the game's clip importer samples a clip of n frames at frames 0 .. n - 1 and
# never its last key, so a roll that ended on the clip's last frame would stop one frame short of home (a tenth of the
# travel at 8 frames) and jump there when the attack is over.
# A tracked vehicle keeps its wheels and belts still: only the hull travels.
def _roll_travel(_f):
    _fb = max(1, (roll_frames * 3) // 10)
    _fh = max(_fb, (roll_frames * 4) // 10)
    if _f >= roll_frames:
        return 0.0
    if _f <= _fb:
        _x = _f / _fb
        return 1.0 - (1.0 - _x) * (1.0 - _x)
    if _f <= _fh:
        return 1.0
    _x = (_f - _fh) / (roll_frames - _fh)
    return 1.0 - _x * _x * (3.0 - 2.0 * _x)


def _key_roll_back(_start):
    _pivot, _axis, _dir, _dist, _rad, _anchor = roll_geom
    _pb = arm.pose.bones["RootRoll"]
    _m3 = (arm.matrix_world @ arm.data.bones["RootRoll"].matrix_local).to_3x3()
    _lax = (_m3.inverted() @ _axis).normalized()
    _theta = _dist / _rad
    # THE SIGN IS FIXED BY THE CONSTRUCTION: the axis is back x up and the anchor stands straight above the pivot, so a
    # positive turn carries the anchor by theta R (back x up) x up = -theta R back - forward. Back is the negative turn.
    _sgn = -1.0
    # THE POSE IS PUT BACK after the keys, on the arm and on every wheel: keyframe_insert reads the value off the pose bone,
    # so each key is assigned first, and what the bone held before is assigned again at the end. The clip gains its curves
    # and the rig is otherwise as it was - whatever is evaluated or exported next finds the pose it would have found.
    _rest_q = Quaternion((1.0, 0.0, 0.0, 0.0))
    _keep_q = _pb.rotation_quaternion.copy()
    if _start > 0:
        _pb.rotation_quaternion = _rest_q
        _pb.keyframe_insert('rotation_quaternion', frame=0)
    for _f in range(roll_frames + 2):
        _gf = _roll_travel(_f)
        _pb.rotation_quaternion = _rest_q if _gf == 0.0 else Quaternion(_lax, _theta * _gf * _sgn)
        _pb.keyframe_insert('rotation_quaternion', frame=_start + _f)
    _pb.rotation_quaternion = _keep_q
    _turned = []
    _too_fast = []
    if not (track_infos or had_static_tracks):
        for bname in cluster_bones:
            _ci = int(bname.split("_")[1])
            if (_ci >= len(clusters) or clusters[_ci].get("is_rotor") or not (clusters[_ci].get("m", 0.0) > 1e-6)
                    or not _cluster_grounded(_ci)):
                continue
            # WHICH WAY AND HOW FAR, by rolling contact and not by the Spin dial (whose sign is the user's to set, and 0
            # with Spin off): the wheel's lowest point must stand still on the ground while the axle travels back. The
            # bone's local Y is the axle a. A turn w about it moves the lowest point (-r up) by -w r (a x up), which
            # must cancel the axle's travel along back: w = (distance / r) (a x up) . back, with
            # (a x up) . back = a.y back.x - a.x back.y. That is 1 or -1 for a wheel that stands square to the tube and
            # 0 for one whose axle lies along it (a gun set across its carriage slides, its wheels do not turn).
            _wa = wheel_axes[bname]
            _turn = _dist / (clusters[_ci]["m"] * 0.5) * (_wa[1] * _dir.x - _wa[0] * _dir.y)
            _wb = arm.pose.bones[bname]   # in 'XYZ' since Spin keyed it: every wheel that is no rotor
            _keep_e = _wb.rotation_euler.copy()
            if _start > 0:
                _wb.rotation_euler = (0.0, 0.0, 0.0)
                _wb.keyframe_insert("rotation_euler", frame=0)
            for _f in range(roll_frames + 2):
                _gf = _roll_travel(_f)
                _wb.rotation_euler = (0.0, 0.0, 0.0) if _gf == 0.0 else (0.0, _turn * _gf, 0.0)   # local Y = the axle
                _wb.keyframe_insert("rotation_euler", frame=_start + _f)
            _wb.rotation_euler = _keep_e
            _turned.append("%s=%.1f" % (bname, math.degrees(_turn)))
            # the first frame is the fastest; the export and the bake turn each frame's Euler into a quaternion, and
            # two of those more than half a turn apart play the short way round - backwards
            if abs(math.degrees(_turn * _roll_travel(1))) > 170.0:
                _too_fast.append("%s=%.0f" % (bname, abs(math.degrees(_turn * _roll_travel(1)))))
    _act = arm.animation_data.action
    try:
        _fcs = list(_act.fcurves)
    except AttributeError:
        _fcs = [fc for l in _act.layers for s in l.strips for cb in s.channelbags for fc in cb.fcurves]
    for _fc in _fcs:
        for _kp in _fc.keyframe_points:
            _kp.interpolation = 'LINEAR'
    _fb = max(1, (roll_frames * 3) // 10)
    _fh = max(_fb, (roll_frames * 4) // 10)
    print("VEHICLE ROLLBACK clip: the carriage rolls %.2f units back over %d frame(s), stands %d, rolls forward over %d, "
          "from frame %d of 'Recoil'; %s"
          % (_dist, _fb, _fh - _fb, roll_frames - _fh, _start,
             ("%d wheel(s) turn with it (deg): %s" % (len(_turned), ", ".join(_turned))) if _turned
             else ("the wheels and tracks stay still (a tracked vehicle)" if (track_infos or had_static_tracks)
                   else "no wheel on the ground to turn")))
    if _too_fast:
        print("VEHICLE ROLLBACK *** WARNING: a wheel turns more than 170 degrees in the first frame (deg: %s) and will play "
              "backwards there — raise Roll-back frames or lower Roll back" % ", ".join(_too_fast))


# THE RECOIL CLIP — the tube kicks back and rides forward again, authored as its own action so it can be assigned
# to the Attack role and fire on a bombard without disturbing Spin or Deploy.
# WHAT SELLS IT IS THE ASYMMETRY, not the distance: a real gun slams back in a few hundredths of a second and the
# recuperator eases it forward over the best part of a second. So the kick is a fixed ~15% of the clip and the
# return gets the rest, derived rather than given its own dial — one number to turn, and it cannot be set to a
# shape that reads wrong.
# This is a TRANSLATION, and the engine's clip bake discards per-bone translation unless the entry ticks
# `keepTranslations`. That flag is the whole reason this can be an honest slide instead of the far-pivot rotation
# trick `deploy_convert` had to use — see HAF Animation-Pitfalls, "the engine contract".
if recoil_bone is not None and gun_axis is not None:
    _rec = bpy.data.actions.new("Recoil")
    arm.animation_data.action = _rec
    try:
        if getattr(_rec, "slots", None):
            arm.animation_data.action_slot = _rec.slots.new(id_type='OBJECT', name=arm.name)
    except Exception:
        pass
    _rb = arm.pose.bones.get(recoil_bone)
    _rdb = arm.data.bones.get(recoil_bone)
    if _rb is not None and _rdb is not None:
        _pivot, _axis, _bore_d, _slide, _R, _gun_c = recoil_geom
        _len = (gun_bore[1] - gun_bore[0]).length if gun_bore is not None else _slide
        _back = -_bore_d * _slide                              # AWAY from the muzzle, along the bore (for reporting)
        # ROTATE THE ARM, don't translate the barrel — the arm's rotation is what survives to the GPU.
        # theta = slide / R by construction, so the tube swings exactly `slide` along its own bore. The SIGN is
        # chosen, as the trails' and the gun's are, by testing which way actually moves the muzzle BACKWARD.
        _rm3 = (arm.matrix_world @ _rdb.matrix_local).to_3x3()
        _local_axis = (_rm3.inverted() @ _axis).normalized()
        _theta = _slide / _R
        # the TUBE centre from recoil_geom, not the module-level _tc: the track skinning and conveyor loops rebind _tc to
        # the last track's bbox centre on the way, which decided this sign for a tracked gun (found 2026-10-19; fixed 2026-11-06)
        _test = (_gun_c - _pivot).copy(); _test.rotate(Quaternion(_axis, _theta))
        _rsign = 1.0 if (_pivot + _test - _gun_c).dot(_bore_d) < 0 else -1.0   # muzzle must go AWAY from the target
        _kick = max(1, int(round(recoil_frames * 0.15)))
        _rb.rotation_mode = 'QUATERNION'
        _rest_q = Quaternion((1.0, 0.0, 0.0, 0.0))
        _kick_q = Quaternion(_local_axis, _theta * _rsign)
        # LEAD-IN: hold the gun still for `recoil_lead` frames before the kick, so the shot reads as landing AFTER
        # the turn even when the engine starts the clip early. Two keys at the rest pose (0 and the lead) make it a
        # genuine hold rather than a slow drift into the kick.
        _total = recoil_lead + recoil_frames
        _keys = [(0, _rest_q)]
        if recoil_lead > 0:
            _keys.append((recoil_lead, _rest_q))
        _keys += [(recoil_lead + _kick, _kick_q), (_total, _rest_q)]
        # If barrel recoil sets the combined clip's end, give it a sampled frame at rest too.
        if roll_geom is not None and recoil_frames > roll_frames:
            _keys.append((_total + 1, _rest_q))
        for _f, _q in _keys:
            _rb.rotation_quaternion = _q
            _rb.keyframe_insert('rotation_quaternion', frame=_f)
        # HOLD THE DEPLOYED POSE THROUGH THE SHOT — as the PROVEN recoil does (2026-08-22).
        # A role clip poses the whole skeleton: bones it does not key sit at the reference pose, so keying only the
        # barrel fires the gun from its TRAVEL pose (level tube, folded trails). A gun only fires deployed.
        # This was briefly reverted on a misreading of the bind==frame-0 contract — that contract governs the PRIMARY
        # (Idle/reference) clip, which defines the reference pose; a ROLE clip legitimately encodes a non-identity
        # pose against it (Law 2 is the same point from the other side: the stance belongs in a role clip, not the
        # primary). The proven M114 settles it empirically: deploy_convert's make_role writes ABSOLUTE poses with no
        # delta-rebasing, and its 'recoil' role is authored from m_home captured at deploy_end — the deployed pose.
        # Keyed at both ends so it holds flat rather than drifting.
        for _bn3, _q3 in deployed_pose.items():
            _hb = arm.pose.bones.get(_bn3)
            if _hb is None:
                continue
            _hb.rotation_mode = 'QUATERNION'
            _hb.rotation_quaternion = _q3.copy()
            _hb.keyframe_insert('rotation_quaternion', frame=0)
            _hb.keyframe_insert('rotation_quaternion', frame=recoil_lead + recoil_frames)
        try:
            _rfcs = list(_rec.fcurves)
        except AttributeError:
            _rfcs = [fc for l in _rec.layers for s in l.strips for cb in s.channelbags for fc in cb.fcurves]
        for _fc in _rfcs:
            for _kp in _fc.keyframe_points:
                _kp.interpolation = 'LINEAR'
        print("VEHICLE RECOIL clip: '%s' slides %.2f of a %.1f-unit tube (%.2f units) back over %d frame(s), "
              "returns over %d after a %d-frame lead-in, holding the deployed pose (%s) — needs Keep bone translations at bake"
              % (recoil_bone, recoil_dist, _len, _len * recoil_dist, _kick, recoil_frames - _kick, recoil_lead,
                 ", ".join(sorted(deployed_pose)) if deployed_pose else "nothing to hold"))
        # BREECH CLEARANCE — the failure this feature invites, measured here rather than left to be found in-game.
        # Sliding back down a RAISED bore drives the breech down as well as back, so a stroke that is fine on a level
        # gun buries the breech at 45°. This is exactly why real howitzers of this class use variable recoil: a
        # shorter stroke the higher they elevate. Measured at the recoil peak, in the deployed pose, against the
        # lowest static vertex on the model.
        bpy.context.view_layer.update()

        # meshes are merged per bone and named "Mesh_<bone>" by this point — bone_of still holds SOURCE part names. The tube
        # rides Barrel (Mesh_Barrel); the arm (recoil_bone) carries no mesh. This searched "Mesh_" + recoil_bone, so no rig
        # ever printed a clearance - and had one, _trun was bound only by the deploy block and the pose-bone quaternion it
        # rotated by lives in the bone's frame, not the world's (found 2026-10-18 porting e3; fixed 2026-11-07)
        # A tube part of a Gun group whose Two-sided box is checked is a mesh of its own on the same bone
        # (Mesh___two__<part>, _two_on_barrel): it slides with the tube, so it is measured with it and is not ground
        # (2026-12-03, user: "the gun should definitely be able to be 2 sided").
        _barrel_meshes = {"Mesh_Barrel"} | _two_on_barrel
        _statics = [o for o in bpy.data.objects
                    if o.type == 'MESH' and o.data.vertices and o.name not in _barrel_meshes]
        if _statics:
            _ground = min(min((o.matrix_world @ _v.co).z for _v in o.data.vertices) for o in _statics)
            _bar_objs = [o for o in bpy.data.objects if o.type == 'MESH' and o.name in _barrel_meshes]
            if _bar_objs:
                # the barrel's own lowest point, deployed (the lift about the trunnion, in world space) and slid fully back
                _trun = gun_axis[0]
                _dq = deployed_world.get("Gun")
                _lowest = None
                # Barrel is a CHILD of Gun, so its local slide is rotated by the elevation too — the recoil vector
                # has to go INSIDE the rotation, not after it. (Left outside, this measured a level-bore slide and
                # reported a near-constant clearance whatever the stroke: 9.68 at 0.10 and 8.80 at 0.30, when the
                # truth is +4.86 and -7.03.)
                for _o in _bar_objs:
                    for _v in _o.data.vertices:
                        _p = (_o.matrix_world @ _v.co) - _trun + _back
                        if _dq is not None:
                            _p.rotate(_dq)
                        _p = _p + _trun
                        if _lowest is None or _p.z < _lowest:
                            _lowest = _p.z
                _clear = _lowest - _ground
                if _clear < 0:
                    print("VEHICLE RECOIL *** WARNING: at full recoil the breech reaches Z %.2f, %.2f BELOW the "
                          "model's lowest static point (Z %.2f) — it will punch through the ground. Lower the "
                          "recoil fraction (a real gun shortens its stroke as it elevates, for this exact reason) "
                          "or lower the deploy elevation." % (_lowest, -_clear, _ground))
                else:
                    print("VEHICLE RECOIL breech clearance at full recoil: %.2f above the model's lowest static "
                          "point (Z %.2f)" % (_clear, _ground))
    if roll_geom is not None:
        _key_roll_back(recoil_lead)
    arm.animation_data.action = act        # 'Spin' stays the active action, as before
elif roll_geom is not None:
    # ROLL-BACK WITHOUT A BARREL RECOIL (a gun with no recoil system: the whole piece runs back): the Recoil clip holds
    # the carriage's travel alone, and the deployed pose through it as the barrel's clip does.
    _rec = bpy.data.actions.new("Recoil")
    arm.animation_data.action = _rec
    try:
        if getattr(_rec, "slots", None):
            arm.animation_data.action_slot = _rec.slots.new(id_type='OBJECT', name=arm.name)
    except Exception:
        pass
    for _bn3, _q3 in deployed_pose.items():
        _hb = arm.pose.bones.get(_bn3)
        if _hb is None:
            continue
        _keep3 = _hb.rotation_quaternion.copy()   # in QUATERNION since Deploy keyed it; the pose put back, as the roll's keys do
        _hb.rotation_quaternion = _q3.copy()
        _hb.keyframe_insert('rotation_quaternion', frame=0)
        _hb.keyframe_insert('rotation_quaternion', frame=recoil_lead + roll_frames + 1)
        _hb.rotation_quaternion = _keep3
    _key_roll_back(recoil_lead)
    arm.animation_data.action = act        # 'Spin' stays the active action, as before

for _oa2 in [a for a in bpy.data.actions if a.name not in ("Spin", "Deploy", "Recoil", "Furl")]:
    print("VEHICLE purged leftover source clip '%s' (only 'Spin'/'Deploy'/'Recoil'/'Furl' are authored here)" % _oa2.name)
    bpy.data.actions.remove(_oa2)
for _o2 in bpy.data.objects:
    if _o2.type != 'ARMATURE' and _o2.animation_data is not None:
        _o2.animation_data_clear()

# FIX INSIDE-OUT FACES (argv[46], opt-in, 2026-09-04): recalculate every mesh's face normals to point outward
# (Shift+N), for sources whose winding ships consistently inverted — the cheap single-sided alternative to
# double-siding a hull that is only wrong-way-out. Per connected shell, so a closed hull orients robustly; open
# sheets (sails) keep exactly one visible side — pick Double-sided instead/as well when both sides must show.
# Runs BEFORE double-sided so a doubled shell insets its back copy the right way. Weights/UVs untouched.
if fix_inside_out:
    # NOT a blind recalc (tried 2026-09-04, twice wrong): bmesh.ops.recalc_face_normals RE-SOLVES orientation for
    # every island, and "outward" is ambiguous for open sheets — it culled half the authored oar blades, and then
    # flipped the DECK invisible from above. Instead, flip ONLY the islands that are provably inside-out: those
    # whose faces consistently point at the ship's INTERIOR, judged against the radial direction from the hull's
    # length axis (the rig convention: length along X). A side plank wound inward scores ~-1 -> flipped; the deck
    # (normals up, radial up from the axis) scores ~+1 -> kept; sails and masts (normals along the axis or mixed)
    # score ~0 -> kept, the artist's winding wins every ambiguous call. Marked OAR meshes are excluded entirely
    # (authored front/back sheet pairs). Winding only: vertices, weights and UVs untouched.
    # Flip ONLY — no sheet classification. Earlier revisions tried to auto-detect sails here (boundary-edge
    # fractions, verticality scores); every heuristic broke on the next surface, and the user's verdict stands:
    # "instead of a complex algorithm, why not just mark it?" Sails are now a ROLE (marked in the Lab, always
    # double-sided, hidden at idle); this pass only reverses what is provably wound inward. Marked Sail and Oar
    # meshes keep their authored winding.
    _fall = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.polygons]
    _fxn = 0; _fxkept = 0
    for _fo in _fall:
        if any(g.name.startswith("Oar_") or g.name in ("Sail", "Flag", "Banner") for g in _fo.vertex_groups) or _fo.name.startswith("Mesh___rud__") or _fo.name.startswith("Mesh___keep__") or _fo.name.startswith("Mesh___two__"):
            continue   # (Flip-marked meshes stay IN this pool — the marked reversal below composes with this pass as an XOR)
        _fb = bmesh.new(); _fb.from_mesh(_fo.data); _fb.normal_update()
        _fb.verts.ensure_lookup_table(); _fb.faces.ensure_lookup_table()
        # The judgement axis must run INSIDE the hull belly. A bbox centre gets dragged to mast height, putting
        # the DECK below the axis — its up-normals then read "interior-facing" and it got flipped invisible
        # (field report). Y: bbox centre (banks are symmetric). Z: the 25th percentile of vertex height — inside
        # the hull mass, below the deck, unmoved by masts and sails. A surface near the axis scores ~0 and can
        # only be kept or sheet-doubled, never wrongly flipped.
        _fmn = Vector((min(v.co.x for v in _fb.verts), min(v.co.y for v in _fb.verts), min(v.co.z for v in _fb.verts)))
        _fmx = Vector((max(v.co.x for v in _fb.verts), max(v.co.y for v in _fb.verts), max(v.co.z for v in _fb.verts)))
        _fcy = 0.5 * (_fmn.y + _fmx.y)
        _fstep = max(1, len(_fb.verts) // 5000)
        _fzs = sorted(_v4.co.z for _i4, _v4 in enumerate(_fb.verts) if _i4 % _fstep == 0)
        _fcz = _fzs[len(_fzs) // 4]
        _seenf = set()
        for _f0 in _fb.faces:
            if _f0.index in _seenf:
                continue
            _stackf = [_f0]; _seenf.add(_f0.index); _ifaces = []
            _dsum = 0.0; _dn = 0
            while _stackf:
                _fc = _stackf.pop(); _ifaces.append(_fc)
                _ctr2 = _fc.calc_center_median()
                _rad = Vector((0.0, _ctr2.y - _fcy, _ctr2.z - _fcz))     # radial from the hull's length axis
                if _rad.length > 1e-6:
                    _dsum += _fc.normal.dot(_rad.normalized()); _dn += 1
                for _e2 in _fc.edges:
                    for _lf in _e2.link_faces:
                        if _lf.index not in _seenf:
                            _seenf.add(_lf.index); _stackf.append(_lf)
            if _dn > 0 and (_dsum / _dn) < -0.25:                        # provably inward -> reverse (cheap)
                bmesh.ops.reverse_faces(_fb, faces=_ifaces); _fxn += 1
            else:
                _fxkept += 1
        _fb.to_mesh(_fo.data); _fb.free()
    print("VEHICLE inside-out fix: %d island(s) reversed (interior-facing), %d kept as authored; Sail/Oar meshes untouched"
          % (_fxn, _fxkept))

# FLIP-marked parts: one UNCONDITIONAL winding reversal, AFTER the inside-out fix so the two compose as an
# XOR (user design 2026-09-08, the Triconter deck/aft-underside: "a part that flips due to inside-out would
# not flip if it's also marked Flip"). Runs whether or not the fix is on — with it off, the mark alone
# corrects a part authored inside-out. Winding only: vertices, weights and UVs untouched.
_flip_done = 0
for _fo9 in bpy.context.scene.objects:
    if _fo9.type == 'MESH' and _fo9.name.startswith("Mesh___flip__") and _fo9.data.polygons:
        _fb9 = bmesh.new(); _fb9.from_mesh(_fo9.data)
        _fb9.faces.ensure_lookup_table()
        bmesh.ops.reverse_faces(_fb9, faces=list(_fb9.faces))
        _fb9.to_mesh(_fo9.data); _fb9.free()
        _flip_done += 1
if _flip_done:
    print("VEHICLE FLIP applied: %d part(s) winding reversed once%s" % (_flip_done, " (on top of the inside-out fix — cancelling where it flipped)" if fix_inside_out else ""))

# DOUBLE-SIDED (argv[41], opt-in, 2026-09-03): the game culls backfaces, so single-sided / CAD source faces (thin
# spokes, flat plates) render see-through in-game. Append a REVERSED copy of every face here, at the SOURCE, so the
# exported Spin GLB is genuinely double-sided and every downstream stage (the animated bake, both previews) treats
# it as ordinary geometry — no runtime doubling, no vertex-count mismatch. bmesh.ops.duplicate copies the deform
# layer, so each duplicated vertex keeps its bone weights (no vert falls to bone 0 -> the skeleton bake still
# validates). The back shell is nudged INWARD along the normal by a small fraction of the model size, so front and
# back faces are NOT coincident — coincident faces make the game's alpha-to-coverage shader read ~50% transparent.
# Marked SAIL, FLAG and RUDDER meshes are ALWAYS double-sided — the role says so, no guessing. (Sail and Rudder: unless
# the role's doubling is switched off, saildouble=off / rudderdouble=off, 2026-12-18 - then NEITHER path below doubles
# that mesh: _role_doubled.)
# Marked OAR meshes are NEVER doubled — not even under the global switch (review find 2026-09-05: the global
# path used to include them): the Khalandian's blades ship as authored front/back sheet pairs, already
# two-sided, and doubling them z-shimmered four near-coincident layers. The role's nature decides, both ways.
# TWO-SIDED parts (2026-11-14): per FACE, by whether its BACK can be seen. From sample points on the face (the centre and
# 60 % toward each corner), rays leave the back side in a fixed set of directions against the WHOLE model:
#   a ray that hits nothing        -> the back is seen from outside
#   no ray escapes, but the air    -> the back is seen from a pocket open to the outside (a cockpit's inner wall, seen only
#   beside the face sees the sky      through a slot no fixed direction lines up with): the midpoint of the LONGEST back ray
#                                     casts the same directions, and one escaping is enough
# A face whose back is seen gets a reversed copy ON ITS OWN POSITIONS - an authored twin, as game rips ship them. Nothing
# is ever reversed in place and the copy is not inset. Both were measured on the U-boat's conning tower (a see-through
# census of 506,759 rays): reversing a face whose front the sampling missed opened new holes (297 rays), and a copy inset
# by the doubling's 0.15 % of the model stuck out at edges and folds (1,241 rays, 3,270 with the pocket test); coincident
# copies and no reversal left 8 rays, the source 4,529. A face that already has a twin (another face on exactly its
# vertices, wound the other way) is left alone; a plain duplicate (same winding) is judged like any face. Runs BEFORE
# the doubling below, so the model it measures against holds no copies. Decided on the rest geometry.
def _two_sided_dirs(n):
    _out = []
    for _k in range(n):                                     # a Fibonacci sphere: fixed, even, no randomness
        _z = 1.0 - 2.0 * (_k + 0.5) / n
        _r = math.sqrt(max(0.0, 1.0 - _z * _z)); _ph = _k * math.pi * (3.0 - math.sqrt(5.0))
        _out.append(Vector((_r * math.cos(_ph), _r * math.sin(_ph), _z)))
    return _out

def _two_sided_newell(pw):
    _n = Vector((0.0, 0.0, 0.0))
    for _i in range(len(pw)):
        _a = pw[_i]; _b = pw[(_i + 1) % len(pw)]
        _n += Vector(((_a.y - _b.y) * (_a.z + _b.z), (_a.z - _b.z) * (_a.x + _b.x), (_a.x - _b.x) * (_a.y + _b.y)))
    return _n

def _two_sided_origin(bvh, sample, direction, epsilon, owners, own):
    # The initial bias may span a small closed solid in a much larger model. Walk it back until the
    # segment from the face crosses no other surface; a backward ray must meet this face first.
    step = epsilon
    while True:
        origin = sample + direction * step
        if origin == sample:
            return sample
        hit = bvh.ray_cast(origin, -direction, step * 1.01)
        if hit[0] is None or owners[hit[2]] == own:
            return origin
        step = max(0.0, min(step * 0.25, (step - hit[3]) * 0.25))

def _two_sided_pass(targets, everything):
    from mathutils.bvhtree import BVHTree
    _vs = []; _ts = []; _owners = []; _twin = {}
    for _o in everything:
        _m = _o.data; _m.calc_loop_triangles(); _base = len(_vs); _mw = _o.matrix_world
        _vs.extend(_mw @ _v.co for _v in _m.vertices)
        _ts.extend(tuple(_base + _i for _i in _lt.vertices) for _lt in _m.loop_triangles)
        _owners.extend((_o, _lt.polygon_index) for _lt in _m.loop_triangles)
        for _p in _m.polygons:
            _pw = [_vs[_base + _i] for _i in _p.vertices]
            _twin.setdefault(frozenset(tuple(_q) for _q in _pw), []).append(_two_sided_newell(_pw))
    _bvh = BVHTree.FromPolygons(_vs, _ts)
    _dim = max((max(_p[_i] for _p in _vs) - min(_p[_i] for _p in _vs)) for _i in range(3)) if _vs else 1.0
    _eps = max(1e-7, _dim * 1e-5)
    _dirs = _two_sided_dirs(64)
    for _o in targets:
        _m = _o.data; _mw = _o.matrix_world
        _both = []; _twinned = 0
        for _p in _m.polygons:
            _pw = [_mw @ _m.vertices[_i].co for _i in _p.vertices]
            _n = _two_sided_newell(_pw)                           # in world space
            if _n.length < 1e-20:
                continue                                          # a degenerate face has no side
            if any(_n2.dot(_n) < 0.0 for _n2 in _twin.get(frozenset(tuple(_q) for _q in _pw), ())):
                _twinned += 1; continue
            _n.normalize()
            _c = sum(_pw, Vector((0.0, 0.0, 0.0))) / len(_pw)
            _back = False
            for _s in [_c] + [_c + (_q - _c) * 0.6 for _q in _pw]:
                _far = 0.0; _mid = None
                for _d in _dirs:
                    if _d.dot(_n) > -1e-3:
                        continue                                  # the back side's directions only
                    _org = _two_sided_origin(_bvh, _s, _d, _eps, _owners, (_o, _p.index))
                    _hit = _bvh.ray_cast(_org, _d)
                    if _hit[0] is None:
                        _back = True; break
                    if _hit[3] > _far:
                        _far = _hit[3]; _mid = _org + _d * (_far * 0.5)
                if not _back and _mid is not None and any(_bvh.ray_cast(_mid, _d2)[0] is None for _d2 in _dirs):
                    _back = True
                if _back:
                    break
            if _back:
                _both.append(_p.index)
        _v0 = len(_m.vertices); _nf = len(_m.polygons)
        if _both:
            _twb = bmesh.new(); _twb.from_mesh(_m); _twb.faces.ensure_lookup_table()
            _ret = bmesh.ops.duplicate(_twb, geom=[_twb.faces[_i] for _i in _both])
            bmesh.ops.reverse_faces(_twb, faces=[_g for _g in _ret['geom'] if isinstance(_g, bmesh.types.BMFace)])
            _twb.to_mesh(_m); _twb.free()
        print("VEHICLE two-sided '%s': %d face(s) doubled (the back shows), %d left; %d authored twin(s) kept; %d -> %d verts"
              % (_o.name, len(_both), _nf - len(_both), _twinned, _v0, len(_m.vertices)))

# TURRET FLOOR (2026-12-03, user: "regarding turret, I think they should always be closed if it's detected they are open
# on the underside so you won't see the deck"). A turret ripped as a shell has no floor: through its gun ports the game
# shows the deck under it. With the Turret group's 2-sided box checked (and only then: user 2026-12-04, "the turret
# floor should only be applied when the option 2 walled is enabled"), every two-sided mesh on the Turret bone is searched, shell by shell (faces joined through vertices on
# one position), for an OPEN UNDERSIDE: a closed ring of edges that have one face each, lying in the bottom tenth of the
# shell's height and spanning at least a quarter of the shell's footprint box, on a shell that is no flat plate (its
# height squared at least a hundredth of that box). Such a shell gets a FLOOR - not at the ring: a turret's rim is
# usually sunk into the deck (the Barbaros: 0.1 to 0.2 units under the planks), and a floor there lies under the deck
# the user wants gone. The floor is a CUT through the wall, level, AT the lowest point of the shell's lowest other
# opening - the sill of its gun ports, which on a turret with a ring around its foot is the ring's top (user, after the
# first floor lay 2 % under the sill: "the floor should be raised to the level of the turret ring, that way it should
# cover the full surface") - or a tenth of the height above the ring when there is no other opening. Openings smaller
# than 5 % of the height are cracks and do not count; neither does an opening whose lowest point lies in the shell's
# UPPER HALF - an open top, a hatch in the roof: a floor at its sill is a lid on the turret (a gun tub got one on its
# top rim, a roof with a hatch one in the roof's own plane). A corner AT the level counts as above it, so the cut runs along
# the sill and under the opening, never through it: the camera, which looks down through a port, meets the floor flush
# with the sill, before the deck or the inside of the far wall. The cut must be ONE closed outline the ear clipping can
# cut up (one that crosses itself leaves it without an ear to start from). At the sill it may not be, so up to three
# levels are tried, from the sill down to a tenth above the ring, and the first good cut is the floor; with none the
# shell is left.
# The outline is cut into triangles by ear clipping (_turret_floor_ears: any outline, a horseshoe too), on vertices of
# its own, wound to face UP. The floor is ONE colour: the wall face under the outline's first point gives the material,
# the middle of its UVs is every corner's UV, and its corner there gives the corner colours and the vertices' data; the
# wall's file normals are not taken (the floor is flat). No switch of its own beside the box: a turret closed underneath has no such ring and is left. Runs BEFORE the Two-sided
# pass, which then meets the floor instead of looking up into the shell from below, and after the inside-out fix, which
# would judge the floor - an island of its own facing inward - by the hull's rule. Decided on exact positions, in
# doubles; a cut's point is computed once per edge, from its lower-numbered position.
def _turret_floor_edges_meet(px, py):
    """Test non-neighbouring edges for a crossing, a self-touch or a collinear overlap."""
    n = len(px)
    edges = []
    for a in range(n):
        b = (a + 1) % n
        edges.append((min(px[a], px[b]), max(px[a], px[b]), min(py[a], py[b]), max(py[a], py[b]), a, b))
    edges.sort(key=lambda edge: edge[0])

    def side(a, b, c):
        return (px[b] - px[a]) * (py[c] - py[a]) - (px[c] - px[a]) * (py[b] - py[a])

    def same_side(a, b):
        return (a > 0 and b > 0) or (a < 0 and b < 0)

    for i, (_, max_x, min_y, max_y, a, b) in enumerate(edges):
        for j in range(i + 1, n):
            other_min_x, _, other_min_y, other_max_y, c, d = edges[j]
            if other_min_x > max_x:
                break
            if b == c or a == d or max_y < other_min_y or other_max_y < min_y:
                continue
            if not same_side(side(a, b, c), side(a, b, d)) and not same_side(side(c, d, a), side(c, d, b)):
                return True
    return False


def _turret_floor_ears(px, py):
    """Triangulate a simple counter-clockwise outline, or return None.
    An ear turns left and contains no other point in or on its triangle."""
    if len(px) < 3 or _turret_floor_edges_meet(px, py):
        return None
    _V = list(range(len(px))); _tris = []
    while len(_V) > 3:
        _m = len(_V); _cut = -1; _flat = -1
        for _i in range(_m):
            _a = _V[(_i + _m - 1) % _m]; _b = _V[_i]; _c = _V[(_i + 1) % _m]
            _cr = (px[_b] - px[_a]) * (py[_c] - py[_a]) - (px[_c] - px[_a]) * (py[_b] - py[_a])
            if _cr == 0.0:
                if _flat < 0: _flat = _i
                continue
            if _cr < 0.0:
                continue
            _ok = True
            for _j in range(_m):
                _p = _V[_j]
                if _p == _a or _p == _b or _p == _c:
                    continue
                if ((px[_b] - px[_a]) * (py[_p] - py[_a]) - (px[_p] - px[_a]) * (py[_b] - py[_a]) >= 0.0 and
                        (px[_c] - px[_b]) * (py[_p] - py[_b]) - (px[_p] - px[_b]) * (py[_c] - py[_b]) >= 0.0 and
                        (px[_a] - px[_c]) * (py[_p] - py[_c]) - (px[_p] - px[_c]) * (py[_a] - py[_c]) >= 0.0):
                    _ok = False; break
            if _ok:
                _cut = _i; break
        if _cut >= 0:
            _tris.append((_V[(_cut + _m - 1) % _m], _V[_cut], _V[(_cut + 1) % _m])); del _V[_cut]
        elif _flat >= 0:
            del _V[_flat]
        else:
            return None
    _a, _b, _c = _V
    _cr = (px[_b] - px[_a]) * (py[_c] - py[_a]) - (px[_c] - px[_a]) * (py[_b] - py[_a])
    if _cr < 0.0:
        return None
    if _cr > 0.0:
        _tris.append((_a, _b, _c))
    return _tris if _tris else None

def _turret_floor(o):
    _m = o.data; _mw = o.matrix_world
    _bm = bmesh.new(); _bm.from_mesh(_m); _bm.verts.index_update()
    _key = {}; _kof = []; _wk = []; _lk = []
    for _v in _bm.verts:
        _c = _v.co; _k = (_c.x, _c.y, _c.z)
        if _k not in _key:
            _key[_k] = len(_key); _w = _mw @ _c; _wk.append((_w.x, _w.y, _w.z)); _lk.append(_k)
        _kof.append(_key[_k])
    _par = list(range(len(_key)))
    def _find(_x):
        while _par[_x] != _x:
            _par[_x] = _par[_par[_x]]; _x = _par[_x]
        return _x
    _uses = {}
    for _f in _bm.faces:
        _r0 = _find(_kof[_f.loops[0].vert.index])
        for _l in _f.loops:
            _a = _kof[_l.vert.index]; _b = _kof[_l.link_loop_next.vert.index]
            _ra = _find(_a)
            if _ra != _r0:
                _par[_ra] = _r0
            if _a != _b:
                _e = (_a, _b) if _a < _b else (_b, _a)
                _uses[_e] = _uses.get(_e, 0) + 1
    _bound = []; _out = {}
    for _f in _bm.faces:
        for _l in _f.loops:
            _a = _kof[_l.vert.index]; _b = _kof[_l.link_loop_next.vert.index]
            if _a != _b and _uses[(_a, _b) if _a < _b else (_b, _a)] == 1:
                _out.setdefault(_a, []).append(len(_bound)); _bound.append((_a, _b))
    _box = {}                                               # per shell: the world box of its positions
    for _k in range(len(_wk)):
        _r = _find(_k); _w = _wk[_k]; _bx = _box.get(_r)
        if _bx is None:
            _box[_r] = [_w[0], _w[0], _w[1], _w[1], _w[2], _w[2]]
        else:
            if _w[0] < _bx[0]: _bx[0] = _w[0]
            if _w[0] > _bx[1]: _bx[1] = _w[0]
            if _w[1] < _bx[2]: _bx[2] = _w[1]
            if _w[1] > _bx[3]: _bx[3] = _w[1]
            if _w[2] < _bx[4]: _bx[4] = _w[2]
            if _w[2] > _bx[5]: _bx[5] = _w[2]
    # Walk the one-face edges. Only closed rings can supply an underside or a port.
    _used = [False] * len(_bound); _rings = []; _rings_by_shell = {}; _walks = 0
    for _i0 in range(len(_bound)):
        if _used[_i0]:
            continue
        _chain = []; _i = _i0; _ok = True
        while True:
            if _used[_i]:
                _ok = False; break                          # ran into an earlier walk: no simple ring
            _used[_i] = True; _chain.append(_i)
            _nx = _out.get(_bound[_i][1], ())
            if len(_nx) != 1:
                _ok = False; break                          # the boundary forks or ends here
            _i = _nx[0]
            if _i == _i0:
                break
        _walks += 1
        if not _ok or len(_chain) < 3:
            continue
        _root = _find(_bound[_chain[0]][0])
        _rings.append((_chain, _root))
        _rings_by_shell.setdefault(_root, []).append(_chain)
    _floors = []; _at = []; _found = 0; _done = set(); _shell = None
    for _chain, _root in _rings:
        if _root in _done:
            continue
        _bx = _box[_root]
        _h = _bx[5] - _bx[4]; _foot = (_bx[1] - _bx[0]) * (_bx[3] - _bx[2])
        if not (_h > 0.0 and _h * _h >= 0.01 * _foot):
            continue                                        # a flat plate has an outline, not an underside
        _n = len(_chain); _top = _wk[_bound[_chain[0]][0]][2]; _a2 = 0.0
        for _q in range(_n):
            _p = _wk[_bound[_chain[_q]][0]]; _pn = _wk[_bound[_chain[(_q + 1) % _n]][0]]
            if _p[2] > _top: _top = _p[2]
            _a2 += _p[0] * _pn[1] - _pn[0] * _p[1]
        if _top > _bx[4] + 0.1 * _h:
            continue                                        # not at the bottom: a port, a hatch
        if abs(_a2) < 0.5 * _foot or _a2 == 0.0:
            continue                                        # under a quarter of the footprint box (the ring's area is |a2| / 2)
        _found += 1; _done.add(_root)
        # the floor's height: under the lowest other opening of this shell that is no crack
        _zp = None
        for _other in _rings_by_shell[_root]:
            if _other is _chain:
                continue
            _p = _wk[_bound[_other[0]][0]]; _lo = [_p[0], _p[1], _p[2]]; _hi = [_p[0], _p[1], _p[2]]
            for _q in _other:
                _p = _wk[_bound[_q][0]]
                for _ax in range(3):
                    if _p[_ax] < _lo[_ax]: _lo[_ax] = _p[_ax]
                    if _p[_ax] > _hi[_ax]: _hi[_ax] = _p[_ax]
            if max(_hi[0] - _lo[0], _hi[1] - _lo[1], _hi[2] - _lo[2]) < 0.05 * _h:
                continue                                    # a crack
            if _lo[2] > _bx[4] + 0.5 * _h:
                continue                                    # in the upper half: an open top or a hatch, no port - a floor at its sill is a lid
            if _zp is None or _lo[2] < _zp:
                _zp = _lo[2]
        _zlo = _top + 0.1 * _h
        if _zp is None:
            _levels = [_zlo]
        else:
            _levels = [_zp, 0.5 * (_zp + _zlo), _zlo] if _zp > _zlo else [_zp]
        if _shell is None:                                  # per shell its faces, in the mesh's order: made at the first open underside
            _shell = {}
            for _f in _bm.faces:
                _shell.setdefault(_find(_kof[_f.loops[0].vert.index]), []).append(_f)
        for _zf in _levels:                                 # (a level at the ring itself - another opening reaching down to it - cuts no wall: no floor)
            # the cut: every face of the shell with corners on both sides of the level gives one piece, from the edge
            # that climbs through it (below -> not below) to the edge that comes back down
            _segs = {}; _order = []; _bad = False
            for _f in _shell[_root]:
                _lu = None; _ld = None; _cross = 0
                for _l in _f.loops:
                    _ba = _wk[_kof[_l.vert.index]][2] < _zf; _bb = _wk[_kof[_l.link_loop_next.vert.index]][2] < _zf
                    if _ba != _bb:
                        _cross += 1
                        if _ba: _lu = _l
                        else: _ld = _l
                if _cross == 0:
                    continue
                if _cross != 2 or _lu is None or _ld is None:
                    _bad = True; break
                _a = _kof[_lu.vert.index]; _b = _kof[_lu.link_loop_next.vert.index]; _ku = (_a, _b) if _a < _b else (_b, _a)
                _a = _kof[_ld.vert.index]; _b = _kof[_ld.link_loop_next.vert.index]; _kd = (_a, _b) if _a < _b else (_b, _a)
                if _ku in _segs:
                    _bad = True; break                      # two faces climb through one edge: not one skin
                _segs[_ku] = (_lu, _kd); _order.append(_ku)
            if _bad or len(_order) < 3:
                continue
            _loop = []; _k = _order[0]
            while True:
                _s = _segs.get(_k)
                if _s is None or len(_loop) >= len(_order):
                    _bad = True; break
                _loop.append(_k); _k = _s[1]
                if _k == _order[0]:
                    break
            if _bad or len(_loop) != len(_order):
                continue                                    # the cut is not one closed outline
            # the outline's points, each once (a cut through a vertex gives the same point on every edge into it)
            _px = []; _py = []; _lp = []; _src = []
            for _k in _loop:
                # an end of the edge AT the level is the point itself (a + (b - a) * 1 need not come to b, and the edges
                # into one corner must give one point); else the point between its ends
                _e = _k[1] if _wk[_k[1]][2] == _zf else _k[0] if _wk[_k[0]][2] == _zf else -1
                if _e >= 0:
                    _x = _wk[_e][0]; _y = _wk[_e][1]; _l3 = _lk[_e]
                else:
                    _za = _wk[_k[0]][2]; _t = (_zf - _za) / (_wk[_k[1]][2] - _za)
                    _x = _wk[_k[0]][0] + (_wk[_k[1]][0] - _wk[_k[0]][0]) * _t; _y = _wk[_k[0]][1] + (_wk[_k[1]][1] - _wk[_k[0]][1]) * _t
                    _l3 = (_lk[_k[0]][0] + (_lk[_k[1]][0] - _lk[_k[0]][0]) * _t, _lk[_k[0]][1] + (_lk[_k[1]][1] - _lk[_k[0]][1]) * _t,
                           _lk[_k[0]][2] + (_lk[_k[1]][2] - _lk[_k[0]][2]) * _t)
                if _px and _px[-1] == _x and _py[-1] == _y:
                    continue
                _px.append(_x); _py.append(_y); _src.append(_segs[_k][0]); _lp.append(_l3)
            if len(_px) > 1 and _px[-1] == _px[0] and _py[-1] == _py[0]:
                _px.pop(); _py.pop(); _lp.pop(); _src.pop()
            _n = len(_px)
            if _n < 3:
                continue
            _a2 = 0.0
            for _q in range(_n):
                _a2 += _px[_q] * _py[(_q + 1) % _n] - _px[(_q + 1) % _n] * _py[_q]
            if _a2 == 0.0:
                continue
            if _a2 < 0.0:                                   # clockwise seen from above: turned, so the triangles face up
                _px.reverse(); _py.reverse(); _lp.reverse(); _src.reverse()
            # a point on the straight line between its neighbours adds only a sliver (the diagonal of a flat wall panel
            # gives one on every panel): out, when the sine of its turn is under a millionth and it does not fold back
            _q = 0
            while len(_px) > 3 and _q < len(_px):
                _m2 = len(_px); _a = (_q + _m2 - 1) % _m2; _c = (_q + 1) % _m2
                _ux = _px[_q] - _px[_a]; _uy = _py[_q] - _py[_a]; _vx = _px[_c] - _px[_q]; _vy = _py[_c] - _py[_q]
                _cr = _ux * _vy - _uy * _vx
                if _cr * _cr <= 1e-12 * (_ux * _ux + _uy * _uy) * (_vx * _vx + _vy * _vy) and _ux * _vx + _uy * _vy > 0.0:
                    del _px[_q]; del _py[_q]; del _lp[_q]; del _src[_q]
                    if _q > 0:
                        _q -= 1                             # its predecessor may be straight now
                else:
                    _q += 1
            _tris = _turret_floor_ears(_px, _py)
            if _tris is None:
                continue
            _floors.append((_tris, _lp, _src)); _at.append(int(100.0 * (_zf - _bx[4]) / _h))
            break
    _v0 = len(_bm.verts); _nf = 0
    _uvl = list(_bm.loops.layers.uv); _cll = list(_bm.loops.layers.color) + list(_bm.loops.layers.float_color)
    for _tris, _lp, _src in _floors:
        # ONE colour for the whole floor: the wall face under the outline's first point gives the material, the middle of
        # its UVs every corner's UV, its corner there the corner colours and its vertex every vertex's data (weights,
        # point colours). (A corner's own wall UV on each floor corner stretched the floor's triangles across the atlas,
        # from island to island: a Barbaros floor spanned 0.24 of its texture's area, grey there by luck.) The file's
        # normals are NOT taken: the floor is flat and faces up.
        _one = _src[0]; _wf = _one.face; _mid = []
        _nv = [_bm.verts.new(_lp[_q], _one.vert) for _q in range(len(_lp))]
        for _ly in _uvl:
            _su = 0.0; _sv = 0.0
            for _l in _wf.loops:
                _su += _l[_ly].uv.x; _sv += _l[_ly].uv.y
            _mid.append((_su / len(_wf.loops), _sv / len(_wf.loops)))
        for _a, _b, _c in _tris:
            _nfc = _bm.faces.new((_nv[_a], _nv[_b], _nv[_c]), _wf)
            for _nl in _nfc.loops:
                for _ly, _uvm in zip(_uvl, _mid):
                    _nl[_ly].uv = _uvm
                for _ly in _cll:
                    _nl[_ly] = _one[_ly]
            _nf += 1
    _v1 = len(_bm.verts)
    if _floors:
        _bm.to_mesh(_m)
    _bm.free()
    print("VEHICLE turret floor '%s': %d of %d open underside(s) closed with %d face(s)%s; %d open ring(s); %d -> %d verts"
          % (o.name, len(_floors), _found, _nf, (" at %s%% of the shell's height" % ", ".join(str(_x) for _x in _at)) if _at else "", _walks, _v0, _v1))

for _tfo in [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.polygons and o.name in _on_turret]:
    _turret_floor(_tfo)
_dall = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.polygons]
_two_targets = [o for o in _dall if o.name.startswith("Mesh___two__")]
if _two_targets:
    _two_sided_pass(_two_targets, _dall)
def _mesh_role_doubled(o, sail, rudder):
    return _role_doubled(o.name, [g.name for g in o.vertex_groups], sail, rudder, o.name in _flag_meshes)
# a canvas or a rudder whose role's doubling is switched off: its role would double it, the tags say no - left by BOTH paths
_dsingle = set(o.name for o in _dall if _mesh_role_doubled(o, True, True) and not _mesh_role_doubled(o, sail_double, rudder_double))
if _dsingle:
    print("VEHICLE not doubled: %d mesh(es) skipped - the role's doubling is switched off (%s)"
          % (len(_dsingle), ", ".join(_t for _t, _on in (("saildouble=off", sail_double), ("rudderdouble=off", rudder_double)) if not _on)))
_dtargets = ([o for o in _dall if not any(g.name.startswith("Oar_") for g in o.vertex_groups) and not o.name.startswith("Mesh___keep__") and not o.name.startswith("Mesh___two__") and o.name not in _dsingle]
             if double_sided else
             [o for o in _dall
              if _mesh_role_doubled(o, sail_double, rudder_double)])   # rigging rides the Sail BONE but stays SINGLE-sided (2026-09-08) — the vgroup test alone would double it with the canvas
if _dtargets:
    # The inset is a fraction of the WHOLE model, not each part. A per-mesh dimension would give a tiny single-sided
    # part (a bolt, an antenna) a tiny inset that can fall below depth precision -> that part reads transparent again.
    # So take one world-space extent across every mesh, derive one world-space offset, and convert it into each
    # mesh's own local units (verts and normals are local) so a scaled part still gets the same visible inset.
    _wpts = [_dso.matrix_world @ Vector(_c) for _dso in _dall for _c in _dso.bound_box]
    _wdim = max((max(p[i] for p in _wpts) - min(p[i] for p in _wpts)) for i in range(3)) if _wpts else 1.0
    _woff = max(1e-5, _wdim * 0.0015)
    _dsn = 0
    for _dso in _dtargets:
        _dm = _dso.data
        _ws = _dso.matrix_world.to_scale()
        _wsavg = (abs(_ws.x) + abs(_ws.y) + abs(_ws.z)) / 3.0
        _doff = _woff / _wsavg if _wsavg > 1e-9 else _woff   # world offset -> this mesh's local units
        _db = bmesh.new(); _db.from_mesh(_dm); _db.normal_update()
        _dsrc = list(_db.faces)
        _dret = bmesh.ops.duplicate(_db, geom=_dsrc)
        _dverts = [g for g in _dret['geom'] if isinstance(g, bmesh.types.BMVert)]
        _dfaces = [g for g in _dret['geom'] if isinstance(g, bmesh.types.BMFace)]
        for _v in _dverts:
            _v.co = _v.co - _v.normal * _doff
        bmesh.ops.reverse_faces(_db, faces=_dfaces)
        _v0 = len(_dm.vertices)
        _db.to_mesh(_dm); _db.free()
        _dsn += 1
        print("VEHICLE double-sided '%s': %d -> %d verts (back shell inset %.4f local)" % (_dso.name, _v0, len(_dm.vertices), _doff))
    print("VEHICLE double-sided: %d mesh(es) made two-sided at the source (whole-model inset %.4f world)" % (_dsn, _woff))

# EXPORT TOTALS (2026-09-05, user request: "where can I see the vertices difference between raw and generated?"):
# one honest line with what actually ships. Compare TRIANGLES against the raw source, not vertices — the per-bone
# join and the export split verts at normal/UV seams (storage bookkeeping), so the vert count can rise even after
# a decimation that removed a fifth of the triangles.
_xt_v = 0; _xt_t = 0; _xt_m = 0
for _xo in bpy.context.scene.objects:
    if _xo.type != 'MESH' or not _xo.data.vertices:
        continue
    _xo.data.calc_loop_triangles()
    _xt_v += len(_xo.data.vertices); _xt_t += len(_xo.data.loop_triangles); _xt_m += 1
print("VEHICLE export totals: %d verts, %d tris across %d mesh(es)" % (_xt_v, _xt_t, _xt_m))
_export_bones = _bone_wall_check(arm)   # every rig, not only the tread path that prints the armature line
if tread_links and _export_bones > _BONE_BUDGET:
    # A track without a measurable pitch can retain its legacy carriers. Check the
    # finished rig too, before either output is written, rather than exporting spikes.
    _error = "rigid links exceed the %d-bone budget (%d bones); mark fewer separate animated parts." % (_BONE_BUDGET, _export_bones)
    print("VEHICLE ERROR: " + _error)
    raise RuntimeError(_error)
_lap("join + clips")
bpy.ops.export_scene.gltf(filepath=out_glb, export_animations=True)
if preview_fbx:
    bpy.ops.export_scene.fbx(filepath=preview_fbx, add_leaf_bones=False, bake_anim=True, **_embed_previews)
# The export totals ride INSIDE the DONE line (user request 2026-09-05: the Lab's status box surfaces only this
# one line, so a separate totals print never reached the eye that asked for it).
_lap("export (glb + preview fbx)")
print("VEHICLE RIG DONE: %d wheel part(s) clustered into %d wheel(s) %s, %d turret part(s) on one Turret bone, %d gun part(s) on one Gun bone%s, %d track loop(s) on own static bones, Spin 0..%d %.0f deg%s, exported %d verts / %d tris -> %s"
      % (len(wheel_names), len(clusters), {b: wheel_axes[b] for b in cluster_bones}, len(turret_names),
         len(gun_names), " (child of Turret)" if (gun_names and turret_names) else "", len(track_names), _clip_frames, degrees,
         (", wave rock %.1f deg x%d fitted cycle(s)" % (rock_deg, _rock_repeats)) if rock_on else "", _xt_v, _xt_t, out_glb))
