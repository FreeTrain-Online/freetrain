/**
 * Runtime bundled content profiles loader.
 * - In the browser: populated by initBundledContent() from /api/content -> bundled.profilesUrl
 *   before the app mounts, and updated live when dev hot reload emits content-reloaded over SSE.
 * - In Deno unit tests: loaded synchronously from the gitignored prepared pack cache
 *   (.cache/prepared-content/exav-stable-bundled.latest.json) built by freetrain-plugins prepare.
 */
import type { ContentBinding, Definition, RequiredPack } from '../generated/contracts.ts';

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
  id: string; pluginId: string; groupJa: string; groupEn: string; variant: number;
  sizeX: number; sizeY: number; height: number; price: number;
}

export interface RoadCarData {
  reference: Definition; pluginId: string; original: boolean; name: string; colors: number; swatches: (number[] | null)[];
}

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
  companyJa?: string; typeJa?: string; nameJa?: string; authorJa?: string; descriptionJa?: string;
  minutes: number; fare: number; amenity: number; lengths: number[];
}

export interface StockMarketData {
  binding: RequiredPack;
  businessTypes: { id: string; name: string }[];
  companies: { id: string; name: string; type: string }[];
  events: { id: string; frequency: number; descriptions: { key: string; text: string }[] }[];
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
  }[];
  ground: {
    reference: Definition; handler: string; selections: Definition[]; price: string;
    gridX: number; gridY: number;
    population: { kind: string; base: number; factor: number; entering: number; children: unknown[]; tables: unknown[] } | null;
    computerCannotBuild: boolean; remover: boolean;
  }[];
  roads: Definition[];
  roadExtensions: { sourceType: string; factoryId: string; menu: Definition; definitions: Definition[] }[];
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

export interface CropAccommodationData {
  sourceRevision: string;
  frames: {
    recipe: string; key: string; originalRectangle: [number, number, number, number]; originalAnchor: [number, number];
    surfaces: Record<string, string>; status: 'ready' | 'invisible';
    rectangle?: [number, number, number, number]; anchor?: [number, number]; masks?: Record<string, string>;
  }[];
  masks: Record<string, string[]>;
}

export interface CategoryTreeNode {
  id: string; en: string; ja: string; icon: { src: string; index: number } | null;
}

export interface PluginManifestsData {
  packId: string; version: string; sourceRevision: string; engineVersion: string;
  plugins: { id: string; homepage: string; version: string }[];
  excluded: { id: string; title: string; author: string; reason: string }[];
}

export interface BundledProfilesBundle {
  terrainProfile: TerrainProfileData;
  railwayProfile: RailwayProfileData;
  stationaryTypes: StationaryTypeData[];
  roadCars: RoadCarData[];
  speedLimitIcons: Record<'low' | 'medium' | 'fast', SpeedLimitIconData>;
  fleetProfile: FleetProfileData;
  stockCatalog: StockCatalogEntry[];
  stockMarket: StockMarketData;
  stationProfile: StationProfileData;
  cityProfile: CityProfileData;
  landPropertyArt: LandPropertyArtData;
  crossingArt: CrossingArtData;
  variableCityArt: CropAccommodationData;
  staticGroundArt: CropAccommodationData;
  categoryTree: CategoryTreeNode[];
  pluginManifests: PluginManifestsData;
}

interface CachePointer {
  id: string; version: string; contentKey: string;
  cacheDirectory: string; catalogPath: string; catalogHash: string;
  profilesPath: string; preparedPackJsonPath: string;
}

let activeBundle: BundledProfilesBundle | null = null;
let activePack: BundledPackInfo | null = null;
let activeCachePointer: CachePointer | null = null;
const reloadListeners = new Set<() => void>();

