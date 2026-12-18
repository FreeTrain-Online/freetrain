#!/usr/bin/env python3
"""Generate the original bundled road-car set (STRETCH-ROAD-CARS).

Owner-approved 16 December 2026: seven original vehicles in the stable ExAV
DummyCar grammar (jp.co.tripod.chiname.lib DummyCarContribution), each declared
four times like the optional jp.co.tripod.chiname.road.cars set: (前)/(後)
heading and * for the other lane. Every type has the same eight colour
variations. The body uses the source key ramp so colorMapped recolours it;
glass, wheels, cargo boxes, the bus's upper body and the lamps (white
headlights, red tail lights) keep fixed colours. No real livery, operator or
brand is depicted.

Owner decision 16 December 2026: the title and author follow the heritage of
C477's jp.co.tripod.chiname.road.cars set (title 自動車, ExAV's own label for
DummyCar), credited in riorio's derived-set style as
FreeTrain Online contributors←C477@2両目. The name, concept and part of the
logic come from C477's DummyCar; the sprites are novel for this project. The
manifest carries the same note as an XML comment.

The PNG master and the expanded UTF-8 plugin.xml are canonical inputs under
plugins/online.freetrain.road.cars/. This script reproduces them byte for byte; --check fails on
drift. Standard library only.
"""
import argparse
from pathlib import Path
import struct
import sys
import uuid
import zlib

ROOT = Path(__file__).resolve().parents[1]
PLUGIN = 'online.freetrain.road.cars'
OUTPUT = ROOT / 'plugins' / PLUGIN
KEY = (255, 0, 255)

# Source key ramp, as in the optional set's colour entities: dark edge, side,
# lit side, roof highlight, top.
RAMP = ((137, 0, 0), (209, 0, 0), (255, 0, 0), (255, 151, 151), (255, 96, 96))
BODY = dict(top=RAMP[4], left=RAMP[2], right=RAMP[1])
ROOF = dict(top=RAMP[3], left=RAMP[2], right=RAMP[1])
GLASS = dict(top=(120, 140, 168), left=(52, 64, 88), right=(36, 44, 64))
CHASSIS = dict(top=(40, 40, 40), left=(28, 28, 28), right=(18, 18, 18))
CREAM = dict(top=(244, 244, 236), left=(214, 214, 206), right=(176, 176, 170))
CARGO = dict(top=(206, 206, 210), left=(172, 172, 178), right=(136, 136, 142))
WINDSHIELD = dict(top=(168, 190, 214), left=(86, 108, 140), right=(70, 90, 120))
# Lamps stay outside the key ramp, so colour variations never recolour them.
HEADLIGHT = dict(top=(255, 255, 240), left=(255, 255, 240), right=(236, 236, 220))
TAIL = dict(top=(224, 24, 40), left=(224, 24, 40), right=(184, 16, 32))
BED = dict(top=(96, 90, 80), left=(70, 66, 60), right=(54, 50, 46))

# Boxes: (along0, along1, across0, across1, z0, z1, material). Along is in
# voxel units with the front at +along; z is in pixels.
def lamps(front, back, half, head, tail):
    """White headlights on the front face and red tail lights on the rear one.

    Each lamp sits at a corner and stands just proud of its face, so the depth
    test draws it over the body; head and tail are (z0, z1) bands.
    """
    corners = ((-half, -half + .06), (half - .06, half))
    return ([(front - .02, front + .01, a, b, *head, HEADLIGHT) for a, b in corners]
            + [(back - .01, back + .02, a, b, *tail, TAIL) for a, b in corners])

def sedan():
    return [(-.36, .36, -.17, .17, 0, 1.5, CHASSIS), (-.36, .36, -.17, .17, 1.5, 4, BODY),
            (-.16, .14, -.15, .15, 4, 6.5, GLASS), (-.15, .13, -.13, .13, 6.5, 7, ROOF),
            *lamps(.36, -.36, .17, (2.5, 3.5), (2.5, 3.5))]

def kei():
    return [(-.26, .26, -.15, .15, 0, 1.5, CHASSIS), (-.26, .26, -.15, .15, 1.5, 4, BODY),
            (-.16, .17, -.14, .14, 4, 7.5, GLASS), (-.15, .16, -.13, .13, 7.5, 8, ROOF),
            *lamps(.26, -.26, .15, (2.5, 3.5), (2.5, 3.5))]

def wagon():
    return [(-.36, .36, -.17, .17, 0, 1.5, CHASSIS), (-.36, .36, -.17, .17, 1.5, 4, BODY),
            (-.34, .14, -.15, .15, 4, 6.5, GLASS), (-.33, .13, -.13, .13, 6.5, 7, ROOF),
            *lamps(.36, -.36, .17, (2.5, 3.5), (2.5, 3.5))]

def minivan():
    return [(-.34, .34, -.17, .17, 0, 1.5, CHASSIS), (-.34, .34, -.17, .17, 1.5, 5, BODY),
            (-.33, .32, -.16, .16, 5, 8, GLASS), (-.33, .31, -.15, .15, 8, 9, ROOF),
            *lamps(.34, -.34, .17, (2.5, 3.5), (3, 4))]

