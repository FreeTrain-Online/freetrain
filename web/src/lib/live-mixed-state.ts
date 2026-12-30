import type {
  City, Fleet, FleetTrain, LiveCity, LiveMixed, LiveEconomyChanges as LiveEconomyPatchChanges, LiveMixedPatch, LiveTrainMove, Mixed, MixedAction, RailwayVoxel, Snapshot, StockCompany,
} from '../generated/contracts.ts';
import {isImmutable,retainUnchanged,retainWhole} from './immutable-sharing.ts';
import {cellKey as cell} from './map-geometry.ts';
import {expandTrainMotion,type TrainMotionRead} from './train-motion-contract.ts';

export type CityRead = LiveCity & Partial<Pick<City, 'heat'>>;
export type MixedRead = Omit<LiveMixed, 'city' | 'journalCursor' | 'bankruptcyIncrement' | 'rescues'> &
  Partial<Pick<LiveMixed, 'journalCursor' | 'bankruptcyIncrement' | 'rescues'>> & Partial<Pick<Mixed, 'accounts' | 'signalQueue'>> & {city?: CityRead};
export type SnapshotRead = Omit<Snapshot, 'mixed' | 'liveMixed' | 'trainMotion'> & {mixed?: MixedRead; trainMotion?: TrainMotionRead};

const projected = new WeakMap<Snapshot, SnapshotRead>();

