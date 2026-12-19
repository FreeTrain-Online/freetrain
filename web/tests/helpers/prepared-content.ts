import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { RenderCatalog } from '../../src/lib/content-recipes.ts';
import type { BundledProfilesBundle } from '../../src/lib/content-profiles.ts';

interface CachePointer {
  id: string;
  version: string;
  contentKey: string;
  cacheDirectory: string;
  catalogPath: string;
  catalogHash: string;
  profilesPath: string;
  preparedPackJsonPath: string;
}

const repoRoot = resolve(fileURLToPath(new URL('../../..', import.meta.url)));
const pointerPath = join(repoRoot, '.cache/prepared-content/exav-stable-bundled.latest.json');

let cachedPointer: CachePointer | null = null;
let cachedCatalog: RenderCatalog | null = null;
let cachedCatalogBytes: Uint8Array | null = null;
let cachedProfiles: BundledProfilesBundle | null = null;

export function bundledPointer(): CachePointer {
  if (!cachedPointer) {
    const raw = JSON.parse(readFileSync(pointerPath, 'utf8')) as CachePointer;
    const cacheDirectory = join(repoRoot, '.cache/prepared-content', raw.id, raw.contentKey);
    cachedPointer = {
      ...raw,
      cacheDirectory,
      catalogPath: join(cacheDirectory, 'catalog.json'),
      profilesPath: join(cacheDirectory, 'profiles.json'),
      preparedPackJsonPath: join(cacheDirectory, 'prepared-pack.json'),
    };
  }
  return cachedPointer;
}

export function bundledCatalogBytes(): Uint8Array {
  if (!cachedCatalogBytes) {
    cachedCatalogBytes = new Uint8Array(readFileSync(bundledPointer().catalogPath));
  }
  return cachedCatalogBytes;
}

export function bundledCatalogHash(): string {
  return createHash('sha256').update(bundledCatalogBytes()).digest('hex');
}

export function bundledCatalog(): RenderCatalog {
  if (!cachedCatalog) {
    cachedCatalog = JSON.parse(new TextDecoder().decode(bundledCatalogBytes())) as RenderCatalog;
  }
  return cachedCatalog;
}

export function bundledProfilesData(): BundledProfilesBundle {
  if (!cachedProfiles) {
    cachedProfiles = JSON.parse(readFileSync(bundledPointer().profilesPath, 'utf8')) as BundledProfilesBundle;
  }
  return cachedProfiles;
}

export function bundledMediaBytes(url: string): Uint8Array {
  const ptr = bundledPointer();
  const prefix = `/api/content/${ptr.id}/${ptr.contentKey}/`;
  const rel = url.startsWith(prefix) ? url.slice(prefix.length) : url.replace(/^\/+/, '');
  return new Uint8Array(readFileSync(join(ptr.cacheDirectory, rel)));
}
