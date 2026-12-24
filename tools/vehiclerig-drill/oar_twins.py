"""oar_twins.py <work root> <x key>:<y key> ...

THE OARS OF A HULL ALONG Y ARE THE OARS OF ITS TWIN ALONG X, TURNED (2026-12-23, the Galliot). The stage comparison holds the C#
to Blender's script, and a defect both share passes it: through every earlier oar fixture the oar block read Y as the beam on both.
This check holds the RULE instead, with no second implementation of it: a fixture whose model is another's turned a quarter turn
about Z (vehiclerig_fixtures.quarter_turn: a swap and a negation, every coordinate keeps its bits) must come out as that other's
rig turned the same way. Read from the exported files (<work root>/work_*/<key>/<key>_Spin.glb - Blender's own, which the drill
holds byte for byte to the C#'s): every Oar_ joint's place in the world, its length axis at rest, and its length axis at every
rotation key of the stroke.

A pair passes when the two rigs have the same number of Oar_ joints (at least one), each of the X rig's joints turned lies on
exactly one of the Y rig's (a bijection by nearest place), the key times are equal, and the worst distance of a place and of an
axis is within TOLERANCE. Every oar must have a rotation channel with finite keys. THE CONTROL: the same pair compared
WITHOUT the turn must be far off (over CONTROL_MIN), else the turn
is not what is being measured (two rigs symmetric under it would pass a check that reads nothing).

Exit 0 with one row per pair and a PASS line; exit 1 with a FAIL line on the first pair that fails, a missing file included.
"""
import glob
import json
import math
import os
import struct
import sys

TOLERANCE = 1e-5      # the measured worst over the six pairs of 2026-12-23 is 8.6e-7 (float32 on coordinates up to 6)
CONTROL_MIN = 0.1     # unturned, the nearest joints of a twin pair are whole units apart


def load(path):
    with open(path, 'rb') as f:
        data = f.read()
    magic, _version, _total = struct.unpack_from('<III', data, 0)
    if magic != 0x46546C67:
        raise ValueError('not a GLB: ' + path)
    length, _kind = struct.unpack_from('<II', data, 12)
    js = json.loads(data[20:20 + length].decode('utf-8'))
    binary = 20 + length + 8

    def accessor(i):
        a = js['accessors'][i]
        view = js['bufferViews'][a['bufferView']]
        if 'byteStride' in view or 'sparse' in a:
            raise ValueError('an accessor shape this check does not read: ' + path)
        n = {'SCALAR': 1, 'VEC3': 3, 'VEC4': 4}[a['type']]
        if a['componentType'] != 5126:
            raise ValueError('a key that is not float32: ' + path)
        at = binary + view.get('byteOffset', 0) + a.get('byteOffset', 0)
        raw = struct.unpack_from('<%df' % (a['count'] * n), data, at)
        return [raw[k * n:(k + 1) * n] for k in range(a['count'])]
    return js, accessor


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz)


def qrot(q, v):
    x, y, z, w = q
    vx, vy, vz = v
    tx = 2 * (y * vz - z * vy)
    ty = 2 * (z * vx - x * vz)
    tz = 2 * (x * vy - y * vx)
    return (vx + w * tx + y * tz - z * ty, vy + w * ty + z * tx - x * tz, vz + w * tz + x * ty - y * tx)


def to_blender(v):
    return (v[0], -v[2], v[1])   # glTF (x, y, z) is Blender (x, -z, y)


def turned(v):
    return (-v[1], v[0], v[2])   # +90 degrees about Blender's Z: (x, y) -> (-y, x)


