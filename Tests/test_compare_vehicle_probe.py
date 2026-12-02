"""Regression coverage for the Blender parity gate's public row protocol, without Blender."""
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

SCRIPT = Path(__file__).parents[1] / "tools" / "vehicle-probe-drill" / "compare_probe.py"


def rows(name="Hull", under_bone=False, bone_chained=False):
    suffix = "|under-bone" if under_bone else "|bone" if bone_chained else ""
    return [f"PART|{name}|3|0,0,0|1,1,1|1||0",
            f"MATRIX|{name}|1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1{suffix}",
            f"VERTEX|{name}|0 0 0|0 0 1{suffix}"]


class CompareVehicleProbeTests(unittest.TestCase):
    def compare(self, cs, bl):
        with tempfile.TemporaryDirectory() as tmp:
            paths = [Path(tmp) / "cs.txt", Path(tmp) / "bl.txt"]
            for path, content in zip(paths, (cs, bl)):
                path.write_text("".join(f"ROW\tmodel\t{row}\n" for row in content), encoding="utf-8")
            result = subprocess.run([sys.executable, str(SCRIPT), *map(str, paths)], capture_output=True, text=True)
        self.assertNotIn("Traceback", result.stderr)
        return result

    def test_pipe_names_preserve_the_numeric_tail(self):
        result = self.compare(rows("Hull|Pipe|"), rows("Hull|Pipe|"))
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("1 matrices and 1 vertex positions", result.stdout)

    def test_empty_probe_output_cannot_pass(self):
        for cs, bl in (([], rows()), (rows(), []), ([], [])):
            self.assertEqual(1, self.compare(cs, bl).returncode)

    def test_missing_diagnostics_fail_on_either_side_even_under_bones(self):
        for under in (False, True):
            complete = rows(under_bone=under)
            for indices in ((1,), (2,), (1, 2)):
                incomplete = [r for i, r in enumerate(complete) if i not in indices]
                for cs, bl in ((incomplete, complete), (complete, incomplete)):
                    with self.subTest(under=under, missing=indices, cs=cs):
                        result = self.compare(cs, bl)
                        self.assertEqual(1, result.returncode)
                        self.assertIn("rows incomplete", result.stdout)

    def test_partial_diagnostics_cannot_hide_one_part(self):
        complete = rows() + rows("Turret")
        result = self.compare(complete[:-1], complete)
        self.assertEqual(1, result.returncode)
        self.assertIn("Turret", result.stdout)

    def test_malformed_diagnostic_shapes_fail_clearly(self):
        for invalid in ("MATRIX|Hull|1 2", "VERTEX|Hull|0 0|0 0 1"):
            result = self.compare([rows()[0], invalid], rows())
            self.assertEqual(1, result.returncode)
            self.assertIn("FAIL input", result.stdout)

    def test_positions_are_held_and_normal_differences_counted(self):
        for vertex, status in (("VERTEX|Hull|1 0 0|0 0 1", 1), ("VERTEX|Hull|0 0 0|0 1 0", 0)):
            result = self.compare(rows()[:2] + [vertex], rows())
            self.assertEqual(status, result.returncode, result.stdout)

    def test_under_bone_values_are_exempt_with_complete_rows(self):
        cs = rows(under_bone=True)
        cs[2] = "VERTEX|Hull|1 2 3|1 0 0|under-bone"
        result = self.compare(cs, rows())
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("1 under bones not held", result.stdout)

    def test_bone_chained_rows_are_held_and_counted(self):
        cs = rows(bone_chained=True)
        result = self.compare(cs, rows())
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertIn("BONE 1 held 0 counted", result.stdout)
        for index, changed in ((1, cs[1].replace("1 0 0 0", "2 0 0 0", 1)),
                               (2, "VERTEX|Hull|1 2 3|0 0 1|bone")):
            with self.subTest(index=index):
                damaged = list(cs); damaged[index] = changed
                self.assertEqual(1, self.compare(damaged, rows()).returncode)

    def test_conflicting_bone_flags_cannot_exempt_a_held_matrix_or_vertex(self):
        for flag in ("|under-bone", ""):
            for index in (1, 2):
                with self.subTest(flag=flag, index=index):
                    cs = rows(bone_chained=True)
                    cs[1] = cs[1].replace("1 0 0 0", "2 0 0 0", 1)
                    cs[2] = "VERTEX|Hull|1 2 3|0 0 1|bone"
                    cs[index] = cs[index][:-len("|bone")] + flag
                    result = self.compare(cs, rows())
                    self.assertEqual(1, result.returncode, result.stdout)
                    self.assertIn("bone flags disagree", result.stdout)

    def test_duplicate_diagnostics_cannot_leave_an_overwritten_exemption(self):
        for index, kind in ((1, "MATRIX"), (2, "VERTEX")):
            duplicate = rows(bone_chained=True)
            duplicate.insert(index, rows(under_bone=True)[index])
            for cs, bl in ((duplicate, rows()), (rows(), duplicate)):
                with self.subTest(kind=kind, cs=cs):
                    result = self.compare(cs, bl)
                    self.assertEqual(1, result.returncode, result.stdout)
                    self.assertIn("duplicate " + kind, result.stdout)


