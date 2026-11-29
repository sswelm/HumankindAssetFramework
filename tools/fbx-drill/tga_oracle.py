"""tga_oracle.py - Blender 5.1's reading of TGA files, as its glTF exporter writes them (the oracle of tools/tga_drill.sh).
Run: blender -b --factory-startup --python-exit-code 1 --python tga_oracle.py -- <out dir> <file.tga>...
For each file: bpy.data.images.load, then the exporter's own happy-path encoder for a non-PNG/JPEG image
(io_scene_gltf2 encode_image.make_temp_image_copy + _encode_temp_image as PNG); writes <out>/<stem>.png and one line of
<out>/oracle.jsonl (name, size, depth, channels, alpha_mode, has_data, png). A file Blender does not load gets a row with
has_data false and no PNG."""
import bpy, json, os, sys
from io_scene_gltf2.blender.exp.material import encode_image as enc

argv = sys.argv[sys.argv.index("--") + 1:]
out, files = argv[0], argv[1:]
os.makedirs(out, exist_ok=True)
settings = {'gltf_image_quality': 75, 'log': None}
with open(os.path.join(out, 'oracle.jsonl'), 'w', encoding='utf-8') as rows:
    for f in files:
        stem = os.path.splitext(os.path.basename(f))[0]
        row = dict(file=f.replace('\\', '/'), name=stem)
        try:
            img = bpy.data.images.load(f, check_existing=False)
            row.update(size=list(img.size), depth=img.depth, channels=img.channels, alpha_mode=img.alpha_mode,
                       has_data=bool(img.has_data), is_float=bool(img.is_float))
            if img.has_data and img.size[0] > 0:
                # the buffer Blender holds (what a composition reads), rows top-down, as bytes: a byte image's floats
                # are byte / 255 exactly, so round(f * 255) gives the byte back
                w, h = img.size
                f = list(img.pixels)
                raw = bytearray(w * h * 4)
                for y in range(h):
                    src = (h - 1 - y) * w * 4
                    for k in range(w * 4):
                        raw[y * w * 4 + k] = max(0, min(255, round(f[src + k] * 255)))
                rp = os.path.join(out, stem + '.rgba')
                with open(rp, 'wb') as s: s.write(bytes(raw))
                row['rgba'] = rp.replace('\\', '/')
                with enc.TmpImageGuard() as guard:
                    enc.make_temp_image_copy(guard, src_image=img)
                    data = enc._encode_temp_image(guard.image, 'PNG', settings)
                p = os.path.join(out, stem + '.png')
                with open(p, 'wb') as s: s.write(data)
                row['png'] = p.replace('\\', '/')
            bpy.data.images.remove(img)
        except Exception as e:   # a file Blender refuses
            row.update(has_data=False, error=str(e))
        rows.write(json.dumps(row) + '\n')
print("TGA_ORACLE wrote", len(files))
