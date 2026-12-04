"""Run the production script on the Two-sided fixture and hold the export pass to its contract.

The fixture's Tower is ONE mesh of five pieces, left to right along x (vehiclerig_fixtures.py two_sided_fixtures):
  a closed cube wound outward      -> every face left (its backs see only the cube's own inside)
  a closed cube wound inside-out   -> every face doubled (its backs face the open air)
  one free-standing sheet          -> doubled
  an authored pair on one quad     -> kept as authored
  a sheet under a cover in a well  -> doubled, and ONLY by the open-pocket test: no straight line from its back leaves the well
A copy lies on its original's own positions, wound the other way; nothing is reversed in place.

The same Tower as a part of a GROUP whose Two-sided box is checked (2026-12-03: fx_two_sided_group, a Structure part;
fx_two_sided_turret, a Turret part) must come out face for face as above, and keep its role: named in its group's own
names file, skinned whole to its role's bone (the copies too). fx_two_sided_reduce is a free-standing sheet of 81
vertices in a checked Structure group at dial 50: the tier cuts it first, the pass doubles every face the cut left.
fx_two_sided_fix is the Structure Tower with Fix inside-out faces and Double-sided both on: neither may touch a two-sided
mesh (the fix would reverse the inside-out cube, the doubling would copy every face), and both must run on the rest.
fx_two_sided_many holds four two-sided meshes at once: that Tower, a Railing sheet at dial 50 (a soup tier), a Default
sheet at dial 0 (named in the twosided= file alone: 25 vertices, 32 faces, all doubled) and a Turret dome at dial -100
(the ADD pass first), each on its role's bone.
fx_two_sided_gun is a hollow tube in a checked GUN group under recoil (2026-12-03, user: "the gun should definitely be
able to be 2 sided, but only on the inside of the barrel which is visible from outside"): one wall wound outward, open at
the muzzle, closed at the breech. The bore faces near the muzzle show their back through the muzzle and are doubled; the
deep bore and the breech cap are left; no outside face is touched; the tube stays whole on the Barrel bone, and the breech
clearance reads what it reads without the box. fx_two_sided_secondaries is a sheet in a checked SECONDARIES group (role
28) at dial 50: the group's own tier cuts it, the pass doubles what is left.
fx_turret_floor (2026-12-03, user: "regarding turret, I think they should always be closed if it's detected they are
open on the underside so you won't see the deck") is seventeen Turret parts under the Turret group's 2-sided box, each a
two-sided mesh of its own, one for each thing the floor's rule decides (vehiclerig_fixtures.py lists them); the last,
the Battery, is one part of two shells with a floor each. The floor
comes with that box (user 2026-12-04: "the turret floor should only be applied when the option 2 walled is enabled ...
the 2 sided checkbox, otherwise it would not make sense"): fx_turret_floor_off is the same model with the box off, and
none of its parts gets one. With the box, eleven get a floor (the Battery two) - a level cut through their wall, facing
up, in their own wall's material, ONE UV on every corner (the middle of a wall face the cut runs through) and none of
the wall's file normals - and six are left as they are.
The expectations below come from that input and the role's contract, not from the script's output."""
import bpy
import contextlib
import io
import math
import os
import re
import sys
import traceback

script, jobs, work = sys.argv[sys.argv.index("--") + 1:]
source = open(script, encoding="utf-8").read()
expected = {"fx_two_sided", "fx_two_sided_small", "fx_two_sided_thin", "fx_two_sided_group", "fx_two_sided_turret", "fx_two_sided_reduce",
            "fx_two_sided_fix", "fx_two_sided_many", "fx_two_sided_artifact", "fx_two_sided_gun", "fx_two_sided_secondaries", "fx_turret_floor", "fx_turret_floor_off"}
