import { bundledProfiles, type ColorSchemeData, type ColorSchemeRole } from './content-profiles.ts';
import { rowText } from './content-localization.ts';
import type { Locale } from './localization.ts';

/** Color schemes come from colorScheme plugin contributions; the bundled set's first one is the default. */
export const colorSchemes = (): readonly ColorSchemeData[] => bundledProfiles.colorSchemes;
export const schemeKey = 'freetrain-online.ui.v1';
const properties = {
  menuBar: '--ui-menu-bar', windowBackground: '--ui-window-background', primaryButton: '--ui-button-primary',
  alternativeButton: '--ui-button-alternative', inactiveButton: '--ui-button-inactive', titleBar: '--ui-title-bar',
} as const satisfies Record<ColorSchemeRole, `--ui-${string}`>;

function findScheme(id: unknown): ColorSchemeData {
  return colorSchemes().find(scheme => scheme.id === id) ?? colorSchemes()[0];
}
export function resolveScheme(value: unknown): string {
  return findScheme(value).id;
}
export function schemeName(scheme: ColorSchemeData, locale: Locale): string {
  return rowText(scheme, 'name', locale);
}
/** Content profiles must be loaded first. */
export function initialScheme(): string {
  try {
    const saved = JSON.parse(localStorage.getItem(schemeKey) ?? 'null');
    return resolveScheme(saved?.version === 1 ? saved.scheme : undefined);
  } catch { return resolveScheme(undefined); }
}
export function applyScheme(id: string): boolean {
  const scheme = findScheme(id), root = document.documentElement;
  root.dataset.uiScheme = scheme.id;
  for (const [role, property] of Object.entries(properties) as [ColorSchemeRole, string][]) {
    const color = scheme.colors[role], tile = scheme.tiles[role];
    // The CSS background shorthand repeats the tile; its average color shows until it loads.
    root.style.setProperty(property, tile ? `${color} url("${tile}")` : color);
  }
  // Bare text on a tiled menu bar needs a plain surface behind it.
  root.style.setProperty('--ui-menu-bar-text-background', scheme.tiles.menuBar ? scheme.colors.windowBackground : 'transparent');
  try { localStorage.setItem(schemeKey, JSON.stringify({ version: 1, scheme: scheme.id })); return true; } catch { return false; /* Optional preference. */ }
}
