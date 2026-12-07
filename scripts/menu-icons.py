#!/usr/bin/env python3
"""P9-03 / P9-D018: the bank and securities menu icons from the source plugin bitmaps.

ExAV embeds plugins/.../bank_icon.bmp (32x32) and SEC_icon.bmp (64x16) as resources
but never loads them (P9-F012). The port shows them beside View -> Bank counter and
View -> Stock market. Pixels are copied unchanged and fully opaque: the source never
applied a colour key to these images, and the upper-left pixel belongs to the logo.

  python3 scripts/menu-icons.py           # write web/public/assets/menu-*.png
  python3 scripts/menu-icons.py --check   # fail on drift (also run by the delivery check)

Reads the bundled source copies under content/bundled-v2/source/trunk/ (byte-identical to
the pinned ExAV blobs 899a8d3b and 5800e3f3), never the obsolete root plugins/ tree.
Provenance: web/public/assets/menu-icons-NOTICE.txt. Standard library only.
"""
import hashlib
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'scripts'))
import content_bitmap  # noqa: E402

SOURCE = 'content/bundled-v2/source/trunk/'
ICONS = (
    # (output, source, source sha256, width, height)
    ('menu-bank.png', SOURCE + 'plugins/jp.co.tripod.chiname.financial.bank/bank_icon.bmp',
     '950872406c404f1549620086e69acb27836535bf76f9c82098ff0ea0848decfc', 32, 32),
    ('menu-securities.png', SOURCE + 'plugins/jp.co.tripod.chiname.financial.stockmarket/SEC_icon.bmp',
     'bfea06a93c06dd43a99a12a09d51b6691509b6e6657955204c31e5d6cbc42a09', 64, 16),
)
OUT = ROOT / 'web/public/assets'


def render(source, digest, width, height):
    data = (ROOT / source).read_bytes()
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError('Source bitmap changed: ' + source)
    w, h, pixels = content_bitmap.decode(data)
    if (w, h) != (width, height):
        raise ValueError('Unexpected bitmap size: ' + source)
    return content_bitmap.png(w, h, [(*p, 255) for p in pixels])


def main(argv):
    check = '--check' in argv
    for name, source, digest, width, height in ICONS:
        image = render(source, digest, width, height)
        path = OUT / name
        if check:
            if not path.exists() or path.read_bytes() != image:
                raise SystemExit('Menu icon drift: ' + str(path.relative_to(ROOT)))
        else:
            path.write_bytes(image)
        print(f'{name}: {source} {width}x{height} sha256 {hashlib.sha256(image).hexdigest()}')


if __name__ == '__main__':
    main(sys.argv[1:])
