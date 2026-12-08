#!/usr/bin/env python3
"""P9-09: the three ExAV effect sounds, served unchanged at web/public/assets/effects/.

ExAV loads core/res/construction.wav (ConstructionSite, RepeatableSoundEffectImpl 5/200),
core/res/train.wav (Train.move, 1/300) and core/res/vehiclePurchase.wav (TrainPlacementController
asynchronously, TrainTradingDialog synchronously) as system resources. The browser plays the same
bytes: they are copied, never re-encoded, so the served files hash equal to the pinned blobs.

  python3 scripts/effect-sounds.py           # write web/public/assets/effects/*.wav
  python3 scripts/effect-sounds.py --check   # fail on drift (also run by the delivery check)

Reads the bundled source copies under content/bundled-v2/source/trunk/ (byte-identical to the
pinned ExAV 883cf7d blobs). web/src/lib/sound-effects.ts carries the same byte counts and hashes
and verifies them before decoding. Provenance: web/public/assets/effects/NOTICE.txt.
Standard library only.
"""
import hashlib
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SOURCE = 'content/bundled-v2/source/trunk/core/res/'
SOUNDS = (
    # (file, bytes, sha256 of the pinned ExAV blob)
    ('construction.wav', 24634, 'b8abf914200b3806a933cca03805042db53d827bb99dd6b3c3bb376a54532563'),
    ('train.wav', 78812, 'f556e0b0ce18bbe2b9f8c86f3468a6767a6a4f96cab3386338d36da08d890efe'),
    ('vehiclePurchase.wav', 17780, 'e5078f98c3c28dff9c2750008b0923c0f7cee1ad34000cbe5679ec5a5ea38110'),
)
OUT = ROOT / 'web/public/assets/effects'
MODULE = ROOT / 'web/src/lib/sound-effects.ts'


def main(argv):
    check = '--check' in argv
    module = MODULE.read_text(encoding='utf-8')
    for name, size, digest in SOUNDS:
        data = (ROOT / SOURCE / name).read_bytes()
        if len(data) != size or hashlib.sha256(data).hexdigest() != digest:
            raise SystemExit('Source sound changed: ' + SOURCE + name)
        if f"'/assets/effects/{name}', bytes: {size}, sha256: '{digest}'" not in module:
            raise SystemExit('sound-effects.ts does not pin ' + name)
        path = OUT / name
        if check:
            if not path.exists() or path.read_bytes() != data:
                raise SystemExit('Effect sound drift: ' + str(path.relative_to(ROOT)))
        else:
            OUT.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        print(f'{name}: {SOURCE}{name} {size} bytes sha256 {digest}')


if __name__ == '__main__':
    main(sys.argv[1:])
