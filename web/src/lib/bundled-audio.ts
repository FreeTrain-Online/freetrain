import type { Media, RenderCatalog } from './content-recipes.ts';
import { pluginText } from './plugin-localization.ts';

export interface BundledBell {
  id: string; pluginId: string; sourcePath: string; name: string;
  media: Media; author: string;
}
/** Reuse the owning plugin's credit only for an exact match. The asset credit is
 * ExAV's declared (Japanese) plugin author, which the English-source manifest now
 * carries as its `ja` author translation; any other credit keeps its own attribution. */
export function bellCredit(catalog: RenderCatalog, bell: BundledBell, locale: string): string {
  const block = catalog.localizations?.[bell.pluginId];
  const entry = block?.locales.ja?.author;
  if (!block || block.packId !== catalog.packId || block.sourceRevision !== catalog.source.revision || entry?.text !== bell.author)
    return bell.author;
  return pluginText(catalog, { id: bell.pluginId, author: entry.source }, 'author', locale) ?? bell.author;
}
/** Bind departure bells to their exact prepared, hashed WAV resources.
 * BGM declarations remain source metadata; playback is deferred. */
export function bundledBells(catalog: RenderCatalog): BundledBell[] {
  return (catalog.contributions ?? []).filter(c => c.type === 'trainDepartureBell').map(c => {
    const children = c.declaration.children;
    const href = children.find(n => n.tag === 'sound')?.attributes.href;
    if (!href || /[\\:#?%]|(^|\/)\.\.?($|\/)/.test(href)) throw new Error('Invalid bundled audio reference');
    const source = c.sourcePath.slice(0, c.sourcePath.lastIndexOf('/') + 1) + href;
    const asset = catalog.assets?.find(a => a.path === source);
    if (!asset?.native || asset.mediaType !== 'wav') throw new Error('Missing bundled audio');
    return { id: c.id, pluginId: c.pluginId, sourcePath: c.sourcePath,
      name: children.find(n => n.tag === 'name')?.text ?? c.id,
      media: asset.native, author: children.find(n => n.tag === 'author')?.text ?? String(asset.author ?? '') };
  });
}
