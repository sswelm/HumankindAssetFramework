"""The GLB writer guard accepts carried metadata and reports unsupported source paths."""
import contextlib
import io
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "tools", "glb-reader-drill"))
import carried_paths as C

CELLS = [6.103515625e-05, 6.103515625e-05, 6.103515625e-05]


class CarriedPathsTests(unittest.TestCase):
    def _run(self, *docs):
        with tempfile.TemporaryDirectory() as d:
            files = []
            for i, doc in enumerate(docs):
                p = os.path.join(d, "m%d.gltf" % i)
                with open(p, "w", encoding="utf-8") as f:
                    json.dump(doc, f)
                files.append(p)
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                rc = C.main(files)
            return rc, out.getvalue().strip()

    def test_a_carried_path_passes_and_says_nothing_of_notes(self):
        rc, out = self._run({"asset": {"version": "2.0"}, "nodes": [{"extras": {"a": 1}}], "materials": [{"extensions": {"KHR_x": {}}}]})
        self.assertEqual(0, rc)
        self.assertEqual("CARRIED\t1 files\t2 extension/extras objects, every one at a path the model carries", out)

    def test_referenced_index_extras_are_carried(self):
        for extras in ({"hafSplitWeldCells": CELLS, "hafMirroredWindingCorrected": True}, {}, [], "note", 1, None):
            doc = {
                "accessors": [{"type": "VEC3"}, {"extras": extras}],
                "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "indices": 1}]}],
            }
            rc, out = self._run(doc)
            self.assertEqual(0, rc, out)
            self.assertIn("1 extension/extras objects", out)

    def test_non_indexed_accessor_extras_are_rejected(self):
        for index in (None, True, 0):
            doc = {
                "accessors": [{"type": "VEC3"}, {"extras": {"hafSplitWeldCells": CELLS}}],
                "meshes": [{"primitives": [{"attributes": {"POSITION": 1}, "indices": index}]}],
            }
            rc, out = self._run(doc)
            self.assertEqual(1, rc, out)
            self.assertTrue(out.endswith("\taccessors[].extras"), out)

    def test_index_accessor_extensions_are_rejected(self):
        rc, out = self._run({
            "accessors": [{"extensions": {"EXT_custom": {}}}],
            "meshes": [{"primitives": [{"indices": 0}]}],
        })
        self.assertEqual(1, rc)
        self.assertTrue(out.endswith("\taccessors[].extensions"), out)

    def test_the_first_fail_names_how_many_more(self):
        rc, out = self._run({"accessors": [{"extras": {"mine": 1}}, {"extras": {"mine": 2}}]})
        self.assertEqual(1, rc)
        self.assertTrue(out.endswith("\taccessors[].extras (and 1 more)"), out)


if __name__ == "__main__":
    unittest.main()
