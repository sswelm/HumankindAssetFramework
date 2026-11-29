"""tga_fixtures.py - Truevision TGA files of every shape Blender 5.1 reads (through OpenImageIO), for the TGA pixel drill
(tools/tga_drill.sh) and the FBX material fixtures. Usage: tga_fixtures.py <out dir>; prints one path per line.

Shapes: image types 1/2/3 and their run-length packed twins 9/10/11; 8 (grey or colour-mapped), 15, 16, 24 and 32 bits;
alpha bits declared or not; the four origins (descriptor bits 4/5); an image ID field; colour maps of 15/16/24/32-bit
entries with a first-entry offset; packets that run across a row end; a 32-bit file whose alpha is zero everywhere; a
TGA 2.0 footer whose extension area names the alpha type (0 none, 1 undefined-ignore, 2 undefined-keep, 3 straight,
4 premultiplied); odd sizes (1 x 1, 7 x 5)."""
import os, struct, sys

W, H = 7, 5


def header(idlen, maptype, imgtype, mapfirst, maplen, mapbits, w, h, bpp, desc):
    return struct.pack('<BBBHHBHHHHBB', idlen, maptype, imgtype, mapfirst, maplen, mapbits, 0, 0, w, h, bpp, desc)


def pixel(x, y, bpp, salt=0):
    """A distinct, deterministic pixel of `bpp` bits in file byte order (BGR[A], or the 16-bit word little-endian)."""
    r = (x * 37 + y * 11 + salt * 5 + 3) & 255
    g = (x * 13 + y * 51 + salt * 17 + 7) & 255
    b = (x * 7 + y * 29 + salt * 3 + 101) & 255
    a = (x * 61 + y * 23 + salt + 9) & 255
    if bpp == 8: return bytes([r])
    if bpp in (15, 16):
        v = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3) | ((0x8000 if (x + y) & 1 else 0) if bpp == 16 else 0)
        return struct.pack('<H', v)
    if bpp == 24: return bytes([b, g, r])
    return bytes([b, g, r, a])


def rows(w, h, bpp, salt=0):
    return [b''.join(pixel(x, y, bpp, salt) for x in range(w)) for y in range(h)]


def rle(row_bytes, bpp, w, h):
    """Packets over the whole image as one stream (a packet may run across a row end): runs of equal pixels packed, the rest raw."""
    n = (bpp + 7) // 8
    px = [row_bytes[i:i + n] for i in range(0, len(row_bytes), n)]
    out = bytearray(); i = 0
    while i < len(px):
        j = i
        while j + 1 < len(px) and px[j + 1] == px[i] and j - i < 127: j += 1
        if j > i:
            out.append(0x80 | (j - i)); out += px[i]; i = j + 1
        else:
            j = i
            while j + 1 < len(px) and px[j + 1] != px[j] and j - i < 127: j += 1
            out.append(j - i); out += b''.join(px[i:j + 1]); i = j + 1
    return bytes(out)


def footer(alpha_type):
    ext = bytearray(495)
    struct.pack_into('<H', ext, 0, 495)
    ext[494] = alpha_type
    return bytes(ext), alpha_type