FLOOR_LINE = r"VEHICLE turret floor '%s': (\d+) of (\d+) open underside\(s\) closed with (\d+) face\(s\)(?: at ([\d, ]+)%% of the shell's height)?; (\d+) open ring\(s\); (\d+) -> (\d+) verts"
# fx_turret_floor's shapes, 4 apart along x in this order: (name, the faces the input holds, its floor or None). A floor
# is (triangles, outline points, the level's height above the shell's foot, the outline's area, the shell's height).
#   wall faces = 2 per panel; a closed end = one fan of n; the floor of an outline of n points = n - 2 triangles
FLOOR_SHAPES = [("Dome", 3 * 24 - 4 + 12, (10, 12, 0.4, 3.0, 1.2)),                           # at the sill of the ports, 0.4
                ("Inside", 3 * 24 + 12, (10, 12, 0.1 * 1.2, 3.0, 1.2)),                       # no other opening: a tenth up
                ("Cup", 2 * 24 + 12, None), ("Plate", 24 + 12, None),
                ("Horseshoe", 16 + 8, (6, 8, 0.1 * 1.0, 7.0, 1.0)),                           # the U: 9 - 2 square units
                ("Drain", 2 * 24 + 12, None), ("Box", 2 * 24 + 2 * 12, None),
                ("Cracked", 4 * 240 - 2 + 120, (118, 120, 0.1 * 1.2, 60 * math.sin(math.radians(3.0)), 1.2)),   # the crack is no opening
                ("LowPort", 3 * 24 - 2 + 12, (10, 12, 0.01, 3.0, 1.2)),                       # at the sill of a port 0.01 above the ring: under a tenth up, the one level
                ("Forked", 2 * 34, (2, 4, 0.1 * 1.5, 9.0, 1.5)),                              # the third level, a tenth up: one box of 3 by 3 (its straight-line points out); the two above (0.7, 0.425) are two outlines
                ("Arch", 2 * 20, None),                                                       # found open, no level to cut at
                ("Tub", 3 * 24, (10, 12, 0.1 * 1.2, 3.0, 1.2)),                               # open above too: the top is no port, a tenth up - no lid
                ("TwoPorts", 4 * 24 - 4 + 12, (10, 12, 0.2, 3.0, 1.2)),                       # at the sill of the LOWER port
                ("Split", 2 * 34, (2, 4, 0.5 * (0.6 + 0.1 * 1.5), 9.0, 1.5)),                 # the second level, halfway down from the sill
                ("Branched", 3 * 24 - 4 + 12, (10, 12, 0.1 * 1.2, 3.0, 1.2)),                # two holes meet at a fork; a tenth up
                ("Crossed", 3 * 12, None),                                                     # a cut through crossed walls must stay open
                # ONE part of TWO shells, 1.2 either side of its middle: a Steel can with a port from 0.4 (floor at the sill)
                # and a Brass tub open above (floor a tenth up); a 12-gon of radius 0.5 is 0.75 square units
                ("Battery", (3 * 24 - 2 + 12) + 3 * 24, [(10, 12, 0.4, 0.75, 1.2), (10, 12, 0.1 * 1.2, 0.75, 1.2)])]
# the walks along one-face edges each shape gives (the line's "open ring(s)"): its underside, its ports, the Tub's top; the
# Branched's two holes meeting at a fork give five, the Crossed's rim and open top two; a closed Box none
FLOOR_WALKS = {"Battery": 2 + 2, "Dome": 3, "Inside": 1, "Cup": 1, "Plate": 1, "Horseshoe": 1, "Drain": 1, "Box": 0, "Cracked": 2, "LowPort": 2, "Forked": 2, "Arch": 2,
               "Tub": 2, "TwoPorts": 3, "Split": 2, "Branched": 5, "Crossed": 2}
# a free-standing sheet of 81 vertices in a checked group at dial 50, by fixture: the part, its tier's label, and the names its group's list holds
SHEET = {"fx_two_sided_reduce": ("Screen", "STRUCTURE", lambda argv: names_of(argv[51])),
         "fx_two_sided_secondaries": ("Shield", "SECONDARIES", lambda argv: names_of(next(a for a in argv if a.startswith("secondariesreduce="))[len("secondariesreduce="):].rsplit("|", 1)[0]))}
CLEARANCE = r"VEHICLE RECOIL (?:\*\*\* WARNING: at full recoil the breech reaches [^\n]*|breech clearance at full recoil: [^\n]*)"
# the Tower's role by fixture: the argument its names travel in besides twosided= (None: the Two-sided role, no other list), its
# bone, and every name the twosided= file holds, in the recipe's order
TOWER = {"fx_two_sided": (None, "Root", ["Tower"]), "fx_two_sided_group": (51, "Root", ["Tower"]), "fx_two_sided_turret": (5, "Turret", ["Tower"]),
         "fx_two_sided_fix": (51, "Root", ["Tower"]), "fx_two_sided_many": (51, "Root", ["Tower", "Rail", "Loose", "Cupola"])}
TWO_LINE = r"VEHICLE two-sided 'Mesh___two__%s': (\d+) face\(s\) doubled \(the back shows\), (\d+) left; (\d+) authored twin\(s\) kept; (\d+) -> (\d+) verts"


def two_line(text, part):
    """The pass's line for a part: (doubled, left, twins, vertices before, vertices after)."""
    m = re.search(TWO_LINE % part, text)
    assert m, "no two-sided line for " + part
    return tuple(int(x) for x in m.groups())


def names_of(arg):
    """A names argument's names: "@file" (one per line) or a ';' list."""
    arg = arg.strip()
    if arg.startswith("@"):
        return [l.strip() for l in open(arg[1:], encoding="utf-8") if l.strip()]
    return [n for n in arg.split(";") if n.strip()]


def whole_on(o, bone):
    """Every vertex of the mesh at weight 1 on this bone and on no other."""
    groups = {g.index: g.name for g in o.vertex_groups}
    for v in o.data.vertices:
        held = [(groups[g.group], g.weight) for g in v.groups if g.weight > 0]
        assert held == [(bone, 1.0)], "vertex %d of %s is on %r, expected only %s at 1" % (v.index, o.name, held, bone)
