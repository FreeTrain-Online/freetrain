import type { RenderCatalog } from './content-recipes.ts';
import { matchLocale } from './locale-matching.ts';

/** Use only text embedded in the owning plugin's prepared manifest. */
export function localizedPluginField(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'>, pluginId: string, key: string,
  original: string, locale: string): string {
  const block = catalog.localizations?.[pluginId];
  if (!block || block.packId !== catalog.packId || block.sourceRevision !== catalog.source.revision) return original;
  const language = matchLocale(locale, [block.sourceLocale, ...Object.keys(block.locales)]);
  if (!language || language === block.sourceLocale) return original;
  const entry = block.locales[language]?.[key];
  return entry?.source === original && entry.text.trim() ? entry.text : original;
}

export function contentText(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'>, target: {pluginId:string;id:string},
  field: string, original: string, locale: string): string {
  return localizedPluginField(catalog, target.pluginId, `${target.id}/${field}`, original, locale);
}
