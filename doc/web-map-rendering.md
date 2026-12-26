# Map rendering

The live map has two renderers. WebGL2 is the default, and Canvas 2D is the fallback.

| | WebGL2 | Canvas 2D |
| --- | --- | --- |
| Used for | The live map | The live map when WebGL2 is not usable, the start page demo, the PNG export |
| Source, in `web/src/lib` | `webgl-map-view.ts`, `webgl-sprites.ts` | `terrain-viewport.ts`, `TrainCompositor.draw` |
| Keeps between frames | The map's drawing operations and art, on the GPU | A finished picture of the map around the view |

## Choosing a renderer

- `/?renderer=canvas2d` keeps the live map on Canvas 2D. Any other address uses
  WebGL2 where it can. The choice applies to that page load and is not stored.
- `data-renderer` on `canvas.world-canvas` is `webgl2` or `canvas2d`, whichever
  painted the last frame.

The map falls back to Canvas 2D by itself when:

- the browser has no WebGL2;
- WebGL2 would run on the CPU, because there is no GPU or hardware acceleration is
  off. The map recognizes software renderers such as SwiftShader and llvmpipe by
  name, since Chrome grants them even with `failIfMajorPerformanceCaveat`;
- the art does not fit the GPU's textures;
- the browser takes the WebGL2 context away, as phones do in the background. WebGL2
  takes over again once the context is restored.

Except for a lost context, the browser console then says "The map falls back to
Canvas 2D." and gives the reason.

## What both share

`TerrainScene` turns the world into drawing operations in painter's order. Both
renderers draw those operations, and picking reads them, so a click finds the same
object with either. `TrainCompositor` decides for both where a moving car goes in
that order and what covers it. `MapRenderer` chooses the renderer.

With WebGL2 the page has two canvases. The map is on `canvas.world-canvas-gl`, and
`canvas.world-canvas` above it holds previews, names and the selection. With Canvas
2D everything is on `canvas.world-canvas`. Input always goes to that canvas.

## WebGL2

- `webgl-sprites.ts` holds the shaders, the texture atlas and the buffers.
  `webgl-map-view.ts` packs each operation as one 32-byte instance, for the view and
  a margin around it. Panning and zooming within the margin rebuild nothing. A local
  edit replaces only its columns.
- No picture of the map is kept. Each frame paints the visible rows again, so a
  moving train needs no repair of what it uncovers. `TrainCompositor.layers` names,
  for each moving car, the operations that hide it, and those are cut out of the car.

## Canvas 2D

- `terrain-viewport.ts` keeps the last finished picture of the view and a margin
  around it. Panning and zooming show that picture at once, while the next one is
  painted in slices between frames.
- A local edit repaints only the rectangles it changed. Each frame,
  `TrainCompositor.draw` repaints the rectangles around moving cars.

Most of this code is there to avoid repainting, which is slow in Safari.

## Plan for Canvas 2D

Canvas 2D stays as the fallback, as the picture that WebGL2 is compared with, and
because test browsers have no GPU. Its live map is frozen: fix wrong pictures and
crashes, but do no more speed work on it.

Review it once WebGL2 has been the default for a few months. The game does not
report which renderer players get, so the review needs bug reports or a counter. If
few players depend on the fallback, replace `terrain-viewport.ts` and
`TrainCompositor.draw` with a plain version that repaints everything. The basic
sprite painting in `terrain-renderer.ts` stays in any case: the PNG export, the
start page demo and the train color preview use it.

## Measurements

Measured on 26 December 2026 on one Mac, headless, with the medium city and its
moving trains, in frames per second (standing still / panning / zoomed out):

| Browser | Canvas 2D | WebGL2 |
| --- | --- | --- |
| WebKit 27.2, 1600x1000 at 2x | 42 / 29 / 15 | 60 / 60 / 60 |
| Firefox, 1560x875 at 1x | 57 / 33 / 12 | 117 / 119 / 119 |

Chromium without a GPU, in a small world with three moving cars, reached 16 frames
per second with WebGL2 and 60 with Canvas 2D.

At whole-number scales, no pixel differs between the two by more than 48 of 255, and
most are equal. The rest are antialiased polygon edges. At fractional zoom about 0.1%
of the pixels pick the neighboring texel, but some 16% at 0.5x in WebKit, whose
canvas rounds such ties the other way than Chrome's.

## Tests

- `web/tests/webgl-map-view.test.ts` compares patched WebGL2 maps with fresh ones and
  checks that software renderers are refused.
- `web/tests/browser/webgl-renderer.spec.ts` compares both renderers in the live app,
  loses and restores the context, and starts without WebGL2.
- The other browser specs run on Canvas 2D, and many read its pixels. A spec asks for
  WebGL2 with `test.use({ renderer: 'webgl2' })`, which then runs on the CPU and is slow.