class CompareGlbCountsTests(unittest.TestCase):
    """tools/glb-reader-drill/compare.py, the GLB reader and writer drills' comparison (the same gate's row protocol)."""
    SCRIPT = Path(__file__).parents[1] / "tools" / "glb-reader-drill" / "compare.py"

    @staticmethod
    def file_row(name, durations, spans):
        return ("FILE\t%s\ttris=2\tmaterials=1\tblendermaterials=1\tblenderimages=0\timages=0\tjoints=0\tanimations=1\tdurations=%s"
                "\tbbox=0,0,0,1,1,1\tarea=1.00000\tcentroid=0.5,0.5,0.5\tnsum=0,0,1\tbones=\tsorteddurations=%s\n" % (name, durations, spans))

    def compare(self, left, right, *flags):
        with tempfile.TemporaryDirectory() as tmp:
            paths = [Path(tmp) / "left.txt", Path(tmp) / "right.txt"]
            for path, content in zip(paths, (left, right)):
                path.write_text(content, encoding="utf-8")
            result = subprocess.run([sys.executable, str(self.SCRIPT), *map(str, paths), *flags], capture_output=True, text=True)
        self.assertNotIn("Traceback", result.stderr)
        return result

    def test_a_clip_that_starts_late_equals_its_own_written_copy(self):
        # 2026-12-02, the fused Barbaros: one take whose only key sits at frame 2. Its span is 0, its largest key time
        # 0.083. File against file the comparison read the right side's largest time and failed a file against itself.
        row = self.file_row("D:/m/ship.glb", "0.083", "0.000")
        result = self.compare(row, self.file_row("C:/t/written/ship.glb", "0.083", "0.000"), "--right-tag", "FILE", "--basename")
        self.assertEqual(0, result.returncode, result.stdout)
        # a written copy whose span really changed is still caught, and the message names the other FILE, not Blender
        result = self.compare(row, self.file_row("C:/t/written/ship.glb", "0.583", "0.500"), "--right-tag", "FILE", "--basename")
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("distinct animation spans differ: C# 0.000 vs the other file 0.500", result.stdout)

    def test_blenders_line_states_its_spans_as_durations(self):
        blender = "BLENDER\tD:/m/ship.glb\ttris=2\tmaterials=1\timages=0\tjoints=0\tanimations=1\tms=5\tbbox=0,0,0,1,1,1\tarea=1.00000\tcentroid=0.5,0.5,0.5\tnsum=0,0,1\tbones=\tdurations=%s\n"
        row = self.file_row("D:/m/ship.glb", "0.083", "0.000")
        self.assertEqual(0, self.compare(row, blender % "0.000").returncode)
        result = self.compare(row, blender % "0.500")
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertIn("vs Blender 0.500", result.stdout)


if __name__ == "__main__":
    unittest.main()
