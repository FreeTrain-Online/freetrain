import { bundledCatalog, bundledCatalogBytes, bundledCatalogHash, bundledMediaBytes, bundledPointer } from './helpers/prepared-content.ts';

const sha = async (bytes: Uint8Array) => [...new Uint8Array(await crypto.subtle.digest('SHA-256', bytes as BufferSource))].map(b => b.toString(16).padStart(2, '0')).join('');
function assert(value: unknown, message = 'Assertion failed'): asserts value { if (!value) throw new Error(message); }

Deno.test('prepared bundled catalog has exact digest, content key, and plugin/contribution counts', async () => {
  const ptr = bundledPointer();
  const bytes = bundledCatalogBytes();
  assert(await sha(bytes) === ptr.catalogHash && bundledCatalogHash() === ptr.catalogHash);
  const catalog = bundledCatalog() as Record<string, any>;
  assert(catalog.packId === 'exav-stable-bundled' && catalog.version === '2');
  assert(catalog.contentKey === ptr.contentKey && /^[0-9a-f]{64}$/.test(ptr.contentKey));
  assert(catalog.plugins.length === 54, `expected 54 plugins, got ${catalog.plugins.length}`);
  assert(catalog.contributions.length === 472, `expected 472 contributions, got ${catalog.contributions.length}`);
});

Deno.test('prepared resources keep their hashes, native dimensions and retained MIDI inputs', async () => {
  const ptr = bundledPointer();
  const prefix = `/api/content/${ptr.id}/${ptr.contentKey}/`;
  const catalog = bundledCatalog() as Record<string, any>;
  for (const asset of catalog.assets) {
    for (const mode of ['day', 'night', 'native']) {
      if (!asset[mode]) continue;
      const descriptor = asset[mode];
      if (!descriptor.url) {
        assert(asset.status === 'retained-midi' && /^[0-9a-f]{64}$/.test(descriptor.sha256) && descriptor.bytes > 0, asset.path);
        continue;
      }
      assert(descriptor.url.startsWith(prefix) && descriptor.url.includes('/media/') && !descriptor.url.includes('..'), descriptor.url);
      const bytes = bundledMediaBytes(descriptor.url);
      assert(await sha(bytes) === descriptor.sha256 && bytes.length === descriptor.bytes, asset.path);
      if (asset.mediaType === 'bmp' || asset.mediaType === 'png') {
        const header = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
        assert(header.getUint32(16) === asset.width && header.getUint32(20) === asset.height, asset.path);
      }
    }
  }
  assert(catalog.assets.filter((a: { status: string }) => a.status === 'retained-midi').length === 3);
  assert(catalog.pictures.length >= 159);
});
