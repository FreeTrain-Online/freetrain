// A page for developers, in English only. Names from content are shown in every language they have.
import { contributionNames } from './lib/content-localization.ts';
import { loadRenderCatalog, RecipeImageCache, instantiate, type RenderCatalog, type Variant, type ReadyScene, type DrawEffect } from './lib/content-recipes.ts';
import {
  NEUTRAL_GALLERY_BG,
  diffRgbaColors,
  formatColorMapXml,
  parseSpriteTypeXml,
  seasonBackgroundHex,
  transformSpriteRgba,
  type ParsedSpriteEffect,
  type PreviewBackgroundMode,
  type PreviewSeason,
} from './lib/picture-previewer.ts';
import './content-gallery.css';

const select = (id: string) => document.getElementById(id) as HTMLSelectElement;
const input = (id: string) => document.getElementById(id) as HTMLInputElement;
const button = (id: string) => document.getElementById(id) as HTMLButtonElement;
const textarea = (id: string) => document.getElementById(id) as HTMLTextAreaElement;

const status = document.getElementById('status')!, frames = document.getElementById('frames')!, credits = document.getElementById('credits')!;
const names = document.getElementById('names') as HTMLTableElement;
const loadFailed = 'Content could not load. Reload to retry.';
const canvas = document.getElementById('composition') as HTMLCanvasElement;
const plugin = select('plugin'), choice = select('recipe'), season = select('season'), effect = select('effect'), night = input('night'), height = input('height');
const zoomSelect = select('zoom'), backgroundSelect = select('background');

// Local PicturePreviewer + ColorDiff elements
const previewerSection = document.getElementById('picture-previewer') as HTMLDetailsElement;
const previewerFile = input('previewer-file');
const previewerVariant = input('previewer-variant');
const previewerSeason = select('previewer-season');
const previewerNight = input('previewer-night');
const previewerZoom = select('previewer-zoom');
const previewerBg = select('previewer-bg');
const previewerReload = button('previewer-reload');
const previewerDropzone = document.getElementById('previewer-dropzone')!;
const previewerStatus = document.getElementById('previewer-status')!;
const previewerCanvas = document.getElementById('previewer-canvas') as HTMLCanvasElement;
const previewerXml = textarea('previewer-xml');
const previewerXmlStatus = document.getElementById('previewer-xml-status')!;
const previewerDiff = textarea('previewer-diff');
const previewerDiffDiag = document.getElementById('previewer-diff-diagnostics')!;
const previewerApplyDiff = button('previewer-apply-diff');
const previewerCopyDiff = button('previewer-copy-diff');

interface LoadedBitmap {
  name: string;
  width: number;
  height: number;
  rgba: Uint8ClampedArray;
  file: File;
}

let previewBase: LoadedBitmap | null = null;
let previewVariantImg: LoadedBitmap | null = null;
let previewEffect: ParsedSpriteEffect = { kind: 'simple' };

renderPreviewer();

const cache = new RecipeImageCache();
let generation = 0, catalog: RenderCatalog, scene: ReadyScene | undefined;
const view = { x: 300, y: 250, zoom: 2 };

function options() {
  const recipes = catalog.renderRecipes.filter(r => !plugin.value || r.pluginId === plugin.value);
  choice.replaceChildren(...recipes.map(r => new Option(`${r.id} (${r.handler})`, r.id)));
  void render();
}

const fieldLabels = { plugin: 'Plugin', name: 'Name', group: 'Group', subgroup: 'Subgroup', design: 'Design', type: 'Type', company: 'Company' };
const languageNames = new Intl.DisplayNames(['en'], { type: 'language' });

function renderNames(recipe: RenderCatalog['renderRecipes'][number]) {
  const { languages, rows } = contributionNames(catalog, recipe);
  const cell = (tag: 'th' | 'td', value: string, lang?: string) => {
    const element = document.createElement(tag);
    element.textContent = value;
    if (lang) element.lang = lang;
    return element;
  };
  const row = (...cells: HTMLElement[]) => {
    const element = document.createElement('tr');
    element.append(...cells);
    return element;
  };
  names.replaceChildren(
    row(cell('th', 'Names'), ...languages.map(id => cell('th', `${languageNames.of(id) ?? id} (${id})`))),
    ...rows.map(({ field, texts }) => row(cell('th', fieldLabels[field]),
      ...texts.map((value, i) => value === undefined ? cell('td', '—') : cell('td', value, languages[i])))),
  );
}

