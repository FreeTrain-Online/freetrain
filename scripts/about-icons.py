#!/usr/bin/env python3
"""P9-13: the lineage icons beside About's copyright lines, from ExAV's core/res GIFs.

ExAV's About dialog (about.html) shows FTicon.gif, FTEXicon.gif and FTEXAVicon.gif beside the
FreeTrain, FreeTrainEx and FreeTrainEx-Av copyright lines. The port shows them as PNG beside the
same lines, with FreeTrain Online's own about-freetrain-ol.png on the fourth. Colours are copied unchanged.
FTEXicon.gif's Graphic Control Extension marks its white index transparent. Adapted: FTicon.gif and
FTEXAVicon.gif have no transparent index, so they would show white squares behind the art. The port
keys their pure white (255, 255, 255) the same way. In both icons every such pixel is background
connected to the edge, and FTicon.gif's keyed pixels are exactly FTEXicon.gif's transparent ones.

  python3 scripts/about-icons.py           # write web/public/assets/ui/about-*.png
  python3 scripts/about-icons.py --check   # fail on drift (also run by the delivery check)

Reads the bundled source copies under content/bundled-v2/source/trunk/ (byte-identical to
the pinned ExAV blobs). Provenance: web/public/assets/ui/about-icons-NOTICE.txt. Standard library only.
"""
import hashlib
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'scripts'))
import content_bitmap  # noqa: E402

SOURCE = 'content/bundled-v2/source/trunk/core/res/'
WHITE = (255, 255, 255)  # FTEXicon.gif's transparent colour
ICONS = (
    # (output, source, source sha256, colour keyed transparent besides the GIF's own transparent index)
    ('about-freetrain.png', SOURCE + 'FTicon.gif', '2be53670cc0a423dd48f6a7b15879f55891a9e884aa35d6ebb4acf8f93287219', WHITE),
    ('about-freetrain-ex.png', SOURCE + 'FTEXicon.gif', '529388f7418def122cbaac0d3ff18dd103a28aeeb1e816212a5f5572c3935a83', None),
    ('about-freetrain-exav.png', SOURCE + 'FTEXAVicon.gif', '50f1dac369355549a9d2b5f6a8cc202896e622d43060881af2fa231c74808486', WHITE),
)
SIZE = 32
OUT = ROOT / 'web/public/assets/ui'


def _sub_blocks(data, i):
    out = bytearray()
    while data[i]:
        out += data[i + 1:i + 1 + data[i]]
        i += 1 + data[i]
    return bytes(out), i + 1


def _lzw(data, min_size, count):
    clear, end = 1 << min_size, (1 << min_size) + 1
    out, table, prev = [], None, None
    size, bits, nbits, pos = min_size + 1, 0, 0, 0
    while len(out) < count:
        while nbits < size:
            if pos >= len(data):
                raise ValueError('Truncated GIF image data')
            bits |= data[pos] << nbits
            nbits, pos = nbits + 8, pos + 1
        code, bits, nbits = bits & ((1 << size) - 1), bits >> size, nbits - size
        if code == clear:
            table, size, prev = [[c] for c in range(clear)] + [None, None], min_size + 1, None
            continue
        if code == end:
            break
        if table is None:
            raise ValueError('GIF data does not start with a clear code')
        if code < len(table):
            entry = table[code]
            if prev is not None:
                table.append(prev + entry[:1])
        elif code == len(table) and prev is not None:
            entry = prev + prev[:1]
            table.append(entry)
        else:
            raise ValueError('Invalid GIF LZW code')
        out += entry
        prev = entry
        if len(table) == 1 << size and size < 12:
            size += 1
    if len(out) < count:
        raise ValueError('Short GIF image data')
    return out[:count]


def decode_gif(data):
    """The first frame of a GIF87a/89a file as (width, height, RGBA pixels)."""
    if data[:6] not in (b'GIF87a', b'GIF89a'):
        raise ValueError('Not a GIF file')
    width, height, flags = struct.unpack_from('<HHB', data, 6)
    i, palette, transparent = 13, None, None
    if flags & 0x80:
        n = 3 << ((flags & 7) + 1)
        palette, i = data[i:i + n], i + n
    while True:
        tag = data[i]
        if tag == 0x21:
            label, (body, i) = data[i + 1], _sub_blocks(data, i + 2)
            if label == 0xF9 and body[0] & 1:
                transparent = body[3]
        elif tag == 0x2C:
            left, top, w, h, iflags = struct.unpack_from('<HHHHB', data, i + 1)
            i += 10
            if iflags & 0x80:
                n = 3 << ((iflags & 7) + 1)
                palette, i = data[i:i + n], i + n
            if (left, top, w, h) != (0, 0, width, height) or palette is None:
                raise ValueError('Unsupported GIF frame layout')
            min_size = data[i]
            body, i = _sub_blocks(data, i + 1)
            indices = _lzw(body, min_size, w * h)
            if iflags & 0x40:
                rows = [y for start, step in ((0, 8), (4, 8), (2, 4), (1, 2)) for y in range(start, h, step)]
                ordered = [None] * h
                for k, y in enumerate(rows):
                    ordered[y] = indices[k * w:(k + 1) * w]
                indices = [v for row in ordered for v in row]
            return width, height, [(*palette[3 * v:3 * v + 3], 0 if v == transparent else 255) for v in indices]
        else:
            raise ValueError('Unsupported GIF block')


def render(source, digest, key):
    data = (ROOT / source).read_bytes()
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError('Source icon changed: ' + source)
    w, h, pixels = decode_gif(data)
    if (w, h) != (SIZE, SIZE):
        raise ValueError('Unexpected icon size: ' + source)
    return content_bitmap.png(w, h, [(*p[:3], 0) if p[:3] == key else p for p in pixels])


def main(argv):
    check = '--check' in argv
    for name, source, digest, key in ICONS:
        image = render(source, digest, key)
        path = OUT / name
        if check:
            if not path.exists() or path.read_bytes() != image:
                raise SystemExit('About icon drift: ' + str(path.relative_to(ROOT)))
        else:
            path.write_bytes(image)
        print(f'{name}: {source} {SIZE}x{SIZE} sha256 {hashlib.sha256(image).hexdigest()}')


if __name__ == '__main__':
    main(sys.argv[1:])
