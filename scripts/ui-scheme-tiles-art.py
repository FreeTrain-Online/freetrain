#!/usr/bin/env python3
"""Generate the bitmap tiles of the bundled UI color schemes.

The PNGs under plugins/online.freetrain.ui.schemes/ are original art drawn by
this script, which reproduces them byte for byte; --check fails on drift. Each
tile wraps at its edges, so it repeats without a seam. Standard library only.
"""
import argparse
from pathlib import Path
import struct
import sys
import zlib

OUTPUT = Path(__file__).resolve().parents[1] / 'plugins' / 'online.freetrain.ui.schemes'

PINK, CREAM = (236, 134, 160), (255, 244, 232)
TEAL, YELLOW, MAGENTA = (32, 178, 170), (255, 214, 10), (240, 60, 150)
PURPLE, ORANGE, INK, WHITE = (98, 52, 168), (255, 128, 32), (28, 24, 48), (255, 255, 255)


def disc(cx, cy, r):
    return lambda x, y: (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def ring(cx, cy, r, width):
    return lambda x, y: (r - width) ** 2 < (x - cx) ** 2 + (y - cy) ** 2 <= r * r


def polygon(*points):
    """A convex polygon, with its points in clockwise order on screen."""
    edges = list(zip(points, points[1:] + points[:1]))
    return lambda x, y: all((bx - ax) * (y - ay) - (by - ay) * (x - ax) >= 0 for (ax, ay), (bx, by) in edges)


def zigzag(x0, y0, step, count, height, thick):
    def inside(x, y):
        if not x0 <= x < x0 + step * count:
            return False
        phase = (x - x0) % (2 * step)
        top = y0 + height * (phase if phase < step else 2 * step - phase) / step
        return top <= y < top + thick
    return inside


def tile(size, ground, shapes):
    """Paint (shape, color) pairs in order. A shape may cross an edge; its rest appears on the other side."""
    rows = [[ground] * size for _ in range(size)]
    for shape, color in shapes:
        for y in range(size):
            for x in range(size):
                if any(shape(x + dx, y + dy) for dx in (-size, 0, size) for dy in (-size, 0, size)):
                    rows[y][x] = color
    return rows


def shadowed(shape, color):
    """The shape over a hard ink shadow, two pixels down and to the right."""
    return [(lambda x, y: shape(x - 2, y - 2), INK), (shape, color)]


def polka_dots():
    return tile(16, PINK, [(disc(3.5, 3.5, 2.9), CREAM), (disc(11.5, 11.5, 2.9), CREAM)])


def nineties():
    return tile(64, TEAL, [
        *shadowed(polygon((13, 3), (22, 19), (4, 19)), YELLOW),
        *shadowed(disc(46, 11, 8), MAGENTA),
        *shadowed(zigzag(24, 25, 5, 6, 5, 4), WHITE),
        *shadowed(polygon((8, 31), (15, 38), (8, 45), (1, 38)), ORANGE),
        *shadowed(polygon((40, 40), (54, 44), (50, 58), (36, 54)), PURPLE),
        *shadowed(ring(21, 54, 7, 3), YELLOW),
        *shadowed(polygon((57, 22), (66, 27), (57, 32)), MAGENTA),
        (disc(30, 7, 1.6), WHITE), (disc(28, 40, 1.6), INK), (disc(60, 60, 1.6), WHITE), (disc(4, 56, 1.6), WHITE),
    ])


def png(rows):
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    raw = b''.join(b'\0' + bytes(v for p in row for v in p) for row in rows)
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', len(rows[0]), len(rows), 8, 2, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    check = parser.parse_args().check
    stale = []
    for name, rows in (('polka-dots.png', polka_dots()), ('nineties.png', nineties())):
        path, data = OUTPUT / name, png(rows)
        if not check:
            path.write_bytes(data)
        elif not path.is_file() or path.read_bytes() != data:
            stale.append(name)
    if stale:
        sys.exit('Stale UI scheme tiles: ' + ', '.join(stale))


if __name__ == '__main__':
    main()
