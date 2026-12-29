import en from '../locales/en/app.json' with { type: 'json' };
import ja from '../locales/ja/app.json' with { type: 'json' };
import enFormats from '../locales/en/formats.json' with { type: 'json' };
import jaFormats from '../locales/ja/formats.json' with { type: 'json' };
import enGallery from '../locales/en/gallery.json' with { type: 'json' };
import jaGallery from '../locales/ja/gallery.json' with { type: 'json' };
import enNames from '../locales/en/names.json' with { type: 'json' };
import jaNames from '../locales/ja/names.json' with { type: 'json' };
import { matchLocale } from './locale-matching.ts';
import { pseudoLocaleEnabled } from './dev-mode.ts';
import { pseudoDefinition, pseudoLocale } from './pseudo-locale.ts';

export { appName } from './app-identity.ts';
export type PluralMessages = Partial<Record<Intl.LDMLPluralRule, string>> & { other: string };
export type Messages = { [K in keyof typeof en]: string };
/** Counted phrases that stand alone. Each language gives the plural forms it needs. */
export type CountPhrase = keyof typeof enFormats.counts;
export interface LocaleDefinition {
  label: string;
  direction: 'ltr' | 'rtl';
  messages: Messages;
  gallery: { [K in keyof typeof enGallery]: string };
  formats: { weekdays: string[]; gameTime: string; statusClock: string; monthDay: string; counts: Record<CountPhrase, PluralMessages> };
  /** Stock market and stadium names (names.json) by content id; check:locales requires every one. */
  names: Record<string, string>;
}
// Register a language here once. Selectors, negotiation and document direction
// all consume this registry; translations live in their own language directory.
// How to add or update one: doc/localization.md.
export const locales = {
  en: { label: 'English', direction: 'ltr', messages: en, formats: enFormats, gallery: enGallery, names: enNames },
  ja: { label: '日本語', direction: 'ltr', messages: ja, formats: jaFormats, gallery: jaGallery, names: jaNames },
} satisfies Record<string, LocaleDefinition>;
export type Locale = keyof typeof locales;
// A generated test language, only for developers (dev-mode.ts). Object.assign keeps it out of the Locale type.
if (pseudoLocaleEnabled()) Object.assign(locales, { [pseudoLocale]: pseudoDefinition(locales.en) });
export const defaultLocale: Locale = 'en';
export const messages = Object.fromEntries(Object.entries(locales).map(([id, definition]) => [id, definition.messages])) as Record<Locale, Messages>;

export function resolveLocale(value: string | null | undefined): Locale {
  return (matchLocale(value, Object.keys(locales)) as Locale | undefined) ?? defaultLocale;
}
export function negotiateLocale(values: readonly string[]): Locale {
  for (const value of values) {
    const match = matchLocale(value, Object.keys(locales));
    if (match) return match as Locale;
  }
  return defaultLocale;
}
export function initialLocale(): Locale {
  try {
    const match = matchLocale(localStorage.getItem('freetrain-online.locale'), Object.keys(locales));
    if (match) return match as Locale;
  } catch { /* A blocked storage setting must not prevent startup. */ }
  return negotiateLocale(navigator.languages?.length ? navigator.languages : [navigator.language]);
}
export function persistLocale(locale: Locale): boolean {
  document.documentElement.lang = locale;
  document.documentElement.dir = locales[locale].direction;
  try { localStorage.setItem('freetrain-online.locale', locale); return true; } catch { return false; /* Preference is optional. */ }
}
/** A stock market or stadium name from the language's names.json, by content id. */
export function nameText(locale: Locale, key: string): string {
  const { names }: LocaleDefinition = locales[locale];
  return names[key];
}
/** Plain text only: placeholders cannot introduce HTML or be substituted twice. */
export function interpolate(template: string, values: Record<string, string | number | bigint>): string {
  return template.replace(/\{([a-zA-Z][a-zA-Z0-9]*)\}/g, (_, key: string) => {
    if (!Object.hasOwn(values, key)) throw new Error(`Missing translation parameter: ${key}`);
    return String(values[key]);
  });
}
/** Each language provides the plural categories it needs, always including
 * 'other'. Never assemble translated noun fragments around English grammar. */
export function pluralMessage(locale: string, forms: PluralMessages, count: number): string {
  const rule = new Intl.PluralRules(locale).select(count);
  return interpolate(forms[rule] ?? forms.other, { count: new Intl.NumberFormat(locale).format(count) });
}
export function countText(locale: Locale, phrase: CountPhrase, count: number): string {
  return pluralMessage(locale, locales[locale].formats.counts[phrase], count);
}