// Fixture snapshots retain their original durable shape. Remote snapshots carry
// the live projection and normalize to the same paths used by the editors.
export function snapshotRead(snapshot: Snapshot): SnapshotRead {
  if (!snapshot.liveMixed && !snapshot.trainMotion) return snapshot as SnapshotRead;
  const project = (): SnapshotRead => {
    const {liveMixed, trainMotion, ...state} = snapshot;
    // parseMessageValue has already rejected motion that does not expand.
    const motion = trainMotion && expandTrainMotion(trainMotion);
    return {...state, ...(liveMixed ? {mixed: liveMixed} : {}), ...(motion ? {trainMotion: motion} : {})};
  };
  if (!isImmutable(snapshot)) return project();
  let read = projected.get(snapshot);
  if (!read) {
    read = project();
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
  if (!(patch.upsert?.length || patch.remove?.length || patch.order?.length)) invalid();
  // Index only the changed rows. The validated predecessor has unique keys.
  const removed = new Set(patch.remove), changed = new Map((patch.upsert ?? []).map(row => [key(row), row]));
  if (removed.size !== (patch.remove?.length ?? 0) || changed.size !== (patch.upsert?.length ?? 0) ||
      patch.upsert?.some(row => removed.has(key(row)))) invalid();
  const result: T[] = [];
  for (const row of before) {
    const name = key(row), next = changed.get(name);
    if (removed.delete(name)) continue;
    result.push(next === undefined ? row : retainUnchanged(row, next));
    if (next !== undefined) changed.delete(name);
  }
  if (removed.size) invalid();
  result.push(...changed.values());
  if (!patch.order) return retainWhole(before, result);
  const values = new Map(result.map(row => [key(row), row]));
  if (patch.order.length !== values.size || new Set(patch.order).size !== values.size ||
      patch.order.some(name => !values.has(name))) invalid();
  return retainWhole(before, patch.order.map(name => values.get(name)!));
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

function movedTrain(train: FleetTrain, move: LiveTrainMove): FleetTrain {
  if (BigInt(move.revision) <= BigInt(train.revision) || move.cars && move.cars.length !== train.cars.length) invalid();
  const cars = !move.cars ? train.cars : train.cars.map((car, i) => {
    const [advance, x, y, z, heading, countdown] = move.cars![i] as number[];
    if (advance === 0 && x === undefined) return car;
    if (advance < 1 || heading === undefined || heading < 0 || heading > 7 || countdown < 0 || countdown > 100) return invalid();
    return {...car, revision: String(BigInt(car.revision) + BigInt(advance)), state: {
      kind: countdown === undefined ? 'inside' as const : 'outside' as const, location: {x, y, z}, heading, countdown: countdown ?? null}};
  }) as FleetTrain['cars'];
  return {...train, revision: move.revision, cars, state: move.state ?? train.state, passengers: move.passengers ?? train.passengers,
    boardingOrigin: move.boardingOrigin ? move.boardingOrigin.value : train.boardingOrigin, forwarding: move.forwarding ?? train.forwarding,
    moveCount: move.moveCount ?? train.moveCount, stopCallCount: move.stopCallCount ?? train.stopCallCount};
}

function movedTrains(trains: FleetTrain[], moves: LiveTrainMove[] | undefined, patch: Rows<FleetTrain> | undefined): FleetTrain[] {
  if (!moves) return trains;
  const pending = new Map(moves.map(move => [move.id, move]));
  if (pending.size !== moves.length || patch?.upsert?.some(train => pending.has(train.id))) invalid();
  const result = trains.map(train => {
    const move = pending.get(train.id);
    if (!move) return train;
    pending.delete(train.id);
    return movedTrain(train, move);
  });
  if (pending.size) invalid();
  return retainWhole(trains, result);
}

// Row positions by voxel, for the immutable arrays of this module only. A row
// array rebuilt for car moves keeps its voxels, so it keeps its index too.
const voxelRows = new WeakMap<readonly RailwayVoxel[], Map<number, number>>();
// A malformed position can only find a wrong voxel, whose car validTrains then refuses.

/** The wire omits voxel changes that are only a car entering or leaving. Place the
 * target fleet's inside cars instead; validFleet then checks them all. */
function placeCars(voxels: RailwayVoxel[], before: Fleet, after: Fleet): RailwayVoxel[] {
  const old = new Map(before.trains.map(train => [train.id, train])), next = new Map(after.trains.map(train => [train.id, train]));
  const left = before.trains.filter(train => next.get(train.id) !== train), entered = after.trains.filter(train => old.get(train.id) !== train);
  if (!left.length && !entered.length) return voxels;
  let index = voxelRows.get(voxels);
  if (!index) voxelRows.set(voxels, index = new Map(voxels.map((voxel, i) => [cell(voxel.position), i])));
  type Car = NonNullable<NonNullable<RailwayVoxel['traffic']>['car']>;
  const cars = new Map<number, Car | null>();
  for (const train of left) for (const car of train.cars) if (car.state.kind === 'inside') {
    const row = index.get(cell(car.state.location!));
    if (row !== undefined && voxels[row].traffic?.car?.trainId === train.id) cars.set(row, null);
  }
  for (const train of entered) for (const car of train.cars) if (car.state.kind === 'inside') {
    const row = index.get(cell(car.state.location!));
    if (row === undefined || !voxels[row].traffic) return invalid();
    cars.set(row, {definition: car.definition, trainId: train.id, carId: car.id});
  }
  const result = voxels.slice();
  for (const [row, car] of cars) {
    const voxel = voxels[row], prior = voxel.traffic!.car;
    if (prior === car || prior && car && prior.carId === car.carId && prior.trainId === car.trainId) continue;
    result[row] = {...voxel, traffic: {...voxel.traffic!, car}};
  }
  const placed = retainWhole(voxels, result);
  voxelRows.set(placed, index);
  return placed;
}

const number = (a: string, b: string) => a.length - b.length || (a < b ? -1 : a > b ? 1 : 0);
/** The queue's order: canonical decimals compare by length, then as text. */
export const actionOrder = (a: MixedAction, b: MixedAction) => number(a.dueMinute, b.dueMinute) || number(a.order, b.order);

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
  if (patch.hardBankruptcy) next.hardBankruptcy = true;
  const limits = field(before.speedLimits, patch.speedLimits);
  if (limits) next.speedLimits = limits;
  const signalLinks = field(before.signalLinks, patch.signalLinks);
  if (signalLinks) next.signalLinks = signalLinks;
  // The server omits the list when no train has a reservation.
  const reservations = rows(before.routeReservations ?? [], patch.routeReservations, row => row.trainId);
  if (reservations.length) next.routeReservations = reservations as typeof next.routeReservations;
  const defaultBell = field(before.defaultBell, patch.defaultBell);
  if (defaultBell) next.defaultBell = defaultBell;
  const weather = field(before.weather, patch.weather);
  if (weather) next.weather = weather;
  const waiting = field(before.waiting, patch.waiting);
  if (waiting) next.waiting = waiting;
  const fleet = section(before.fleet, patch.fleet, (old, d) => {
    const groups = rows(old.groups, d.groups, id);
    const controllers = rows(old.controllers, d.controllers, id);
    if (!groups.length || controllers.length < 2) return invalid();
    const trains = movedTrains(rows(old.trains, d.trains, id), d.moves, d.trains);
    const result = {rootGroupId: d.rootGroupId, trains,
      groups: groups as typeof old.groups, controllers: controllers as typeof old.controllers};
    const colorTest = field(old.colorTest, d.colorTest);
    return retainWhole(old, colorTest ? {...result, colorTest} : result);
  });
  if (fleet) next.fleet = fleet;
  if (fleet && before.fleet && fleet !== before.fleet) next.voxels = placeCars(next.voxels, before.fleet, fleet);
  const queue = section(before.queue, patch.queue, (old, d) => retainWhole(old, {
    nextOrder: d.nextOrder, pending: d.pending ? retainWhole(old.pending, rows(old.pending, d.pending, row => row.handlerId).slice().sort(actionOrder)) : old.pending,
  }));
  if (queue) next.queue = queue;
  const stationGraph = section(before.stationGraph, patch.stationGraph, (old, d) => retainWhole(old, {
    nextStationName: d.nextStationName, nextPlatformName: d.nextPlatformName,
    buildings: rows(old.buildings, d.buildings, id), platforms: rows(old.platforms, d.platforms, id),
    passages: rows(old.passages, d.passages, row => row.trafficOwnerId),
    listeners: rows(old.listeners, d.listeners, row => row.providerId),
    listenerMemberships: rows(old.listenerMemberships, d.listenerMemberships, row => row.stationId),
  }));
  if (stationGraph) next.stationGraph = stationGraph;
  const city = section(before.city, patch.city, (old, d) => retainWhole(old, {
    ...old,
    properties: rows(old.properties, d.properties, id), structures: rows(old.structures, d.structures, id),
    ground: rows(old.ground, d.ground, id), producers: rows(old.producers, d.producers, row => row.ownerId),
    fences: rows(old.fences, d.fences, row => `${pos(row.location)}/${row.side}`),
    settings: d.settings ? retainUnchanged(old.settings, d.settings) : old.settings,
    plans: rows(old.plans, d.plans, row => row.stationId),
    landCache: rows(old.landCache, d.landCache, row => `${pos(row.corner)}/${row.sizeX}/${row.sizeY}`),
    fenceHosts: rows(old.fenceHosts, d.fenceHosts, id),
    heatCallback: field(old.heatCallback ?? undefined, d.heatCallback) ?? null,
    developmentCallback: field(old.developmentCallback ?? undefined, d.developmentCallback) ?? null,
  }));
  if (city) next.city = city;
  // P8-05: subsidiaries and bank are replaced whole; stadium rows by owner id.
  const stocks = (old: NonNullable<MixedRead['economy']>['stocks'], patch: NonNullable<LiveEconomyPatchChanges['stocks']>) =>
    section(old ?? undefined, patch, (old, d) => {
      const companies = new Map(old.companies.map(company => [company.id, company]));
      const upsert = d.companies?.upsert?.map(company => {
        const row = {...companies.get(company.id), ...company};
        if (!companies.has(company.id) && Object.keys(row).length !== 19) invalid();
        return row as StockCompany;
      });
      return {
        businessTrend: d.businessTrend ?? old.businessTrend, nextEventDays: d.nextEventDays ?? old.nextEventDays,
        businesses: rows(old.businesses, d.businesses, id),
        companies: rows(old.companies, d.companies && {...d.companies, upsert}, id),
        majorCallback: d.majorCallback ?? old.majorCallback, minorCallback: d.minorCallback ?? old.minorCallback,
        news: d.news ?? old.news,
      };
    }) ?? null;
  const economy = section(before.economy, patch.economy, (old, d) => retainUnchanged(old, {
    format: old.format,
    subsidiaries: d.subsidiaries ?? old.subsidiaries,
    bank: d.bank ?? old.bank,
    stocks: d.stocks ? stocks(old.stocks, d.stocks) : old.stocks,
    stadiums: rows(old.stadiums, d.stadiums, row => row.ownerId),
  }));
  if (economy) next.economy = economy;
  return retainWhole(before, next);
}
