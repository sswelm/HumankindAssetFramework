"""FBX input coverage: both source slots, BOM recipes, project-relative paths, failures and missing populations."""
import json
from pathlib import Path
import tempfile
import unittest
from fbx_inputs import collect


class FbxInputTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name).resolve()
        self.recipes = self.root / 'Assets/FactorySource/VehicleLab/Recipes'
        self.recipes.mkdir(parents=True)

    def recipe(self, value):
        (self.recipes / 'model.json').write_text(json.dumps(value), encoding='utf-8-sig')

    def test_both_source_slots_bom_and_project_relative_paths_are_included(self):
        first, second = self.root / 'first.fbx', self.root / 'second.FBX'
        first.write_bytes(b'first'); second.write_bytes(b'second')
        self.recipe({'srcFile': str(first), 'srcFile2': 'second.FBX'})
        files, sources, missing = collect(self.root)
        self.assertEqual(files, [])
        self.assertEqual(sources, [first.as_posix(), second.as_posix()])
        self.assertEqual(missing, [])

    def test_sources_already_in_the_project_or_both_slots_are_only_drilled_once(self):
        source = self.root / 'Assets/source.FBX'
        source.write_bytes(b'input')
        self.recipe({'srcFile': str(source), 'srcFile2': str(source)})
        files, sources, missing = collect(self.root)
        self.assertEqual(files, [source.as_posix()])
        self.assertEqual(sources, [])
        self.assertEqual(missing, [])

    def test_throwaway_bakes_are_left_out_and_said(self):
        factory = self.root / 'Assets/FactorySource'
        names = ('__smoketest__14of34_fbx_Lembos', '__feat_Fuse', '__convgate__Model', 'Lembos', 'My__smoketest__')
        for name in names:
            (factory / name / 'anim').mkdir(parents=True)
            (factory / name / 'anim' / (name + '_anim.fbx')).write_bytes(b'clip')
        (self.root / 'Assets/__smoketest__loose.fbx').write_bytes(b'loose')
        files, sources, missing = collect(self.root)
        self.assertEqual(files, [(factory / n / 'anim' / (n + '_anim.fbx')).as_posix() for n in ('Lembos', 'My__smoketest__')])
        self.assertEqual(sources, [])
        self.assertEqual(len(missing), 1)
        self.assertIn('3 folder(s) with a throwaway name (__...) left out, NOT drilled', missing[0])

    def test_a_recipe_source_is_drilled_whatever_its_folder_is_called(self):
        source = self.root / 'Assets/__mine/source.fbx'
        source.parent.mkdir()
        source.write_bytes(b'input')
        self.recipe({'srcFile': str(source)})
        files, sources, missing = collect(self.root)
        self.assertEqual((files, sources), ([], [source.as_posix()]))

    def test_missing_optional_sources_are_named(self):
        self.recipe({'srcFile': 'missing.fbx', 'srcFile2': 'missing.glb'})
        files, sources, missing = collect(self.root)
        self.assertEqual(files + sources, [])
        self.assertEqual(len(missing), 1)
        self.assertIn('srcFile is unavailable, NOT drilled: missing.fbx', missing[0])

    def test_recipes_only_keeps_sources_inside_assets_without_including_generated_outputs(self):
        source = self.root / 'Assets/source.fbx'
        source.write_bytes(b'input')
        (self.root / 'Assets/generated.fbx').write_bytes(b'output')
        self.recipe({'srcFile': 'Assets/source.fbx', 'srcFile2': str(source)})
        self.assertEqual(([], [source.as_posix()], []), collect(self.root, include_project=False))

    def test_malformed_recipes_do_not_silently_remove_a_population(self):
        path = self.recipes / 'model.json'
        for value in ('{broken', '[]', '{"srcFile":42}', '{"srcFile":0}'):
            with self.subTest(value=value):
                path.write_text(value, encoding='utf-8')
                with self.assertRaisesRegex(ValueError, 'cannot enumerate recipe inputs'):
                    collect(self.root)

    def test_no_project_is_an_explicit_empty_population(self):
        self.assertEqual(collect(self.root / 'absent'), ([], [], []))


if __name__ == '__main__':
    unittest.main()