def oars(path):
    """{joint name: (place, [axis at rest, axis at key 0, ...], key times)}, in Blender's axes."""
    js, accessor = load(path)
    nodes = js['nodes']
    parent = {}
    for i, node in enumerate(nodes):
        for child in node.get('children', []):
            parent[child] = i

    def world(i):
        chain = []
        while i is not None:
            chain.append(i)
            i = parent.get(i)
        q = (0.0, 0.0, 0.0, 1.0)
        t = (0.0, 0.0, 0.0)
        for k in reversed(chain):
            node = nodes[k]
            if 'matrix' in node or max(abs(c - 1.0) for c in node.get('scale', (1, 1, 1))) > 1e-4:
                raise ValueError('a scaled or matrix node above an oar joint (%s): %s' % (node.get('name'), path))
            r = qrot(q, tuple(node.get('translation', (0, 0, 0))))
            t = (t[0] + r[0], t[1] + r[1], t[2] + r[2])
            q = qmul(q, tuple(node.get('rotation', (0, 0, 0, 1))))
        return q, t

    keys = {}
    for animation in js.get('animations', []):
        for channel in animation['channels']:
            name = nodes[channel['target']['node']].get('name', '')
            if channel['target']['path'] == 'rotation' and name.startswith('Oar_'):
                if name in keys:
                    raise ValueError('two rotation channels on %s: %s' % (name, path))
                sampler = animation['samplers'][channel['sampler']]
                keys[name] = ([k[0] for k in accessor(sampler['input'])], accessor(sampler['output']))
    out = {}
    for i, node in enumerate(nodes):
        name = node.get('name', '')
        if not name.startswith('Oar_'):
            continue
        q, t = world(i)
        local = tuple(node.get('rotation', (0, 0, 0, 1)))
        above = qmul(q, (-local[0], -local[1], -local[2], local[3]))   # the parents' rotation: the rest without the joint's own
        times, values = keys.get(name, ([], []))
        if not times or len(times) != len(values):
            raise ValueError('missing or incomplete rotation keys on %s: %s' % (name, path))
        axes = [to_blender(qrot(q, (0.0, 1.0, 0.0)))] + [to_blender(qrot(qmul(above, tuple(v)), (0.0, 1.0, 0.0))) for v in values]
        if not all(map(math.isfinite, (*t, *times))) or any(not all(map(math.isfinite, a)) for a in axes):
            raise ValueError('non-finite place or rotation keys on %s: %s' % (name, path))
        out[name] = (to_blender(t), axes, times)
    return out


def find(root, key):
    found = glob.glob(os.path.join(root, 'work_*', key, key + '_Spin.glb'))
    if len(found) != 1:
        raise ValueError('%d exported file(s) for %s under %s (one expected)' % (len(found), key, root))
    return found[0]


def compare(x_rig, y_rig, turn):
    """(worst place distance, worst axis distance, None) over the nearest pairing, or (None, None, why) when it is no pairing."""
    move = turned if turn else (lambda v: v)
    used = set()
    worst_place = worst_axis = 0.0
    for name in sorted(x_rig):
        place, axes, times = x_rig[name]
        place = move(place)
        other = min(y_rig, key=lambda n: math.dist(place, y_rig[n][0]))
        if other in used:
            return None, None, 'two joints of the X rig land on %s' % other
        used.add(other)
        y_place, y_axes, y_times = y_rig[other]
        if times != y_times or len(axes) != len(y_axes):
            return None, None, '%s and %s are keyed differently (%d and %d keys)' % (name, other, len(times), len(y_times))
        worst_place = max(worst_place, math.dist(place, y_place))
        worst_axis = max([worst_axis] + [math.dist(move(a), b) for a, b in zip(axes, y_axes)])
    return worst_place, worst_axis, None


def main(argv):
    if len(argv) < 3:
        print('usage: oar_twins.py <work root> <x key>:<y key> ...')
        return 1
    root = argv[1]
    joints = keyed = 0
    worst = 0.0
    for pair in argv[2:]:
        x_key, _, y_key = pair.partition(':')
        try:
            x_rig = oars(find(root, x_key))
            y_rig = oars(find(root, y_key))
        except (OSError, ValueError, KeyError, struct.error) as error:
            print('FAIL — oar twins %s: %s' % (pair, error))
            return 1
        if not x_rig or len(x_rig) != len(y_rig):
            print('FAIL — oar twins %s: %d Oar_ joints along X, %d along Y' % (pair, len(x_rig), len(y_rig)))
            return 1
        n_keys = sum(len(v[2]) for v in x_rig.values())
        place, axis, why = compare(x_rig, y_rig, True)
        if why is not None:
            print('FAIL — oar twins %s: %s' % (pair, why))
            return 1
        if place > TOLERANCE or axis > TOLERANCE:
            print('FAIL — oar twins %s: the rig along Y is not its twin turned (worst place %.6f, worst axis %.6f, tolerance %.6f)' % (pair, place, axis, TOLERANCE))
            return 1
        c_place, c_axis, c_why = compare(x_rig, y_rig, False)
        if c_why is None and max(c_place, c_axis) <= CONTROL_MIN:
            print('FAIL — oar twins %s: the control passed - the two rigs are equal WITHOUT the turn (%.6f), so this pair measures nothing' % (pair, max(c_place, c_axis)))
            return 1
        print('TWIN %s: %d joints, %d keys, worst place %.6f, worst axis %.6f (unturned: %s)' % (pair, len(x_rig), n_keys, place, axis, c_why if c_why is not None else '%.3f' % max(c_place, c_axis)))
        joints += len(x_rig)
        keyed += n_keys
        worst = max(worst, place, axis)
    print('PASS — %d oar twin pair(s): every Oar_ joint of a hull along Y is its twin along X turned a quarter turn - %d joints, their places, rest axes and %d keyed axes within %.6f (worst %.6f)' % (len(argv) - 2, joints, keyed, TOLERANCE, worst))
    return 0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    sys.exit(main(sys.argv))