async function render() {
  if (!catalog) return;
  const current = ++generation;
  scene = undefined;
  canvas.dataset.ready = 'false';
  frames.replaceChildren();
  names.replaceChildren();
  const ctx = canvas.getContext('2d')!;
  ctx.clearRect(0, 0, canvas.width, canvas.height);
  const recipe = catalog.renderRecipes.find(r => r.id === choice.value);
  if (!recipe) return;
  renderNames(recipe);
  const zoom = Math.max(1, Number(zoomSelect.value) || 2);
  view.zoom = zoom;
  status.textContent = 'Loading…';
  credits.textContent = `${recipe.pluginId}\n${recipe.sourcePath ?? ''}\n${recipe.id}\n${recipe.handler}\nDeclared plugin author: ${JSON.stringify(catalog.plugins?.find(p => p.id === recipe.pluginId)?.author ?? null)}\nImage credits are retained as declared evidence; namespace alone does not verify individual authorship.`;
  const variant: Variant = { season: season.value as Variant['season'], night: night.checked };
  const variantKey = `${variant.season}/${variant.night ? 'night' : 'day'}`;
  if (recipe.handler === 'variable-height') {
    height.min = String(recipe.fields.minHeight);
    height.max = String(recipe.fields.maxHeight);
    height.value = String(Math.max(Number(height.min), Math.min(Number(height.max), Number(height.value))));
  }
  height.disabled = recipe.handler !== 'variable-height';
  try {
    const layers = instantiate(recipe, recipe.id, [0, 0, 0], { height: Number(height.value) });
    const ready = await cache.ready(catalog, layers, variant);
    const cards = await Promise.all(recipe.frames.map(async frame => {
      const article = document.createElement('article'), label = document.createElement('p');
      label.textContent = frame.key;
      article.append(label);
      if (frame.status === 'invisible') { label.textContent += ' — Invisible'; return article; }
      if (!frame.masks?.[variantKey]) { label.textContent += ' — Invalid source crop'; article.dataset.diagnostic = 'true'; return article; }
      const binding = catalog.surfaceSets[frame.surfaceSet!][variantKey];
      const asset = catalog.assets?.find(a => a.path === binding.sourcePath);
      const source = document.createElement('p');
      source.textContent = `${binding.sourcePath} · Author: ${JSON.stringify(asset?.author ?? null)} · Credits: ${JSON.stringify(asset?.credits ?? null)}`;
      article.append(source);
      const image = await cache.get(binding.image), [sx, sy, w, h] = frame.rectangle!;
      const c = document.createElement('canvas');
      c.width = w * zoom; c.height = h * zoom;
      const context = c.getContext('2d')!;
      if (backgroundSelect.value === 'season') {
        context.fillStyle = seasonBackgroundHex(variant.season as PreviewSeason, variant.night);
        context.fillRect(0, 0, c.width, c.height);
      }
      context.imageSmoothingEnabled = false;
      context.drawImage(image.image, sx, sy, w, h, 0, 0, w * zoom, h * zoom);
      article.append(c);
      return article;
    }));
    if (current !== generation) return;
    frames.replaceChildren(...cards);
    scene = ready;
    ctx.fillStyle = backgroundSelect.value === 'season'
      ? seasonBackgroundHex(variant.season as PreviewSeason, variant.night)
      : NEUTRAL_GALLERY_BG;
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    const drawEffect: DrawEffect = effect.value === 'shape' ? { kind: 'shape', color: '#ffd45a' } : effect.value === 'alpha' ? { kind: 'alpha' } : { kind: 'normal' };
    ready.draw(ctx, view, drawEffect);
    canvas.dataset.ready = 'true';
    canvas.dataset.recipe = recipe.id;
    canvas.dataset.variant = variantKey;
    const frameCount = recipe.frames.length, diagnostics = recipe.frames.filter(f => f.status === 'invalid-source-crop').length;
    status.textContent = `${frameCount} ${frameCount === 1 ? 'frame' : 'frames'} · ${diagnostics} source crop diagnostics · ${catalog.renderRecipes.length} recipes`;
  } catch (error) {
    if (current === generation) status.textContent = loadFailed;
  }
}