def build(imgtype, bpp, desc, w=W, h=H, idfield=b'', cmap=None, cmapfirst=0, salt=0, runs=False, alpha_type=None, zero_alpha=False,
          index_base=None, header_first=None):
    """index_base: what the indices start at (default: the map's first entry); header_first: the first entry the header
    states (default cmapfirst) - cmap24_badindex states 0 and writes indices 4..9 into a map of 6."""
    maptype = 1 if cmap is not None else 0
    mapbits = cmap[0] if cmap else 0
    mapdata = b''.join(cmap[1]) if cmap else b''
    maplen = len(cmap[1]) if cmap else 0
    rs = rows(w, h, bpp if imgtype not in (1, 9) else 8, salt)
    if imgtype in (1, 9):   # indices into the map
        base = cmapfirst if index_base is None else index_base
        if header_first is not None: base = cmapfirst
        rs = [bytes(((x * 3 + y * 5 + salt) % maplen) + base for x in range(w)) for y in range(h)]
        if header_first is not None: cmapfirst = header_first
    if runs:   # long equal runs, some crossing a row end
        n = (bpp + 7) // 8
        flat = bytearray(b''.join(rs))
        for k in range(len(flat) // n):
            if (k // 3) % 2 == 0: flat[k * n:(k + 1) * n] = flat[(k // 3) * 3 * n:(k // 3) * 3 * n + n]
        rs = [bytes(flat[y * w * n:(y + 1) * w * n]) for y in range(h)]
    if zero_alpha:
        rs = [bytes(b if (i % 4) != 3 else 0 for i, b in enumerate(r)) for r in rs]
    body = b''.join(rs)
    data = rle(body, bpp, w, h) if imgtype >= 9 else body
    out = header(len(idfield), maptype, imgtype, cmapfirst, maplen, mapbits, w, h, bpp, desc) + idfield + mapdata + data
    if alpha_type is not None:
        ext, _ = footer(alpha_type)
        ext_at = len(out)
        out += ext + struct.pack('<II', ext_at, 0) + b'TRUEVISION-XFILE.\x00'
    return out


def cmap_entries(bits, count):
    return bits, [pixel(i, i * 2 + 1, bits, 9) for i in range(count)]


def fixtures():
    yield 'rgb24_bottomleft', build(2, 24, 0x00)
    yield 'rgb24_topleft', build(2, 24, 0x20)
    yield 'rgb24_bottomright', build(2, 24, 0x10)
    yield 'rgb24_topright', build(2, 24, 0x30)
    yield 'rgb24_idfield', build(2, 24, 0x00, idfield=b'made by the drill')
    yield 'rgb24_1x1', build(2, 24, 0x00, w=1, h=1)
    yield 'rgba32_alpha8', build(2, 32, 0x08)
    yield 'rgba32_alpha8_top', build(2, 32, 0x28)
    yield 'rgba32_noalphabits', build(2, 32, 0x00)
    yield 'rgba32_zeroalpha', build(2, 32, 0x08, zero_alpha=True)
    yield 'rgba32_zeroalpha_noalphabits', build(2, 32, 0x00, zero_alpha=True)
    for t in range(5):
        yield f'rgba32_alpha8_ext{t}', build(2, 32, 0x08, alpha_type=t)
    yield 'rgb24_ext0', build(2, 24, 0x00, alpha_type=0)
    yield 'rgb16_alpha1', build(2, 16, 0x01)
    yield 'rgb16_alpha0', build(2, 16, 0x00)
    yield 'rgb15', build(2, 15, 0x00)
    yield 'grey8', build(3, 8, 0x00)
    yield 'grey8_top', build(3, 8, 0x20)
    yield 'rle_rgb24', build(10, 24, 0x00, runs=True)
    yield 'rle_rgb24_top', build(10, 24, 0x20, runs=True)
    yield 'rle_rgba32', build(10, 32, 0x08, runs=True)
    yield 'rle_rgb16', build(10, 16, 0x01, runs=True)
    yield 'rle_grey8', build(11, 8, 0x00, runs=True)
    for bits in (15, 16, 24, 32):
        yield f'cmap{bits}', build(1, 8, 0x00 if bits != 32 else 0x08, cmap=cmap_entries(bits, 6))
    yield 'cmap24_first3', build(1, 8, 0x00, cmap=cmap_entries(24, 6), cmapfirst=3)
    yield 'cmap24_first3_low', build(1, 8, 0x00, cmap=cmap_entries(24, 6), cmapfirst=3, index_base=0)
    yield 'cmap24_badindex', build(1, 8, 0x00, cmap=cmap_entries(24, 6), cmapfirst=4, index_base=0, header_first=0)
    yield 'rle_cmap24', build(9, 8, 0x00, cmap=cmap_entries(24, 6), runs=True)
    whole = build(2, 24, 0x00)
    yield 'rgb24_truncated', whole[:len(whole) - 10]
    packed = build(10, 24, 0x00, runs=True)
    yield 'rle_rgb24_truncated', packed[:len(packed) - 4]


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for name, data in fixtures():
        p = os.path.join(out, name + '.tga')
        with open(p, 'wb') as f: f.write(data)
        print(p.replace('\\', '/'))


if __name__ == '__main__':
    main()
