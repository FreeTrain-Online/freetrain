/**
 * Runtime content profiles loader.
 * - In the browser: populated by initContent() from /api/content -> profiles (the server's composed
 *   profile: the bundled profiles plus every enabled pack's fragment, or the bundled profiles alone)
 *   before the app mounts, and updated live when dev hot reload emits content-reloaded over SSE.
 * - In Deno unit tests: loaded synchronously from the gitignored prepared pack cache
 *   (.cache/prepared-content/fto-bundled.latest.json) built by freetrain-plugins prepare.
 */
import type { ContentBinding, Definition, RequiredPack } from '../generated/contracts.ts';
import type { PluginPack } from './optional-content.ts';

/** A row's translated fields by language tag. The row's own fields are the English source text. */
export type Translations<Field extends string> = Record<string, Partial<Record<Field, string>>>;

export interface MediaRef { url: string; sha256: string; bytes: number }
export interface SurfaceBinding { image: MediaRef; width: number; height: number; sourcePath: string }

export interface BundledPackInfo {
  id: string;
  version: string;
  contentKey?: string;
  catalogHash: string;
  catalogUrl: string;
  profilesUrl?: string;
  profilesHash?: string;
  sourceRevision: string;
  profile: string;
  /** plugin-set.xml's localized credits and notices, as /api/content announces them (absent in Deno tests). */
  credits?: PluginPack['credits'];
  notices?: { path: string; url: string; sha256: string }[];
}

export interface TerrainProfileData {
  ruleset: string;
  contentVersion: string;
  requiredPacks: RequiredPack[];
  definitions: { reference: Definition; kind: string; treeSpriteCount: number; treeDensity: number; price: number }[];
}

export interface RailwayProfileData {
  ruleset: string;
  contentVersion: string;
  requiredPacks: RequiredPack[];
  trafficOwner: Definition;
  slopeOwner: Definition;
  bindings: { reference: Definition; handler: string; variant: number; stationary?: { sizeX: number; sizeY: number; height: number; price: number }; colors?: number }[];
}

export interface StationaryTypeData {
  id: string; pluginId: string; group: string; translations: Translations<'group'>; variant: number;
  sizeX: number; sizeY: number; height: number; price: number;
}

export interface RoadCarData {
  reference: Definition; pluginId: string; original: boolean; name: string; translations: Translations<'name'>; colors: number; swatches: (number[] | null)[];
}

export interface RoadAccessoryData { reference: Definition; pluginId: string; name: string }

export interface SpeedLimitIconData {
  id: string; image: MediaRef; width: number; height: number; mask: string[];
}

export interface FleetProfileData {
  colorTemplates: Definition[];
  requiredPacks: RequiredPack[];
  cars: { reference: Definition; normal: number; seated: number }[];
  trains: { binding: ContentBinding; pricePerCar: number; head: string | null; body: string | null; tail: string | null; patterns: string[][] }[];
  providers: { binding: ContentBinding; kind: string }[];
}

export interface StockCatalogEntry {
  id: string; pluginId: string; binding: ContentBinding;
  company: string; type: string; name: string; author: string; description: string;
  translations: Translations<'company' | 'type' | 'name' | 'author' | 'description'>;
  minutes: number; fare: number; amenity: number; lengths: number[];
}

export interface StockMarketData {
  binding: RequiredPack;
  /** Names are in each language's names.json; `news` lists the names.json keys of an event's messages. */
  businessTypes: { id: string }[];
  companies: { id: string; type: string }[];
  events: { id: string; frequency: number; news: string[] }[];
}

export interface StationProfileData {
  definitions: { reference: Definition; sizeX: number; sizeY: number; height: number }[];
  bells: Definition[];
}

export interface CityProfileData {
  requiredPacks: RequiredPack[];
  propertyDefinition: Definition;
  fenceHostDefinition: Definition;
  structures: {
    reference: Definition; kind: 'fixed' | 'variable' | 'half' | 'stadium';
    sizeX: number; sizeY: number; minimumHeight: number; maximumHeight: number; unitPrice: string;
    population: { kind: string; base: number; factor: number; entering: number; children: unknown[]; tables: unknown[] } | null;
    computerCannotBuild: boolean;
    halfVariants: { direction: number; side: number; color: number }[];
    capacity?: number;
    /** A GenericStructure child: its parent's contribution ID, and its color and sprite index. */
    generatedFrom?: string; color?: number; sprite?: number;
  }[];
  ground: {
    reference: Definition; handler: string; selections: Definition[]; price: string;
    gridX: number; gridY: number;
    population: { kind: string; base: number; factor: number; entering: number; children: unknown[]; tables: unknown[] } | null;
    computerCannotBuild: boolean; remover: boolean;
  }[];
  roads: Definition[];
  roadExtensions: { sourceType: string; definitions: Definition[] }[];
}

