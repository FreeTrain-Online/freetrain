export type PreviewSeason = 'spring' | 'summer' | 'autumn' | 'winter';
export type PreviewBackgroundMode = 'neutral' | 'season' | 'transparent';

export interface Rgb {
  r: number;
  g: number;
  b: number;
}

export interface ColorMapEntry {
  sr: number;
  sg: number;
  sb: number;
  tr: number;
  tg: number;
  tb: number;
}

export type ParsedSpriteEffect =
  | { kind: 'simple' }
  | { kind: 'color-map'; maps: ColorMapEntry[] }
  | { kind: 'hue'; targets: (Rgb | null)[] };

export interface ColorDiffConflict {
  source: Rgb;
  firstTarget: Rgb;
  conflictingTarget: Rgb;
  x: number;
  y: number;
}

export interface ColorDiffResult {
  mappings: ColorMapEntry[];
  conflicts: ColorDiffConflict[];
  warnings: string[];
}

export const NEUTRAL_GALLERY_BG = '#c7d5c2';

export function nightColor(r: number, g: number, b: number): [number, number, number] {
  if (r === 8 && g === 0 && b === 0) return [255, 8, 8];
  if (r === 0 && g === 8 && b === 0) return [252, 243, 148];
  if (r === 0 && g === 0 && b === 8) return [255, 227, 99];
  return [r >> 2, g >> 2, b >> 2];
}

export function seasonBackgroundRgb(season: PreviewSeason, night: boolean): [number, number, number] {
  if (season === 'winter') return night ? [90, 89, 99] : [239, 235, 239];
  return night ? [66, 56, 57] : [222, 195, 132];
}

export function seasonBackgroundHex(season: PreviewSeason, night: boolean): string {
  const [r, g, b] = seasonBackgroundRgb(season, night);
  return `#${r.toString(16).padStart(2, '0')}${g.toString(16).padStart(2, '0')}${b.toString(16).padStart(2, '0')}`;
}

function parseByte(raw: string, full: string): number {
  const trimmed = raw.trim();
  if (!/^\d+$/.test(trimmed)) throw new Error(`Expected 'r,g,b', got '${full}'.`);
  const n = Number(trimmed);
  if (!Number.isInteger(n) || n < 0 || n > 255) throw new Error(`RGB component out of range (0..255) in '${full}'.`);
  return n;
}

function parseColor(raw: string): Rgb {
  const parts = raw.split(',');
  if (parts.length !== 3) throw new Error(`Expected 'r,g,b', got '${raw}'.`);
  return { r: parseByte(parts[0], raw), g: parseByte(parts[1], raw), b: parseByte(parts[2], raw) };
}

function parseAttributes(attrText: string): Record<string, string> {
  const attrs: Record<string, string> = {};
  const re = /([A-Za-z_][\w:.-]*)\s*=\s*(?:"([^"]*)"|'([^']*)')/g;
  let lastIndex = 0;
  for (const m of attrText.matchAll(re)) {
    const gap = attrText.slice(lastIndex, m.index).trim();
    if (gap.length > 0) throw new Error(`Malformed XML attributes near '${gap}'.`);
    attrs[m[1]] = m[2] ?? m[3] ?? '';
    lastIndex = (m.index ?? 0) + m[0].length;
  }
  const trailing = attrText.slice(lastIndex).trim();
  if (trailing.length > 0) throw new Error(`Malformed XML attributes near '${trailing}'.`);
  return attrs;
}

/**
 * Parses a FreeTrain <spriteType> (or <colorVariation>) XML snippet into a SpriteEffect
 * matching RenderRecipeCompiler.ParseSpriteTypeElement.
 */
