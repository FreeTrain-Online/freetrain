// STRETCH-TRAIN-STRIP: states, order, counts, minimap marker, keys and the local switch.
import { bundledProfilesData } from './helpers/prepared-content.ts';
import assert from 'node:assert/strict';
import type { Fleet, FleetTrain, Snapshot } from '../src/generated/contracts.ts';
import { overviewCell, overviewPlan } from '../src/lib/map-overview.ts';
import {
  loadTrainStripPreference, saveTrainStripPreference, trainStripCounts, trainStripGroups, trainStripKeyStep, trainStripMarker, trainStripPreferenceKey,
} from '../src/lib/train-strip.ts';

const passengers = JSON.parse(await Deno.readTextFile(new URL('./fixtures/passenger-feedback.snapshot.json', import.meta.url))) as Snapshot;
const train = (id: string, groupId: string, state: FleetTrain['state'], location: { x: number; y: number; z: number } | null = null) =>
  ({ id, name: `TR${id}`, groupId, state, cars: [{ id: `${id}0`, state: { kind: location ? 'inside' : 'unplaced', location } }] }) as unknown as FleetTrain;
const world = (fleet: Partial<Fleet>, voxels: unknown[] = []) => ({ ...passengers, mixed: { ...passengers.mixed!, voxels, fleet } }) as unknown as Snapshot;

Deno.test('trains keep the selector order, a group\'s own trains stay together, and empty groups are left out', () => {
  const read = world({ rootGroupId: '1',
    groups: [{ id: '1', name: 'Root', members: ['10', '2', '11', '3'] }, { id: '2', name: 'Night', members: ['20'] }, { id: '3', name: 'Empty', members: [] }] as unknown as Fleet['groups'],
    trains: [train('20', '2', 'moving'), train('11', '1', 'emergencystopping'), train('10', '1', 'unplaced')] });
  const groups = trainStripGroups(read, 'All');
  assert.deepEqual(groups.map(g => [g.name, g.entries.map(e => `${e.number}:${e.id}:${e.state}`)]), [['All', ['1:10:unplaced', '2:11:emergency']], ['Night', ['3:20:moving']]]);
  assert.deepEqual(trainStripCounts(groups), [{ state: 'moving', count: 1 }, { state: 'waiting', count: 0 }, { state: 'signal', count: 0 }, { state: 'emergency', count: 1 }, { state: 'unplaced', count: 1 }]);
  // A sale leaves no entry behind; a world without a fleet has no strip.
  assert.deepEqual(trainStripGroups(world({ ...read.mixed!.fleet!, trains: [] }), 'All'), []);
  assert.deepEqual(trainStripGroups({ ...passengers, mixed: undefined } as unknown as Snapshot, 'All'), []);
});

Deno.test('a wait at a signal is told from a wait at a station, and looked up once per stop', () => {
  const { railwayProfile } = bundledProfilesData();
  const signal = railwayProfile.bindings.find(b => b.handler === 'signal')!, at = { x: 4, y: 5, z: 1 };
  const fleet = (t: FleetTrain) => ({ rootGroupId: '1', groups: [{ id: '1', name: 'Root', members: ['10'] }] as unknown as Fleet['groups'], trains: [t] });
  const rail = (definition: unknown) => [{ position: at, traffic: { rail: { definition } } }];
  const state = (t: FleetTrain, voxels: unknown[]) => trainStripGroups(world(fleet(t), voxels), 'All')[0].entries[0].state;
  assert.equal(state(train('10', '1', 'stoppingatstation', at), rail(signal.reference)), 'signal');
  assert.equal(state(train('10', '1', 'stoppingatstation', at), rail({ ...signal.reference, contributionId: 'other' })), 'waiting');
  const stopped = Object.freeze(train('10', '1', 'stoppingatstation', at));
  assert.equal(state(stopped, rail(signal.reference)), 'signal');
  assert.equal(state(stopped, new Proxy([], { get() { throw new Error('scanned again'); } })), 'signal');
});

Deno.test('the marker sits on the head cell, is held at the edge outside the map and is absent for an unplaced or sold train', () => {
  const plan = overviewPlan(passengers), at = { x: 20, y: 20, z: 2 }, cell = overviewCell(plan, passengers, at);
  const read = world({ trains: [train('10', '1', 'moving', at), train('11', '1', 'moving', { x: -500, y: 20, z: 2 }), train('12', '1', 'unplaced')] });
  assert.deepEqual(trainStripMarker(plan, read, '10'), { u: cell.column + 1, v: cell.row + .5 });
  const outside = trainStripMarker(plan, read, '11')!;
  assert(outside.u >= 0 && outside.u <= plan.columns && outside.v >= 0 && outside.v <= plan.rows);
  assert.equal(trainStripMarker(plan, read, '12'), undefined);
  assert.equal(trainStripMarker(plan, read, '99'), undefined);
});

Deno.test('arrow keys follow the order across and the nearest column up and down, over group names', () => {
  // Two groups of 5 + 2 and 1 trains, 34 px apart, with a 16 px name between them.
  const places = [0, 1, 2, 3, 4].map(i => ({ x: i * 34, y: 16 })).concat([{ x: 0, y: 50 }, { x: 34, y: 50 }, { x: 0, y: 100 }]);
  assert.equal(trainStripKeyStep(places, 4, 'ArrowRight'), 5);
  assert.equal(trainStripKeyStep(places, 0, 'ArrowLeft'), 0);
  assert.equal(trainStripKeyStep(places, 4, 'ArrowDown'), 6);
  assert.equal(trainStripKeyStep(places, 6, 'ArrowDown'), 7);
  assert.equal(trainStripKeyStep(places, 7, 'ArrowUp'), 5);
  assert.equal(trainStripKeyStep(places, 7, 'ArrowDown'), 7);
  assert.equal(trainStripKeyStep(places, 3, 'Home'), 0);
  assert.equal(trainStripKeyStep(places, 3, 'End'), 7);
  assert.equal(trainStripKeyStep(places, 3, 'a'), undefined);
  assert.equal(trainStripKeyStep(places, -1, 'End'), undefined);
});

Deno.test('the switch is local, default on, and survives corrupt or full storage', () => {
  const store = new Map<string, string>(), storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
  assert.deepEqual(loadTrainStripPreference(storage), { visible: true });
  assert(saveTrainStripPreference({ visible: false }, storage));
  assert.deepEqual(loadTrainStripPreference(storage), { visible: false });
  store.set(trainStripPreferenceKey, '{corrupt');
  assert.deepEqual(loadTrainStripPreference(storage), { visible: true });
  assert.equal(saveTrainStripPreference({ visible: true }, { setItem: () => { throw new Error('quota'); } }), false);
});
