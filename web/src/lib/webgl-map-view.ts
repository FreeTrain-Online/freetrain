import type { Layer, View } from './content-recipes.ts';
import type { Point } from './map-geometry.ts';
import type { RailwayPickPolicy } from './railway-renderer.ts';
import type { TerrainOperation, TerrainScene } from './terrain-renderer.ts';
import { TerrainOperationIndex } from './terrain-operation-index.ts';
import {
  colorBytes, colorWord, instanceKind, InstanceBuffer, instanceWords, maskWord, noMask, polygonFlag,
  slotSheetSize, slotWords, SpriteAtlas, SpritePainter, type Projection,
} from './webgl-sprites.ts';

/** A moving car, and every operation whose pixels hide the car's. */
export type CarLayer = { op: TerrainOperation; covers: readonly TerrainOperation[] };
type Bounds = { left: number; top: number; right: number; bottom: number };

// The margin around the view that is packed too, in viewports, and at least so many map pixels.
const overscan = .75, minimumOverscan = 384;
// Refill once less than this share of the margin is left.
const refill = .35;

/** Packs operations as instances: one each, so both share an index. */
class InstancePacker {
  private scratch = new Uint32Array(2);
  private bytes = new Uint8Array(this.scratch.buffer);
  constructor(private atlas: SpriteAtlas) {}
  /** Ground chips share their pattern of holes: remember where it is, by its rows. */
  private lone = new Map<readonly string[], { x: number; y: number; width: number; height: number; word: number }>();
  private maskOf(scene: TerrainScene, op: TerrainOperation, b: Bounds): number {
    if (!op.terrainMasks?.length) return noMask;
    const width = b.right - b.left, height = b.bottom - b.top, masks = op.terrainMasks;
    if (masks.length > 1) return this.place(scene, op, b, width, height, masks);
    const [{ rows, left, top }] = masks, x = left - b.left, y = top - b.top, known = this.lone.get(rows);
    if (known && known.x === x && known.y === y && known.width === width && known.height === height) return known.word;
    const word = this.place(scene, op, b, width, height, masks);
    this.lone.set(rows, { x, y, width, height, word });
    return word;
  }
  private place(scene: TerrainScene, op: TerrainOperation, b: Bounds, width: number, height: number, masks: NonNullable<TerrainOperation['terrainMasks']>): number {
    return maskWord(this.atlas.place(`${width},${height}/${scene.maskKey(op, b)}`, width, height, () => {
      const pixels = new Uint8Array(width * height * 4);
      for (const mask of masks) mask.rows.forEach((row, y) => {
        const v = mask.top + y - b.top;
        if (v < 0 || v >= height) return;
        for (let x = 0; x < row.length; x++) {
          const u = mask.left + x - b.left;
          if (row[x] === '1' && u >= 0 && u < width) pixels[(v * width + u) * 4 + 3] = 255;
        }
      });
      return pixels;
    }));
  }
  pack(scene: TerrainScene, op: TerrainOperation, words: Uint32Array, floats: Float32Array, at: number) {
    words.fill(0, at, at + instanceWords);
    words[at + 5] = noMask;
    const b = scene.boundsFor(op);
    if ('layer' in op) { this.sprite(scene, op, op.layer, b, words, floats, at); return; }
    let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
    for (const { x, y } of op.points) { left = Math.min(left, x); top = Math.min(top, y); right = Math.max(right, x); bottom = Math.max(bottom, y); }
    floats[at] = left; floats[at + 1] = top;
    const segment = op.points.length === 2;
    if (!segment && op.points.length !== 4) throw new Error('Unsupported map polygon');
    this.scratch.fill(0);
    op.points.forEach((p, i) => { this.bytes[i * 2] = p.x - left; this.bytes[i * 2 + 1] = p.y - top; });
    words[at + 2] = this.scratch[0]; words[at + 3] = this.scratch[1];
    const convex = !segment && op.points.every((p, i) => {
      const q = op.points[(i + 1) % 4], r = op.points[(i + 2) % 4];
      return (q.x - p.x) * (r.y - q.y) - (q.y - p.y) * (r.x - q.x) > 0;
    });
    const flags = (segment ? polygonFlag.segment : 0) | (convex ? polygonFlag.convex : 0);
    words[at + 4] = instanceKind.polygon << 8 | flags << 16;
    // The shader reads a polygon's mask from two pixels outside its corners, with or without an edge.
    if (op.terrainMasks?.length) words[at + 5] = this.maskOf(scene, op, { left: left - 2, top: top - 2, right: right + 2, bottom: bottom + 2 });
    words[at + 6] = colorWord(op.color);
    if (op.edge) words[at + 7] = colorWord(op.edge);
  }
  private sprite(scene: TerrainScene, op: TerrainOperation, l: Layer, b: Bounds, words: Uint32Array, floats: Float32Array, at: number) {
    const [x, y, z] = l.position;
    if (scene.lacksArt(l)) {
      floats[at] = 16 * (x + y); floats[at + 1] = 8 * (y - x) - 16 * z - 16;
      words[at + 2] = 32 | 32 << 16; words[at + 4] = instanceKind.placeholder << 8; words[at + 7] = colorWord('#e00000');
      return;
    }
    const [sx, sy, w, h] = l.frame.rectangle!, sheet = scene.spriteImage(l);
    const place = this.atlas.place(sheet.image, sheet.width, sheet.height, () => sheet.image as TexImageSource);
    floats[at] = b.left; floats[at + 1] = b.top;
    words[at + 2] = w | h << 16; words[at + 3] = place.u + sx | place.v + sy << 16;
    words[at + 4] = place.layer | instanceKind.sprite << 8;
    words[at + 5] = this.maskOf(scene, op, b);
  }
}

