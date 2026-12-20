import assert from 'node:assert/strict';
const assertEquals = (actual: unknown, expected: unknown) => assert.deepEqual(actual, expected);
const assertThrows = (fn: () => unknown) => assert.throws(fn);
import {
  diffRgbaColors,
  formatColorMapXml,
  nightColor,
  parseSpriteTypeXml,
  seasonBackgroundHex,
  seasonBackgroundRgb,
  transformSpriteRgba,
} from '../src/lib/picture-previewer.ts';

function rgba(...pixels: [number, number, number, number?][]): Uint8ClampedArray {
  const out = new Uint8ClampedArray(pixels.length * 4);
  for (let i = 0; i < pixels.length; i++) {
    out[i * 4] = pixels[i][0];
    out[i * 4 + 1] = pixels[i][1];
    out[i * 4 + 2] = pixels[i][2];
    out[i * 4 + 3] = pixels[i][3] ?? 255;
  }
  return out;
}

Deno.test('nightColor and seasonal ground swatches match ExAV / PicturePreviewer semantics', () => {
  assertEquals(nightColor(8, 0, 0), [255, 8, 8]);
  assertEquals(nightColor(0, 8, 0), [252, 243, 148]);
  assertEquals(nightColor(0, 0, 8), [255, 227, 99]);
  assertEquals(nightColor(200, 100, 40), [50, 25, 10]);

  assertEquals(seasonBackgroundRgb('spring', false), [222, 195, 132]);
  assertEquals(seasonBackgroundRgb('autumn', true), [66, 56, 57]);
  assertEquals(seasonBackgroundRgb('winter', false), [239, 235, 239]);
  assertEquals(seasonBackgroundRgb('winter', true), [90, 89, 99]);
  assertEquals(seasonBackgroundHex('winter', true), '#5a5963');
});

Deno.test('parseSpriteTypeXml handles colorMapped, hueTransform, colorVariation wrapper, and rejects invalid XML', () => {
  assertEquals(parseSpriteTypeXml(''), { kind: 'simple' });
  assertEquals(parseSpriteTypeXml('<colorVariation />'), { kind: 'simple' });

  const mapped = parseSpriteTypeXml(`
    <colorVariation>
      <spriteType name="colorMapped">
        <!-- comment -->
        <map from="255,0,0" to="0,128,255" />
      </spriteType>
    </colorVariation>
  `);
  assertEquals(mapped, { kind: 'color-map', maps: [{ sr: 255, sg: 0, sb: 0, tr: 0, tg: 128, tb: 255 }] });

  const hue = parseSpriteTypeXml(`
    <spriteType name="hueTransform">
      <map from="*,0,0" to="0,128,255" />
      <map from="blue" to="255,200,0" />
    </spriteType>
  `);
  assertEquals(hue, {
    kind: 'hue',
    targets: [{ r: 0, g: 128, b: 255 }, null, { r: 255, g: 200, b: 0 }],
  });

  assertThrows(() => parseSpriteTypeXml('<!DOCTYPE x><spriteType name="default" />'));
  assertThrows(() => parseSpriteTypeXml('<spriteType name="unknown" />'));
  assertThrows(() => parseSpriteTypeXml('<spriteType name="colorMapped"><map from="256,0,0" to="0,0,0" /></spriteType>'));
  assertThrows(() => parseSpriteTypeXml('<spriteType name="hueTransform"><map from="1,2,3" to="0,0,0" /></spriteType>'));
});

Deno.test('transformSpriteRgba matches PluginImageCodec night transparency, colorMapped, and hueTransform', () => {
  const src = rgba([255, 0, 255], [8, 0, 0], [200, 0, 0], [253, 1, 254]);

  const night = transformSpriteRgba(src, 2, 2, { night: true, effect: { kind: 'simple' } });
  assertEquals([...night.slice(0, 4)], [0, 0, 0, 0]);       // key transparent
  assertEquals([...night.slice(4, 8)], [255, 8, 8, 255]);   // red night light
  assertEquals([...night.slice(8, 12)], [50, 0, 0, 255]);   // quartered red
  assertEquals([...night.slice(12, 16)], [0, 0, 0, 0]);     // night quarter-color trap -> transparent

  const mapped = transformSpriteRgba(src, 2, 2, {
    night: true,
    effect: { kind: 'color-map', maps: [{ sr: 200, sg: 0, sb: 0, tr: 0, tg: 120, tb: 200 }] },
  });
  // Night colorMapped maps NightColor(200,0,0)=(50,0,0) -> NightColor(0,120,200)=(0,30,50).
  assertEquals([...mapped.slice(8, 12)], [0, 30, 50, 255]);

  const hued = transformSpriteRgba(src, 2, 2, {
    night: false,
    effect: { kind: 'hue', targets: [{ r: 0, g: 128, b: 255 }, null, null] },
  });
  assertEquals([...hued.slice(8, 12)], [0, 100, 200, 255]);
});

Deno.test('diffRgbaColors emits colorMapped XML, detects conflicts, and warns on night traps', () => {
  const base = rgba([255, 0, 255], [200, 0, 0], [100, 0, 0], [40, 40, 40]);
  const variant = rgba([255, 0, 255], [0, 120, 220], [0, 60, 110], [40, 40, 40]);

  const diff = diffRgbaColors(base, variant, 2, 2);
  assertEquals(diff.conflicts, []);
  assertEquals(diff.warnings, []);
  assertEquals(diff.mappings, [
    { sr: 200, sg: 0, sb: 0, tr: 0, tg: 120, tb: 220 },
    { sr: 100, sg: 0, sb: 0, tr: 0, tg: 60, tb: 110 },
  ]);

  const xml = formatColorMapXml(diff.mappings, true);
  const roundTripped = transformSpriteRgba(base, 2, 2, { night: false, effect: parseSpriteTypeXml(xml) });
  assertEquals([...roundTripped.slice(4, 16)], [0, 120, 220, 255, 0, 60, 110, 255, 40, 40, 40, 255]);

  // Conflict detection + night transparency trap warning.
  const badBase = rgba([255, 0, 255], [200, 0, 0], [200, 0, 0], [10, 20, 30]);
  const badVar = rgba([255, 0, 255], [253, 1, 254], [0, 0, 200], [10, 20, 30]);
  const badDiff = diffRgbaColors(badBase, badVar, 2, 2);
  assertEquals(badDiff.conflicts.length, 1);
  assertEquals(badDiff.conflicts[0].x, 0);
  assertEquals(badDiff.conflicts[0].y, 1);
  assertEquals(badDiff.warnings.some(w => w.includes('automatic night conversion')), true);
});
