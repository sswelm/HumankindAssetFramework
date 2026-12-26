"""Pure regression tests for Vehicle Lab math; runs without Blender.

Usage: python Tests/test_vehicle_rig_math.py
"""
import ast
import math
from pathlib import Path
import unittest


SCRIPT = Path(__file__).parents[1] / "editor" / "Tools~" / "vehicle_rig.py"
SOURCE = SCRIPT.read_text(encoding="utf-8")
TREE = ast.parse(SOURCE, filename=str(SCRIPT))
PURE_NAMES = {"_tread_runs_along_y", "_role_doubled", "_coincident_faces", "_add_dial_for", "_fitted_cycle_count", "_oar_recovery_metrics", "_merge2_scale", "_tagged_reduce_pct", "_tagged_names_pct", "_rigid_link_budget", "_tread_link_count", "_two_sided_origin", "_area_centroid", "_reduce_dial", "_add_angle", "_add_plan", "_turret_floor_edges_meet", "_turret_floor_ears"}
PURE_DEFS = [node for node in TREE.body if isinstance(node, ast.FunctionDef) and node.name in PURE_NAMES]
if {node.name for node in PURE_DEFS} != PURE_NAMES:
    raise RuntimeError("Vehicle Lab pure helper contract changed; update this test deliberately")
# the ADD pass's constants (_ADD_COS, ...) travel with its pure helpers
PURE_CONSTS = [node for node in TREE.body if isinstance(node, ast.Assign) and len(node.targets) == 1
               and isinstance(node.targets[0], ast.Name) and node.targets[0].id.startswith("_ADD_")]
NAMESPACE = {"math": math}
exec(compile(ast.Module(body=PURE_CONSTS + PURE_DEFS, type_ignores=[]), str(SCRIPT), "exec"), NAMESPACE)


class VehicleRigMathTests(unittest.TestCase):
    def test_two_sided_ray_bias_never_skips_an_intervening_wall(self):
        class Planes:
            def __init__(self, positions):
                self.positions = positions

            def ray_cast(self, origin, direction, limit):
                hits = [((p - origin) / direction, i, p) for i, p in enumerate(self.positions)
                        if 0 <= (p - origin) / direction <= limit]
                if not hits:
                    return (None, None, None, None)
                distance, index, point = min(hits)
                return (point, None, index, distance)

        origin = NAMESPACE["_two_sided_origin"]
        for sign in (-1.0, 1.0):
            walls = Planes([0.0, sign * 1e-5, sign * 1e-4, sign * 1e-3])
            start = origin(walls, 0.0, sign, 0.01, list(range(4)), 0)
            self.assertGreater(sign * start, 0.0)
            self.assertLess(sign * start, 1e-5)
            # A single sheet has no wall to jump: keep the original bias, on either side.
            self.assertEqual(sign * 0.01, origin(Planes([0.0]), 0.0, sign, 0.01, [0], 0))

    def test_rigid_links_respect_all_role_bones_and_exhausted_capacity(self):
        budget = NAMESPACE["_rigid_link_budget"]
        for existing, removable, tracks, expected in ((23, 18, 2, 60), (93, 18, 2, 25),
                                                     (132, 18, 2, 6), (136, 18, 2, 4),
                                                     (143, 18, 2, 0), (1, 0, 0, 0)):
            with self.subTest(existing=existing, tracks=tracks):
                actual = budget(existing, removable, tracks)
                self.assertEqual(expected, actual)
                if actual:
                    self.assertLessEqual(existing - removable + actual * tracks, 126)

    def test_default_rowing_repeats_through_long_wave_clip(self):
        fitted = NAMESPACE["_fitted_cycle_count"]
        self.assertEqual(5, fitted(120, 24))
        self.assertEqual(2, fitted(24, 15))
        self.assertEqual(1, fitted(24, 90))

    def test_oar_tolerances_follow_uniform_source_scale(self):
        metrics = NAMESPACE["_oar_recovery_metrics"]
        base = metrics((-8.0, -3.0, -1.0), (8.0, 3.0, 1.0))
        scaled = metrics((-800.0, -300.0, -100.0), (800.0, 300.0, 100.0))
        self.assertAlmostEqual(base[0] * 100.0, scaled[0])
        self.assertAlmostEqual(base[1] * 100.0, scaled[1])
        self.assertAlmostEqual(base[2] * 100.0, scaled[2])

    def test_khalandion_absolute_calibration(self):
        """Pin the drill-validated ABSOLUTES, not just the scaling law: the validation model's oar-bank
        diagonal 10.8132 must map to merge eps 0.085 and min island span 0.15 (exactly 64 recovered oars).
        The scaling tests alone let the 104-oar bug through — eps 0.0051x also scales linearly."""
        metrics = NAMESPACE["_oar_recovery_metrics"]
        diagonal, eps, span, _ = metrics((0.0, 0.0, 0.0), (10.8132, 0.0, 0.0))
        self.assertAlmostEqual(10.8132, diagonal)
        self.assertAlmostEqual(0.085, eps, places=3)
        self.assertAlmostEqual(0.15, span, places=3)

    def test_beam_centre_tracks_translation_instead_of_world_zero(self):
        metrics = NAMESPACE["_oar_recovery_metrics"]
        base = metrics((-8.0, -3.0, -1.0), (8.0, 3.0, 1.0))
        moved = metrics((92.0, 47.0, 9.0), (108.0, 53.0, 11.0))
        self.assertAlmostEqual(0.0, base[3])
        self.assertAlmostEqual(50.0, moved[3])
        self.assertAlmostEqual(base[0], moved[0])
        self.assertAlmostEqual(base[1], moved[1])
        self.assertAlmostEqual(base[2], moved[2])

    def test_beam_centre_is_measured_on_the_beam_axis(self):
        """A hull along Y has its banks on either side of an X centre (2026-12-23, the Galliot: the centre was
        always Y's, so its 'banks' were the bow and stern halves). The tolerances do not depend on the axis."""
        metrics = NAMESPACE["_oar_recovery_metrics"]
        lo, hi = (92.0, 47.0, 9.0), (108.0, 53.0, 11.0)
        self.assertAlmostEqual(50.0, metrics(lo, hi)[3])       # the default: Y, a hull along X
        self.assertAlmostEqual(50.0, metrics(lo, hi, 1)[3])
        self.assertAlmostEqual(100.0, metrics(lo, hi, 0)[3])   # a hull along Y: X's midpoint
        self.assertEqual(metrics(lo, hi)[:3], metrics(lo, hi, 0)[:3])


    # ---- second-model scale, per axis (2026-09-21) ----
    def test_merge2_scale_reads_three_axes(self):
        parse = NAMESPACE["_merge2_scale"]
        self.assertEqual((0.5, 2.0, 1.25, []), parse("0.5,2,1.25"))

    def test_merge2_scale_single_number_is_still_uniform(self):
        """The pre-change argument carried ONE number; a stale Lab talking to a new script must mean the same thing."""
        parse = NAMESPACE["_merge2_scale"]
        self.assertEqual((0.01, 0.01, 0.01, []), parse("0.01"))
        self.assertEqual((1.0, 1.0, 1.0, []), parse(""))

    def test_merge2_scale_refuses_collapse_and_mirror_per_component(self):
        """Zero flattens the model; a negative component mirrors it and reverses every winding. Only the bad
        component falls back - the other two keep what the author typed."""
        parse = NAMESPACE["_merge2_scale"]
        sx, sy, sz, bad = parse("0,-2,3")
        self.assertEqual((1.0, 1.0, 3.0), (sx, sy, sz))
        self.assertEqual(["0", "-2"], bad)
        sx, sy, sz, bad = parse("nan,inf,abc")
        self.assertEqual((1.0, 1.0, 1.0), (sx, sy, sz))
        self.assertEqual(3, len(bad))

    def test_gunreduce_tag_is_the_percent_alone_clamped_and_absent_at_zero(self):
        """gunreduce=<percent> (2026-09-25): the Gun parts already travel positionally, so the tag carries the percent
        alone. Absent -> 0.0 (the dial at 0 sends nothing); clamped to -100..95 like every other weld tier (a negative dial
        ADDS vertices, 2026-12-02); a value that is
        not a finite number is refused (the script turns that into a VEHICLE ERROR, never a silent skip)."""
        pct = NAMESPACE["_tagged_reduce_pct"]
        self.assertEqual(0.0, pct(["rig", "a.glb", "shroudreduce=@x.txt|50"], "gunreduce"))
        self.assertEqual(35.5, pct(["rig", "gunreduce=35.5", "flagfold=0"], "gunreduce"))
        self.assertEqual(95.0, pct(["gunreduce=120"], "gunreduce"))
        self.assertEqual(-4.0, pct(["gunreduce=-4"], "gunreduce"))
        self.assertEqual(-100.0, pct(["gunreduce=-450"], "gunreduce"))
        self.assertEqual(50.0, pct(["gunreduce=50", "shroudreduce=@x.txt|20"], "gunreduce"))
        for bad in ("gunreduce=", "gunreduce=abc", "gunreduce=nan", "gunreduce=inf", "gunreduce=@guns.txt|50"):
            with self.assertRaises(ValueError, msg=bad):
                pct([bad], "gunreduce")

    def test_windowreduce_tag_carries_the_names_file_and_the_percent(self):
        """windowreduce=@<names file>|<percent> (2026-09-25): the Window parts travel nowhere else, so the tag carries
        both. Absent -> ("", 0.0); the names text is everything before the LAST '|' (a part name may hold one); the
        percent is clamped -100..95 (a rope tier's caller lifts it to 0); a missing '|' or a non-finite percent is refused
        (a VEHICLE ERROR in the script)."""
        tag = NAMESPACE["_tagged_names_pct"]
        self.assertEqual(("", 0.0), tag(["rig", "gunreduce=50", "shroudreduce=@s.txt|20"], "windowreduce"))
        self.assertEqual(("@C:/p/x_window.txt", 40.0), tag(["rig", "windowreduce=@C:/p/x_window.txt|40", "flagfold=0"], "windowreduce"))
        self.assertEqual(("@a|b.txt", 95.0), tag(["windowreduce=@a|b.txt|120"], "windowreduce"))
        self.assertEqual(("", -3.0), tag(["windowreduce=|-3"], "windowreduce"))
        self.assertEqual(("", -100.0), tag(["windowreduce=|-101"], "windowreduce"))
        self.assertEqual(("@s.txt", 20.0), tag(["windowreduce=@w.txt|10", "shroudreduce=@s.txt|20"], "shroudreduce"))
        for bad in ("windowreduce=", "windowreduce=@w.txt", "windowreduce=@w.txt|", "windowreduce=@w.txt|abc", "windowreduce=@w.txt|nan", "windowreduce=@w.txt|inf"):
            with self.assertRaises(ValueError, msg=bad):
                tag([bad], "windowreduce")

    def test_merge2_scale_rejects_a_wrong_component_count(self):
        parse = NAMESPACE["_merge2_scale"]
        with self.assertRaises(ValueError):
            parse("1,2")
        with self.assertRaises(ValueError):
            parse("1,2,3,4")