export interface LandPropertyArtData {
  sourceRevision: string;
  sets: Record<string, SurfaceBinding>;
  masks: Record<string, string[]>;
  frameMasks: Record<string, string>;
}

export interface CrossingArtData {
  sourceRevision: string;
  sets: Record<string, SurfaceBinding>;
  masks: Record<string, string[]>;
  frames: {
    key: string; pictureId: string; rectangle: [number, number, number, number]; anchor: [number, number];
    cell: [number, number, number]; stage: number; selector: { axis: number; state: number };
    status: 'ready'; surfaceSet: string; baseSurfaceSet: string; masks: Record<string, string>;
  }[];
}

export interface CategoryTreeNode {
  id: string; names: Record<string, string>; icon: { src: string; index: number } | null;
}

export interface PluginManifestsData {
  packId: string; version: string; sourceRevision: string; engineVersion: string;
  plugins: { id: string; homepage: string; version: string }[];
  excluded: { id: string; title: string; author: string; reason: string }[];
}

/** A GenericStructure parent (ExAV GenericStructureContribution): the selector its catalog card reads.
 * Its children {id}-{color}:{sprite} are ordinary fixed or variable structures. */
export interface GenericStructureData {
  reference: Definition; pluginId: string; name: string; design: string | null; kind: 'fixed' | 'variable';
  colors: number; sprites: number; directions: number[]; opposite: boolean[];
  sizeX: number; sizeY: number; minimumHeight: number; maximumHeight: number; unitPrice: string;
  population: CityProfileData['structures'][number]['population']; computerCannotBuild: boolean; playerCannotBuild: boolean;
}

export type ColorSchemeRole = 'menuBar' | 'windowBackground' | 'primaryButton' | 'alternativeButton' | 'inactiveButton' | 'titleBar';
/** A colorScheme contribution: CSS colors for the web UI's surface roles, and image URLs for the roles that repeat a bitmap. */
export interface ColorSchemeData {
  id: string; name: string; translations: Translations<'name'>;
  colors: Record<ColorSchemeRole, string>;
  tiles: Partial<Record<ColorSchemeRole, string>>;
}

export interface ComposedProfilesInfo { url: string; hash: string }

export interface BundledProfilesBundle {
  terrainProfile: TerrainProfileData;
  railwayProfile: RailwayProfileData;
  stationaryTypes: StationaryTypeData[];
  roadCars: RoadCarData[];
  roadAccessories: RoadAccessoryData[];
  speedLimitIcons: Record<'low' | 'medium' | 'fast', SpeedLimitIconData>;
  fleetProfile: FleetProfileData;
  stockCatalog: StockCatalogEntry[];
  stockMarket: StockMarketData;
  stationProfile: StationProfileData;
  cityProfile: CityProfileData;
  landPropertyArt: LandPropertyArtData;
  crossingArt: CrossingArtData;
  categoryTree: CategoryTreeNode[];
  pluginManifests: PluginManifestsData;
  colorSchemes: ColorSchemeData[];
  /** GenericStructure selectors. Optional packs expand their city structure definitions on load. */
  genericStructures?: GenericStructureData[];
  packManifests?: PluginManifestsData[];
}


export const genericChildId = (parent: string, color: number, sprite: number) => `${parent}-${color}:${sprite}`;

/**
 * ExAV GenericStructureContribution.loadSprites, as the server prepares it: one child per color and
 * sprite node, color-major, with the parent's price and heights and its footprint swapped for an
 * `opposite` sprite. Fragments list only the selector rows; this restores the child rows.
 */
export function expandGenericStructures(bundle: BundledProfilesBundle): BundledProfilesBundle {
  const structures = bundle.cityProfile.structures;
  const known = new Set(structures.map(d => d.reference.contributionId));
  for (const g of bundle.genericStructures ?? []) {
    for (let color = 0; color < g.colors; color++) for (let sprite = 0; sprite < g.sprites; sprite++) {
      const id = genericChildId(g.reference.contributionId, color, sprite);
      if (known.has(id)) continue;
      const [sizeX, sizeY] = g.opposite[sprite] ? [g.sizeY, g.sizeX] : [g.sizeX, g.sizeY];
      structures.push({ reference: { packId: g.reference.packId, contributionId: id, recipeId: id }, kind: g.kind,
        sizeX, sizeY, minimumHeight: g.minimumHeight, maximumHeight: g.maximumHeight, unitPrice: g.unitPrice,
        population: g.population, computerCannotBuild: g.computerCannotBuild, halfVariants: [],
        generatedFrom: g.reference.contributionId, color, sprite });
    }
  }
  return bundle;
}

