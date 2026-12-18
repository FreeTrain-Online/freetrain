import type { RenderCatalog } from './content-recipes.ts';
import { localizedPluginField } from './content-localization.ts';

/** Localize presentation only. English and unsupported locales retain source
 * metadata; missing owners and changed source fields keep their original text. */
export function pluginText(pack: Pick<RenderCatalog,'localizations'|'packId'|'source'>,
  plugin: { id: string; title?: string; author: unknown }, field: 'title' | 'author', locale: string): string | undefined {
  const original = plugin[field];
  if (typeof original !== 'string') return;
  return localizedPluginField(pack, plugin.id, field, original, locale);
}