seen = set()
failed = False
for row in open(jobs, encoding="utf-8"):
    fields = row.rstrip("\r\n").split("\t")
    if fields[0] != "JOB":
        continue
    key, argv = fields[1], fields[2:]
    log = io.StringIO()
    try:
        assert key in expected and key not in seen, "unexpected or duplicate fixture: " + key
        seen.add(key)
        assert any(a.startswith("twosided=@") for a in argv), "the job carries no twosided= tag"
        two_names = names_of(next(a for a in argv if a.startswith("twosided="))[9:])
        os.makedirs(work, exist_ok=True)
        argv[2], argv[3] = os.path.join(work, key + ".glb"), ""
        sys.argv = [script, "--"] + argv
        g = {"__name__": "__main__", "__file__": script}
        with contextlib.redirect_stdout(log):
            exec(compile(source, script, "exec"), g)
        assert os.path.getsize(argv[2]) > 0, "no GLB export"
        text = log.getvalue()
        if key == "fx_two_sided_artifact":
            unmarked = next(a.split("=", 1)[1] for a in argv if a.startswith("twosidedunmarked="))
            assert names_of(unmarked) == ["Icosphere.Helper", "Icosphere.Sheet"], names_of(unmarked)
            assert "VEHICLE flatten: purged glTF importer bone-shape artifact: Icosphere.Helper" in text, text
            assert "Mesh___two__Icosphere.Helper" not in bpy.data.objects
            whole_on(bpy.data.objects["Mesh___two__Icosphere.Marked"], "Root")
            whole_on(bpy.data.objects["Mesh___two__Icosphere.Sheet"], "Root")
            assert two_line(text, r"Icosphere\.Sheet")[0] > 0
            print("TWOSIDED PASS\t" + key, flush=True)
            continue
        if key == "fx_turret_floor_off":
            # the box OFF: the same seventeen parts join into the plain Mesh_Turret and none gets a floor - no line, no face
            names = [n for n, f, fl in FLOOR_SHAPES]
            assert names_of(argv[5]) == names and two_names == ["Pennant"], "the Turret list is %r, the twosided= file %r" % (names_of(argv[5]), two_names)
            assert "VEHICLE turret floor" not in text, "a turret floor was made without the Turret group's 2-sided box: " + re.search(r"VEHICLE turret floor[^\n]*", text).group(0)
            o = bpy.data.objects["Mesh_Turret"]
            whole_on(o, "Turret")
            assert len(o.data.polygons) == sum(f for n, f, fl in FLOOR_SHAPES), "Mesh_Turret holds %d faces, its seventeen parts %d" % (len(o.data.polygons), sum(f for n, f, fl in FLOOR_SHAPES))
            assert not any(ob.name.startswith("Mesh___two__") and ob.name != "Mesh___two__Pennant" for ob in bpy.data.objects), "a Turret part is two-sided without the box"
            print("TWOSIDED PASS\t" + key, flush=True)
            continue
        if key == "fx_turret_floor":
            # the Turret group's 2-sided box ON: every part is a two-sided mesh of its own on the Turret bone, with its own
            # floor line and, after it, its own two-sided line
            names = [n for n, f, fl in FLOOR_SHAPES]
            assert names_of(argv[5]) == names and two_names == names + ["Pennant"], "the Turret list is %r, the twosided= file %r" % (names_of(argv[5]), two_names)
            assert "Mesh_Turret" not in bpy.data.objects, "a plain Mesh_Turret beside the two-sided Turret parts"
            for i, (name, nfaces_in, fl) in enumerate(FLOOR_SHAPES):
                o = bpy.data.objects["Mesh___two__" + name]
                whole_on(o, "Turret")
                line = re.search(FLOOR_LINE % ("Mesh___two__" + name), text)
                assert line, "no turret floor line for " + name
                closed, found, nfaces, at, rings, v0, v1 = line.groups()
                fls = fl if isinstance(fl, list) else [fl] if fl else []      # (a part of several shells has a floor per shell)
                tris = sum(x[0] for x in fls); points = sum(x[1] for x in fls)
                # found open: every shell with a floor, and the Arch and the Crossed, whose cuts cannot be triangulated
                want = (len(fls), len(fls) or (1 if name in ("Arch", "Crossed") else 0), tris, FLOOR_WALKS[name])
                assert (int(closed), int(found), int(nfaces), int(rings)) == want, "%s: closed/found/faces/rings = %r, expected %r" % (name, (closed, found, nfaces, rings), want)
                assert int(v1) - int(v0) == points, "%s: the floor added %d vertices, its outline holds %d points" % (name, int(v1) - int(v0), points)
                assert (at is None) == (not fls), "%s: the floor's height is %r" % (name, at)
                want_at = sorted(100.0 * x[2] / x[4] for x in fls); got_at = sorted(int(x) for x in at.split(",")) if at else []
                assert len(got_at) == len(fls) and all(w - 1.001 <= g <= w + 0.001 for g, w in zip(got_at, want_at)), "%s: the floors at %r %%, expected the whole percents of %r" % (name, got_at, want_at)
                # the pass after the floor: on what the floor left, its copies beside the input's faces and the floor's
                dbl, left, twins, t0, t1 = two_line(text, name)
                assert t0 == int(v1) and dbl + left == nfaces_in + tris, "%s: the pass met %d vertices and %d faces, the floor left %s and %d" % (name, t0, dbl + left, v1, nfaces_in + tris)
                assert len(o.data.polygons) == nfaces_in + tris + dbl, "%s holds %d faces, expected its %d, a floor of %d and %d copies" % (name, len(o.data.polygons), nfaces_in, tris, dbl)
                mw = o.matrix_world; uvl = o.data.uv_layers.active.data
                faces = []
                for f in o.data.polygons:
                    pw = [mw @ o.data.vertices[k].co for k in f.vertices]
                    faces.append((f, pw, (pw[1] - pw[0]).cross(pw[2] - pw[0])))
                all_faces = faces
                assert all(abs(sum(pw, pw[0] * 0).x / len(pw) - 4.0 * i) < 2.6 for f, pw, n in faces), name + " does not stand at its own place, x = %d" % (4 * i)
                for k, (tris, points, height, area, h) in enumerate(fls):
                    # the Battery's shells stand 1.2 either side of the part's middle: each floor is held to its OWN shell's faces
                    if len(fls) > 1:
                        mid_x = 4.0 * i + (-1.2 if k == 0 else 1.2); name = "Battery shell %d" % k
                        faces = [x for x in all_faces if abs(sum(x[1], x[1][0] * 0).x / len(x[1]) - mid_x) < 0.7]
                    at_level = [x for x in faces if all(abs(q.z - height) < 1e-3 for q in x[1])]
                    level = [x for x in at_level if x[2].z > 0]             # (a floor face whose back shows has a copy facing down)
                    assert len(level) == tris and len(at_level) <= 2 * tris, "%s: %d faces look up at the floor's height %.4f (%d lie there), expected %d" % (name, len(level), height, len(at_level), tris)
                    assert all(n.z > 0.999 * n.length for f, pw, n in level), name + ": a floor face does not face up"
                    got_area = sum(n.length for f, pw, n in level) / 2
                    assert abs(got_area - area) < 2e-3, "%s: the floor's area is %.4f, the outline's %s" % (name, got_area, area)
                    # ONE colour: its own wall's material (the closed ends are Paint, the Horseshoe's wall Brass), and on every
                    # corner one UV - the middle of a wall face of this shell that the cut runs through (a corner below the
                    # level, a corner not below it); and no file normal: every corner looks straight up
                    wall_mat = "Brass" if name in ("Horseshoe", "Battery shell 1") else "Steel"
                    first = uvl[level[0][0].loop_indices[0]].uv.copy()
                    for f, pw, n in level:
                        assert o.material_slots[f.material_index].material.name.startswith(wall_mat), name + ": a floor face is not in its wall's material " + wall_mat
                        for li in f.loop_indices:
                            assert (uvl[li].uv - first).length < 1e-6, "%s: the floor's corners carry different UVs, %r and %r" % (name, tuple(uvl[li].uv), tuple(first))
                            cn = o.data.corner_normals[li].vector
                            assert cn.z > 0.999, "%s: a floor corner's normal is (%.3f, %.3f, %.3f), not straight up" % (name, cn.x, cn.y, cn.z)
                    cut = [f for f, pw, n in faces if min(q.z for q in pw) < height - 1e-4 and max(q.z for q in pw) > height - 1e-4 and not all(abs(q.z - height) < 1e-3 for q in pw)]
                    mids = [sum((uvl[li].uv for li in f.loop_indices), first * 0) / len(f.loop_indices) for f in cut]
                    assert any((m - first).length < 1e-5 for m in mids), "%s: the floor's UV (%.4f, %.4f) is the middle of none of the %d wall faces the cut runs through" % (name, first.x, first.y, len(cut))
                    assert not any(o.material_slots[f.material_index].material.name.startswith("Paint") for f in cut), name + ": the cut runs through a closed end"
                    if name == "Dome":
                        # the Dome's wall has a colour per vertex: the floor wears ONE of them, a wall corner's of a face the cut runs through
                        ca = o.data.color_attributes
                        assert len(ca) == 1, "the Dome's mesh holds %d colour attributes, expected one" % len(ca)
                        def colour(f, k):
                            return tuple(round(x, 4) for x in ca[0].data[f.loop_indices[k] if ca[0].domain == 'CORNER' else f.vertices[k]].color)
                        worn = {colour(f, k) for f, pw, n in level for k in range(3)}
                        assert len(worn) == 1, "the Dome's floor wears %d colours: %r" % (len(worn), sorted(worn)[:4])
                        assert worn <= {colour(f, k) for f in cut for k in range(len(f.vertices))}, "the Dome's floor colour %r is no corner's of a wall face the cut runs through" % (worn,)
                        assert len({colour(f, k) for f in cut for k in range(len(f.vertices))}) > 6, "the Dome's wall holds no colour per vertex: the check would hold nothing"
                    if name == "Horseshoe":
                        # inside the U: no floor over the notch (x 1..2 from z 1 up, about the outline's own middle at 1.5)
                        for f, pw, n in level:
                            c = sum(pw, pw[0] * 0) / 3
                            lx = c.x - 4.0 * 4 + 1.5; lz = -c.y + 1.5                     # Blender y = - glTF z
                            assert not (1.0 < lx < 2.0 and lz > 1.0), "the Horseshoe's floor covers its notch at (%.2f, %.2f)" % (lx, lz)
            print("TWOSIDED PASS\t" + key, flush=True)
            continue
        if key in SHEET:
            part, tier, own_names = SHEET[key]
            assert two_names == [part] and own_names(argv) == [part], "the %s is not in both lists: twosided %r, its group %r" % (part, two_names, own_names(argv))
            cut = re.search(r"VEHICLE %s '%s': (\d+) -> (\d+) verts \(welded from (\d+) raw; dial 50%% = target (\d+)\)" % (tier, part), text)
            assert cut, "the %s tier did not cut the %s" % (tier, part)
            c0, c1, raw, target = (int(x) for x in cut.groups())
            assert (c0, raw) == (81, 81) and c1 < 81, "the %s tier at 50%% took the %s %d -> %d (from %d raw)" % (tier, part, c0, c1, raw)
            dbl, left, twins, v0, v1 = two_line(text, part)
            assert v0 == c1, "the pass met %d vertices, the cut left %d: it did not run on the reduced part" % (v0, c1)
            assert dbl > 0 and (left, twins) == (0, 0) and v1 == 2 * v0, "a free-standing sheet: doubled/left/twins %r, %d -> %d verts" % ((dbl, left, twins), v0, v1)
            o = bpy.data.objects["Mesh___two__" + part]
            assert len(o.data.polygons) == 2 * dbl, "the %s holds %d faces after %d were doubled" % (part, len(o.data.polygons), dbl)
            whole_on(o, "Root")
            print("TWOSIDED PASS\t" + key, flush=True)
            continue
        if key == "fx_two_sided_gun":
            # the tube keeps its role: in the Gun list and the twosided= file, whole on the Barrel bone the recoil split off
            assert two_names == ["Tube"] and names_of(argv[11]) == ["Tube"], "the Tube is not in both lists: twosided %r, guns %r" % (two_names, names_of(argv[11]))
            assert "VEHICLE BARREL bone split off for recoil: 1 tube part(s) slide" in text, "the recoil did not split the Barrel bone off"
            assert "Mesh_Barrel" not in bpy.data.objects, "a Mesh_Barrel beside the two-sided tube: the tube was joined with its bone"
            o = bpy.data.objects["Mesh___two__Tube"]
            whole_on(o, "Barrel")
            dbl, left, twins, v0, v1 = two_line(text, "Tube")
            assert (dbl + left, twins, v0) == (136, 0, 73), "the pass met %d faces, %d twins, %d vertices; the tube is 128 wall and 8 cap triangles on 73" % (dbl + left, twins, v0)
            # the fixture, in Blender's frame: the bore along +y from the breech (y 1.2) to the muzzle (y 7.2), the axis at x 0, z -1.05
            RAD, MUZZLE, BREECH, AXIS_Z = 0.1, 7.2, 1.2, -1.05
            mw = o.matrix_world
            outside = []; inside = []; cap_out = 0; cap_in = 0
            for f in o.data.polygons:
                pw = [mw @ o.data.vertices[i].co for i in f.vertices]
                c = sum(pw, pw[0] * 0) / len(pw)
                n = (pw[1] - pw[0]).cross(pw[2] - pw[0]).normalized()
                if all(abs(q.y - BREECH) < 1e-4 for q in pw):
                    if n.y < 0: cap_out += 1
                    else: cap_in += 1
                    continue
                radial = n.x * c.x + n.z * (c.z - AXIS_Z)
                assert abs(radial) > 1e-6, "a wall face with no side"
                (outside if radial > 0 else inside).append((c, n, MUZZLE - max(q.y for q in pw)))
            # nothing on the outside changed, and the cap - six deep, facing away from the muzzle - got no copy
            assert (len(outside), cap_out, cap_in) == (128, 8, 0), "outward wall faces / cap faces / cap copies = %r, expected (128, 8, 0)" % ((len(outside), cap_out, cap_in),)
            assert len(inside) == dbl, "%d faces face the bore, the pass doubled %d" % (len(inside), dbl)
            for c, n, depth in inside:   # a copy lies on its original, wound the other way
                assert sum(1 for c2, n2, d2 in outside if (c2 - c).length < 1e-5 and n2.dot(n) < -0.999) == 1, "a bore face without its one original"
            has_copy = [any((c2 - c).length < 1e-5 for c2, n2, d2 in inside) for c, n, depth in outside]
            # the pass's directions, from its definition: a Fibonacci sphere of 64
            dirs = []
            for k in range(64):
                z = 1.0 - 2.0 * (k + 0.5) / 64
                rr = math.sqrt(max(0.0, 1.0 - z * z)); ph = k * math.pi * (3.0 - math.sqrt(5.0))
                dirs.append((rr * math.cos(ph), rr * math.sin(ph), z))
            # LEFT, certainly: a face 5 or more deep. The tube is closed but for the muzzle, so a line from the bore to the open
            # air leaves through the muzzle: from depth D it leans at most atan(2 RAD / D) off the axis. The open-pocket test
            # starts halfway along a line that stayed inside, so no nearer the muzzle than D / 2: atan(4 RAD / D). No direction of
            # the 64 is that near the axis (the nearest is asserted, with a degree to spare), so no test can find these backs.
            nearest = min(math.degrees(math.acos(max(-1.0, min(1.0, d[1])))) for d in dirs)
            assert nearest > math.degrees(math.atan(4 * RAD / 5.0)) + 1.0, "the fixture's bound does not hold: a direction lies %.2f degrees off the bore" % nearest
            deep = [i for i, (c, n, depth) in enumerate(outside) if depth >= 5.0 - 1e-6]
            assert len(deep) == 16 and not any(has_copy[i] for i in deep), "the deep bore: %d faces, %d doubled; expected 16 and none" % (len(deep), sum(has_copy[i] for i in deep))
            # DOUBLED, certainly: a face from whose centre one of the 64 directions, on its back side, runs through the muzzle
            # well inside the opening (the bore is a convex prism: that line meets nothing on the way, and nothing lies beyond)
            sure = []
            for i, (c, n, depth) in enumerate(outside):
                for d in dirs:
                    if d[0] * n.x + d[1] * n.y + d[2] * n.z > -1e-3 or d[1] <= 1e-6:
                        continue
                    t = (MUZZLE - c.y) / d[1]
                    if math.hypot(c.x + d[0] * t, c.z + d[2] * t - AXIS_Z) < RAD * math.cos(math.radians(22.5)) * 0.9:
                        sure.append(i); break
            assert len(sure) >= 16, "only %d faces certainly show their back: the fixture holds too little" % len(sure)
            missed = [i for i in sure if not has_copy[i]]
            assert not missed, "%d face(s) whose back shows through the muzzle were left (depths %s)" % (len(missed), sorted({round(outside[i][2], 2) for i in missed}))
            assert 0 < dbl < 128, "the pass doubled %d of the 128 wall faces: neither none nor all" % dbl
            by_depth = {}
            for i, (c, n, depth) in enumerate(outside):
                by_depth.setdefault(round(depth, 2), []).append(has_copy[i])
            print("TWOSIDED INFO\t%s\tdoubled per ring, by depth from the muzzle: %s (certainly shown: %d, certainly hidden: %d)"
                  % (key, ", ".join("%g: %d of %d" % (dp, sum(v), len(v)) for dp, v in sorted(by_depth.items())), len(sure), len(deep)), flush=True)
            # the breech clearance: printed, measured against the hull's floor (the tube is no ground), and the line the same
            # recipe prints with the box off - there the tube is Mesh_Barrel
            clear = re.findall(CLEARANCE, text)
            assert len(clear) == 1, "the breech clearance was printed %d time(s)" % len(clear)
            # the hull is a box from 0 to 2: its floor, z 0, is the ground; the tube's lowest vertices lie at z -1.05 - 0.1, and a
            # level slide about the breech leaves them there
            assert "the breech reaches Z -1.15, 1.15 BELOW the model's lowest static point (Z 0.00)" in clear[0], "the clearance is not the tube against the hull's floor: " + clear[0]
            plain = [a for a in argv if not a.startswith("twosided")]
            plain[2] = os.path.join(work, key + "_plain.glb")
            sys.argv = [script, "--"] + plain
            plain_log = io.StringIO()
            with contextlib.redirect_stdout(plain_log):
                exec(compile(source, script, "exec"), {"__name__": "__main__", "__file__": script})
            ptext = plain_log.getvalue()
            assert "VEHICLE two-sided '" not in ptext and "Mesh_Barrel" in bpy.data.objects, "the run without the tag is not the plain gun"
            assert re.findall(CLEARANCE, ptext) == clear, "the clearance with the box: %r; without: %r" % (clear, re.findall(CLEARANCE, ptext))
            print("TWOSIDED PASS\t" + key, flush=True)
            continue
        if key not in TOWER:
            line = re.search(r"VEHICLE two-sided 'Mesh___two__Closed': (\d+) face\(s\) doubled \(the back shows\), (\d+) left; (\d+) authored twin\(s\) kept; (\d+) -> (\d+) verts", text)
            assert line, "no closed-solid two-sided line"
            assert tuple(int(x) for x in line.groups()) == (0, 12, 0, 8, 8), "a small closed solid was changed: " + line.group(0)
            assert len(bpy.data.objects["Mesh___two__Closed"].data.polygons) == 12, "closed solid acquired back faces"
            if key == "fx_two_sided_small":
                # Even a direct/headless rigfast call must refuse the repair it cannot perform.
                fast = list(argv); fast[0] = "rigfast"
                sys.argv = [script, "--"] + fast
                fast_log = io.StringIO()
                with contextlib.redirect_stdout(fast_log):
                    try:
                        exec(compile(source, script, "exec"), {"__name__": "__main__", "__file__": script})
                    except SystemExit as e:
                        assert e.code == 1, "rigfast did not refuse the Two-sided role"
                    else:
                        raise AssertionError("rigfast silently accepted the Two-sided role")
                assert "VEHICLE ERROR: Two-sided needs mesh parts" in fast_log.getvalue(), fast_log.getvalue()
            print("TWOSIDED PASS\t" + key, flush=True)
            continue
        # the Tower keeps its role: in its group's own names list (or, as the Two-sided role, in no other), on its role's bone
        own_arg, bone, two_expected = TOWER[key]
        assert two_names == two_expected, "the twosided= file names %r, expected %r" % (two_names, two_expected)
        assert len(re.findall(r"VEHICLE two-sided '", text)) == len(two_expected), "the pass printed %d line(s) for %d two-sided part(s)" % (len(re.findall(r"VEHICLE two-sided '", text)), len(two_expected))
        if key == "fx_two_sided_fix":
            # both switches ran on the rest of the model, and neither touched the two-sided mesh (the Tower's own checks below
            # hold that: a reversed inside-out cube or an inset copy of every face changes its counts)
            assert argv[46].strip() == "1" and argv[41].strip() == "1", "the job does not ask for both switches: argv[46]=%r argv[41]=%r" % (argv[46], argv[41])
            assert "VEHICLE inside-out fix:" in text and "VEHICLE double-sided:" in text, "a facing pass did not run"
            assert "VEHICLE double-sided 'Mesh___two__" not in text, "the doubling took a two-sided mesh"
            for other in ("Mesh_Root",):
                assert ("VEHICLE double-sided '%s'" % other) in text, "the doubling did not take " + other
        if key == "fx_two_sided_many":
            # the Railing sheet: a soup tier at 50, then every face the cut left doubled
            cut = re.search(r"VEHICLE RAILING 'Rail': (\d+) -> (\d+) verts \(dissolve pass: (\d+); dial 50% = target (\d+)\)", text)
            assert cut, "the Railing tier did not cut the Rail"
            r0, r1 = int(cut.group(1)), int(cut.group(2))
            assert r0 == 81 and r1 < 81, "the Railing tier at 50%% took the Rail %d -> %d" % (r0, r1)
            dbl, left, twins, v0, v1 = two_line(text, "Rail")
            assert v0 == r1 and dbl > 0 and (left, twins) == (0, 0) and v1 == 2 * v0, "the Rail (cut to %d): doubled/left/twins %r, %d -> %d verts" % (r1, (dbl, left, twins), v0, v1)
            assert names_of(next(a for a in argv if a.startswith("railingreduce="))[14:].rsplit("|", 1)[0]) == ["Rail"], "the Rail is not in the Railing list"
            whole_on(bpy.data.objects["Mesh___two__Rail"], "Root")
            # the Default sheet at dial 0: in no reduce tier and no other list, 25 vertices and 32 faces, every one doubled
            assert not any(a.startswith("defaultreduce=") for a in argv), "a Default list travels at dial 0"
            assert not re.search(r"VEHICLE \w+ 'Loose': \d+ -> \d+ verts", text), "a reduce tier took the Loose sheet"
            assert two_line(text, "Loose") == (32, 0, 0, 25, 50), "the Loose sheet: %r, expected (32, 0, 0, 25, 50)" % (two_line(text, "Loose"),)
            whole_on(bpy.data.objects["Mesh___two__Loose"], "Root")
            # the Turret dome at -100: the ADD pass first, then the pass on what it made, on the Turret bone
            add = re.search(r"VEHICLE TURRET 'Cupola': (\d+) -> (\d+) verts \(welded from (\d+) raw; dial -100% = target (\d+); vertices added\)", text)
            assert add and int(add.group(2)) > int(add.group(1)), "the Turret tier added nothing to the Cupola"
            # ...and, a dome with a brim open underneath on the Turret bone, its floor first: a tenth up, cut through the dome's
            # lowest panels (the brim lies flat at the foot, under the cut), then the pass on what the floor left
            floor = re.search(FLOOR_LINE % "Mesh___two__Cupola", text)
            assert floor and floor.group(1, 2, 4, 5) == ("1", "1", "10", "1"), "the Cupola's floor: " + (floor.group(0) if floor else "no line")
            assert int(floor.group(6)) == int(add.group(2)) and int(floor.group(7)) - int(floor.group(6)) == int(floor.group(3)) + 2, "the Cupola's floor: %s vertices in, %s out, %s faces" % floor.group(6, 7, 3)
            dbl, left, twins, v0, v1 = two_line(text, "Cupola")
            assert v0 == int(floor.group(7)) and dbl > 0 and v1 > v0, "the Cupola (rounded to %s, floored to %s): %r" % (add.group(2), floor.group(7), (dbl, left, twins, v0, v1))
            assert names_of(argv[5]) == ["Cupola"], "the Cupola is not in the Turret list"
            whole_on(bpy.data.objects["Mesh___two__Cupola"], "Turret")
        assert own_arg is None or names_of(argv[own_arg]) == ["Tower"], "argv[%d] names %r, expected the Tower" % (own_arg, names_of(argv[own_arg]))
        assert sum(1 for i in (5, 51, 53) if "Tower" in names_of(argv[i])) == (0 if own_arg is None else 1), "the Tower is in other than its own role's list"
        line = re.search(r"VEHICLE two-sided 'Mesh___two__Tower': (\d+) face\(s\) doubled \(the back shows\), (\d+) left; (\d+) authored twin\(s\) kept; (\d+) -> (\d+) verts", text)
        assert line, "no per-mesh two-sided line"
        dbl, left, twins, v0, v1 = (int(x) for x in line.groups())
        assert (dbl, left, twins) == (16, 16, 4), "doubled/left/twins = %r, expected (16, 16, 4)" % ((dbl, left, twins),)
        assert v1 - v0 == 16, "the copies added %d vertices, expected 16 (a cube's 8 and two quads' 4 each)" % (v1 - v0)
        o = bpy.data.objects["Mesh___two__Tower"]
        whole_on(o, bone)
        mw = o.matrix_world
        faces = []
        for p in o.data.polygons:
            pw = [mw @ o.data.vertices[i].co for i in p.vertices]
            c = sum(pw, pw[0] * 0) / len(pw)
            n = (pw[1] - pw[0]).cross(pw[2] - pw[0]).normalized()
            faces.append((c, n))
        faces.sort(key=lambda f: f[0].x)
        groups = [[faces[0]]]
        for prev, f in zip(faces, faces[1:]):
            if f[0].x - prev[0].x > 0.5: groups.append([])
            groups[-1].append(f)
        assert [len(g) for g in groups] == [12, 24, 4, 4, 4], "the pieces hold %r faces, expected [12, 24, 4, 4, 4]" % [len(g) for g in groups]
        centre = sum((c for c, n in groups[0]), groups[0][0][0] * 0) / 12
        assert all(n.dot(c - centre) > 0 for c, n in groups[0]), "the outward cube does not face outward on every face"
        centre = sum((c for c, n in groups[1]), groups[1][0][0] * 0) / 24
        outward = [f for f in groups[1] if f[1].dot(f[0] - centre) > 0]; inward = [f for f in groups[1] if f[1].dot(f[0] - centre) < 0]
        assert len(outward) == 12 and len(inward) == 12, "the inside-out cube is not 12 faces each way (%d out, %d in)" % (len(outward), len(inward))
        for name, grp, each in (("the inside-out cube", groups[1], 12), ("the sheet", groups[2], 2), ("the authored pair", groups[3], 2), ("the sheet in the well", groups[4], 2)):
            # every face has exactly one partner at its own centre, wound the other way
            for c, n in grp:
                partners = [1 for c2, n2 in grp if (c2 - c).length < 1e-5 and n2.dot(n) < -0.999]
                assert len(partners) == 1, name + ": a face has %d opposite partner(s) on its own position, expected 1" % len(partners)
            assert len(grp) == 2 * each, name + " holds %d faces" % len(grp)
        print("TWOSIDED PASS\t" + key, flush=True)
    except BaseException:
        failed = True
        print(log.getvalue())
        traceback.print_exc()
        print("TWOSIDED FAIL\t" + key, flush=True)
if seen != expected:
    failed = True
    print("TWOSIDED FAIL\tmissing fixtures: " + repr(expected - seen), flush=True)
if failed:
    # Blender does not propagate an ordinary Python exception to its process exit status.
    sys.stdout.flush(); sys.stderr.flush(); os._exit(1)
