"""The Vehicle Lab's direct FBX import in the unit suite (Tests/VehicleFbxDirectGoldenTests.cs): a static .fbx Generate in
C# against Blender's own vehicle_rig.py output for the same file, byte for byte.

two_parts.fbx: two triangulated cubes as two objects (the direct import leaves a single mesh of polygons, and a mesh
without a complete Edges list, to Blender), per-corner UVs (the glTF round trip splits vertices at every UV seam, the
direct import welds them), one material each, the second turned by an Euler rotation that is not a multiple of 90
degrees (the flatten writes every world back through matrix_world: the XYZ Euler path, not the quaternion one).

    python tools/fbx-drill/fbx_vehicle_fixtures.py tools/fbx-drill Tests/Fixtures/fbx_vehicle
    then the golden, Blender 5.1 (see Tests/Fixtures/fbx_vehicle/README.md):
    blender --background --python editor/Tools~/vehicle_rig.py -- rig <fbx> <glb> "" "" "" AUTO 15 -360 + 67 empty args
"""
import sys
sys.path.insert(0, sys.argv[1])
from fbx_model_fixtures import CUBE_V, CUBE_F, connect, geometry, header, layer, material, model, scene, vec
from fbx_fixtures import write_fbx

out = sys.argv[2]
TRIS = [t for f in CUBE_F for t in ([f[0], f[1], f[2]], [f[0], f[2], f[3]])]
edges, seen, corner = [], set(), 0
for face in TRIS:
    for i, v in enumerate(face):
        key = frozenset((v, face[(i + 1) % len(face)]))
        if key not in seen:
            seen.add(key); edges.append(corner)
        corner += 1
# per-corner UVs: each quad's two triangles take the quad's four corners of the unit square
QUAD_UV = [0.0, 0.0, 1.0, 0.0, 1.0, 1.0, 0.0, 1.0]
uv_index = [i for _ in CUBE_F for i in (0, 1, 2, 0, 2, 3)]


def cube(ident, name):
    layers = [layer('UV', 'UV', 'ByPolygonVertex', 'IndexToDirect', QUAD_UV, uv_index, 'UVIndex', 'map1'),
              layer('Material', 'Materials', 'AllSame', 'IndexToDirect', [0], typ='i')]
    return geometry(ident, name, CUBE_V, TRIS, layers, edges)


objects = [model(1, 'Hull', vec('Lcl Translation', 0, 0, 0)),
           model(2, 'Turret', vec('Lcl Translation', 0, 250, 40), vec('Lcl Rotation', 17, 33, 71), vec('Lcl Scaling', 60, 60, 60)),
           cube(30, 'HullGeo'), cube(31, 'TurretGeo'), material(40, 'HullMat'), material(41, 'TurretMat')]
conns = [connect(1, 0), connect(2, 0), connect(30, 1), connect(31, 2), connect(40, 1), connect(41, 2)]
write_fbx(out + '/two_parts.fbx', 7400, scene(objects, conns, header()))
print('two_parts')