interface CachePointer {
  id: string; version: string; contentKey: string;
  cacheDirectory: string; catalogPath: string; catalogHash: string;
  profilesPath: string; preparedPackJsonPath: string;
}

// Browser test bundles use a snapshot of the prepared profiles at build time.
declare const __FREETRAIN_TEST_PROFILES__: BundledProfilesBundle | undefined;
let activeBundle: BundledProfilesBundle | null = typeof __FREETRAIN_TEST_PROFILES__ === 'undefined'
  ? null : __FREETRAIN_TEST_PROFILES__;
let activePack: BundledPackInfo | null = null;
let activeProfiles: ComposedProfilesInfo | null = null;
let activeCachePointer: CachePointer | null = null;
const reloadListeners = new Set<() => void>();

// In Deno (unit tests / CLI checks), load synchronously from the gitignored prepared pack cache.
const denoRuntime = (globalThis as { Deno?: { readTextFileSync?: (path: string | URL) => string } }).Deno;
if (typeof denoRuntime?.readTextFileSync === 'function') {
  try {
    const pointerUrl = new URL('../../../.cache/prepared-content/fto-bundled.latest.json', import.meta.url);
    const pointer = JSON.parse(denoRuntime.readTextFileSync(pointerUrl)) as CachePointer;
    const baseDir = new URL(`./${pointer.id}/${pointer.contentKey}/`, pointerUrl);
    pointer.cacheDirectory = baseDir.pathname.replace(/\/$/, '');
    pointer.catalogPath = new URL('catalog.json', baseDir).pathname;
    pointer.profilesPath = new URL('profiles.json', baseDir).pathname;
    pointer.preparedPackJsonPath = new URL('prepared-pack.json', baseDir).pathname;
    activeCachePointer = pointer;
    activeBundle = JSON.parse(denoRuntime.readTextFileSync(pointer.profilesPath)) as BundledProfilesBundle;
    activePack = {
      id: pointer.id,
      version: pointer.version,
      contentKey: pointer.contentKey,
      catalogHash: pointer.catalogHash,
      catalogUrl: `/api/content/${pointer.id}/${pointer.contentKey}/catalog.json`,
      profilesUrl: `/api/content/${pointer.id}/${pointer.contentKey}/profiles.json`,
      sourceRevision: '883cf7d81cf49db25ff38cd3a25d0f140afe31a0',
      profile: 'bundled-v2',
    };
  } catch {
    // Cache not prepared yet or running in a context that will call initBundledContent().
  }
}

export function getCachedPointer(): CachePointer | null {
  return activeCachePointer;
}

export function getActiveBundledPack(): BundledPackInfo | null {
  return activePack;
}

export function onContentReload(listener: () => void): () => void {
  reloadListeners.add(listener);
  return () => reloadListeners.delete(listener);
}

async function digestHex(bytes: Uint8Array): Promise<string> {
  return [...new Uint8Array(await crypto.subtle.digest('SHA-256', bytes as BufferSource))]
    .map(b => b.toString(16).padStart(2, '0')).join('');
}

/** An enabled optional pack as /api/content announces it. */
export interface EnabledPackInfo { id: string; version: string; browseUrl?: string | null; browseHash?: string | null }
export interface ContentIndex { setHash?: string; bundled?: BundledPackInfo; profiles?: ComposedProfilesInfo; packs?: (EnabledPackInfo | PluginPack)[] }
let activePacks: readonly EnabledPackInfo[] = [];
let initialContentIndex: { setHash: string; packs: PluginPack[] } | null = null;
/** Consumes the initial /api/content response if its setHash still matches, avoiding a duplicate fetch on startup. */
export function consumeInitialContentIndex(expectedHash: string): { setHash: string; packs: PluginPack[] } | null {
  if (initialContentIndex?.setHash === expectedHash) {
    const cached = initialContentIndex;
    initialContentIndex = null;
    return cached;
  }
  return null;
}
/** The optional packs whose content the active profiles compose (empty in Deno tests and bundled-only servers). */
export function getEnabledPacks(): readonly EnabledPackInfo[] {
  return activePacks;
}

/** The server's one gameplay profile: composed from every enabled pack, else the bundled profiles. */
function profilesOf(index: ContentIndex): ComposedProfilesInfo {
  if (index.profiles) return index.profiles;
  if (!index.bundled?.profilesUrl || !index.bundled.profilesHash) throw new Error('Server did not announce bundled profiles URL');
  return { url: index.bundled.profilesUrl, hash: index.bundled.profilesHash };
}