canvas.addEventListener('click', event => {
  const rect = canvas.getBoundingClientRect();
  const picked = scene?.pick((event.clientX - rect.left) * canvas.width / rect.width, (event.clientY - rect.top) * canvas.height / rect.height, view);
  document.getElementById('selection')!.textContent = picked ? `${picked.recipeId} · ${picked.frame.key}` : 'No opaque sprite';
});

plugin.addEventListener('change', options);
for (const control of [choice, season, night, height, effect, zoomSelect, backgroundSelect]) {
  control.addEventListener('change', () => void render());
}

loadRenderCatalog().then(value => {
  catalog = value;
  plugin.append(...[...new Set(catalog.renderRecipes.map(r => r.pluginId))].sort().map(p => new Option(p, p)));
  options();
}).catch(() => { status.textContent = loadFailed; });

// --- Local PicturePreviewer + ColorDiff ---

async function decodeLocalFile(file: File): Promise<LoadedBitmap> {
  const bitmap = await createImageBitmap(file);
  try {
    const offscreen = document.createElement('canvas');
    offscreen.width = bitmap.width;
    offscreen.height = bitmap.height;
    const ctx = offscreen.getContext('2d')!;
    ctx.drawImage(bitmap, 0, 0);
    const data = ctx.getImageData(0, 0, bitmap.width, bitmap.height).data;
    return { name: file.name, width: bitmap.width, height: bitmap.height, rgba: data, file };
  } finally {
    bitmap.close();
  }
}

function updateSpriteTypeFromTextarea(): void {
  try {
    previewEffect = parseSpriteTypeXml(previewerXml.value);
    previewerXmlStatus.classList.remove('error');
    previewerXmlStatus.textContent = previewerXml.value.trim()
      ? `Effect applied (${previewEffect.kind}).`
      : '';
  } catch (err) {
    previewerXmlStatus.classList.add('error');
    previewerXmlStatus.textContent = err instanceof Error ? err.message : String(err);
  }
}

function renderPreviewer(): void {
  const ctx = previewerCanvas.getContext('2d')!;
  if (!previewBase) {
    previewerStatus.textContent = 'Drop a PNG or BMP image here, or choose a file above.';
    ctx.clearRect(0, 0, previewerCanvas.width, previewerCanvas.height);
    return;
  }

  const z = Math.max(1, Number(previewerZoom.value) || 2);
  const s = previewerSeason.value as PreviewSeason;
  const isNight = previewerNight.checked;
  const bgMode = previewerBg.value as PreviewBackgroundMode;

  const transformed = transformSpriteRgba(previewBase.rgba, previewBase.width, previewBase.height, {
    night: isNight,
    effect: previewEffect,
  });

  const srcCanvas = document.createElement('canvas');
  srcCanvas.width = previewBase.width;
  srcCanvas.height = previewBase.height;
  srcCanvas.getContext('2d')!.putImageData(new ImageData(new Uint8ClampedArray(transformed), previewBase.width, previewBase.height), 0, 0);

  previewerCanvas.width = previewBase.width * z;
  previewerCanvas.height = previewBase.height * z;
  ctx.clearRect(0, 0, previewerCanvas.width, previewerCanvas.height);
  if (bgMode === 'season') {
    ctx.fillStyle = seasonBackgroundHex(s, isNight);
    ctx.fillRect(0, 0, previewerCanvas.width, previewerCanvas.height);
  } else if (bgMode === 'neutral') {
    ctx.fillStyle = NEUTRAL_GALLERY_BG;
    ctx.fillRect(0, 0, previewerCanvas.width, previewerCanvas.height);
  }
  ctx.imageSmoothingEnabled = false;
  ctx.drawImage(srcCanvas, 0, 0, previewBase.width, previewBase.height, 0, 0, previewerCanvas.width, previewerCanvas.height);

  previewerStatus.textContent = `${previewBase.name} (${previewBase.width}×${previewBase.height})`;
}