class AddPassTests(unittest.TestCase):
    # 2026-12-02 (user: "the opposite of reduce and set a negative value to add vertices that smooth the object"): a weld tier
    # at a negative dial runs the ADD pass. Its arithmetic is plain Python (the C# port repeats it to the bit; the parity
    # drill holds the two together) - these tests hold what it DECIDES, without Blender.
    @staticmethod
    def _mesh(P, FV):
        """(EV, EF) of a triangle list: the edges in the order the corners first name them, each with its faces."""
        EV = []; EF = []; index = {}
        for fi, vs in enumerate(FV):
            for k in range(3):
                a, b = vs[k], vs[(k + 1) % 3]
                key = (min(a, b), max(a, b))
                if key not in index:
                    index[key] = len(EV); EV.append((a, b)); EF.append([])
                EF[index[key]].append(fi)
        return EV, EF

    @staticmethod
    def _tube(n=8):
        P = [(math.cos(2 * math.pi * i / n), math.sin(2 * math.pi * i / n), 0.0) for i in range(n)]
        P += [(x, y, 1.0) for x, y, _ in P]
        FV = []
        for i in range(n):
            j = (i + 1) % n
            FV += [[i, j, n + j], [i, n + j, n + i]]
        return P, FV

    def test_a_weld_dial_reads_minus_100_to_95_and_a_rope_dial_stops_at_zero(self):
        dial = NAMESPACE["_reduce_dial"]
        self.assertEqual(-50.0, dial(-50.0))
        self.assertEqual(-100.0, dial(-100.0))
        self.assertEqual(-100.0, dial(-100.5))         # the dial's end: at most twice the vertices (the user's limit, 2026-12-02)
        self.assertEqual(-100.0, dial(-400.0))
        self.assertEqual(-100.0, dial(float("-inf")))
        self.assertEqual(95.0, dial(120.0))
        self.assertEqual(95.0, dial(float("inf")))
        self.assertEqual(0.0, dial(float("nan")))      # max(-100.0, nan) alone would be -100: a whole ADD pass from a typo
        self.assertEqual(0.0, dial(-50.0, 0.0))        # a rope tier
        self.assertEqual(-4.0, NAMESPACE["_tagged_reduce_pct"](["turretreduce=-4"], "turretreduce"))
        # the four rope tiers never reach the ADD pass: their dials stop at 0 where they are read
        self.assertIn("rigging_reduce = min(95.0, max(0.0, float(argv[50])))", SOURCE)
        self.assertIn("shroud_reduce = min(95.0, max(0.0, float(_shpct)))", SOURCE)
        self.assertIn("railing_reduce = max(0.0, railing_reduce)", SOURCE)
        self.assertIn("chain_reduce = max(0.0, chain_reduce)", SOURCE)
        # ... and the tier loop asks for a weld tier before it adds
        self.assertIn("_add = _weld and _rpct < -0.5", SOURCE)
        self.assertIn("if not _rnames or (_rpct <= 0.5 and not _add):", SOURCE)
        # every dial that is not a rope tier's goes through _reduce_dial
        for name, idx in (("structure", 52), ("body", 54), ("oar", 61), ("sail", 62), ("rudder", 64), ("wheel", 65), ("flip", 67), ("preserve", 68), ("detail", 70)):
            self.assertIn("%s_reduce = _reduce_dial(float(argv[%d]))" % (name, idx), SOURCE)
        self.assertLess(SOURCE.index("def _reduce_dial("), SOURCE.index("structure_reduce = _reduce_dial("))   # defined before its first use

    def test_the_arctangent_follows_atan2_within_1e7(self):
        angle = NAMESPACE["_add_angle"]
        worst = 0.0
        for i in range(0, 2001):
            a = math.pi * i / 2000.0
            for r in (1e-9, 0.37, 1.0, 5e6):
                worst = max(worst, abs(angle(r * math.sin(a) if 0 < i < 2000 else 0.0, r * math.cos(a)) - (a if 0 < i < 2000 else (0.0 if i == 0 else math.pi))))
        self.assertLess(worst, 1e-7)
        self.assertEqual(0.0, angle(0.0, 0.0))
        self.assertEqual(1.5707963267948966, angle(1.0, 0.0))
        self.assertAlmostEqual(math.pi / 4, angle(1.0, 1.0), delta=1e-7)

    def test_an_eight_sided_tube_is_rounded_whole_or_not_at_all(self):
        plan = NAMESPACE["_add_plan"]
        P, FV = self._tube(8); EV, EF = self._mesh(P, FV)
        hard, take, mid, need = plan(P, FV, EV, EF, [True] * len(EV), True, 1000, 1e-4)
        rims = [ei for ei, fs in enumerate(EF) if len(fs) == 1]
        uprights = [ei for ei, (a, b) in enumerate(EV) if abs(a - b) == 8]
        diagonals = [ei for ei in range(len(EV)) if ei not in rims and ei not in uprights]
        self.assertEqual((16, 8, 8), (len(rims), len(uprights), len(diagonals)))
        self.assertEqual(sorted(rims + diagonals), take)                       # ascending: the operator's own order
        for ei in uprights:
            self.assertIs(False, hard[ei])                                        # 45 degrees between two sides: smooth
            self.assertIsNone(mid[ei])                                            # ... and straight along the axis: nothing to round
        for ei in rims:
            self.assertIsNone(hard[ei])                                           # one face: an open border, no verdict to write
            r = math.hypot(mid[ei][0], mid[ei][1])
            self.assertGreater(r, 0.99); self.assertLess(r, 1.0005)               # the chord's middle is at 0.9239
            self.assertIn(mid[ei][2], (0.0, 1.0))                                 # the rim stays in its plane
        for ei in diagonals:
            self.assertIs(False, hard[ei])
            r = math.hypot(mid[ei][0], mid[ei][1])
            self.assertGreater(r, 0.99); self.assertLess(r, 1.0005)
            self.assertAlmostEqual(0.5, mid[ei][2], delta=1e-12)
        # a dial with three vertices left rounds nothing: three sides of eight would be a dent, not a rounder funnel
        self.assertEqual([], plan(P, FV, EV, EF, [True] * len(EV), True, 3, 1e-4)[1])
        self.assertEqual([], plan(P, FV, EV, EF, [True] * len(EV), True, 23, 1e-4)[1])
        self.assertEqual(24, len(plan(P, FV, EV, EF, [True] * len(EV), True, 24, 1e-4)[1]))
        self.assertEqual([], plan(P, FV, EV, EF, [True] * len(EV), True, 0, 1e-4)[1])
        # a later pass reads the smooth flags instead of measuring: every edge marked hard = eight flat panels again
        again = plan(P, FV, EV, EF, [False] * len(EV), False, 1000, 1e-4)
        self.assertIsNone(again[0])
        self.assertEqual(sorted(rims), again[1])                                  # the outline still rounds; the panels stay flat

    def test_a_regular_dome_takes_whole_rings_when_the_pass_may_relax(self):
        # 3 rings of 8 panels and an apex, welded: 25 vertices, 64 edges in eight classes of 8 (rings, uprights, diagonals,
        # spokes). "Down to half the threshold" makes one group of the five most bent classes: 40 edges or nothing. A pass
        # that may relax (a quarter of the dial still unspent) groups within 25 %, then 10 % - whole classes of 8, never
        # part of one.
        plan = NAMESPACE["_add_plan"]
        n = 8; P = []
        for k in range(3):
            a = math.radians(30.0 * k)
            P += [(math.cos(a) * math.cos(2 * math.pi * i / n), math.cos(a) * math.sin(2 * math.pi * i / n), math.sin(a)) for i in range(n)]
        P.append((0.0, 0.0, 1.0))
        FV = []
        for k in range(2):
            for i in range(n):
                j = (i + 1) % n
                FV += [[k * n + i, k * n + j, (k + 1) * n + j], [k * n + i, (k + 1) * n + j, (k + 1) * n + i]]
        FV += [[2 * n + i, 2 * n + (i + 1) % n, 3 * n] for i in range(n)]
        EV, EF = self._mesh(P, FV)
        def classes(take):
            count = {}
            for ei in take:
                a, b = EV[ei]
                key = "spoke" if max(a, b) == 3 * n else "ring%d" % (a // n) if a // n == b // n else ("up%d" if a % n == b % n else "diag%d") % min(a // n, b // n)
                count[key] = count.get(key, 0) + 1
            return count
        smooth = [True] * len(EV)
        for budget in (8, 16, 25, 33, 39):
            self.assertEqual([], plan(P, FV, EV, EF, smooth, True, budget, 1e-4)[1], budget)
        self.assertEqual({"ring0": 8, "diag0": 8, "ring1": 8, "diag1": 8, "spoke": 8}, classes(plan(P, FV, EV, EF, smooth, True, 40, 1e-4)[1]))
        self.assertEqual([], plan(P, FV, EV, EF, smooth, True, 8, 1e-4, True)[1])            # the two most bent classes are 3 % apart: 16 or nothing
        self.assertEqual({"ring0": 8, "diag0": 8}, classes(plan(P, FV, EV, EF, smooth, True, 16, 1e-4, True)[1]))
        self.assertEqual({"ring0": 8, "diag0": 8, "diag1": 8}, classes(plan(P, FV, EV, EF, smooth, True, 25, 1e-4, True)[1]))
        self.assertEqual({"ring0": 8, "diag0": 8, "ring1": 8, "diag1": 8}, classes(plan(P, FV, EV, EF, smooth, True, 33, 1e-4, True)[1]))
        # where the first grouping fits, relaxing changes nothing
        self.assertEqual(plan(P, FV, EV, EF, smooth, True, 40, 1e-4)[1], plan(P, FV, EV, EF, smooth, True, 40, 1e-4, True)[1])
        # the eight-sided tube's rim and diagonals are 5 % apart: still 24 or nothing, relaxed or not
        P, FV = self._tube(8); EV, EF = self._mesh(P, FV)
        self.assertEqual([], plan(P, FV, EV, EF, [True] * len(EV), True, 23, 1e-4, True)[1])
        # ... and the script relaxes only while a quarter of the dial is unspent
        self.assertIn("added, need = _add_pass(me, first, left, dim * _ADD_TOL, 4 * left >= target - v0)", SOURCE)

    def test_a_dial_too_small_is_told_the_smallest_step_and_the_dial_it_needs(self):
        plan = NAMESPACE["_add_plan"]; dial_for = NAMESPACE["_add_dial_for"]
        P, FV = self._tube(8); EV, EF = self._mesh(P, FV)
        for budget in (0, 8, 23):
            self.assertEqual(([], 24), plan(P, FV, EV, EF, [True] * len(EV), True, budget, 1e-4, True)[1::2], budget)
        self.assertEqual(0, plan(P, FV, EV, EF, [True] * len(EV), True, 24, 1e-4, True)[3])      # it fits: no step to name
        # the dial that step needs, by the tier's own target formula - when the dial reaches that far: 16 welded vertices
        # and 24 more would be -150 %, past the dial's end at -100
        self.assertEqual(0, dial_for(16, 24))
        self.assertEqual(25, dial_for(33, 8))
        for v0, need in ((25, 16), (33, 8), (1722, 1), (7, 3), (1000, 999), (1000, 1000), (16, 16)):
            p = dial_for(v0, need)
            self.assertTrue(1 <= p <= 100, (v0, need, p))
            self.assertGreaterEqual(int(v0 * (1.0 - (-p) / 100.0)) - v0, need)
            if p > 1:
                self.assertLess(int(v0 * (1.0 - (-(p - 1)) / 100.0)) - v0, need)
        self.assertEqual(0, dial_for(1000, 1001))                                                 # more than -100 % gives
        self.assertIn("more than the dial's -100% gives", SOURCE)
        # a flat part has nothing to round: no step either
        P = [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (1.0, 1.0, 0.0), (0.0, 1.0, 0.0)]; FV = [[0, 1, 2], [0, 2, 3]]
        EV, EF = self._mesh(P, FV)
        self.assertEqual(([], 0), plan(P, FV, EV, EF, [True] * len(EV), True, 1000, 1e-4, True)[1::2])
        # the three endings of a part's line
        for text in ('_how = "vertices added"', '"none added: the smallest step is %d vertices, %s"', '_how = "none added: nothing to round"'):
            self.assertIn(text, SOURCE)

    def test_a_box_keeps_its_edges_and_gains_nothing(self):
        plan = NAMESPACE["_add_plan"]
        P = [(x, y, z) for z in (0.0, 1.0) for y in (0.0, 1.0) for x in (0.0, 1.0)]
        quads = [(0, 2, 3, 1), (4, 5, 7, 6), (0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5)]
        FV = []
        for a, b, c, d in quads:
            FV += [[a, b, c], [a, c, d]]
        EV, EF = self._mesh(P, FV)
        hard, take, mid, need = plan(P, FV, EV, EF, [True] * len(EV), True, 1000, 1e-4)
        self.assertEqual([], take)
        self.assertEqual(12, sum(1 for h in hard if h is True))                   # the box's edges, 90 degrees
        self.assertEqual(6, sum(1 for h in hard if h is False))                   # the six diagonals, flat
        self.assertTrue(all(m is None for m in mid))

    def test_an_outline_rounds_through_a_shallow_turn_and_keeps_a_corner(self):
        plan = NAMESPACE["_add_plan"]
        # a flat fan of eight triangles: the rim turns 45 degrees at every vertex - an outline, rounded; the spokes are flat
        P = [(0.0, 0.0, 0.0)] + [(math.cos(math.pi * i / 4), math.sin(math.pi * i / 4), 0.0) for i in range(8)]
        FV = [[0, 1 + i, 1 + (i + 1) % 8] for i in range(8)]
        EV, EF = self._mesh(P, FV)
        hard, take, mid, need = plan(P, FV, EV, EF, [True] * len(EV), True, 1000, 1e-4)
        rim = [ei for ei, fs in enumerate(EF) if len(fs) == 1]
        self.assertEqual(sorted(rim), take)
        for ei in rim:
            self.assertGreater(math.hypot(mid[ei][0], mid[ei][1]), 0.99)
            self.assertEqual(0.0, mid[ei][2])
        # a flat square of two triangles: every corner of its outline turns 90 degrees - kept, and nothing to add
        P = [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (1.0, 1.0, 0.0), (0.0, 1.0, 0.0)]
        FV = [[0, 1, 2], [0, 2, 3]]
        EV, EF = self._mesh(P, FV)
        self.assertEqual([], plan(P, FV, EV, EF, [True] * len(EV), True, 1000, 1e-4)[1])

    def test_a_face_without_area_and_an_edge_without_length_are_passed_over(self):
        plan = NAMESPACE["_add_plan"]
        P, FV = self._tube(8)
        P = P + [P[0]]                              # a vertex on vertex 0, and a sliver face between them
        FV = FV + [[0, 16, 1]]
        EV, EF = self._mesh(P, FV)
        hard, take, mid, need = plan(P, FV, EV, EF, [True] * len(EV), True, 1000, 1e-4)
        zero = [ei for ei, (a, b) in enumerate(EV) if {a, b} == {0, 16}]
        self.assertEqual(1, len(zero))
        self.assertNotIn(zero[0], take)
        self.assertTrue(all(m is None or all(c == c and abs(c) < 2.0 for c in m) for m in mid))   # no nan, nothing flung away


class DissolveOrderGuard(unittest.TestCase):
    # 2026-10-12: the chunked _dissolve_limited handed each cell's edges and verts to bmesh.ops.dissolve_limit in
    # Python SET order - by object address, different in every Blender process - and a limited dissolve is greedy
    # over that order. The Lab goldens recorded three dissolve counts for one part in three runs. The lists are
    # sorted by element index, after an index refresh; this keeps a `list(_es)` from coming back.
    def test_the_chunked_dissolve_hands_blender_its_cells_in_index_order(self):
        start = SOURCE.index("def _dissolve_limited(")
        body = SOURCE[start:SOURCE.index("\n_lap(", start)]
        self.assertIn("sorted(_es, key=lambda _e: _e.index)", body)
        self.assertIn("sorted(_vs, key=lambda _v: _v.index)", body)
        self.assertNotIn("list(_es)", body)
        self.assertNotIn("list(_vs)", body)
        self.assertLess(body.index("index_update()"), body.index("_jobs = []"), "indices are refreshed before the cells are gathered")


class RailingTierGuard(unittest.TestCase):
    # 2026-11-12 (user: "add Railing as a new reducible classification"): railingreduce=@<names>|<percent> is parsed right
    # after windowreduce, its names join _role_marked, and the RAILING tier runs right after SHROUD as a SOUP tier (no weld).
    # The C# port (BlenderVehicleRig) mirrors the three; this keeps the script's side.
    def test_railing_is_parsed_after_window_marked_and_a_soup_tier_after_shroud(self):
        win = SOURCE.index('_tagged_names_pct(argv, "windowreduce")')
        rai = SOURCE.index('_tagged_names_pct(argv, "railingreduce")')
        self.assertLess(win, rai)
        self.assertIn("shroud_names, window_names, railing_names,", SOURCE)
        loop = SOURCE[SOURCE.index("for _rlabel, _rnames, _rpct in ("):]
        loop = loop[:loop.index(chr(10))]
        self.assertIn('("SHROUD", shroud_names, shroud_reduce), ("RAILING", railing_names, railing_reduce), ("CHAIN"', loop)
        self.assertIn('_weld = _rlabel not in ("RIGGING", "SHROUD", "RAILING", "CHAIN")', SOURCE)   # CHAIN joined the soup tiers 2026-11-25

    def test_railingreduce_tag_carries_the_names_file_and_the_percent(self):
        tag = NAMESPACE["_tagged_names_pct"]
        self.assertEqual(("@C:/p/x_railing.txt", 60.0), tag(["rig", "windowreduce=@w.txt|10", "railingreduce=@C:/p/x_railing.txt|60"], "railingreduce"))
        self.assertEqual(("", 0.0), tag(["rig", "windowreduce=@w.txt|10"], "railingreduce"))


class ChainTierGuard(unittest.TestCase):
    # 2026-11-25 (user: "add an additional Reduce group called Chains"): chainreduce=@<names>|<percent> is parsed right after
    # railingreduce, its names join _role_marked, and the CHAIN tier runs right after RAILING as a SOUP tier (no weld).

    def test_chain_is_parsed_after_railing_marked_and_a_soup_tier_after_railing(self):
        rai = SOURCE.index('_tagged_names_pct(argv, "railingreduce")')
        cha = SOURCE.index('_tagged_names_pct(argv, "chainreduce")')
        two = SOURCE.index('a.startswith("twosided=")')
        self.assertLess(rai, cha); self.assertLess(cha, two)
        self.assertIn("chain_names, deck_names, secondaries_names):", SOURCE)   # DECK joined after CHAIN 2026-11-27, SECONDARIES after DECK 2026-12-03
        self.assertIn('("RAILING", railing_names, railing_reduce), ("CHAIN", chain_names, chain_reduce), ("STRUCTURE"', SOURCE)
        self.assertIn('_weld = _rlabel not in ("RIGGING", "SHROUD", "RAILING", "CHAIN")', SOURCE)

    def test_chainreduce_tag_carries_the_names_file_and_the_percent_and_is_nothing_when_absent(self):
        tag = NAMESPACE["_tagged_names_pct"]
        self.assertEqual(("@C:/p/x_chain.txt", 85.0), tag(["rig", "railingreduce=@r.txt|10", "chainreduce=@C:/p/x_chain.txt|85"], "chainreduce"))
        self.assertEqual(("", 0.0), tag(["rig", "railingreduce=@r.txt|10"], "chainreduce"))


class DeckTierGuard(unittest.TestCase):
    # 2026-11-27 (user: "could you add one additional Reduce group called Deck"): deckreduce=@<names>|<percent> is parsed right
    # after chainreduce, its names join _role_marked, and the DECK tier runs right after BODY as a WELD tier.

    def test_deck_is_parsed_after_chain_marked_and_a_weld_tier_after_body(self):
        cha = SOURCE.index('_tagged_names_pct(argv, "chainreduce")')
        dck = SOURCE.index('_tagged_names_pct(argv, "deckreduce")')
        two = SOURCE.index('a.startswith("twosided=")')
        self.assertLess(cha, dck); self.assertLess(dck, two)
        self.assertIn("chain_names, deck_names, secondaries_names):", SOURCE)
        self.assertIn('("BODY", body_names, body_reduce), ("DECK", deck_names, deck_reduce), ("OAR"', SOURCE)
        self.assertIn('_weld = _rlabel not in ("RIGGING", "SHROUD", "RAILING", "CHAIN")', SOURCE)   # DECK is not among them: it welds

    def test_deckreduce_tag_carries_the_names_file_and_the_percent_and_is_nothing_when_absent(self):
        tag = NAMESPACE["_tagged_names_pct"]
        self.assertEqual(("@C:/p/x_deck.txt", 35.0), tag(["rig", "chainreduce=@c.txt|10", "deckreduce=@C:/p/x_deck.txt|35"], "deckreduce"))
        self.assertEqual(("", 0.0), tag(["rig", "chainreduce=@c.txt|10"], "deckreduce"))


class SecondariesTierGuard(unittest.TestCase):
    # 2026-12-03 (user: "create an extra reduce group called secondaries"): secondariesreduce=@<names>|<percent> is parsed right
    # after deckreduce, its names join _role_marked, and the SECONDARIES tier runs right after GUN as a WELD tier.

    def test_secondaries_is_parsed_after_deck_marked_and_a_weld_tier_after_gun(self):
        dck = SOURCE.index('_tagged_names_pct(argv, "deckreduce")')
        sec = SOURCE.index('_tagged_names_pct(argv, "secondariesreduce")')
        two = SOURCE.index('a.startswith("twosided=")')
        self.assertLess(dck, sec); self.assertLess(sec, two)
        self.assertIn("chain_names, deck_names, secondaries_names):", SOURCE)
        self.assertIn('("GUN", gun_names, gun_reduce), ("SECONDARIES", secondaries_names, secondaries_reduce), ("WINDOW"', SOURCE)
        self.assertIn('_weld = _rlabel not in ("RIGGING", "SHROUD", "RAILING", "CHAIN")', SOURCE)   # SECONDARIES is not among them: it welds

    def test_secondariesreduce_tag_carries_the_names_file_and_the_percent_and_is_nothing_when_absent(self):
        tag = NAMESPACE["_tagged_names_pct"]
        self.assertEqual(("@C:/p/x_secondaries.txt", 45.0), tag(["rig", "deckreduce=@d.txt|10", "secondariesreduce=@C:/p/x_secondaries.txt|45"], "secondariesreduce"))
        self.assertEqual(("", 0.0), tag(["rig", "deckreduce=@d.txt|10"], "secondariesreduce"))

    def test_a_two_sided_tube_on_the_Barrel_bone_is_measured_with_the_barrel(self):
        # the Gun group's Two-sided box (2026-12-03): the join records the two-sided meshes on the Barrel bone by the name it
        # gives them, and the breech clearance takes them for barrel, not for ground
        join = SOURCE[SOURCE.index("def _join_per_bone():"):SOURCE.index("_guard(_join_per_bone)")]
        self.assertIn('if bname.startswith("__two__") and bone_of.get(bname[7:]) == "Barrel":', join)
        self.assertIn("_two_on_barrel.add(m0.name)", join)
        self.assertLess(join.index('m0.name = "Mesh_" + bname'), join.index("_two_on_barrel.add(m0.name)"))
        clear = SOURCE[SOURCE.index('_barrel_meshes = {"Mesh_Barrel"} | _two_on_barrel'):SOURCE.index("VEHICLE RECOIL *** WARNING: at full recoil")]
        self.assertIn("o.name not in _barrel_meshes]", clear)
        self.assertIn("o.name in _barrel_meshes]", clear)
        self.assertNotIn("_barrel_mesh]", SOURCE)   # the single-name lookup is gone


class CaterpillarDialGuard(unittest.TestCase):
    # 2026-12-24 (user: "could you make the catapilar a reducable group"): caterpillarreduce=<percent> is parsed right after
    # secondariesreduce, never below 0; STATIC tracks are a WELD tier right after WHEEL, under the names taken before track_names
    # is emptied; rigid links cut their template link (_reduce_link) in a scene of its own; the conveyor says the dial is not applied.

    def test_the_dial_is_parsed_after_secondaries_and_reduces_only(self):
        sec = SOURCE.index('_tagged_names_pct(argv, "secondariesreduce")')
        cat = SOURCE.index('caterpillar_reduce = max(0.0, _tagged_reduce_pct(argv, "caterpillarreduce"))')
        two = SOURCE.index('a.startswith("twosided=")')
        self.assertLess(sec, cat); self.assertLess(cat, two)
        pct = NAMESPACE["_tagged_reduce_pct"]
        self.assertEqual(45.0, pct(["rig", "gunreduce=10", "caterpillarreduce=45"], "caterpillarreduce"))
        self.assertEqual(0.0, pct(["rig", "gunreduce=10"], "caterpillarreduce"))
        self.assertEqual(95.0, pct(["rig", "caterpillarreduce=150"], "caterpillarreduce"))
        self.assertEqual(0.0, max(0.0, pct(["rig", "caterpillarreduce=-30"], "caterpillarreduce")))   # the script's own max(): no ADD pass
        self.assertRaises(ValueError, pct, ["rig", "caterpillarreduce=nan"], "caterpillarreduce")

    def test_static_tracks_are_a_weld_tier_after_wheel_under_the_names_taken_before_they_are_emptied(self):
        block = SOURCE[SOURCE.index("caterpillar_static_names = []"):SOURCE.index("# ---- rigfast mode")]
        self.assertLess(block.index("caterpillar_static_names = list(track_names)"), block.index("track_names = []"))
        self.assertIn("elif caterpillar_reduce > 0.5 and track_names and not tread_links:", block)   # the conveyor: said, not applied
        self.assertIn("VEHICLE CATERPILLAR: the reduce dial (%.0f%%) is not applied to a conveyor tread", block)
        self.assertIn('("WHEEL", wheel_names, wheel_reduce), ("CATERPILLAR", caterpillar_static_names, caterpillar_reduce), ("TURRET"', SOURCE)
        self.assertIn('_weld = _rlabel not in ("RIGGING", "SHROUD", "RAILING", "CHAIN")', SOURCE)   # CATERPILLAR is not among them: it welds

    def test_the_template_link_is_cut_in_a_scene_of_its_own_and_its_copies_stay_inside_their_cells(self):
        fn = SOURCE[SOURCE.index("def _reduce_link(bo, keep, lv, owner, pct):"):SOURCE.index("def _tread_circuit_cycles(")]
        body = fn[fn.index('"""', fn.index('"""') + 3) + 3:]            # past the docstring, which names the call it avoids
        self.assertNotIn("evaluated_depsgraph_get", body)                 # that call evaluates every object of the working scene
        self.assertIn("sc.view_layers[0].update()", body); self.assertIn("dg = sc.view_layers[0].depsgraph", body)
        self.assertIn("bpy.data.scenes.remove(sc)", body); self.assertIn("bpy.data.objects.remove(ob, do_unlink=True)", body)
        self.assertLess(body.index("bmesh.ops.triangulate(rb"), body.index("bmesh.ops.remove_doubles(rb"))   # triangles before the weld
        self.assertIn("target = max(8, int(vmid * (1.0 - pct / 100.0)))", body)
        self.assertIn("dm.ratio = max(0.02, float(target) / float(vmid))", body)
        links = SOURCE[SOURCE.index("_cat_on = caterpillar_reduce > 0.5"):SOURCE.index("# HYBRID LINK/SHUTTLE SPLIT")]
        self.assertIn("_reduce_link(_bo, _keep, _lv, o, caterpillar_reduce)", links)
        self.assertIn("_ds, _hv = max(-_hl, min(_hl, _nv.co.x)), _nv.co.z", links)   # a copy never reaches past its cell's ends
        self.assertIn("bpy.data.meshes.remove(_rme)", links)


class TreadLinkCountGuard(unittest.TestCase):
    # 2026-12-25 (a half-track whose tracks are smooth bands with painted links: "I want them to move correctly ... like the other
    # tracked units"): treadlinks=<n> cuts each track into n rigid links whatever the band measures. It is read only beside
    # treadmode=links; it keeps the band as modelled, enters the link block without a measured pitch, takes the centre line from
    # the middle of the band's thickness and the template from the middle of the ground run, and levels the template by its own
    # vertices. Without it nothing changes: every rule is gated on the count. These are guards on the script's text; what the
    # rules DO is held by the C# port's unit tests and by the drill, which compares the two.

    def test_the_count_is_one_to_three_digits_after_the_tag(self):
        count = NAMESPACE["_tread_link_count"]
        self.assertEqual(49, count(["rig", "treadmode=links", "treadlinks=49"]))
        self.assertEqual(7, count(["  treadlinks=7\t"]))                 # strip(), as every tag
        self.assertEqual(999, count(["treadlinks=999"]))
        self.assertEqual(0, count(["rig", "treadmode=links"]))
        for bad in ("treadlinks=1000", "treadlinks=", "treadlinks=4x", "treadlinks=-4", "treadlinks=+4", "treadlinks=\uff14\uff19", "xtreadlinks=49"):
            with self.subTest(bad=bad):
                self.assertEqual(0, count([bad]))                        # anything else is not this argument
        self.assertEqual(12, count(["treadlinks=x", "treadlinks=12", "treadlinks=30"]))   # the first well-formed one
        self.assertIn("tread_link_count = _tread_link_count(argv) if tread_links else 0", SOURCE)   # rigid links that run, nothing else

    def test_a_count_keeps_the_band_and_enters_the_link_block_without_a_measured_pitch(self):
        self.assertIn("if tread_links and (_fund > 0.03 or tread_link_count > 0):", SOURCE)         # _band0: the template is cut from it
        self.assertIn("_counted = tread_link_count > 0", SOURCE)
        self.assertIn("if _fund_p > 0.03 or _counted:", SOURCE)
        block = SOURCE[SOURCE.index("_counted = tread_link_count > 0"):SOURCE.index("# HYBRID LINK/SHUTTLE SPLIT")]
        first = block.index("_L = _S[_M]")                                 # the belt's own length, before the centre-line refit
        # the link is the loop over the links that will be made: at least 4, at most what the bone wall leaves
        made = block.index("_fund_p = _L / max(4, min(tread_link_count, _rigid_budget))")
        self.assertLess(first, made); self.assertLess(made, block.index("_s_of = _project(_pts, _S)"))
        said = block.index("RIGID LINKS count: %d link(s) asked by 'Links per track'; the measured link %s")
        self.assertLess(first, said); self.assertLess(said, made)          # printed with the MEASURED link, before the count replaces it
        self.assertIn('("is %.3f" % _fund_p) if _fund_p > 0.03 else "was not found"', block)
        self.assertIn("_nl = max(4, tread_link_count if _counted else int(round(_L / _fund_p)))", block)
        self.assertLess(block.index("_nl = max(4, tread_link_count if _counted"), block.index("if _nl > _link_budget:"))   # the bone wall still caps it

    def test_a_counted_treads_centre_line_is_the_middle_of_the_thickness(self):
        block = SOURCE[SOURCE.index("_counted = tread_link_count > 0"):SOURCE.index("# HYBRID LINK/SHUTTLE SPLIT")]
        mean = block.index("_ctr_pts.append(Vector((_cbx[_i] / _cbc[_i], 0.0, _cbz[_i] / _cbc[_i])))")
        mid = block.index("_ctr_pts.append(None if _lo is None else _pts[_m] + _nrm[_m] * (0.5 * (_lo + _hi)))")
        fill = block.index("for _i in range(_M):   # fill gaps from circular neighbors")
        self.assertLess(mean, mid); self.assertLess(mid, fill)             # over the mean, before the gaps are filled
        self.assertIn("if _counted:", block[mean:mid])
        own = block[mean:mid]
        self.assertIn("_bi = min(_M - 1, int(_s_of[_vi] / _L * _M))", own)  # the sample the mean puts the vertex in
        self.assertIn("_hof.append(Vector((_v.co[0] - _pts[_bi].x, 0.0, _v.co[2] - _pts[_bi].z)).dot(_nrm[_bi]))", own)   # along the path's normal there
        self.assertIn("return Vector((-_tp.z, 0.0, _tp.x))", own)
        # strays are clipped to the fifth and ninety-fifth percentile of all the tread's heights before the thickness is taken
        self.assertIn("_srt = sorted(_hof); _clip = int(0.05 * (len(_srt) - 1))", own)
        self.assertIn("_qlo = _srt[_clip] + 0.0; _qhi = _srt[len(_srt) - 1 - _clip] + 0.0", own)
        clip = own.index("_h = min(max(_hof[_vi], _qlo), _qhi)")
        self.assertLess(clip, own.index("if _hlo[_bi] is None or _h < _hlo[_bi]:"))
        # the window: the band's longest edge each side, in samples, never more than the loop
        self.assertIn("_wn = max((o.data.vertices[_e.vertices[0]].co - o.data.vertices[_e.vertices[1]].co).length for _e in o.data.edges)", own)
        self.assertIn("_kw = min(_M, int(_wn / (_L / _M)) + 1)", own)
        self.assertIn("for _k in range(-_kw, _kw + 1):", own)
        # and the offset is smoothed once, by the window every tread has
        self.assertEqual(1, block.count("_dsm = [sum(("))

    def test_a_counted_treads_template_is_read_off_the_path_and_off_what_the_band_covers(self):
        block = SOURCE[SOURCE.index("_counted = tread_link_count > 0"):SOURCE.index("# HYBRID LINK/SHUTTLE SPLIT")]
        rule = block.index("_tj = min(_cand, key=lambda _j:")              # the measured rule first, the ground run's link over it
        low = block.index("_low = [_zs[_j] <= _zlo + 0.1 * (_zhi - _zlo) for _j in range(_nl)]")   # by the path alone: no face in it
        self.assertLess(rule, low); self.assertIn("if _counted:", block[rule:low])
        self.assertIn("_zs = [sum(_frame_of[_j * _kph + _q][1].z for _q in range(_kph)) for _j in range(_nl)]", block)   # every cell of a link
        self.assertIn("_run_n, _run_0 = (_nl, 0) if all(_low) else (0, 0)", block)
        self.assertIn("if _n > _run_n:", block)                            # the first of two equal runs
        # cover: the samples from the first to the last a face's vertices project to, the loop's seam included
        self.assertIn("_scell = [min(_NC - 1, int(((_S[_m] + _best_off) % _L) / _cellL)) for _m in range(_M)]", block)
        self.assertIn("_ss = sorted(_s_of[_v.index] for _v in _f.verts)", block)
        self.assertIn("if _ss[-1] - _ss[0] > 0.5 * _L:", block)
        self.assertIn("_m0 = _bs.bisect_left(_S, min(_sv for _sv in _ss if _sv > 0.5 * _L))", block)
        self.assertIn("_m1 = _bs.bisect_right(_S, max(_sv for _sv in _ss if _sv <= 0.5 * _L))", block)
        self.assertIn("_span = list(range(_m0, _M)) + list(range(0, min(_m1, _M)))", block)
        self.assertIn("_span = range(_bs.bisect_left(_S, _ss[0]), min(_bs.bisect_right(_S, _ss[-1]), _M))", block)
        # Whole: every sample of every cell. Covered: at least one sample in every cell.
        self.assertIn("_whole = [all(_n_in[_j * _kph + _q] > 0 and _n_cov[_j * _kph + _q] == _n_in[_j * _kph + _q] for _q in range(_kph)) for _j in range(_nl)]", block)
        self.assertIn("_covered = [all(_n_cov[_j * _kph + _q] > 0 for _q in range(_kph)) for _j in range(_nl)]", block)
        # the run's whole link, else its covered link - nearest the middle, the earlier at the same distance
        run = block.index("_zone = [_i for _i in range(_run_n) if _whole[(_run_0 + _i) % _nl]]")
        any_ = block.index("_zone = [_i for _i in range(_run_n) if _covered[(_run_0 + _i) % _nl]]")
        take = block.index("_tj = (_run_0 + min(_zone, key=lambda _i: (abs(_i - _im), _i))) % _nl")
        self.assertLess(run, any_); self.assertLess(any_, take)
        self.assertIn("if not _zone:", block[run:any_])
        self.assertIn("_im = (_run_n - 1) // 2\r\n" if "\r\n" in SOURCE else "_im = (_run_n - 1) // 2\n", block)
        self.assertIn("if _zone:", block[any_:take])
        self.assertIn("elif not _covered[_tj]:", block[take:])
        self.assertIn("_counted and len(set(_instanced_cells)) != _NC", block)
        # the template's source faces are the ones that reach its cell
        src = block.index("_src = [_f for _cq in ((_tc - 1) % _NC, _tc, (_tc + 1) % _NC) for _f in _faces_of.get(_cq, [])]")
        self.assertIn("_src = list(_reach.get(_tc, []))", block[src:src + 600])
        self.assertIn("_reach.setdefault(_last, []).append(_f)", block)

    def test_a_counted_template_is_level_until_the_cut_and_then_levelled_by_its_own_vertices(self):
        block = SOURCE[SOURCE.index("_counted = tread_link_count > 0"):SOURCE.index("# HYBRID LINK/SHUTTLE SPLIT")]
        self.assertIn("if _ins and not _counted:", block)                  # no fit over the subdivided band's vertices
        fit = block.index("if _counted and _keep:")
        self.assertLess(block.index("_keep = [_f for _f in _bo.faces if all("), fit)
        self.assertLess(fit, block.index('print("VEHICLE tread \'%s\' rigid template cell %d:'))   # before the line that prints the slope
        own = block[fit:block.index('print("VEHICLE tread \'%s\' rigid template cell %d:')]
        self.assertIn("if _v not in _tvs:", own)                           # each vertex once, in the faces' order
        self.assertIn("_tvs[_v] = _lb[_v]", own)
        self.assertIn("_slope = sum((_d - _mds) * (_h - _mhv) for _d, _h in _fit) / _sxx if _sxx > 1e-12 else 0.0", own)

    def test_rigid_links_without_a_pitch_or_a_count_say_what_to_set(self):
        tail = SOURCE[SOURCE.index("skinned (carrier blend fallback)"):SOURCE.index('md = o.modifiers.new("Armature", \'ARMATURE\'); md.object = arm', SOURCE.index("skinned (carrier blend fallback)"))]
        self.assertIn("if tread_links and _rigid_budget >= 4:", tail)      # not where a count would end in the "at least 4 bones" error
        self.assertIn("no measurable link pitch, so Rigid links did not rebuild it - the band rides the carriers. Set 'Links per track' to cut it into that many links (the bone wall leaves %d per track).", tail)
        self.assertIn("% (o.name, _rigid_budget))", tail)


class TurretFloorGuard(unittest.TestCase):
    # 2026-12-03 (user: "regarding turret, I think they should always be closed if it's detected they are open on the underside
    # so you won't see the deck"): the floor's ear clipping on whole-number outlines - every product and sum exact, one answer.
    # Tests/VehicleRigTurretFloorTests.cs holds BlenderVehicleRig.TurretFloorEars to the SAME lists. The floor itself needs
    # Blender (fx_turret_floor in the vehicle_rig drill); the last test keeps the wiring around it.
    CASES = [("0,0 1,0 1,1 0,1", "3,0,1 1,2,3"), ("0,0 2,0 0,2", "0,1,2"),
             ("0,0 3,0 3,3 2,3 2,1 1,1 1,3 0,3", "1,2,3 1,3,4 0,1,4 0,4,5 7,0,5 5,6,7"),
             ("0,0 8,0 8,4 7,4 7,1 5,1 5,4 4,4 4,1 2,1 2,4 0,4", "1,2,3 1,3,4 0,1,4 0,4,5 5,6,7 5,7,8 0,5,8 0,8,9 11,0,9 9,10,11"),
             ("0,0 1,0 2,0 2,2 0,2", "4,0,1 4,1,2 2,3,4"),
             ("0,0 4,0 4,4 2,4 2,6 2,4 0,4", "none"), ("0,0 3,0 4,2 0,4 2,1 3,4", "none"),
             ("0,0 1,1 1,0 0,1", "none"), ("0,0 0,1 1,1 1,0", "none"), ("0,0 1,0 2,0", "none")]

    def test_an_outline_is_cut_into_the_same_triangles_as_the_port(self):
        ears = NAMESPACE["_turret_floor_ears"]
        for outline, expected in self.CASES:
            pts = [tuple(float(c) for c in p.split(",")) for p in outline.split(" ")]
            got = ears([p[0] for p in pts], [p[1] for p in pts])
            self.assertEqual(expected, "none" if got is None else " ".join("%d,%d,%d" % t for t in got), outline)

    def test_the_port_holds_the_same_cases(self):
        port = (SCRIPT.parents[2] / "Tests" / "VehicleRigTurretFloorTests.cs").read_text(encoding="utf-8")
        for outline, expected in self.CASES:
            self.assertIn('[InlineData("%s", "%s")]' % (outline, expected), port)

    def test_the_floor_runs_on_the_turret_meshes_after_the_fix_and_before_the_two_sided_pass(self):
        join = SOURCE[SOURCE.index("def _join_per_bone():"):SOURCE.index("_guard(_join_per_bone)")]
        self.assertIn('        if bname.startswith("__two__") and bone_of.get(bname[7:]) == "Turret":\n            _on_turret.add(m0.name)', join)   # only with the Turret group's 2-sided box (user 2026-12-04)
        self.assertNotIn('bname == "Turret"', join)
        self.assertIn("_on_turret.add(m0.name)", join)
        call = SOURCE.index("for _tfo in [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.polygons and o.name in _on_turret]:")
        self.assertLess(SOURCE.index("if fix_inside_out:"), call)
        self.assertLess(call, SOURCE.index('_two_targets = [o for o in _dall if o.name.startswith("Mesh___two__")]'))
        self.assertLess(SOURCE.index("def _turret_floor(o):"), call)


class TurretTierGuard(unittest.TestCase):
    # 2026-10-16 (user: "could you add a turret reduce slider"): turretreduce=<percent> is parsed right after gunreduce
    # and the TURRET tier runs in the tier loop right before GUN, on the positional turret_names - both before the
    # Turret bone is measured. The C# port (BlenderVehicleRig) mirrors both orders; this keeps the script's side.
    def test_turretreduce_is_parsed_after_gunreduce_and_the_tier_runs_before_gun(self):
        gun = SOURCE.index('gun_reduce = _tagged_reduce_pct(argv, "gunreduce")')
        tur = SOURCE.index('turret_reduce = _tagged_reduce_pct(argv, "turretreduce")')
        win = SOURCE.index('_tagged_names_pct(argv, "windowreduce")')
        self.assertLess(gun, tur); self.assertLess(tur, win)
        loop = SOURCE[SOURCE.index("for _rlabel, _rnames, _rpct in ("):]
        loop = loop[:loop.index(chr(10))]
        self.assertIn('("WHEEL", wheel_names, wheel_reduce), ("CATERPILLAR", caterpillar_static_names, caterpillar_reduce), ("TURRET", turret_names, turret_reduce), ("GUN", gun_names, gun_reduce)', loop)   # CATERPILLAR (static tracks, 2026-12-24) sits between WHEEL and TURRET
        self.assertLess(SOURCE.index("for _rlabel, _rnames, _rpct in ("), SOURCE.index("tc, ts = _combined_bbox(turret_names)"))
        self.assertEqual(35.5, NAMESPACE["_tagged_reduce_pct"](["rig", "turretreduce=35.5", "gunreduce=10"], "turretreduce"))


class BoneBudgetGuard(unittest.TestCase):
    def test_the_cap_removes_only_the_excess_and_keeps_weighted_leaves(self):
        from types import SimpleNamespace
        rig_source = (SCRIPT.parent / "rig_anim.py").read_text(encoding="utf-8")
        fn = next(n for n in ast.parse(rig_source).body if isinstance(n, ast.FunctionDef) and n.name == "_zero_weight_leaves_for_cap")
        scope = {}
        exec(compile(ast.Module(body=[fn], type_ignores=[]), "rig_anim.py", "exec"), scope)
        choose = scope[fn.name]
        bones = [SimpleNamespace(name="Root", children=[1])] + [SimpleNamespace(name="Leaf%03d" % i, children=[]) for i in range(126)]
        self.assertEqual(["Leaf000"], choose(bones, {"Root"}, 126))
        self.assertEqual([], choose(bones[:126], {"Root"}, 126))
        self.assertEqual(["Leaf001"], choose(bones, {"Root", "Leaf000"}, 126))

    def test_the_fast_path_checks_its_finished_skeleton_before_export(self):
        fast = SOURCE[SOURCE.index('    def _fast():'):SOURCE.index('    _guard(_fast)')]
        self.assertIn('_bone_wall_check(arm)', fast)
        self.assertLess(fast.index('_bone_wall_check(arm)'), fast.index('bpy.ops.export_scene.gltf('))

    # 2026-09-28 (the wall corrected): the engine breaks past bone INDEX 127, so one budget of 126 in vehicle_rig.py and
    # rig_anim.py, and in their C# ports, whose log lines the drills hold to the scripts' own. A budget that drifts in
    # one place (240 again) sends a rig past the wall without a word.
    def test_one_bone_budget_of_126_in_both_scripts_and_both_ports(self):
        editor = SCRIPT.parent.parent
        rig_anim = (editor / "Tools~" / "rig_anim.py").read_text(encoding="utf-8")
        self.assertIn("_BONE_BUDGET = 126", SOURCE)
        self.assertIn("_bone_wall_check(arm)", SOURCE)
        self.assertIn("_BONE_LIMIT = 126", rig_anim)
        self.assertIn("bones after every cull and socket — past the %d-bone budget", rig_anim)
        port = (editor / "BlenderRigAnim.cs").read_text(encoding="utf-8")
        self.assertEqual(2, port.count("ad.BoneNodes.Count > 126"))
        self.assertIn("(budget 126: bone indices break past 127; weighted bones untouched)", port)
        self.assertIn("bones after every cull and socket — past the 126-bone budget", port)
        stage5 = (editor / "BlenderVehicleRig.Stage5.cs").read_text(encoding="utf-8")
        self.assertIn("s.Armature.BoneNodes.Count > 126", stage5)
        self.assertIn("past the 126-bone budget (bone indices break past 127 in-game", stage5)
        for text in (SOURCE, rig_anim, port, stage5):
            self.assertNotIn("> 240", text); self.assertNotIn("= 240", text)


class TwoSidedRoleGuard(unittest.TestCase):
    # 2026-11-14 (user: "the double walling should be applied discriminately"): twosided=@<names> marks parts whose faces are
    # doubled or left one by one at export. The pass itself needs Blender (tools/vehiclerig-drill/
    # blender_two_sided_check.py, in the vehicle_rig drill); this keeps the wiring around it.
    def test_the_tag_is_optional_and_its_names_are_marked(self):
        self.assertIn('_tsarg = next((a for a in argv if a.startswith("twosided=")), None)', SOURCE)
        self.assertIn('twosided_names = namelist(_tsarg[9:]) if _tsarg is not None and _tsarg[9:].strip() else []', SOURCE)
        block = SOURCE[SOURCE.index("_role_marked = set()"):SOURCE.index("for _fo in mesh_objects():")]
        role_loop = ast.parse(block).body[1]
        env = {n.id: [] for n in role_loop.iter.elts}
        env.update(body_names=["Explicit body"], twosided_names=["Two-sided role", "Default helper", "Explicit body"],
                   twosided_unmarked={"Default helper", "Explicit body"})
        exec(block, env)
        self.assertEqual({"Explicit body", "Two-sided role"}, env["_role_marked"])

    def test_a_marked_part_keeps_its_own_mesh_and_both_older_passes_leave_it(self):
        self.assertIn('_k = "__two__" + o.name', SOURCE)
        fix = SOURCE[SOURCE.index("if fix_inside_out:\n    # NOT a blind recalc"):]
        self.assertIn('_fo.name.startswith("Mesh___two__")', fix[:fix.index("_fb = bmesh.new()")])
        targets = SOURCE[SOURCE.index("_dtargets = (["):]
        self.assertIn('not o.name.startswith("Mesh___two__")', targets[:targets.index("if double_sided else")])

    def test_the_pass_measures_the_model_before_any_face_is_doubled(self):
        self.assertLess(SOURCE.index("    _two_sided_pass(_two_targets, _dall)"), SOURCE.index("_dtargets = (["))
        self.assertLess(SOURCE.index("VEHICLE FLIP applied"), SOURCE.index("    _two_sided_pass(_two_targets, _dall)"))

    def test_only_an_opposite_face_on_the_same_vertices_is_a_twin(self):
        body = SOURCE[SOURCE.index("def _two_sided_pass(targets, everything):"):SOURCE.index("_dall = [o for o in bpy.context.scene.objects")]
        self.assertIn("if any(_n2.dot(_n) < 0.0 for _n2 in _twin.get(", body)
        # the back side only, a pocket test on the longest blocked ray, a coincident copy and no reversal in place
        self.assertIn("if _d.dot(_n) > -1e-3:", body)
        self.assertIn("any(_bvh.ray_cast(_mid, _d2)[0] is None for _d2 in _dirs)", body)
        self.assertNotIn("_loff", body); self.assertNotIn("_flip", body)
        self.assertEqual(1, body.count("bmesh.ops.reverse_faces("))
        self.assertIn("bmesh.ops.reverse_faces(_twb, faces=[_g for _g in _ret['geom'] if isinstance(_g, bmesh.types.BMFace)])", body)


class WheelCentreTests(unittest.TestCase):
    # 2026-11-23, the H.L. Hunley's screw: "wheelcentre=area" puts a wheel bone at its cluster's surface centroid. The contract,
    # from the shape and not from the code: a shape that maps onto itself under a turn about its axle has its surface centroid ON
    # the axle, whatever its blade count - and its box centre there only when the count is even.
    class _P:
        def __init__(self, x, y, z):
            self.x, self.y, self.z = x, y, z

    class _World:
        def __matmul__(self, co):
            return co

    @classmethod
    def _part(cls, points, faces, triangles=None):
        class _V:
            def __init__(self, co): self.co = co
        class _F:
            def __init__(self, vertices): self.vertices = vertices
        class _Data:
            def calc_loop_triangles(self):
                self.loop_triangles = [_F(t) for t in (faces if triangles is None else triangles)]
        class _O: pass
        o = _O(); o.matrix_world = cls._World(); o.data = _Data()
        o.data.vertices = [_V(cls._P(*p)) for p in points]; o.data.polygons = [_F(f) for f in faces]
        return o

    @classmethod
    def _screw(cls, blades, cx=2.0, cz=1.0):
        # in Blender's frame: thin along Y, blades in the XZ plane about (cx, cz), each of two unequal triangles
        pts = []; faces = []
        for b in range(blades):
            a = math.radians(20.0 + 360.0 * b / blades); ca, sa = math.cos(a), math.sin(a)
            at = len(pts)
            for rad, off in ((0.1, -0.08), (0.1, 0.08), (1.0, 0.0), (0.6, 0.3)):
                pts.append((cx + rad * ca - off * sa, 0.0, cz + rad * sa + off * ca))
            faces += [(at, at + 1, at + 2), (at + 1, at + 3, at + 2)]
        return pts, faces

    def _centroid(self, parts, names=None):
        NAMESPACE["find"] = lambda name: parts[name]
        try:
            return NAMESPACE["_area_centroid"](list(parts) if names is None else names)
        finally:
            del NAMESPACE["find"]

    def test_the_surface_centroid_is_on_the_shaft_for_every_blade_count(self):
        for blades in (2, 3, 4, 5, 7):
            pts, faces = self._screw(blades)
            c = self._centroid({"Screw": self._part(pts, faces)})
            self.assertAlmostEqual(2.0, c[0], places=12, msg="%d blades" % blades)
            self.assertAlmostEqual(1.0, c[2], places=12, msg="%d blades" % blades)

    def test_a_three_bladed_screws_box_centre_is_off_its_shaft(self):
        pts, _ = self._screw(3)
        box_x = (min(p[0] for p in pts) + max(p[0] for p in pts)) / 2.0
        box_z = (min(p[2] for p in pts) + max(p[2] for p in pts)) / 2.0
        self.assertGreater(abs(box_x - 2.0), 0.05)  # the fixture discriminates on BOTH axes: the box centre is NOT the answer here
        self.assertGreater(abs(box_z - 1.0), 0.05)

    def test_a_cluster_weighs_its_parts_by_area_and_a_quad_as_its_two_triangles(self):
        # a 2 x 1 rectangle (area 2, centre (1, 0.5)) as ONE four-corner face, and a right triangle (area 0.5, centroid (10 + 1/3, 1/3))
        quad = self._part([(0, 0, 0), (2, 0, 0), (2, 0, 1), (0, 0, 1)], [(0, 1, 2, 3)], [(0, 1, 2), (0, 2, 3)])
        tri = self._part([(10, 0, 0), (11, 0, 0), (10, 0, 1)], [(0, 1, 2)])
        c = self._centroid({"Quad": quad, "Tri": tri})
        self.assertAlmostEqual((2 * 1.0 + 0.5 * (10 + 1 / 3.0)) / 2.5, c[0], places=12)
        self.assertAlmostEqual((2 * 0.5 + 0.5 * (1 / 3.0)) / 2.5, c[2], places=12)
        self.assertEqual(0.0, c[1])
        # a part LISTED TWICE is one surface (review 2026-11-23): the same centroid, to the bit
        self.assertEqual(c, self._centroid({"Quad": quad, "Tri": tri}, names=["Quad", "Tri", "Tri"]))   # ONE of the two repeated: repeating both would leave the centroid where it is

    def test_a_concave_face_counts_only_the_area_inside_its_boundary(self):
        # An L: a 4 x 1 rectangle centred at (2, 0.5), plus a 1 x 2 rectangle centred at (0.5, 2).
        points = [(4, 0, 0), (4, 0, 1), (1, 0, 1), (1, 0, 3), (0, 0, 3), (0, 0, 0)]
        face = (0, 1, 2, 3, 4, 5)
        triangles = [(5, 0, 1), (5, 1, 2), (5, 2, 4), (2, 3, 4)]
        for f, t in ((face, triangles), ((0, 5, 4, 3, 2, 1), [tri[::-1] for tri in triangles])):
            centroid = self._centroid({"ConcaveWheel": self._part(points, [f], t)})
            self.assertEqual((1.5, 0.0, 1.0), centroid)

    def test_the_part_s_world_matrix_is_applied(self):
        # review 2026-11-23: the identity world of the other tests let a dropped `_mw @` through
        class _Shift:
            def __matmul__(self, co):
                return WheelCentreTests._P(co.x + 10.0, co.y, co.z * 2.0)
        tri = self._part([(0, 0, 0), (3, 0, 0), (0, 0, 3)], [(0, 1, 2)]); tri.matrix_world = _Shift()
        c = self._centroid({"Tri": tri})
        self.assertAlmostEqual(11.0, c[0], places=12); self.assertAlmostEqual(2.0, c[2], places=12)

    def test_the_warning_is_one_the_lab_surfaces_and_the_bone_is_laid_from_the_pivot(self):
        loop = SOURCE[SOURCE.index("for i, cl in enumerate(clusters):"):SOURCE.index("# ONE Turret bone shared by every turret part")]
        self.assertIn('print("VEHICLE *** WARNING: wheel centre: Wheel_%02d has no surface area - the box centre kept" % i)', loop)
        self.assertIn("                eb.head = _wpiv\n", loop.replace("\r\n", "\n"))
        self.assertIn('        eb.tail = _wpiv + ax * _dirn * max(0.05, max(cl["s"]) * 0.25)', loop)
        self.assertIn('_wac = _area_centroid(cl["names"])', loop)

    def test_no_area_or_a_non_finite_one_is_no_centroid(self):
        self.assertIsNone(self._centroid({"Line": self._part([(0, 0, 0), (1, 0, 0), (2, 0, 0)], [(0, 1, 2)])}))
        self.assertIsNone(self._centroid({"Empty": self._part([(0, 0, 0)], [])}))
        self.assertIsNone(self._centroid({"Nan": self._part([(0, 0, 0), (float("nan"), 0, 0), (0, 0, 1)], [(0, 1, 2)])}))
        self.assertIsNone(self._centroid({"Inf": self._part([(0, 0, 0), (float("inf"), 0, 0), (0, 0, 1)], [(0, 1, 2)])}))

    def test_only_the_wheel_bones_pivot_moves(self):
        # the tag is read as written; the clustering, the tread and the rolling-contact radius keep the box (cl["c"], cl["m"])
        self.assertEqual(1, SOURCE.count('wheel_centre_area = any(a.strip() == "wheelcentre=area" for a in argv)'))
        self.assertEqual(1, SOURCE.count('if wheel_centre_area and not cl.get("is_rotor"):'))
        loop = SOURCE[SOURCE.index("for i, cl in enumerate(clusters):"):SOURCE.index("# ONE Turret bone shared by every turret part")]
        self.assertNotIn('cl["c"] =', loop); self.assertNotIn('cl["m"] =', loop); self.assertNotIn('cl["s"] =', loop)
        self.assertIn('_wpiv = Vector(tuple(cl["c"][_k] if ax[_k] != 0.0 else _wac[_k] for _k in range(3)))', loop)


class PreviewRigGuard(unittest.TestCase):
    # 2026-11-14: the in-process rig (HafModelRig) is sampled and rendered in one editor frame. Without this flag Unity draws the
    # skin of the first pose for ever - the Vehicle Lab's Generate preview stood still while its bones turned. Unity itself is the
    # only judge of the picture (a batch render at four clip times: identical without the flag, different with it); this keeps
    # the line from being dropped.
    def test_the_rig_skins_at_every_render(self):
        rig = (SCRIPT.parents[1] / "HafModelRig.cs").read_text(encoding="utf-8")
        self.assertEqual(1, rig.count("smr.forceMatrixRecalculationPerRender = true;"))
        self.assertLess(rig.index("var smr = host.AddComponent<SkinnedMeshRenderer>();"), rig.index("smr.forceMatrixRecalculationPerRender = true;"))


class WheelGroupTests(unittest.TestCase):
    # 2026-12-14, a battering ram: two axles, each fused with both its wheels into one part marked Wheel, turned about ONE centre -
    # the front pair orbited the rear axle. The grouping takes a part into the first hub whose anchor lies within 3/4 of the
    # anchor's LARGEST extent, and an axle's largest extent is its length. "wheelgroup=part" makes every part its own wheel. The
    # expectations come from the shapes: two parts 1.0 apart cannot be shards of a wheel 0.52 across; two halves of one shaft are.
    class _V:
        def __init__(self, x, y, z):
            self.x, self.y, self.z = x, y, z

        def __sub__(self, o):
            return WheelGroupTests._V(self.x - o.x, self.y - o.y, self.z - o.z)

        @property
        def length(self):
            return math.sqrt(self.x * self.x + self.y * self.y + self.z * self.z)

    BLOCK = ("wheel_info = []\n_wg_across = ", "# a wheel made of Secondary wheel parts alone carries no tread")

    @classmethod
    def _run(cls, parts, tag, axis="AUTO"):
        """The script's own lines, from the parts' boxes to the hubs, on (name, centre, size) parts."""
        block = SOURCE[SOURCE.index(cls.BLOCK[0]):SOURCE.index(cls.BLOCK[1])]
        said = []
        boxes = {n: (cls._V(*c), s) for n, c, s in parts}
        env = {"wheel_names": [n for n, _, _ in parts], "find": lambda n: n, "world_bbox": lambda n: boxes[n], "axis_arg": axis,
               "wheel_group_part": tag, "print": lambda *a: said.append(" ".join(str(x) for x in a))}
        exec(block, env)
        return env["clusters"], said

    @classmethod
    def _clusters(cls, parts, tag, axis="AUTO"):
        """The hubs' name lists and what the script printed."""
        clusters, said = cls._run(parts, tag, axis)
        return [cl["names"] for cl in clusters], said

    @classmethod
    def _diameters(cls, parts, tag, axis="AUTO"):
        return {cl["names"][0]: cl["m"] for cl in cls._run(parts, tag, axis)[0]}

    # the ram in small: 1.81 and 1.8 long across the vehicle, 0.52 thick, 1.0 apart along it
    RAM = [("Rear", (0.0, -0.5, 0.26), (1.81, 0.52, 0.52)), ("Front", (0.0, 0.5, 0.26), (1.8, 0.52, 0.52))]

    def test_two_axles_closer_than_they_are_long_share_a_hub_by_distance(self):
        # the defect as reported: 1.0 apart is inside 0.75 * 1.81
        self.assertEqual(([["Rear", "Front"]], []), self._clusters(self.RAM, False))

    def test_the_tag_gives_every_part_its_own_wheel(self):
        hubs, said = self._clusters(self.RAM, True)
        self.assertEqual([["Rear"], ["Front"]], hubs)   # the biggest first, as before
        self.assertEqual(["VEHICLE wheel grouping: every part its own wheel - 2 wheel(s)"], said)

    def test_a_shaft_cut_lengthwise_is_why_distance_stays_the_default(self):
        # a saved recipe's screw: two halves 0.028 long, 0.0055 and 0.006 across, their centres 0.0056 apart - further apart than
        # 0.75 of either half's size across the shaft, so no rule measured across the axle keeps them together; by distance they are one
        halves = [("CutB", (-0.054, 0.0028, -0.003), (0.028, 0.0055, 0.006)), ("CutA", (-0.054, -0.0028, -0.003), (0.028, 0.0055, 0.006))]
        apart = (self._V(*halves[0][1]) - self._V(*halves[1][1])).length
        self.assertAlmostEqual(0.0056, apart)
        self.assertGreater(apart, 0.75 * max(halves[0][2][1:]))   # outside a reach measured across the shaft (X) ...
        self.assertLess(apart, 0.75 * max(halves[0][2]))          # ... inside the reach by the largest extent
        self.assertEqual([["CutB", "CutA"]], self._clusters(halves, False)[0])
        self.assertEqual([["CutB"], ["CutA"]], self._clusters(halves, True)[0])   # the trade: under the tag they come apart

    def test_a_part_listed_twice_is_one_wheel_under_the_tag(self):
        hubs, said = self._clusters([self.RAM[0], self.RAM[1], self.RAM[0]], True)
        self.assertEqual([["Rear", "Rear"], ["Front"]], hubs)
        self.assertEqual(["VEHICLE wheel grouping: every part its own wheel - 2 wheel(s)"], said)

    def test_parts_far_apart_are_the_same_wheels_either_way(self):
        far = [("A", (0.0, 0.0, 0.0), (0.2, 1.0, 1.0)), ("B", (5.0, 0.0, 0.0), (0.2, 0.9, 0.9))]
        self.assertEqual(self._clusters(far, False)[0], self._clusters(far, True)[0])
        self.assertEqual([["A"], ["B"]], self._clusters(far, True)[0])

    def test_no_wheel_no_line(self):
        self.assertEqual(([], []), self._clusters([], True))

    # two axles of unequal length carrying the same 0.52 wheels, and a tire 1.0 across, thin along X
    CART = [("Rear", (0.0, -2.0, 0.26), (1.81, 0.52, 0.52)), ("Front", (0.0, 2.0, 0.26), (1.2, 0.52, 0.52)), ("Tire", (6.0, 0.0, 0.5), (0.2, 1.0, 1.0))]

    def test_under_the_tag_a_forced_axle_says_what_the_diameter_is(self):
        # across X the axles are 0.52 whatever their length: equal wheels, equal diameters, the tire the largest wheel
        self.assertEqual({"Rear": 0.52, "Front": 0.52, "Tire": 1.0}, self._diameters(self.CART, True, "X"))
        self.assertEqual([["Tire"], ["Rear"], ["Front"]], self._clusters(self.CART, True, "X")[0])   # the largest wheel first; a tie keeps the list's order

    def test_the_diameter_is_read_across_each_forced_axis(self):
        # each part is LONGEST along the forced axis (5), so any pair of axes that includes it gives 5; the two extents across
        # it are unequal and given in both orders, so reading one of them alone gives the smaller in one of the two
        for axis, a, b in (("X", (5.0, 1.0, 2.0), (5.0, 2.0, 1.0)), ("Y", (1.0, 5.0, 2.0), (2.0, 5.0, 1.0)), ("Z", (1.0, 2.0, 5.0), (2.0, 1.0, 5.0))):
            self.assertEqual({"P": 2.0}, self._diameters([("P", (0.0, 0.0, 0.0), a)], True, axis), axis)
            self.assertEqual({"P": 2.0}, self._diameters([("P", (0.0, 0.0, 0.0), b)], True, axis), axis)

    def test_on_auto_and_without_the_tag_the_diameter_is_the_largest_extent(self):
        # every recipe before the tag, and the tag on AUTO: as it was
        self.assertEqual({"Rear": 1.81, "Front": 1.2, "Tire": 1.0}, self._diameters(self.CART, True, "AUTO"))
        self.assertEqual({"Rear": 1.81, "Front": 1.2, "Tire": 1.0}, self._diameters(self.CART, False, "X"))
        self.assertEqual({"Rear": 1.81, "Front": 1.2, "Tire": 1.0}, self._diameters(self.CART, False, "AUTO"))

    def test_the_tag_is_read_as_written_and_only_the_grouping_and_the_diameter_read_it(self):
        self.assertEqual(1, SOURCE.count('wheel_group_part = any(a.strip() == "wheelgroup=part" for a in argv)'))
        self.assertEqual(4, SOURCE.count("wheel_group_part"))   # the assignment, the diameter's axes, the loop's branch, the line's guard
        block = SOURCE[SOURCE.index(self.BLOCK[0]):SOURCE.index(self.BLOCK[1])]
        self.assertEqual(3, block.count("wheel_group_part"))
        # the reach by distance is what it was: 3/4 of the anchor's largest extent
        self.assertIn('if (c - cl["c"]).length <= 0.75 * cl["m"]:', block)


class RoleDoublingTests(unittest.TestCase):
    # 2026-12-18, the Sail and Rudder rows' 2-sided box: "sometimes the sails are already double sided so there should be an
    # ability to untick the double sided checkbox so it won't get an extra layer wasting quads and vertices". The Sail and the
    # Rudder role double EVERY face at export; "saildouble=off" / "rudderdouble=off" leave that role's mesh as authored. The
    # expectations come from the request: an unticked role is not doubled, everything else is doubled exactly as it was.
    MESHES = [("Mesh_Sail", ["Sail"]), ("Mesh_Sail", ["Sail", "SailF1", "SailF2", "SailF3"]), ("Mesh_Flag", ["Flag"]), ("Mesh_Banner", ["Banner"]),
              ("Mesh___rud__Helm", ["Root"]), ("Mesh___rigsail__", ["Sail"]), ("Mesh_Root", ["Root"]), ("Mesh___oar__Bank", ["Oar_00", "Oar_01"]),
              ("Mesh___keep__Keep", ["Root"]), ("Mesh___two__Wall", ["Root"]), ("Mesh___rud__Jib", ["Sail"]), ("Mesh_Flag", ["Flag", "Sail"]),
              ("Mesh_Flag", ["Sail", "SailF3"]), ("Mesh_Banner", ["Sail"]), ("Mesh___rud__Jib", ["SailF2", "SailF3"])]

    @staticmethod
    def _before(name, groups):
        """The role doubling as the script had it before the tags, written out from its one line."""
        return (any(g in ("Sail", "Flag", "Banner") for g in groups) or name.startswith("Mesh___rud__")) and not name.startswith("Mesh___rigsail__")

    def test_with_both_roles_doubling_the_rule_is_the_one_every_recipe_ran(self):
        doubled = NAMESPACE["_role_doubled"]
        for name, groups in self.MESHES:
            self.assertEqual(self._before(name, groups), doubled(name, groups, True, True, name in ("Mesh_Flag", "Mesh_Banner")), (name, groups))

    def test_an_unticked_role_leaves_its_own_mesh_and_no_other(self):
        doubled = NAMESPACE["_role_doubled"]
        got = {(sail, rudder): [i for i, (name, groups) in enumerate(self.MESHES) if doubled(name, groups, sail, rudder, name in ("Mesh_Flag", "Mesh_Banner"))]
               for sail in (True, False) for rudder in (True, False)}
        # by index into MESHES: 0, 1 the canvas (plain and with its fold bands), 2 a flag, 3 a banner, 4 a rudder, 10 a part
        # listed as sail AND rudder without the fold (the rudder's own mesh carrying the Sail bone's group; under the fold it
        # carries the bands' groups only and is case 4), 11 a burgee listed as sail and flag (in the Flag mesh). Never: the
        # rigging on the Sail bone (5), the hull (6), the oars (7), Preserve (8), a Two-sided part (9)
        # 12, 13: a part listed as sail AND flag (or banner) under the fold - the Flag bone's mesh with the sail's band groups
        # and no "Flag" group: flags have no box, so it is doubled whatever the Sail switch says. 14: a sail-and-rudder part
        # hanging in the upper fold bands only - no "Sail" group, the rudder's doubling alone
        self.assertEqual([0, 1, 2, 3, 4, 10, 11, 12, 13, 14], got[(True, True)])
        self.assertEqual([2, 3, 4, 10, 11, 12, 13, 14], got[(False, True)])       # the sails left; the part that is also a rudder still doubled, as a rudder
        self.assertEqual([0, 1, 2, 3, 10, 11, 12, 13], got[(True, False)])        # the rudder left; the part that is also a sail still doubled, as canvas
        self.assertEqual([2, 3, 11, 12, 13], got[(False, False)])                 # flags and banners have no box: doubled as ever

    def test_joined_flag_or_banner_keeps_doubling_even_with_only_lower_fold_bands(self):
        doubled = NAMESPACE["_role_doubled"]
        for sail in (True, False):
            for rudder in (True, False):
                self.assertTrue(doubled("Mesh_Flag.001", ["SailF3"], sail, rudder, True))
                self.assertTrue(doubled("Mesh_Banner", ["SailF2"], sail, rudder, True))

    # 2026-12-26, the Deploy section's "Hide banners while moving": bannerhide=on hangs the Banner bone under the Flag bone;
    # absent - the default - under the body bone, out of the Flag bone's box and keys. The riders' list is what every later
    # test of "is there a flag to key" asks, so a model with banners alone authors no Furl clip and no strike.
    def test_the_banner_tag_is_read_as_written_and_the_flag_keys_ask_the_riders(self):
        self.assertEqual(1, SOURCE.count('banner_hide = any(a.strip() == "bannerhide=on" for a in argv)'))
        self.assertEqual(1, SOURCE.count('flag_riders = list(flag_found) if banner_hide else [_n for _n in flag_found if _n not in _banner_found_set]'))
        bone = SOURCE[SOURCE.index("# ---- FLAG bone:"):SOURCE.index("# ---- OAR bones")]
        self.assertIn("for _n in flag_riders for _c in bpy.data.objects[_n].bound_box]", bone)   # the Flag bone's box: the riders'
        self.assertIn("if banner_found and banner_hide:", bone)
        self.assertIn("_bebn.parent = _gebn", bone)       # hidden: a child of the Flag bone
        self.assertIn("_bebn.parent = eb_body", bone)     # shown: a child of the body bone
        self.assertLess(bone.index("_bebn.parent = _gebn"), bone.index("elif banner_found:"))
        self.assertLess(bone.index("elif banner_found:"), bone.index("_bebn.parent = eb_body"))
        # after the bone section nothing asks flag_found again: every clip test is the riders'
        self.assertNotIn("flag_found", SOURCE[SOURCE.index("# ---- OAR bones"):])
        self.assertEqual(1, SOURCE.count('_banners_stay = bool(banner_found) and not banner_hide'))   # the flag clip's line: "flags" beside banners that stay
        self.assertEqual(1, SOURCE.count('"flags" if _banners_stay else "banners", _hold_desc, _clip_frames, " (the banners stay shown)" if _banners_stay else ""'))
        self.assertEqual(3, SOURCE.count('flag_riders and arm.pose.bones.get("Flag") is not None'))   # the Furl clip, its flag keys, the Spin hold

    def test_the_tags_are_read_as_written_and_both_doubling_paths_ask_the_one_rule(self):
        self.assertEqual(1, SOURCE.count('sail_double = not any(a.strip() == "saildouble=off" for a in argv)'))
        self.assertEqual(1, SOURCE.count('rudder_double = not any(a.strip() == "rudderdouble=off" for a in argv)'))
        block = SOURCE[SOURCE.index("def _mesh_role_doubled(o, sail, rudder):"):SOURCE.index("if _dtargets:")]
        # the meshes left: what the roles would double with both on, less what they double as the tags stand
        self.assertIn("_dsingle = set(o.name for o in _dall if _mesh_role_doubled(o, True, True) and not _mesh_role_doubled(o, sail_double, rudder_double))", block)
        # the global switch's pass leaves them (beside the oars, Preserve and the Two-sided parts), the role pass asks the rule itself
        self.assertIn('and not o.name.startswith("Mesh___two__") and o.name not in _dsingle]', block)
        self.assertIn("if _mesh_role_doubled(o, sail_double, rudder_double)])", block)
        # nothing else reads the switches: the assignment, the role line's wording, the reduce tier's weld watch (TwinFaceTests), and
        # this block's three (the meshes left, their line, the role pass)
        self.assertEqual(6, SOURCE.count("sail_double")); self.assertEqual(6, SOURCE.count("rudder_double"))
        self.assertEqual(3, block.count("sail_double")); self.assertEqual(3, block.count("rudder_double"))

    def test_a_moving_tread_runs_along_y_when_its_box_does_and_its_wheels_do_not_say_x(self):
        # 2026-12-26, the Sd.Kfz. 251/22 (hull along Y as imported): the tread rig reads x as the band's travel. The same table
        # is in Tests/VehicleRigTreadTests.cs (BlenderVehicleRig.TreadRunsAlongY): box size, the wheels' centres (x, y), the verdict.
        along_y = NAMESPACE["_tread_runs_along_y"]
        for size, wheels, expected in (
                ((3.65, 0.28, 0.89), (), False),                                              # along X: every tracked vehicle so far
                ((0.28, 3.65, 0.89), (), True),                                               # the half-track's band, no wheel marked
                ((0.28, 3.65, 0.89), ((0.8, 1.6),), True),                                    # one wheel says nothing
                ((0.28, 3.65, 0.89), ((0.8, -1.25), (0.8, 1.61), (-0.8, -1.25), (-0.8, 1.61)), True),
                ((4.0, 5.0, 0.1), ((1.6, 1.2), (-1.6, 1.2), (1.6, -1.2), (-1.6, -1.2)), False),   # wider than long, the wheels along X
                ((4.0, 5.0, 0.1), ((1.2, 1.2), (-1.2, 1.2), (1.2, -1.2), (-1.2, -1.2)), True),    # the wheels say neither: the part decides
                ((4.0, 5.0, 0.1), ((1.6, 0.0), (-1.6, 0.0)), False),                          # two wheels in line along X
                ((0.28, 3.65, 0.89), ((0.8, -1.25), (-0.8, -1.25)), True),                    # only the two sprockets: one axle is spread across the hull
                ((2.0, 5.0, 0.1), ((1.6, 1.2), (-1.6, 1.2), (1.6, -1.2), (-1.6, -1.2)), True),    # wheels along X, the part does not reach them
                ((3.200000047683716, 5.0, 0.1), ((1.600000023841858, 1.2), (-1.600000023841858, 1.2), (1.600000023841858, -1.2), (-1.600000023841858, -1.2)), False),   # exactly as long as the spread (float32 values)
                ((4.0, 5.0, 0.1), ((1.0, 1.0), (0.0, 9.99999993922529e-09)), False),          # the spreads are doubles: 1 against 1 - 1e-8
                ((2.0, 2.0, 0.5), (), False),                                                 # a tie is X
                ((0.28, 0.89, 3.65), (), False),                                              # a band on end: another fault
                ((0.28, 3.65, 3.65), (), True)):                                              # as high as long still runs along Y
            with self.subTest(size=size, wheels=wheels):
                self.assertIs(expected, along_y(size[0], size[1], size[2], [w[0] for w in wheels], [w[1] for w in wheels]))


class TwinFaceTests(unittest.TestCase):
    # 2026-12-18, the review of the unticked box: a back side modelled on its front's own positions is merged away by a weld
    # tier's weld. The tier counts the faces lying exactly on another face before the weld; a face counts when another face
    # has the same SET of corner positions, whatever its winding and whichever vertices it uses.
    class _V:
        def __init__(self, co): self.co = co
    class _F:
        def __init__(self, *cos): self.verts = [TwinFaceTests._V(c) for c in cos]

    A, B, C, D = (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (1.0, 1.0, 0.5)

    def count(self, *faces):
        return len(NAMESPACE["_coincident_faces"]([self._F(*f) for f in faces]))

    def test_a_face_and_its_back_on_the_same_positions_are_two(self):
        self.assertEqual(2, self.count((self.A, self.B, self.C), (self.A, self.C, self.B)))    # wound the other way
        self.assertEqual(2, self.count((self.A, self.B, self.C), (self.B, self.C, self.A)))    # a plain duplicate counts too: the weld drops it alike
        self.assertEqual(3, self.count((self.A, self.B, self.C), (self.A, self.C, self.B), (self.C, self.A, self.B)))
        self.assertEqual(2, self.count((self.A, self.B, self.C), (self.A, self.C, self.B), (self.B, self.D, self.C)))   # a neighbour sharing an edge is no twin

    def test_faces_on_other_positions_are_none(self):
        self.assertEqual(0, self.count((self.A, self.B, self.C), (self.B, self.D, self.C)))
        self.assertEqual(0, self.count((self.A, self.B, self.C), (self.A, self.B, (0.0, 1.0, 1e-7))))   # a hair apart: not in one place
        self.assertEqual(0, self.count())
        self.assertEqual(2, self.count((self.A, self.B, self.C), ((-0.0, 0.0, 0.0), self.C, self.B)))   # 0 and -0 are one position


if __name__ == "__main__":
    unittest.main()
