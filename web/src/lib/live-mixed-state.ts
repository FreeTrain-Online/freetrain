import type {
  City, LiveCity, LiveMixed, LiveMixedPatch, Mixed, Snapshot,
} from '../generated/contracts.ts';
import {retainUnchanged} from './immutable-sharing.ts';

export type CityRead = LiveCity & Partial<Pick<City, 'heat'>>;
export type MixedRead = Omit<LiveMixed, 'city' | 'journalCursor' | 'bankruptcyIncrement' | 'rescues'> &
  Partial<Pick<LiveMixed, 'journalCursor' | 'bankruptcyIncrement' | 'rescues'>> & Partial<Pick<Mixed, 'accounts'>> & {city?: CityRead};
export type SnapshotRead = Omit<Snapshot, 'mixed' | 'liveMixed'> & {mixed?: MixedRead};

const projected = new WeakMap<Snapshot, SnapshotRead>();

// Fixture snapshots retain their original durable shape. Remote snapshots carry
// the live projection and normalize to the same paths used by the editors.
export function snapshotRead(snapshot: Snapshot): SnapshotRead {
  if (!snapshot.liveMixed) return snapshot;
  if (!Object.isFrozen(snapshot)) {
    const {liveMixed, ...state} = snapshot;
    return {...state, mixed: liveMixed};
  }
  let read = projected.get(snapshot);
  if (!read) {
    const {liveMixed, ...state} = snapshot;
    read = {...state, mixed: liveMixed};
    projected.set(snapshot, read);
  }
  return read;
}

interface Rows<T> {upsert?: T[]; remove?: string[]; order?: string[]}
interface Field<T> {value: T | null}
type Section<T, C> = {replace: Field<T>} | {changes: C};
const invalid = () => { throw new Error('Invalid mixed patch'); };
const pos = (p: {x: number; y: number; z: number}) => `${p.x}/${p.y}/${p.z}`;
const id = (row: {id: string}) => row.id;

function rows<T>(before: T[], patch: Rows<T> | undefined, key: (row: T) => string): T[] {
  if (!patch) return before;
  const values = new Map(before.map(row => [key(row), row]));
  if (values.size !== before.length || !(patch.upsert?.length || patch.remove?.length || patch.order?.length)) invalid();
  const touched = new Set<string>();
  for (const remove of patch.remove ?? []) {
    if (!values.delete(remove)) invalid();
    touched.add(remove);
  }
  for (const row of patch.upsert ?? []) {
    const name = key(row);
    if (touched.has(name)) invalid();
    touched.add(name);
    values.set(name, retainUnchanged(values.get(name), row));
  }
  if (!patch.order) return [...values.values()];
  if (patch.order.length !== values.size || new Set(patch.order).size !== values.size ||
      patch.order.some(name => !values.has(name))) invalid();
  return patch.order.map(name => values.get(name)!);
}

function field<T>(before: T | undefined, patch?: Field<T>): T | undefined {
  return patch ? retainUnchanged(before, patch.value ?? undefined) : before;
}

function section<T, C>(before: T | undefined, patch: Section<T, C> | undefined,
                       apply: (before: T, changes: C) => T): T | undefined {
  if (!patch) return before;
  if ('replace' in patch) {
    // Replacement is reserved for attachment or clear. Updates of an attached
    // section must use its keyed changes.
    if ('changes' in patch || !Object.hasOwn(patch.replace, 'value') ||
        (before === undefined) === (patch.replace.value === null)) invalid();
    return patch.replace.value ?? undefined;
  }
  if (before === undefined || !patch.changes) return invalid();
  return apply(before, patch.changes);
}

export function patchMixed(before: MixedRead, patch: LiveMixedPatch): MixedRead {
  const next: MixedRead = {
    geometryRevision: patch.geometryRevision,
    nextEntityId: patch.nextEntityId,
    journalCursor: patch.journalCursor,
    // P8-08: the shared increment is always sent; rescues replace the list when present.
    bankruptcyIncrement: patch.bankruptcyIncrement,
    rescues: patch.rescues ? retainUnchanged(before.rescues, patch.rescues) : before.rescues,
    voxels: rows(before.voxels, patch.voxels, row => `${row.ownerId}/${pos(row.position)}`),
    slopes: rows(before.slopes, patch.slopes, row => row.entityId),
  };
  const limits = field(before.speedLimits, patch.speedLimits);
  if (limits) next.speedLimits = limits;
  const fleet = section(before.fleet, patch.fleet, (old, d) => {
    const groups = rows(old.groups, d.groups, id);
    const controllers = rows(old.controllers, d.controllers, id);
    if (!groups.length || controllers.length < 2) return invalid();
    const result = {rootGroupId: d.rootGroupId, trains: rows(old.trains, d.trains, id),
      groups: groups as typeof old.groups, controllers: controllers as typeof old.controllers};
    const colorTest = field(old.colorTest, d.colorTest);
    return retainUnchanged(old, colorTest ? {...result, colorTest} : result);
  });
  if (fleet) next.fleet = fleet;
  const queue = section(before.queue, patch.queue, (old, d) => retainUnchanged(old, {
    nextOrder: d.nextOrder, pending: rows(old.pending, d.pending, row => row.handlerId),
  }));
  if (queue) next.queue = queue;
  const stationGraph = section(before.stationGraph, patch.stationGraph, (old, d) => retainUnchanged(old, {
    nextStationName: d.nextStationName, nextPlatformName: d.nextPlatformName,
    buildings: rows(old.buildings, d.buildings, id), platforms: rows(old.platforms, d.platforms, id),
    passages: rows(old.passages, d.passages, row => row.trafficOwnerId),
    listeners: rows(old.listeners, d.listeners, row => row.providerId),
    listenerMemberships: rows(old.listenerMemberships, d.listenerMemberships, row => row.stationId),
  }));
  if (stationGraph) next.stationGraph = stationGraph;
  const city = section(before.city, patch.city, (old, d) => retainUnchanged(old, {
    ...old,
    properties: rows(old.properties, d.properties, id), structures: rows(old.structures, d.structures, id),
    ground: rows(old.ground, d.ground, id), producers: rows(old.producers, d.producers, row => row.ownerId),
    fences: rows(old.fences, d.fences, row => `${pos(row.location)}/${row.side}`),
    settings: d.settings ?? old.settings,
    plans: rows(old.plans, d.plans, row => row.stationId),
    landCache: rows(old.landCache, d.landCache, row => `${pos(row.corner)}/${row.sizeX}/${row.sizeY}`),
    fenceHosts: rows(old.fenceHosts, d.fenceHosts, id),
    heatCallback: field(old.heatCallback ?? undefined, d.heatCallback) ?? null,
    developmentCallback: field(old.developmentCallback ?? undefined, d.developmentCallback) ?? null,
  }));
  if (city) next.city = city;
  // P8-05: subsidiaries and bank are replaced whole; stadium rows by owner id.
  const economy = section(before.economy, patch.economy, (old, d) => retainUnchanged(old, {
    format: old.format,
    subsidiaries: d.subsidiaries ?? old.subsidiaries,
    bank: d.bank ?? old.bank,
    stocks: d.stocks ? d.stocks.value : old.stocks,
    stadiums: rows(old.stadiums, d.stadiums, row => row.ownerId),
  }));
  if (economy) next.economy = economy;
  return retainUnchanged(before, next);
}