/** The packed operations of one part of the map. */
class PackedMap {
  words = new Uint32Array(4096 * instanceWords);
  floats = new Float32Array(this.words.buffer);
  count = 0;
  index!: TerrainOperationIndex;
  /** What each row's art reaches, in map pixels. */
  private tops: Float32Array;
  private bottoms: Float32Array;
  /** Cars drawn apart from the scene: their instances are emptied. */
  private hidden = new Map<string, number>();
  private packer: InstancePacker;
  constructor(public scene: TerrainScene, readonly atlas: SpriteAtlas, readonly buffer: InstanceBuffer,
    /** The part of the map packed here; undefined for all of it. */
    readonly area: Bounds | undefined, private columns: number, rows: number) {
    this.tops = new Float32Array(rows).fill(Infinity); this.bottoms = new Float32Array(rows).fill(-Infinity);
    this.packer = new InstancePacker(atlas);
  }
  private write(op: TerrainOperation, i: number) {
    this.packer.pack(this.scene, op, this.words, this.floats, i * instanceWords);
    const b = this.scene.boundsFor(op), row = Math.floor(this.scene.columnIndex(op) / this.columns);
    if (b.top < this.tops[row]) this.tops[row] = b.top;
    if (b.bottom > this.bottoms[row]) this.bottoms[row] = b.bottom;
  }
  private resize(instances: number) {
    const words = new Uint32Array(Math.ceil(instances * 1.25) * instanceWords);
    words.set(this.words.subarray(0, this.count * instanceWords));
    this.words = words; this.floats = new Float32Array(words.buffer);
  }
  add(op: TerrainOperation) {
    if ((this.count + 1) * instanceWords > this.words.length) this.resize(this.count * 2);
    this.write(op, this.count++);
  }
  finish(operations: readonly TerrainOperation[]) {
    this.index = new TerrainOperationIndex(this.scene, operations);
    this.buffer.upload(this.words, this.count * instanceWords);
  }
  /** Replaces the columns that differ in a newer scene. */
  patch(scene: TerrainScene, columns: readonly number[]) {
    this.show();
    const cells = this.area && columns.length ? scene.viewportCells({ x: 0, y: 0, zoom: 1 }, [this.area]) : undefined;
    const changes: { column: number; start: number; end: number; next: readonly TerrainOperation[] }[] = [];
    for (const column of [...columns].sort((a, b) => a - b)) {
      const [start, end] = this.index.range(column);
      const next = !cells || end > start || cells.contains(column) ? scene.columnOperations(column) : [];
      if (end > start || next.length) changes.push({ column, start, end, next });
    }
    this.index.replace(scene, new Map(changes.map(c => [c.column, c.next])));
    this.scene = scene;
    if (!changes.length) return;
    if (changes.every(c => c.end - c.start === c.next.length)) {
      for (const { start, next } of changes) {
        next.forEach((op, i) => this.write(op, start + i));
        this.buffer.patch(this.words, start * instanceWords, next.length * instanceWords);
      }
      return;
    }
    const old = this.words, count = changes.reduce((n, c) => n + c.next.length - c.end + c.start, this.count);
    this.words = new Uint32Array(Math.max(old.length, Math.ceil(count * 1.25) * instanceWords));
    this.floats = new Float32Array(this.words.buffer);
    let from = 0, to = 0;
    for (const { start, end, next } of changes) {
      this.words.set(old.subarray(from * instanceWords, start * instanceWords), to * instanceWords);
      to += start - from; from = end;
      for (const op of next) this.write(op, to++);
    }
    this.words.set(old.subarray(from * instanceWords, this.count * instanceWords), to * instanceWords);
    this.count = count;
    this.buffer.upload(this.words, count * instanceWords);
  }
  /** Leaves out exactly these cars. */
  hide(cars: ReadonlySet<string>) {
    for (const [car, i] of this.hidden) if (!cars.has(car)) { this.restore(i); this.hidden.delete(car); }
    for (const car of cars) {
      if (this.hidden.has(car)) continue;
      const op = this.index.cars.get(car); if (!op) continue;
      const i = this.index.position(op); if (i < 0) continue;
      this.words[i * instanceWords + 2] = 0;
      this.buffer.patch(this.words, i * instanceWords, instanceWords);
      this.hidden.set(car, i);
    }
  }
  private restore(i: number) {
    this.write(this.index.operations[i], i);
    this.buffer.patch(this.words, i * instanceWords, instanceWords);
  }
  private show() { for (const i of this.hidden.values()) this.restore(i); this.hidden.clear(); }
  /** The instances of the rows that reach between two heights. */
  visible(top: number, bottom: number): [first: number, end: number] {
    let low = 0, high = this.tops.length;
    while (low < high && !(this.bottoms[low] >= top && this.tops[low] <= bottom)) low++;
    while (high > low && !(this.bottoms[high - 1] >= top && this.tops[high - 1] <= bottom)) high--;
    return [this.index.range(low * this.columns)[0], this.index.range(high * this.columns)[0]];
  }
}