def pickup():
    return [(-.36, .36, -.16, .16, 0, 1.5, CHASSIS), (.08, .36, -.16, .16, 1.5, 4, BODY),
            (.10, .30, -.15, .15, 4, 7, GLASS), (.10, .29, -.14, .14, 7, 7.5, ROOF),
            (-.36, .06, -.16, .16, 1.5, 3, BED), (-.36, .06, -.16, .16, 3, 3.5, CREAM),
            *lamps(.36, -.36, .16, (2.5, 3.5), (2, 3))]

def box_truck():
    return [(-.44, .44, -.18, .18, 0, 2, CHASSIS), (.20, .44, -.18, .18, 2, 5, BODY),
            (.22, .40, -.17, .17, 5, 9, GLASS), (.22, .39, -.16, .16, 9, 9.5, ROOF),
            (-.44, .18, -.18, .18, 2, 12, CARGO),
            *lamps(.44, -.44, .18, (2.5, 3.5), (3, 4))]

def bus():
    # Kept close to the minivan's height. The front carries a tall windshield
    # above the headlights; the rear is a cream panel with a small window, so
    # the heading reads at a glance from either end.
    return [(-.46, .46, -.18, .18, 0, 1.5, CHASSIS), (-.46, .38, -.18, .18, 1.5, 4, BODY),
            (.38, .46, -.18, .18, 1.5, 3.5, BODY), (.38, .46, -.18, .18, 3.5, 7.5, WINDSHIELD),
            (-.38, .36, -.18, .18, 4, 7.5, GLASS), (.36, .38, -.18, .18, 4, 7.5, BODY),
            (-.46, -.38, -.18, .18, 4, 7.5, CREAM), (-.47, -.44, -.11, .11, 5, 7, GLASS),
            (-.46, .46, -.18, .18, 7.5, 9.5, CREAM), *lamps(.46, -.46, .18, (2, 3), (2, 3))]

# (key, Japanese source-style name, English name, model). Each sprite offset is
# the smallest multiple of 4 that keeps every variant inside its cell.
VEHICLES = [('sedan', 'セダン', 'Sedan', sedan), ('kei', '軽自動車', 'Kei car', kei),
            ('wagon', 'ワゴン車', 'Station wagon', wagon), ('minivan', '1BOX車', 'Minivan', minivan),
            ('pickup', '軽トラック', 'Pickup truck', pickup), ('box-truck', 'トラック', 'Box truck', box_truck),
            ('bus', '路線バス', 'City bus', bus)]
# Sheet columns follow the optional set: 前 at x0, 後 at x64, 前* at x128,
# 後* at x192. 前 faces south/east (screen right) in the far lane, which is the
# left of its travel as in Japan; 後 faces north/west in the near lane; * swaps
# the lane. An across offset of 0.3 is the lane nearer the viewer on both axes.
VARIANTS = [('前', 'front', 1, .7, 0), ('後', 'back', -1, .3, 64),
            ('前*', 'front*', 1, .3, 128), ('後*', 'back*', -1, .7, 192)]
# Eight colour variations; the first is the authored red (identity map).
COLOURS = [None,
           ((96, 94, 90), (156, 152, 146), (194, 190, 182), (252, 252, 248), (236, 234, 228)),  # white
           ((70, 72, 76), (110, 112, 118), (134, 136, 142), (204, 206, 210), (174, 176, 182)),  # silver
           ((6, 6, 8), (26, 26, 30), (44, 44, 50), (118, 118, 126), (86, 86, 94)),  # black
           ((6, 10, 44), (16, 26, 100), (22, 36, 136), (96, 110, 170), (56, 72, 150)),  # navy
           ((30, 74, 92), (62, 128, 156), (88, 164, 196), (210, 236, 244), (160, 210, 228)),  # sky blue
           ((28, 70, 40), (46, 112, 64), (60, 140, 80), (170, 214, 178), (120, 190, 136)),  # green
           ((120, 96, 0), (190, 160, 10), (230, 200, 30), (255, 246, 170), (250, 228, 96))]  # yellow
SAMPLES = 64


