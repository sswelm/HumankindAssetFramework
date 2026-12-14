"""tools/glb-reader-drill/carried_paths.py: every extensions/extras object of a source must sit where the model carries
it, or the writer drops it without a word. One exception is named and counted (2026-12-14): the Workshop's own note on
an index accessor, which the registry's first source split after 2026-12-08 carried 2,973 times. These tests hold the
exception to exactly that note - the expectations come from the rule's text, not from a run of the script."""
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

    def test_an_accessors_extras_is_not_carried(self):
        # the rule as it stood: the model has no accessors, so anything there would be dropped on write
        rc, out = self._run({"accessors": [{"extras": {"mine": 1}}]})
        self.assertEqual(1, rc)
        self.assertTrue(out.startswith("FAIL\t") and out.endswith("\taccessors[].extras"), out)

    def test_the_workshops_split_note_is_counted_not_failed(self):
        doc = {"accessors": [{"extras": {"hafSplitWeldCells": CELLS}}, {"count": 3}, {"extras": {"hafSplitWeldCells": CELLS}}],
               "nodes": [{"extras": {"a": 1}}]}
        rc, out = self._run(doc, {"asset": {"version": "2.0"}})
        self.assertEqual(0, rc)
        self.assertEqual("CARRIED\t2 files\t1 extension/extras objects, every one at a path the model carries; "
                         "2 Workshop note(s) on accessors in 1 file(s) are NOT carried (hafSplitWeldCells: the writer drops them)", out)

    def test_another_key_beside_the_note_is_still_a_fail(self):
        # also when the other key's value has the note's own shape: the keys decide, not the values
        for other in (1, [1.0, 2.0, 3.0]):
            rc, out = self._run({"accessors": [{"extras": {"hafSplitWeldCells": CELLS, "mine": other}}]})
            self.assertEqual(1, rc, repr(other))
            self.assertIn("accessors[].extras", out)

    def test_the_workshops_mirror_note_is_still_a_fail_alone_and_beside_the_weld_cells(self):
        # the Fuser writes both on one accessor for a mirrored loose part (GlbDisconnectedParts.AppendIndices); losing the
        # mirror note is not harmless, so it is not excepted
        for extras in ({"hafMirroredWindingCorrected": True}, {"hafMirroredWindingCorrected": True, "hafSplitWeldCells": CELLS}):
            rc, out = self._run({"accessors": [{"extras": extras}]})
            self.assertEqual(1, rc, repr(extras))
            self.assertIn("accessors[].extras", out)

    def test_a_note_of_another_shape_is_a_fail(self):
        for value in ("junk", [1.0, 2.0], [1.0, 2.0, 3.0, 4.0], [1.0, "2", 3.0], [True, True, True], {"extras": {"a": 1}}, None):
            rc, out = self._run({"accessors": [{"extras": {"hafSplitWeldCells": value}}]})
            self.assertEqual(1, rc, repr(value))

    def test_the_note_passes_only_on_an_accessor(self):
        # the same key anywhere the model does not carry is a FAIL: the exception is the path AND the key
        for doc in ({"bufferViews": [{"extras": {"hafSplitWeldCells": CELLS}}]}, {"meshes": [{"primitives": [{"extras": {"hafSplitWeldCells": CELLS}}]}]}):
            rc, out = self._run(doc)
            self.assertEqual(1, rc, out)

    def test_an_empty_or_non_object_extras_on_an_accessor_is_a_fail(self):
        for extras in ({}, [], "hafSplitWeldCells", 1, None):
            rc, out = self._run({"accessors": [{"extras": extras}]})
            self.assertEqual(1, rc, repr(extras))

    def test_the_first_fail_names_how_many_more(self):
        rc, out = self._run({"accessors": [{"extras": {"mine": 1}}, {"extras": {"mine": 2}}, {"extras": {"hafSplitWeldCells": CELLS}}]})
        self.assertEqual(1, rc)
        self.assertTrue(out.endswith("\taccessors[].extras (and 1 more)"), out)   # the note is not among the failures

    def test_the_key_is_the_splitters(self):
        src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "editor", "GlbDisconnectedParts.cs"), encoding="utf-8").read()
        self.assertEqual(1, src.count('const string SplitWeldCellsKey = "hafSplitWeldCells";'))
        self.assertEqual(1, src.count('const string CorrectedMirrorWinding = "hafMirroredWindingCorrected";'))   # the key the mirror test names
        self.assertEqual({"accessors[].extras": ("hafSplitWeldCells",)}, C.WORKSHOP_NOTES)


if __name__ == "__main__":
    unittest.main()
