// The art variant the map currently shows (P9-05). Tool and catalog previews read it so
// they redraw on an appearance change, as ExAV's controller forms do through
// GlobalViewOptions.OnViewOptionChanged → updatePreview: previews share the map's pictures.
import { neutralAppearance, type Appearance } from './appearance.ts';

export const shownAppearance: Appearance = $state({ ...neutralAppearance });
export function showAppearance(next: Appearance) {
  if (shownAppearance.season !== next.season) shownAppearance.season = next.season;
  if (shownAppearance.night !== next.night) shownAppearance.night = next.night;
}