def render(boxes, north_south, lane, heading, offset):
    """Depth-tested face sampling of axis-aligned boxes in one voxel cell.

    World x/y in voxel units, z in pixels; the WorldSpace projection is
    screen = (16(x+y), 8(y-x) + 8 + offset - z) within a 32 x (16+offset) cell.
    The viewer sees the top, the -x face and the +y face.
    """
    height = 16 + offset
    image = [[KEY] * 32 for _ in range(height)]
    depth = [[-1e9] * 32 for _ in range(height)]
    def world(along, across):
        along *= heading
        across += lane
        return (across, .5 + along) if north_south else (.5 + along, 1 - across)
    for a0, a1, b0, b1, z0, z1, material in boxes:
        (xa, ya), (xb, yb) = world(a0, b0), world(a1, b1)
        x0, x1 = sorted((xa, xb))
        y0, y1 = sorted((ya, yb))
        def splat(x, y, z, colour, bias):
            sx, sy = int(16 * (x + y)), int(8 * (y - x) + 8 + offset - z)
            if 0 <= sy < height and 0 <= sx < 32:
                d = -x + y + z / 16 + bias
                if d > depth[sy][sx]:
                    depth[sy][sx], image[sy][sx] = d, colour
        for i in range(SAMPLES + 1):
            for j in range(SAMPLES + 1):
                u, v = i / SAMPLES, j / SAMPLES
                splat(x0 + (x1 - x0) * u, y0 + (y1 - y0) * v, z1, material['top'], .002)
                splat(x0, y0 + (y1 - y0) * u, z0 + (z1 - z0) * v, material['left'], 0)
                splat(x0 + (x1 - x0) * u, y1, z0 + (z1 - z0) * v, material['right'], 0)
    return image


def offset_for(model):
    probe = 32
    top = min(y for _, _, heading, lane, _ in VARIANTS for north_south in (True, False)
              for y, row in enumerate(render(model(), north_south, lane, heading, probe)) if any(p != KEY for p in row))
    return max(0, -(-(probe - top) // 4) * 4)


def sheet():
    rows, origins = [], []
    for _, _, _, model in VEHICLES:
        offset = offset_for(model)
        top = len(rows)
        band = [[KEY] * 256 for _ in range(16 + offset)]
        for *_, heading, lane, x in VARIANTS:
            for cell, north_south in ((0, True), (32, False)):
                for y, row in enumerate(render(model(), north_south, lane, heading, offset)):
                    band[y][x + cell:x + cell + 32] = row
        rows += band
        origins.append((top, offset))
    if rows[0][0] != KEY:
        raise ValueError('The colour key must be the top-left pixel')
    return rows, origins


def png(rows):
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    raw = b''.join(b'\0' + bytes(v for p in row for v in p) for row in rows)
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', len(rows[0]), len(rows), 8, 2, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def identity(vehicle, variant):
    return '{' + str(uuid.uuid5(uuid.NAMESPACE_URL, f'https://github.com/FreeTrain-Online/freetrain/road-cars/{vehicle}/{variant}')).upper() + '}'


def manifest(origins):
    def colour(c):
        return ','.join(str(v) for v in c)
    lines = ['<?xml version="1.0" encoding="utf-8"?>', '<plug-in>',
             '  <!-- The name, concept and part of the logic come from DummyCar by C477@2両目',
             '       (jp.co.tripod.chiname.lib DummyCars, and the jp.co.tripod.chiname.road.cars',
             '       set). The sprites (cars.png) are novel, drawn for FreeTrain Online.',
             '       名前・概念・ロジックの一部は C477@2両目 氏の DummyCar に由来します。',
             '       スプライト (cars.png) は FreeTrain Online のための新規作成です。 -->',
             '  <title>自動車</title>',
             '  <author>FreeTrain Online contributors←C477@2両目</author>',
             '  <homepage>https://github.com/FreeTrain-Online/freetrain</homepage>',
             '  <depend on="jp.co.tripod.chiname.lib" />',
             '  <contribution type="picture" id="{5D0E3F0C-8C55-5B0E-9A4E-2C1A7E6D3B10}">',
             '    <picture src="cars.png" />', '  </contribution>']
    for (key, ja, _, _), (y, offset) in zip(VEHICLES, origins):
        for suffix, variant, _, _, x in VARIANTS:
            lines += [f'  <contribution type="DummyCar" id="{identity(key, variant)}">',
                      f'    <name>{ja}({suffix[0]}){suffix[1:]}</name>',
                      f'    <sprite origin="{x},{y}" offset="{offset}">',
                      '      <picture ref="{5D0E3F0C-8C55-5B0E-9A4E-2C1A7E6D3B10}" />', '      <variations>']
            for mapping in COLOURS:
                if mapping is None:
                    lines.append('        <colorVariation />')
                    continue
                lines.append('        <colorVariation><spriteType name="colorMapped">')
                lines += [f'          <map from="{colour(s)}" to="{colour(t)}" />' for s, t in zip(RAMP, mapping)]
                lines.append('        </spriteType></colorVariation>')
            lines += ['      </variations>', '    </sprite>', '  </contribution>']
    lines.append('</plug-in>')
    return ('\n'.join(lines) + '\n').encode('utf-8')


def outputs():
    rows, origins = sheet()
    return {'cars.png': png(rows), 'plugin.xml': manifest(origins)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    for name, data in outputs().items():
        path = OUTPUT / name
        if args.check:
            if not path.is_file() or path.read_bytes() != data:
                print('Road car art drift: ' + str(path.relative_to(ROOT)), file=sys.stderr)
                sys.exit(1)
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    print('Road car art: ' + ', '.join(sorted(outputs())))


if __name__ == '__main__':
    main()