async function loadProfilesFromDescriptor(index: ContentIndex, signal?: AbortSignal): Promise<void> {
  if (!index.bundled) throw new Error('Server did not announce bundled plugin pack');
  const profiles = profilesOf(index);
  const res = await fetch(profiles.url, { signal, credentials: 'same-origin' });
  if (!res.ok) throw new Error(`Content profiles unavailable (${res.status})`);
  const bytes = new Uint8Array(await res.arrayBuffer());
  if (await digestHex(bytes) !== profiles.hash) throw new Error('Content profiles hash mismatch');
  activeBundle = expandGenericStructures(JSON.parse(new TextDecoder().decode(bytes)) as BundledProfilesBundle);
  activePack = index.bundled;
  activeProfiles = profiles;
  activePacks = index.packs ?? [];
}

let eventSourceStarted = false;

/** The composed profile's identity, or null for a bundled-only server and in Deno tests. */
export function getActiveProfiles(): ComposedProfilesInfo | null {
  return activeProfiles;
}

export async function initContent(signal?: AbortSignal, onIndex?: (index: ContentIndex) => void): Promise<BundledProfilesBundle> {
  const res = await fetch('/api/content', { signal, credentials: 'same-origin', cache: 'no-store' });
  if (!res.ok) throw new Error(`Content index unavailable (${res.status})`);
  const data = await res.json() as ContentIndex;
  if (typeof data.setHash === 'string' && Array.isArray(data.packs)) {
    initialContentIndex = { setHash: data.setHash, packs: data.packs as PluginPack[] };
  }
  onIndex?.(data);
  await loadProfilesFromDescriptor(data, signal);

  // Subscribe to dev-mode hot reload events when running in a browser.
  if (!eventSourceStarted && typeof EventSource !== 'undefined') {
    eventSourceStarted = true;
    try {
      const es = new EventSource('/api/content/events');
      es.addEventListener('content-reloaded', (ev: MessageEvent) => {
        try {
          const payload = JSON.parse(String(ev.data)) as ContentIndex;
          if (payload.bundled && (payload.bundled.contentKey !== activePack?.contentKey || profilesOf(payload).hash !== activeProfiles?.hash)) {
            void loadProfilesFromDescriptor(payload).then(() => {
              for (const fn of reloadListeners) fn();
            });
          }
        } catch { /* ignore transient reload parse error */ }
      });
    } catch { /* SSE optional */ }
  }

  return activeBundle!;
}

/** @deprecated The profiles are composed from every enabled pack; use initContent. */
export const initBundledContent = initContent;

function requireBundle(): BundledProfilesBundle {
  if (!activeBundle) {
    throw new Error('Content profiles are not loaded. In browser call initContent(); in Deno run freetrain-plugins prepare.');
  }
  return activeBundle;
}

export const bundledProfiles = {
  get terrainProfile(): TerrainProfileData { return requireBundle().terrainProfile; },
  get railwayProfile(): RailwayProfileData { return requireBundle().railwayProfile; },
  get stationaryTypes(): StationaryTypeData[] { return requireBundle().stationaryTypes; },
  get roadCars(): RoadCarData[] { return requireBundle().roadCars; },
  get roadAccessories(): RoadAccessoryData[] { return requireBundle().roadAccessories; },
  get speedLimitIcons(): Record<'low' | 'medium' | 'fast', SpeedLimitIconData> { return requireBundle().speedLimitIcons; },
  get fleetProfile(): FleetProfileData { return requireBundle().fleetProfile; },
  get stockCatalog(): StockCatalogEntry[] { return requireBundle().stockCatalog; },
  get stockMarket(): StockMarketData { return requireBundle().stockMarket; },
  get stationProfile(): StationProfileData { return requireBundle().stationProfile; },
  get cityProfile(): CityProfileData { return requireBundle().cityProfile; },
  get landPropertyArt(): LandPropertyArtData { return requireBundle().landPropertyArt; },
  get crossingArt(): CrossingArtData { return requireBundle().crossingArt; },
  get categoryTree(): CategoryTreeNode[] { return requireBundle().categoryTree; },
  get pluginManifests(): PluginManifestsData { return requireBundle().pluginManifests; },
  get colorSchemes(): ColorSchemeData[] { return requireBundle().colorSchemes; },
  get genericStructures(): GenericStructureData[] { return requireBundle().genericStructures ?? []; },
  get packManifests(): PluginManifestsData[] { return requireBundle().packManifests ?? []; },
};