// In Deno (unit tests / CLI checks), load synchronously from the gitignored prepared pack cache.
const denoRuntime = (globalThis as { Deno?: { readTextFileSync?: (path: string | URL) => string } }).Deno;
if (typeof denoRuntime?.readTextFileSync === 'function') {
  try {
    const pointerUrl = new URL('../../../.cache/prepared-content/exav-stable-bundled.latest.json', import.meta.url);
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

async function loadProfilesFromDescriptor(bundled: BundledPackInfo, signal?: AbortSignal): Promise<void> {
  if (!bundled.profilesUrl) throw new Error('Server did not announce bundled profiles URL');
  const res = await fetch(bundled.profilesUrl, { signal, credentials: 'same-origin' });
  if (!res.ok) throw new Error(`Bundled profiles unavailable (${res.status})`);
  const bytes = new Uint8Array(await res.arrayBuffer());
  if (bundled.profilesHash && await digestHex(bytes) !== bundled.profilesHash)
    throw new Error('Bundled profiles hash mismatch');
  activeBundle = JSON.parse(new TextDecoder().decode(bytes)) as BundledProfilesBundle;
  activePack = bundled;
}

let eventSourceStarted = false;

export async function initBundledContent(signal?: AbortSignal): Promise<BundledProfilesBundle> {
  const res = await fetch('/api/content', { signal, credentials: 'same-origin', cache: 'no-store' });
  if (!res.ok) throw new Error(`Content index unavailable (${res.status})`);
  const data = await res.json() as { bundled?: BundledPackInfo };
  if (!data.bundled) throw new Error('Server did not announce bundled plugin pack');
  await loadProfilesFromDescriptor(data.bundled, signal);

  // Subscribe to dev-mode hot reload events when running in a browser.
  if (!eventSourceStarted && typeof EventSource !== 'undefined') {
    eventSourceStarted = true;
    try {
      const es = new EventSource('/api/content/events');
      es.addEventListener('content-reloaded', (ev: MessageEvent) => {
        try {
          const payload = JSON.parse(String(ev.data)) as { bundled?: BundledPackInfo };
          if (payload.bundled && payload.bundled.contentKey !== activePack?.contentKey) {
            void loadProfilesFromDescriptor(payload.bundled).then(() => {
              for (const fn of reloadListeners) fn();
            });
          }
        } catch { /* ignore transient reload parse error */ }
      });
    } catch { /* SSE optional */ }
  }

  return activeBundle!;
}

function requireBundle(): BundledProfilesBundle {
  if (!activeBundle) {
    throw new Error('Bundled content profiles are not loaded. In browser call initBundledContent(); in Deno run freetrain-plugins prepare.');
  }
  return activeBundle;
}

export const bundledProfiles = {
  get terrainProfile(): TerrainProfileData { return requireBundle().terrainProfile; },
  get railwayProfile(): RailwayProfileData { return requireBundle().railwayProfile; },
  get stationaryTypes(): StationaryTypeData[] { return requireBundle().stationaryTypes; },
  get roadCars(): RoadCarData[] { return requireBundle().roadCars; },
  get speedLimitIcons(): Record<'low' | 'medium' | 'fast', SpeedLimitIconData> { return requireBundle().speedLimitIcons; },
  get fleetProfile(): FleetProfileData { return requireBundle().fleetProfile; },
  get stockCatalog(): StockCatalogEntry[] { return requireBundle().stockCatalog; },
  get stockMarket(): StockMarketData { return requireBundle().stockMarket; },
  get stationProfile(): StationProfileData { return requireBundle().stationProfile; },
  get cityProfile(): CityProfileData { return requireBundle().cityProfile; },
  get landPropertyArt(): LandPropertyArtData { return requireBundle().landPropertyArt; },
  get crossingArt(): CrossingArtData { return requireBundle().crossingArt; },
  get variableCityArt(): CropAccommodationData { return requireBundle().variableCityArt; },
  get staticGroundArt(): CropAccommodationData { return requireBundle().staticGroundArt; },
  get categoryTree(): CategoryTreeNode[] { return requireBundle().categoryTree; },
  get pluginManifests(): PluginManifestsData { return requireBundle().pluginManifests; },
};