export function parseSpriteTypeXml(rawXml: string): ParsedSpriteEffect {
  const stripped = rawXml.replace(/<!--[\s\S]*?-->/g, '').trim();
  if (!stripped) return { kind: 'simple' };
  if (/<!DOCTYPE/i.test(stripped)) throw new Error('DOCTYPE declarations are not allowed.');

  // Unwrap optional <colorVariation>...</colorVariation> wrapper.
  let xml = stripped;
  const cvSelf = /^<colorVariation\s*\/>$/.exec(xml);
  if (cvSelf) return { kind: 'simple' };
  const cvWrap = /^<colorVariation(?:\s+[^>]*)?>([\s\S]*)<\/colorVariation>$/.exec(xml);
  if (cvWrap) {
    const inner = cvWrap[1].trim();
    if (!inner) return { kind: 'simple' };
    xml = inner;
  }

  const selfClosing = /^<(spriteType|colorVariation)\b([^>]*)\/>$/.exec(xml);
  let tag: string;
  let attrText: string;
  let body = '';
  if (selfClosing) {
    tag = selfClosing[1];
    attrText = selfClosing[2];
  } else {
    const openClose = /^<(spriteType|colorVariation)\b([^>]*)>([\s\S]*)<\/\1>$/.exec(xml);
    if (!openClose) throw new Error('Expected a valid <spriteType name="...">...</spriteType> element.');
    tag = openClose[1];
    attrText = openClose[2];
    body = openClose[3].trim();
  }

  const attrs = parseAttributes(attrText);
  const name = (attrs.name ?? '').trim();
  if (tag === 'colorVariation' && !name && !body) return { kind: 'simple' };
  if (name === 'default') return { kind: 'simple' };

  const mapNodes: Record<string, string>[] = [];
  if (body) {
    const mapRe = /<map\b([^>]*?)(?:\/>|>\s*<\/map>)/g;
    let cursor = 0;
    for (const m of body.matchAll(mapRe)) {
      const gap = body.slice(cursor, m.index).trim();
      if (gap.length > 0) throw new Error(`Unexpected content inside <${tag}>: '${gap}'.`);
      mapNodes.push(parseAttributes(m[1]));
      cursor = (m.index ?? 0) + m[0].length;
    }
    const tail = body.slice(cursor).trim();
    if (tail.length > 0) throw new Error(`Unexpected content inside <${tag}>: '${tail}'.`);
  }

  if (name === 'colorMapped') {
    const maps: ColorMapEntry[] = mapNodes.map(a => {
      if (a.from === undefined) throw new Error("<map> element is missing required 'from' attribute.");
      if (a.to === undefined) throw new Error("<map> element is missing required 'to' attribute.");
      const s = parseColor(a.from);
      const t = parseColor(a.to);
      return { sr: s.r, sg: s.g, sb: s.b, tr: t.r, tg: t.g, tb: t.b };
    });
    return { kind: 'color-map', maps };
  }

  if (name === 'hueTransform') {
    const targets: (Rgb | null)[] = [null, null, null];
    for (const a of mapNodes) {
      if (a.from === undefined) throw new Error("<map> element is missing required 'from' attribute.");
      if (a.to === undefined) throw new Error("<map> element is missing required 'to' attribute.");
      const src = a.from.trim();
      const parts = src.split(',').map(p => p.trim());
      let idx = -1;
      if (parts.length === 3 && parts.includes('*')) {
        idx = parts.indexOf('*');
      } else {
        const lower = src.toLowerCase();
        if (lower === 'r' || lower === 'red') idx = 0;
        else if (lower === 'g' || lower === 'green') idx = 1;
        else if (lower === 'b' || lower === 'blue') idx = 2;
      }
      if (idx < 0) throw new Error(`Invalid hue mask '${src}'.`);
      targets[idx] = parseColor(a.to);
    }
    return { kind: 'hue', targets };
  }

  throw new Error(`Unsupported spriteType '${name}'.`);
}

/**
 * Applies ExAV automatic night conversion, top-left color-key transparency,
 * and optional colorMapped/hueTransform effects to raw RGBA pixel data.
 */
export function transformSpriteRgba(
  sourceRgba: Uint8ClampedArray,
  width: number,
  height: number,
  options: { night: boolean; effect: ParsedSpriteEffect },
): Uint8ClampedArray {
  const count = width * height;
  const out = new Uint8ClampedArray(count * 4);
  if (count === 0) return out;

  const [kr, kg, kb] = options.night
    ? nightColor(sourceRgba[0], sourceRgba[1], sourceRgba[2])
    : [sourceRgba[0], sourceRgba[1], sourceRgba[2]];

  for (let i = 0; i < count; i++) {
    const o = i * 4;
    const [r, g, b] = options.night
      ? nightColor(sourceRgba[o], sourceRgba[o + 1], sourceRgba[o + 2])
      : [sourceRgba[o], sourceRgba[o + 1], sourceRgba[o + 2]];
    if (r === kr && g === kg && b === kb) {
      out[o] = 0; out[o + 1] = 0; out[o + 2] = 0; out[o + 3] = 0;
    } else {
      out[o] = r; out[o + 1] = g; out[o + 2] = b; out[o + 3] = 255;
    }
  }

  const effect = options.effect;
  if (effect.kind === 'color-map' && effect.maps.length > 0) {
    const table: ColorMapEntry[] = [];
    if (options.night) {
      for (const m of effect.maps) {
        const [sr, sg, sb] = nightColor(m.sr, m.sg, m.sb);
        const [tr, tg, tb] = nightColor(m.tr, m.tg, m.tb);
        table.push({ sr, sg, sb, tr, tg, tb });
      }
    }
    for (const m of effect.maps) table.push(m);

    for (let i = 0; i < out.length; i += 4) {
      if (out[i + 3] === 0) continue;
      const r = out[i], g = out[i + 1], b = out[i + 2];
      for (let t = table.length - 1; t >= 0; t--) {
        const e = table[t];
        if (r === e.sr && g === e.sg && b === e.sb) {
          out[i] = e.tr; out[i + 1] = e.tg; out[i + 2] = e.tb;
          break;
        }
      }
    }
  } else if (effect.kind === 'hue') {
    for (let i = 0; i < out.length; i += 4) {
      if (out[i + 3] === 0) continue;
      const r = out[i], g = out[i + 1], b = out[i + 2];
      for (let ch = 0; ch < 3; ch++) {
        const target = effect.targets[ch];
        if (!target || (target.r === 0 && target.g === 0 && target.b === 0)) continue;
        const primary = ch === 0 ? r : ch === 1 ? g : b;
        if (primary === 0) continue;
        const othersZero = ch === 0 ? g === 0 && b === 0 : ch === 1 ? r === 0 && b === 0 : r === 0 && g === 0;
        if (!othersZero) continue;
        out[i] = (target.r * primary) >> 8;
        out[i + 1] = (target.g * primary) >> 8;
        out[i + 2] = (target.b * primary + 255) >> 8;
        break;
      }
    }
  }

  return out;
}