function renderColorDiff(): void {
  previewerDiffDiag.classList.remove('error');
  previewerDiffDiag.textContent = '';
  previewerApplyDiff.disabled = true;
  previewerCopyDiff.disabled = true;
  if (!previewBase || !previewVariantImg) {
    previewerDiff.value = '';
    return;
  }
  if (previewBase.width !== previewVariantImg.width || previewBase.height !== previewVariantImg.height) {
    previewerDiff.value = '';
    previewerDiffDiag.classList.add('error');
    previewerDiffDiag.textContent = `Images have different dimensions (${previewBase.width}×${previewBase.height} vs ${previewVariantImg.width}×${previewVariantImg.height}).`;
    return;
  }
  const diff = diffRgbaColors(previewBase.rgba, previewVariantImg.rgba, previewBase.width, previewBase.height);
  const xml = diff.mappings.length > 0 ? formatColorMapXml(diff.mappings, true) : '';
  previewerDiff.value = xml || 'No color differences found.';
  previewerApplyDiff.disabled = diff.mappings.length === 0;
  previewerCopyDiff.disabled = diff.mappings.length === 0;

  const lines: string[] = [];
  for (const c of diff.conflicts) {
    lines.push(`error: Inconsistent mapping at (${c.x},${c.y}): (${c.source.r},${c.source.g},${c.source.b}) -> (${c.conflictingTarget.r},${c.conflictingTarget.g},${c.conflictingTarget.b}), previously (${c.firstTarget.r},${c.firstTarget.g},${c.firstTarget.b})`);
  }
  for (const w of diff.warnings) {
    lines.push(`warning: ${w}`);
  }
  if (diff.conflicts.length > 0) previewerDiffDiag.classList.add('error');
  previewerDiffDiag.textContent = lines.join('\n');
}

async function loadBaseFile(file: File): Promise<void> {
  previewBase = await decodeLocalFile(file);
  renderPreviewer();
  renderColorDiff();
}

async function loadVariantFile(file: File): Promise<void> {
  previewVariantImg = await decodeLocalFile(file);
  renderColorDiff();
}

previewerFile.addEventListener('change', () => {
  const file = previewerFile.files?.[0];
  if (file) void loadBaseFile(file);
});

previewerVariant.addEventListener('change', () => {
  const file = previewerVariant.files?.[0];
  if (file) void loadVariantFile(file);
});

previewerReload.addEventListener('click', () => {
  if (previewBase?.file) void loadBaseFile(previewBase.file);
  if (previewVariantImg?.file) void loadVariantFile(previewVariantImg.file);
});

for (const control of [previewerSeason, previewerNight, previewerZoom, previewerBg]) {
  control.addEventListener('change', renderPreviewer);
}

previewerXml.addEventListener('input', () => {
  updateSpriteTypeFromTextarea();
  renderPreviewer();
});

previewerApplyDiff.addEventListener('click', () => {
  if (!previewerDiff.value || previewerApplyDiff.disabled) return;
  previewerXml.value = previewerDiff.value;
  updateSpriteTypeFromTextarea();
  renderPreviewer();
});

previewerCopyDiff.addEventListener('click', () => {
  if (!previewerDiff.value || previewerCopyDiff.disabled) return;
  void navigator.clipboard?.writeText(previewerDiff.value).then(() => {
    previewerCopyDiff.textContent = 'Copied';
    setTimeout(() => { previewerCopyDiff.textContent = 'Copy XML'; }, 1200);
  });
});

previewerDropzone.addEventListener('dragover', event => {
  event.preventDefault();
  previewerDropzone.classList.add('dragover');
});
previewerDropzone.addEventListener('dragleave', () => previewerDropzone.classList.remove('dragover'));
previewerDropzone.addEventListener('drop', event => {
  event.preventDefault();
  previewerDropzone.classList.remove('dragover');
  const file = event.dataTransfer?.files?.[0];
  if (file) void loadBaseFile(file);
});

previewerSection.addEventListener('keydown', event => {
  if (event.key === 'F4') {
    event.preventDefault();
    previewerReload.click();
  }
});
