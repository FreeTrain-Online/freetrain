import type { RenderCatalog } from './content-recipes.ts';
import type { Translations } from './content-profiles.ts';
import { matchLocale } from './locale-matching.ts';

const languages = new WeakMap<object, Map<string, string>>();

/** Use only text embedded in the owning plugin's prepared manifest. */
export function localizedPluginField(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'|'packIds'>, pluginId: string, key: string,
  original: string, locale: string): string {
  const block = catalog.localizations?.[pluginId];
  // A composed catalog carries each optional pack's own blocks (multi-pack design §4).
  if (!block || !(block.packId === catalog.packId || catalog.packIds?.includes(block.packId)) || block.sourceRevision !== catalog.source.revision) return original;
  let matches = languages.get(block);
  if (!matches) languages.set(block, matches = new Map());
  let language = matches.get(locale);
  if (language === undefined) matches.set(locale, language = matchLocale(locale, [block.sourceLocale, ...Object.keys(block.locales)]) ?? '');
  if (!language || language === block.sourceLocale) return original;
  const entry = block.locales[language]?.[key];
  return entry?.source === original && entry.text.trim() ? entry.text : original;
}

/** A field of a prepared profile row (stock, color scheme, …) in the best language its plugin has; English otherwise. */
export function rowText<Field extends string>(row: Record<Field, string> & { translations?: Translations<Field> }, field: Field, locale: string): string {
  const match = matchLocale(locale, ['en', ...Object.keys(row.translations ?? {})]);
  return (match && row.translations?.[match]?.[field]) || row[field];
}

export function contentText(catalog: Pick<RenderCatalog,'localizations'|'packId'|'source'|'packIds'>, target: {pluginId:string;id:string},
  field: string, original: string, locale: string): string {
  return localizedPluginField(catalog, target.pluginId, `${target.id}/${field}`, original, locale);
}

export type NameField = 'plugin' | 'name' | 'group' | 'subgroup' | 'design' | 'type' | 'company';
/** Every name of a recipe's plugin and contribution, in each language the plugin has; undefined where it has no
 * translation. For inspecting content, so nothing falls back to English as it does for players. */
export function contributionNames(catalog: RenderCatalog, recipe: { id: string; pluginId: string }):
  { languages: string[]; rows: { field: NameField; texts: (string | undefined)[] }[] } {
  const block = catalog.localizations?.[recipe.pluginId], translations = Object.values(block?.locales ?? {});
  const find = (id: string) => catalog.contributions?.find(c => c.id === id && c.pluginId === recipe.pluginId);
  // A generated variant has no names of its own: they are its parent's.
  const variant = find(recipe.id), contribution = (variant?.generatedFrom && find(variant.generatedFrom)) || variant;
  const own = (field: string): string | undefined => {
    // A contribution's `type` is its kind; the name is a train's trainType or the <type> element.
    const direct = (contribution as Record<string, unknown> | undefined)?.[field === 'type' ? 'trainType' : field];
    return typeof direct === 'string' ? direct : contribution?.declaration?.children.find(n => n.tag === field)?.text;
  };
  const rows: { field: NameField; texts: (string | undefined)[] }[] = [];
  const add = (field: NameField, original: string | undefined, key: string) => {
    const entries = translations.map(texts => texts[key]);
    const source = original?.trim() ? original : entries.find(Boolean)?.source;
    if (source) rows.push({ field, texts: [source, ...entries.map(entry => entry?.source === source ? entry.text : undefined)] });
  };
  add('plugin', catalog.plugins?.find(p => p.id === recipe.pluginId)?.title, 'title');
  if (contribution) for (const field of ['name', 'group', 'subgroup', 'design', 'type', 'company'] as const)
    add(field, own(field), `${contribution.id}/${field}`);
  return { languages: [block?.sourceLocale ?? 'en', ...Object.keys(block?.locales ?? {})], rows };
}