function rgbKey(r: number, g: number, b: number): number {
  return (r << 16) | (g << 8) | b;
}

function isNightLightMarker(r: number, g: number, b: number): boolean {
  return (r === 8 && g === 0 && b === 0) || (r === 0 && g === 8 && b === 0) || (r === 0 && g === 0 && b === 8);
}

export function diffRgbaColors(
  baseRgba: Uint8ClampedArray,
  variantRgba: Uint8ClampedArray,
  width: number,
  height: number,
): ColorDiffResult {
  if (baseRgba.length !== variantRgba.length || baseRgba.length !== width * height * 4) {
    throw new Error('Images must have matching dimensions.');
  }
  const mappings: ColorMapEntry[] = [];
  const conflicts: ColorDiffConflict[] = [];
  const warnings: string[] = [];
  if (width === 0 || height === 0) return { mappings, conflicts, warnings };

  const baseKey = rgbKey(baseRgba[0], baseRgba[1], baseRgba[2]);
  const variantKey = rgbKey(variantRgba[0], variantRgba[1], variantRgba[2]);
  const baseKeyNight = rgbKey(...nightColor(baseRgba[0], baseRgba[1], baseRgba[2]));
  const variantKeyNight = rgbKey(...nightColor(variantRgba[0], variantRgba[1], variantRgba[2]));

  if (baseKey !== variantKey) {
    warnings.push(
      `Top-left transparency keys differ: base=(${baseRgba[0]},${baseRgba[1]},${baseRgba[2]}), variant=(${variantRgba[0]},${variantRgba[1]},${variantRgba[2]}).`,
    );
  }

  const assoc = new Map<number, number>();
  const conflicted = new Set<number>();

  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      const o = (y * width + x) * 4;
      const sr = baseRgba[o], sg = baseRgba[o + 1], sb = baseRgba[o + 2];
      const tr = variantRgba[o], tg = variantRgba[o + 1], tb = variantRgba[o + 2];
      const sk = rgbKey(sr, sg, sb);
      const tk = rgbKey(tr, tg, tb);
      const existing = assoc.get(sk);
      if (existing !== undefined) {
        if (existing !== tk && !conflicted.has(sk)) {
          conflicted.add(sk);
          conflicts.push({
            source: { r: sr, g: sg, b: sb },
            firstTarget: { r: (existing >> 16) & 255, g: (existing >> 8) & 255, b: existing & 255 },
            conflictingTarget: { r: tr, g: tg, b: tb },
            x,
            y,
          });
        }
      } else {
        assoc.set(sk, tk);
        if (sk !== tk && !(sk === baseKey && tk === variantKey)) {
          mappings.push({ sr, sg, sb, tr, tg, tb });
        }
      }
    }
  }

  for (const m of mappings) {
    const sk = rgbKey(m.sr, m.sg, m.sb);
    const tk = rgbKey(m.tr, m.tg, m.tb);
    if (sk === baseKey) warnings.push(`Source color (${m.sr},${m.sg},${m.sb}) matches base transparency key.`);
    if (tk === variantKey) warnings.push(`Target color (${m.tr},${m.tg},${m.tb}) matches variant transparency key.`);
    if (sk !== baseKey && rgbKey(...nightColor(m.sr, m.sg, m.sb)) === baseKeyNight) {
      warnings.push(`Source color (${m.sr},${m.sg},${m.sb}) turns transparent under automatic night conversion.`);
    }
    if (tk !== variantKey && rgbKey(...nightColor(m.tr, m.tg, m.tb)) === variantKeyNight) {
      warnings.push(`Target color (${m.tr},${m.tg},${m.tb}) turns transparent under automatic night conversion.`);
    }
    if (isNightLightMarker(m.sr, m.sg, m.sb)) {
      warnings.push(`Source color (${m.sr},${m.sg},${m.sb}) is an ExAV automatic-night light marker.`);
    }
    if (isNightLightMarker(m.tr, m.tg, m.tb)) {
      warnings.push(`Target color (${m.tr},${m.tg},${m.tb}) is an ExAV automatic-night light marker.`);
    }
  }

  return { mappings, conflicts, warnings };
}

export function formatColorMapXml(mappings: ColorMapEntry[], wrapInSpriteType = true): string {
  const lines: string[] = [];
  if (wrapInSpriteType) lines.push('<spriteType name="colorMapped">');
  const indent = wrapInSpriteType ? '  ' : '';
  for (const m of mappings) {
    lines.push(`${indent}<map from="${m.sr},${m.sg},${m.sb}" to="${m.tr},${m.tg},${m.tb}" />`);
  }
  if (wrapInSpriteType) lines.push('</spriteType>');
  return lines.join('\n');
}
