import type { LocaleDefinition, PluralMessages } from './localization.ts';

/** A generated language for finding text that does not come from the locale catalogs and layouts that cannot
 * hold longer wording: accented English, about 40% longer, in ⟦brackets⟧. See doc/localization.md. */
export const pseudoLocale = 'en-XA';
const plain = 'ACDEGHIJKLNORSTUWYZacdeghijklnorstuwyz', accented = 'ÀÇÐÉĜĤÎĴĶĻÑÖŔŠŢÛŴÝŽàçðéĝĥîĵķļñöŕšţûŵýž';

// Named parameters keep their names.
const accent = (text: string) => text.split(/(\{[a-zA-Z][a-zA-Z0-9]*\})/).map((part, i) => i % 2 ? part
  : [...part].map(c => accented[plain.indexOf(c)] ?? c).join('')).join('');

export function pseudoText(text: string): string {
  const letters = text.replace(/\{[^}]*\}/g, '').length;
  return `⟦${accent(text)}${letters > 1 ? ' ' + '~'.repeat(Math.ceil(letters * .4)).replace(/~{8}(?=~)/g, '$& ') : ''}⟧`;
}
const each = <T extends Record<string, string>>(texts: T) =>
  Object.fromEntries(Object.entries(texts).map(([key, text]) => [key, pseudoText(text)])) as T;

export function pseudoDefinition(source: LocaleDefinition): LocaleDefinition {
  const { formats } = source;
  return {
    label: pseudoText('Test language'), direction: source.direction,
    messages: each(source.messages), gallery: each(source.gallery),
    // Names stay plain, as names from content packs do.
    names: source.names,
    formats: {
      // The clock has a fixed place, so its parts are marked but not lengthened.
      weekdays: formats.weekdays.map(accent), gameTime: `⟦${accent(formats.gameTime)}⟧`, statusClock: `⟦${accent(formats.statusClock)}⟧`, monthDay: formats.monthDay,
      counts: Object.fromEntries(Object.entries(formats.counts).map(([key, forms]) => [key, each(forms)])) as Record<keyof typeof formats.counts, PluralMessages>,
    },
  };
}
