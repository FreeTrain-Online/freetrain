// P9-14 (P9-14-A04): every local preference applies at once and is kept in this browser. When the browser refuses to
// store one (storage blocked, full or unavailable), the choice still applies until the page is reloaded and the panel
// that holds it says so, as the report genre editor does (accountGenresSaveFailed). A later successful write clears it.
// ExAV wrote every option to its application options file on OK and had no such failure path.
export type PreferencePanel = 'settings' | 'view' | 'sound';
const failures = $state<Record<string, PreferencePanel>>({});
export function recordPreferenceWrite(id: string, panel: PreferencePanel, ok: boolean): void {
  if (ok) delete failures[id];
  else failures[id] = panel;
}
export function preferenceWriteFailed(panel: PreferencePanel): boolean {
  return Object.values(failures).includes(panel);
}
