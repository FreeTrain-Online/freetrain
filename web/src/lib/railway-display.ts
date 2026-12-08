// P9-14 railway accessories on the map: ExAV GlobalOptions.drawElectlicPoles (default true), set by ConfigDialog's
// 全般 check box 架線柱を画面に表示 and by the electric-pole plugin's View menu item (MenuContributionImpl toggles the
// same option). ElectricPole.cs skips its sprite while it is off; the option is an application option, so it
// persists per Windows user. The port keeps it per browser and never in the world (P9-14-A01).
// Port addition (P9-14-A06): ExAV has no option to hide speed-limit signs; the View switch the port added for them
// is kept the same way, default on.

export interface RailwayDisplay { poles: boolean; speedLimits: boolean }
export const railwayDisplayKey = 'freetrain-online.railway-display.v1';
export const defaultRailwayDisplay: RailwayDisplay = { poles: true, speedLimits: true };

/** Each field falls back to its default (on) when missing or invalid. */
export function resolveRailwayDisplay(value: unknown): RailwayDisplay {
  const v = (value && typeof value === 'object' ? value : {}) as Partial<Record<keyof RailwayDisplay, unknown>>;
  return {
    poles: typeof v.poles === 'boolean' ? v.poles : true,
    speedLimits: typeof v.speedLimits === 'boolean' ? v.speedLimits : true,
  };
}
export function loadRailwayDisplay(storage: Pick<Storage, 'getItem'> | undefined = globalThis.localStorage): RailwayDisplay {
  try { return resolveRailwayDisplay(JSON.parse(storage?.getItem(railwayDisplayKey) ?? 'null')); } catch { return { ...defaultRailwayDisplay }; }
}
export function saveRailwayDisplay(value: RailwayDisplay, storage: Pick<Storage, 'setItem'> | undefined = globalThis.localStorage): boolean {
  try { storage?.setItem(railwayDisplayKey, JSON.stringify(resolveRailwayDisplay(value))); return !!storage; } catch { return false; /* Optional local presentation. */ }
}
