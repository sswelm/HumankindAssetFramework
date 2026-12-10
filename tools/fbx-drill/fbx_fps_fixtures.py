"""Three static FBX fixtures for HafModelLoaderTests: one cube (tools/fbx-drill/fbx_model_fixtures.py's CUBE_V/CUBE_F with a
faces split into triangles - the direct import leaves a single mesh of polygons to Blender -, a complete Edges list,
normals by vertex, one material) at 24 fps (TimeMode 11), 30 fps (TimeMode 6) and 29.97 fps (TimeMode
9: Blender sets fps 30, fps_base 30 / (30 / 1.001)).

    python tools/fbx-drill/fbx_fps_fixtures.py tools/fbx-drill Tests/Fixtures/fbx_loader
"""
import math
import os
import sys
sys.path.insert(0, os.path.dirname(__file__))
from fbx_model_fixtures import CUBE_V, CUBE_F, connect, geometry, header, layer, material, model, scene
from fbx_fixtures import write_fbx

TRIS = [t for f in CUBE_F for t in ([f[0], f[1], f[2]], [f[0], f[2], f[3]])]
# the Edges array: one entry per unique edge, the polygon-vertex index of the corner that starts it, in first-seen order
edges, seen, corner = [], set(), 0
for face in TRIS:
    for i, v in enumerate(face):
        key = frozenset((v, face[(i + 1) % len(face)]))
        if key not in seen:
            seen.add(key); edges.append(corner)
        corner += 1
vnorm = []
for i in range(8):
    x, y, z = CUBE_V[3 * i:3 * i + 3]
    n = math.sqrt(3.0)
    vnorm += [x / n, y / n, z / n]
layers = [layer('Normal', 'Normals', 'ByVertice', 'Direct', vnorm),
          # MeshData names UV layers by ordinal; use its canonical first name so the stage comparison reaches timing.
          layer('UV', 'UV', 'ByVertice', 'Direct', [0.1 * i for i in range(16)], name='UVMap')]
body = [model(1, 'Cube'), geometry(30, 'CubeGeo', CUBE_V, TRIS, layers, edges), material(40, 'Mat')]
conns = [connect(1, 0), connect(30, 1), connect(40, 1)]
def fixtures():
    for name, mode in (('static_24fps', 11), ('static_30fps', 6), ('static_2997fps', 9)):
        yield name, scene(body, conns, header(time_mode=mode))


if __name__ == '__main__':
    for name, nodes in fixtures():
        write_fbx(os.path.join(sys.argv[2], name + '.fbx'), 7400, nodes)
        print(name)