type Work = { map: PackedMap; publication: number; steps: Generator<void> };
const covers = (area: Bounds | undefined, b: Bounds, x = 0, y = 0) => !area ||
  area.left <= b.left - x && area.top <= b.top - y && area.right >= b.right + x && area.bottom >= b.bottom + y;

/** The WebGL2 counterpart of TerrainViewport and of TrainCompositor's painting.
 * It keeps no image of the map: each frame paints the visible rows from one
 * instance buffer. The camera can move within the packed area without any
 * rebuilding, and at any zoom. */
/** Without a GPU, WebGL2 runs on the CPU and paints moving trains slower than Canvas 2D does.
 * Chrome grants SwiftShader contexts in spite of failIfMajorPerformanceCaveat. */
function softwareRenderer(gl: WebGL2RenderingContext) {
  const info = gl.getExtension('WEBGL_debug_renderer_info');
  return /swiftshader|llvmpipe|softpipe|software|basic render/i.test(String(gl.getParameter(info?.UNMASKED_RENDERER_WEBGL ?? gl.RENDERER)));
}
export class WebGLMapView {
  private painter: SpritePainter;
  private front?: PackedMap;
  private work?: Work;
  private atlas: SpriteAtlas;
  private publication = 0;
  private displayed = 0;
  private updateKind = 'full';
  private cars = 0;
  private spareBuffer?: InstanceBuffer;
  private streams: InstanceBuffer[];
  private painted = '';
  private version = 0;
  constructor(private canvas: HTMLCanvasElement, private scene: TerrainScene, private map: { width: number; height: number }) {
    const gl = canvas.getContext('webgl2', { alpha: false, antialias: false, depth: false, stencil: false, failIfMajorPerformanceCaveat: true });
    if (!gl) throw new Error('WebGL2 unavailable');
    if (softwareRenderer(gl)) throw new Error('WebGL2 without a GPU');
    this.painter = new SpritePainter(gl);
    this.atlas = new SpriteAtlas(gl);
    this.streams = [new InstanceBuffer(gl), new InstanceBuffer(gl)];
  }
  dispose() {
    this.abandon(); this.atlas.dispose(); this.painter.dispose();
    for (const b of [this.spareBuffer, this.front?.buffer, this.work?.map.buffer, ...this.streams]) b?.dispose();
    this.front = this.work = undefined;
  }
  setScene(scene: TerrainScene) {
    this.scene = scene; this.publication++;
    const columns = this.front && scene.changedColumns(this.front.scene);
    this.updateKind = columns ? 'local' : 'full';
    if (this.work && !scene.changedColumns(this.work.map.scene)) this.abandon();
    if (!columns) return;
    this.front!.patch(scene, columns);
    this.displayed = this.publication; this.version++;
    scene.retainViewportOperations(this.front!.index.operations);
  }
  private abandon() {
    if (!this.work) return;
    const { map } = this.work; this.work = undefined; this.spareBuffer = map.buffer;
    if (map.atlas !== this.atlas) map.atlas.dispose();
  }
  private *build(map: PackedMap, area: Bounds): Generator<void> {
    const operations: TerrainOperation[] = [];
    for (const batch of map.scene.viewportOperations({ x: -area.left, y: -area.top, zoom: 1 }, area.right - area.left, area.bottom - area.top)) {
      for (let i = 0; i < batch.length; i++) {
        operations.push(batch[i]); map.add(batch[i]);
        if (i % 256 === 255) yield;
      }
      yield;
    }
    map.finish(operations);
  }
  private start(b: Bounds) {
    this.abandon();
    const x = Math.max(minimumOverscan, (b.right - b.left) * overscan), y = Math.max(minimumOverscan, (b.bottom - b.top) * overscan);
    const area = { left: Math.floor(b.left - x), top: Math.floor(b.top - y), right: Math.ceil(b.right + x), bottom: Math.ceil(b.bottom + y) };
    // The front keeps its own atlas until the new map replaces it.
    const atlas = this.atlas.crowded ? new SpriteAtlas(this.painter.gl) : this.atlas;
    const buffer = this.spareBuffer ?? new InstanceBuffer(this.painter.gl); this.spareBuffer = undefined;
    const map = new PackedMap(this.scene, atlas, buffer, this.scene.boundedCells ? area : undefined, this.map.width, this.map.height);
    this.work = { map, publication: this.publication, steps: this.build(map, area) };
  }
  private complete({ map, publication }: Work) {
    if (publication !== this.publication) {
      // setScene drops work that the latest scene cannot patch.
      map.patch(this.scene, this.scene.changedColumns(map.scene)!);
    }
    this.spareBuffer = this.front?.buffer;
    if (map.atlas !== this.atlas) { this.atlas.dispose(); this.atlas = map.atlas; }
    this.front = map; this.displayed = this.publication; this.version++;
    this.scene.retainViewportOperations(map.index.operations);
  }
  private bounds(view: View, width: number, height: number): Bounds {
    return { left: -view.x / view.zoom, top: -view.y / view.zoom, right: (width - view.x) / view.zoom, bottom: (height - view.y) / view.zoom };
  }
  /** Prepares the map for a view. Paint follows, once the cars are known. */
  prepare(view: View, width: number, height: number) {
    const b = this.bounds(view, width, height), front = this.front;
    const marginX = Math.max(minimumOverscan, (b.right - b.left) * overscan) * refill, marginY = Math.max(minimumOverscan, (b.bottom - b.top) * overscan) * refill;
    const outdated = this.displayed !== this.publication, wanted = !front || outdated || !covers(front.area, b, marginX, marginY);
    if (!wanted) { if (this.work) this.abandon(); }
    else if (!this.work || !covers(this.work.map.area, b)) this.start(b);
    if (this.work) {
      const deadline = performance.now() + (front && covers(front.area, b) ? 6 : 12);
      do {
        if (this.work.steps.next().done) { const work = this.work; this.work = undefined; this.complete(work); break; }
      } while (performance.now() < deadline);
    }
    const ready = !!this.front, complete = ready && this.displayed === this.publication && covers(this.front!.area, b);
    return { ready, settled: complete, pending: !!this.work || !complete, renderZoom: view.zoom, updateKind: this.updateKind };
  }
  /** Paints the scene with these cars, rearmost first, instead of the hidden ones. Returns the instances painted. */
  paint(view: View, width: number, height: number, dpr: number, hidden: ReadonlySet<string>, cars: readonly CarLayer[]): number {
    const front = this.front!, canvas = this.canvas, w = Math.round(width * dpr), h = Math.round(height * dpr);
    const resized = canvas.width !== w || canvas.height !== h;
    if (resized) { canvas.width = w; canvas.height = h; }
    // A whole-pixel camera keeps every sprite's phase, so panning does not shimmer.
    const scale = view.zoom * dpr, shiftX = Math.round(view.x * dpr), shiftY = Math.round(view.y * dpr);
    const baseX = Math.round((w / 2 - shiftX) / scale), baseY = Math.round((h / 2 - shiftY) / scale);
    const p: Projection = { baseX, baseY, shiftX: shiftX + baseX * scale, shiftY: shiftY + baseY * scale, scale };
    const b = this.bounds(view, width, height), [first, end] = front.visible(b.top - 2 / scale, b.bottom + 2 / scale);
    // The browser keeps showing the last frame, so an overlay change needs no new one.
    const key = [this.version, scale, shiftX, shiftY, w, h].join('/');
    if (!cars.length && !hidden.size && !this.cars && key === this.painted && !resized) return end - first;
    this.painted = key; this.cars = cars.length + hidden.size;
    front.hide(hidden);
    const sheets = this.layOut(front, cars, p, w, h);
    // Finish the first sheet before the screen: changing targets mid-frame is slow on phones.
    if (sheets.length) this.cut(front, sheets[0], p);
    this.painter.begin(w, h, colorBytes(front.scene.backgroundColor));
    this.painter.paint(front.atlas, front.buffer, first, end - first, p, w, h);
    sheets.forEach((sheet, i) => {
      if (i) this.cut(front, sheet, p);
      this.streams[1].upload(sheet.cars, sheet.cars.length, true);
      this.painter.paint(front.atlas, this.streams[1], 0, sheet.cars.length / instanceWords, p, w, h);
    });
    return end - first;
  }
  private cut(front: PackedMap, sheet: Sheet, p: Projection) {
    if (!sheet.slots) return;
    this.streams[0].upload(sheet.pieces, sheet.pieces.length, true);
    this.painter.cut(front.atlas, this.streams[0], sheet.slots, sheet.pieces.length / slotWords - sheet.slots, sheet.height, p);
  }
  /** Gives each partly covered car a slot beside the others, where the covers are cut out of it. */
  private layOut(front: PackedMap, cars: readonly CarLayer[], p: Projection, width: number, height: number): Sheet[] {
    const sheets: Sheet[] = [], packer = new InstancePacker(front.atlas);
    let final: number[][] = [], bodies: number[][] = [], holes: number[][] = [], x = 0, y = 0, row = 0;
    const flush = () => {
      if (final.length) sheets.push({ cars: new Uint32Array(final.flat()), pieces: new Uint32Array([...bodies, ...holes].flat()), slots: bodies.length, height: y + row });
      final = []; bodies = []; holes = []; x = y = row = 0;
    };
    const words = new Uint32Array(slotWords), floats = new Float32Array(words.buffer), shorts = new Int16Array(words.buffer);
    for (const { op, covers } of cars) {
      const b = front.scene.boundsFor(op);
      const left = Math.max(0, Math.floor((b.left - p.baseX) * p.scale + p.shiftX) - 1), top = Math.max(0, Math.floor((b.top - p.baseY) * p.scale + p.shiftY) - 1);
      const w = Math.min(width, Math.ceil((b.right - p.baseX) * p.scale + p.shiftX) + 1) - left, h = Math.min(height, Math.ceil((b.bottom - p.baseY) * p.scale + p.shiftY) + 1) - top;
      if (w <= 0 || h <= 0) continue;
      packer.pack(front.scene, op, words, floats, 0);
      if (!covers.length || w > slotSheetSize || h > slotSheetSize) { final.push([...words.subarray(0, instanceWords)]); continue; }
      if (x + w > slotSheetSize) { x = 0; y += row; row = 0; }
      if (y + h > slotSheetSize) flush();
      const place = (into: number[][]) => {
        shorts.set([x - left, y - top, x, y, x + w, y + h], instanceWords * 2);
        into.push([...words]);
      };
      place(bodies);
      for (const cover of covers) { packer.pack(front.scene, cover, words, floats, 0); place(holes); }
      words.fill(0);
      floats[0] = left; floats[1] = top; words[2] = w | h << 16; words[3] = x | y << 16;
      words[4] = instanceKind.slot << 8; words[5] = noMask;
      final.push([...words.subarray(0, instanceWords)]);
      x += w; row = Math.max(row, h);
    }
    flush();
    return sheets;
  }
  get presentation() { return this.front ? { scene: this.front.scene, operations: this.front.index.operations, index: this.front.index } : undefined; }
  private inside(p: Point, view: View): boolean {
    const x = (p.x - view.x) / view.zoom, y = (p.y - view.y) / view.zoom;
    return covers(this.front!.area, { left: x, top: y, right: x, bottom: y });
  }
  pick(p: Point, view: View) {
    return this.front && this.inside(p, view) ? this.front.scene.pickOperations(p, view, this.front.index.operations) : undefined;
  }
  pickLocation(p: Point, view: View, policy: RailwayPickPolicy) {
    return this.front && this.inside(p, view) ? this.front.scene.pickLocation(p, view, policy) : undefined;
  }
}
type Sheet = { cars: Uint32Array; pieces: Uint32Array; slots: number; height: number };
