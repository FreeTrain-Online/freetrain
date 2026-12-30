import { manualLanguages } from '../../manual/src/languages.ts';
import { matchLocale } from './locale-matching.ts';
import type { Locale } from './localization.ts';
import type { Panel, Tool } from './game-ui.ts';

declare const __FREETRAIN_MANUAL_URL__: string | undefined;
export const manualBase = typeof __FREETRAIN_MANUAL_URL__ === 'string'
  ? __FREETRAIN_MANUAL_URL__ : 'https://freetrain-online.github.io/freetrain/';

export function manualUrl(locale: Locale, panel?: Panel, tool?: Tool, base = manualBase): string {
  let destination = 'interface.html';
  if (panel === 'newWorld') destination = 'worlds.html#create';
  else if (panel === 'saves') destination = 'saves.html#save';
  else if (panel === 'session') destination = 'saves.html#roles';
  else if (panel === 'settings' || panel === 'sound') destination = 'interface.html#time';
  else if (panel === 'landValue') destination = 'worlds.html#land';
  else if (panel === 'development') destination = 'city.html#development';
  else if (panel === 'catalog') destination = 'city.html#buildings';
  else if (panel === 'fleet' || panel === 'trains') destination = 'trains.html#buy';
  else if (panel === 'stations') destination = 'stations.html#service';
  else if (panel === 'accounts' || panel === 'balance' || panel === 'market' || panel === 'bank' || panel === 'bankbook' || panel === 'shares') destination = 'city.html#reports';
  else if (tool === 'terrain' || tool === 'land') destination = 'worlds.html#terrain';
  else if (tool === 'build' || tool === 'slope' || tool === 'bridge' || tool === 'girder' || tool === 'tunnel' || tool === 'garage' || tool === 'pole' || tool === 'stationary') destination = 'railway.html#track';
  else if (tool === 'signal' || tool === 'speed') destination = 'railway.html#traffic';
  else if (tool === 'road' || tool === 'car' || tool === 'accessory') destination = 'railway.html#roads';
  else if (tool === 'station') destination = 'stations.html#build';
  else if (tool === 'city') destination = 'city.html#buildings';
  // A game language can be added before its manual: such players get the English one.
  const language = matchLocale(locale, Object.keys(manualLanguages)) ?? 'en';
  return new URL(`${language}/${destination}`, base.endsWith('/') ? base : `${base}/`).href;
}
