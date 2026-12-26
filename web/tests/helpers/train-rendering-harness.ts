import { bundledProfiles } from '../../src/lib/content-profiles.ts';
import {trainTurnScene} from './train-turn-scene.ts';
import {trainSlopeScene} from './train-slope-scene.ts';
import {normalPorts} from '../../src/lib/world-identity.ts';
import {TrainCompositor} from '../../src/lib/train-compositor.ts';
import {movingCarLayer,compareTrainLayers} from '../../src/lib/train-motion.ts';
// Bundled only by the focused browser test and served through a test route.
// Uses the production pose/painter/picker with actual decoded prepared PNGs.
import {trainCarLayer} from '../../src/lib/train-renderer.ts';
import {RecipeImageCache,runtimeSurfaces,variantKey,type RenderCatalog,type Variant} from '../../src/lib/content-recipes.ts';
import fixtures from '../../../doc/parity/train-fixtures.json' with {type:'json'};
import source from '../../../protocol/fixtures/snapshot-fleet.json' with {type:'json'};
import mixedSource from '../../../protocol/fixtures/snapshot-mixed.json' with {type:'json'};
const stationProfile = bundledProfiles.stationProfile;
import type {Snapshot,StationPlatform} from '../../src/generated/contracts.ts';
import {trainSceneFixture} from './train-scene.ts';
import {TerrainScene} from '../../src/lib/terrain-renderer.ts';
import {TerrainOperationIndex} from '../../src/lib/terrain-operation-index.ts';
import {TerrainViewport} from '../../src/lib/terrain-viewport.ts';
import {RailwayRenderPlan} from '../../src/lib/railway-renderer.ts';
import {railwayProfile} from '../../src/lib/mixed-state.ts';
import {offset,WorldSpace} from '../../src/lib/map-geometry.ts';
import { addCity, cityScene, fixedDefinitions } from './city-scene.ts';
import { crossingId } from '../../src/lib/crossing-art.ts';
import { roadStyles } from '../../src/lib/road-art.ts';

/** A copy of the catalog in which an electric pole is drawn as a station roof:
 * a post in its back frames and a canopy slab across the track in its front
 * frames. Bundled poles are too thin to overlap a car beside them. */
function canopyCatalog(catalog: RenderCatalog, pole: string): RenderCatalog {
 const sheet = new OffscreenCanvas(128, 32), ink = sheet.getContext('2d')!;
 const opaque = (frame: number, x: number, y: number) => frame < 2 ? x >= 12 && x < 20 && y >= 8 : y >= 2 && y < 18;
 const masks: Record<string, string[]> = {};
 for (let frame = 0; frame < 4; frame++) {
  ink.fillStyle = frame < 2 ? '#5a5a5a' : '#e8e8e8';
  const rows = Array.from({ length: 32 }, (_, y) => Array.from({ length: 32 }, (_, x) => opaque(frame, x, y) ? '1' : '0').join(''));
  rows.forEach((row, y) => { for (let x = 0; x < 32; x++) if (row[x] === '1') ink.fillRect(frame * 32 + x, y, 1, 1); });
  masks[`test-canopy-${frame}`] = rows;
 }
 const keys = ['spring', 'summer', 'autumn', 'winter'].flatMap(season => [`${season}/day`, `${season}/night`]);
 const binding = { image: { url: '/content/bundled-v2/test-canopy.png', sha256: '0'.repeat(64), bytes: 0 }, width: 128, height: 32, sourcePath: 'test-canopy' };
 const recipes = catalog.renderRecipes.map(r => r.id !== pole ? r : { ...r, frames: r.frames.map(f => {
  const frame = f.rectangle![0] / 32;
  return { ...f, surfaceSet: 'test-canopy', baseSurfaceSet: 'test-canopy', masks: Object.fromEntries(keys.map(k => [k, `test-canopy-${frame}`])) };
 }) });
 return { ...catalog, renderRecipes: recipes, surfaceSets: { ...catalog.surfaceSets, 'test-canopy': Object.fromEntries(keys.map(k => [k, binding])) },
  masks: { ...catalog.masks, ...masks },
  [runtimeSurfaces]: new Map(keys.map(k => [`test-canopy/${k}`, { image: sheet, width: 128, height: 32 }])) };
}

/** Compare the fractional compositor to a reference that paints the rear gate,
 * road and rail before the car and the front gate after it. Given an electric
 * pole instead, it is drawn as a station roof whose back and front frames take
 * the place of the gates. */
export async function crossingPassPixels(catalog: RenderCatalog, pole?: string) {
 if (pole) catalog = canopyCatalog(catalog, pole);
 const variant: Variant = { season: 'spring', night: false };
 const cache = new RecipeImageCache(), stock = catalog.renderRecipes.find(r => r.handler === 'train-composition')!;
 const space = new WorldSpace(16, 32, 6);
 const anchor = space.location({ h: 6, v: 14, z: 2 }), point = space.project(anchor);
 const width = 112, height = 96, view = { x: 40 - point.x, y: 48 - point.y, zoom: 1 };
 const canvas = new OffscreenCanvas(width, height), reference = new OffscreenCanvas(width, height);
 const paint = canvas.getContext('2d', { willReadFrequently: true })! as unknown as CanvasRenderingContext2D;
 const ref = reference.getContext('2d', { willReadFrequently: true })! as unknown as CanvasRenderingContext2D;
 let foreground = 0, background = 0;
 for (const heading of [0, 2, 4, 6]) {
  const read = trainSceneFixture(source as Snapshot, catalog, stock), mixed = read.mixed!, train = mixed.fleet!.trains[0];
  mixed.city = cityScene(16, 32).mixed!.city;
  const dir = offset(heading), pattern = heading % 4 === 0 ? 10 : 4;
  const definition = (id: string) => ({ packId: catalog.packId, recipeId: id, contributionId: id });
  const car = train.cars[0];
  train.cars = [car];
  Object.assign(car.state, { location: anchor, heading });
  for (const [i, v] of mixed.voxels.entries()) {
   const position = { x: anchor.x + (i - 1) * dir.x, y: anchor.y + (i - 1) * dir.y, z: anchor.z };
   v.position = read.entities![i].anchor = position;
   v.traffic!.rail = { ...v.traffic!.rail!, pattern, definition: definition(`system:pattern/${pattern}`) };
   v.traffic!.car = i === 1 ? { trainId: train.id, carId: car.id, definition: car.definition } : null;
   if (i === 1 && pole) v.traffic!.accessory = { definition: definition(pole), direction: heading % 4 === 0 ? 1 : 0 };
   else if (i === 1) {
    v.traffic!.road = { definition: roadStyles[0].definition, edges: heading % 4 === 0 ? 68 : 17 };
    v.traffic!.accessory = { definition: definition(crossingId), direction: 0 };
   }
  }
  const scene = await TerrainScene.prepare(read, catalog, cache, variant, 5);
  const original = scene.operations.find(o => o.target.kind === 'train')!;
  const fronts = scene.operations.filter(o => o.target.kind === 'railway' && o.target.component === 'accessory' &&
   'layer' in o && (o.layer.frame.stage ?? 20) >= 30);
  const rears = scene.operations.filter(o => o.target.kind === 'railway' && o.target.component === 'accessory' &&
   'layer' in o && (o.layer.frame.stage ?? 20) < 30);
  const base = scene.operations.filter(o => o !== original && !fronts.includes(o));
  const compositor = new TrainCompositor();
  const raster = { view, width, height, index: new TerrainOperationIndex(scene, scene.operations) };
  const recipe = catalog.renderRecipes.find(r => r.id === car.definition.recipeId)!;
  for (const n of [0, 1]) for (const progress of [.25, .49, .5, .75]) {
   const from = { position: mixed.voxels[n].position, heading, outgoing: heading, reversed: false };
   const to = { ...from, position: mixed.voxels[n + 1].position };
   const moving = { trainId: train.id, carId: car.id, from, to, progress };
   const sprite = { target: original.target, layer: movingCarLayer(recipe, moving, space.centerX) };
   paint.fillStyle = ref.fillStyle = scene.backgroundColor;
   paint.fillRect(0, 0, width, height); ref.fillRect(0, 0, width, height);
   scene.draw(paint, view, width, height);
   compositor.draw(paint, view, width, height, scene, scene.operations, catalog, [moving], space.horizontalSize, space.centerX, raster);
   const order = [...base, sprite, ...fronts];
   scene.paintOperations(ref, view, width, height, order);
   const actual = paint.getImageData(0, 0, width, height).data, expected = ref.getImageData(0, 0, width, height).data;
   for (let y = 24; y < 72; y++) for (let x = 16; x < 96; x++) {
    const p = { x: x + .5, y: y + .5 };
    if (!scene.pickOperations(p, view, [sprite])) continue;
    if (scene.pickOperations(p, view, fronts)) foreground++;
    else if (scene.pickOperations(p, view, rears)) background++;
    else continue;
    const i = 4 * (y * width + x);
    if (!actual.subarray(i, i + 4).every((value, j) => value === expected[i + j]) ||
        JSON.stringify(compositor.pick(p, view)) !== JSON.stringify(scene.pickOperations(p, view, order)))
     throw new Error(`${pole ? 'Roof' : 'Crossing'} pass at ${heading}/${n}/${progress}/${x},${y}`);
   }
  }
 }
 return { foreground, background };
}

/** Raised track over a deck of one-voxel viaducts, three cells wide. The deck
 * tops lie in the plane of the rails, so the whole car stays in front of them. */
export async function viaductDeckPixels(catalog: RenderCatalog, viaduct: string) {
 const variant: Variant = { season: 'spring', night: false };
 const cache = new RecipeImageCache(), stock = catalog.renderRecipes.find(r => r.handler === 'train-composition')!;
 const space = new WorldSpace(16, 32, 6);
 const anchor = space.location({ h: 6, v: 14, z: 3 }), point = space.project(anchor);
 const width = 112, height = 96, view = { x: 40 - point.x, y: 48 - point.y, zoom: 1 };
 const canvas = new OffscreenCanvas(width, height), reference = new OffscreenCanvas(width, height);
 const paint = canvas.getContext('2d', { willReadFrequently: true })! as unknown as CanvasRenderingContext2D;
 const ref = reference.getContext('2d', { willReadFrequently: true })! as unknown as CanvasRenderingContext2D;
 const definition = (id: string) => ({ packId: catalog.packId, recipeId: id, contributionId: id });
 let compared = 0, overlapping = 0;
 for (const heading of [0, 2, 4, 6]) {
  const read = trainSceneFixture(source as Snapshot, catalog, stock), mixed = read.mixed!, train = mixed.fleet!.trains[0];
  mixed.city = cityScene(16, 32).mixed!.city;
  const dir = offset(heading), side = offset((heading + 2) % 8), pattern = heading % 4 === 0 ? 10 : 4;
  const car = train.cars[0];
  train.cars = [car];
  Object.assign(car.state, { location: anchor, heading });
  const track = [...mixed.voxels];
  for (const [i, v] of track.entries()) {
   const position = { x: anchor.x + (i - 1) * dir.x, y: anchor.y + (i - 1) * dir.y, z: anchor.z };
   v.position = read.entities![i].anchor = position;
   v.traffic!.rail = { ...v.traffic!.rail!, pattern, definition: definition(`system:pattern/${pattern}`) };
   v.traffic!.car = i === 1 ? { trainId: train.id, carId: car.id, definition: car.definition } : null;
   for (const across of [-1, 0, 1]) {
    const id = String(40 + 3 * i + across + 1), p = { x: position.x + across * side.x, y: position.y + across * side.y, z: anchor.z - 1 };
    mixed.voxels.push({ position: p, ownerId: id, kind: 'stationary', traffic: null, definition: definition(viaduct), sprite: 0,
     drawGroundBelow: true, drawGroundAbove: true, supportedOwnerId: null });
    read.entities!.push({ ...structuredClone(read.entities![i]), id, definition: definition(viaduct), anchor: p });
   }
  }
  mixed.nextEntityId = '60';
  const scene = await TerrainScene.prepare(read, catalog, cache, variant, 5);
  const original = scene.operations.find(o => o.target.kind === 'train')!;
  const deck = scene.operations.filter(o => o.target.kind === 'railway' && o.target.component === 'stationary');
  if (deck.length !== 9) throw new Error(`Viaduct deck has ${deck.length} operations`);
  const base = scene.operations.filter(o => o !== original);
  const compositor = new TrainCompositor();
  const raster = { view, width, height, index: new TerrainOperationIndex(scene, scene.operations) };
  const recipe = catalog.renderRecipes.find(r => r.id === car.definition.recipeId)!;
  for (const n of [0, 1]) for (const progress of [.25, .49, .5, .75]) {
   const from = { position: track[n].position, heading, outgoing: heading, reversed: false };
   const to = { ...from, position: track[n + 1].position };
   const moving = { trainId: train.id, carId: car.id, from, to, progress };
   const sprite = { target: original.target, layer: movingCarLayer(recipe, moving, space.centerX) };
   paint.fillStyle = ref.fillStyle = scene.backgroundColor;
   paint.fillRect(0, 0, width, height); ref.fillRect(0, 0, width, height);
   scene.draw(paint, view, width, height);
   compositor.draw(paint, view, width, height, scene, scene.operations, catalog, [moving], space.horizontalSize, space.centerX, raster);
   const order = [...base, sprite];
   scene.paintOperations(ref, view, width, height, order);
   const actual = paint.getImageData(0, 0, width, height).data, expected = ref.getImageData(0, 0, width, height).data;
   for (let y = 0; y < height; y++) for (let x = 0; x < width; x++) {
    const p = { x: x + .5, y: y + .5 };
    if (!scene.pickOperations(p, view, [sprite])) continue;
    compared++;
    if (scene.pickOperations(p, view, deck)) overlapping++;
    const i = 4 * (y * width + x);
    if (!actual.subarray(i, i + 4).every((value, j) => value === expected[i + j]) ||
        JSON.stringify(compositor.pick(p, view)) !== JSON.stringify(scene.pickOperations(p, view, order)))
     throw new Error(`Viaduct deck at ${heading}/${n}/${progress}/${x},${y}`);
   }
  }
 }
 return { compared, overlapping };
}

/** A multi-voxel station building on the near side (x-1) of a north-south track.
 * Its right-edge slices share the depth row of the nearer track endpoint, so a
 * moving car crossing into that cell must still stay behind the building. */
export async function nearStationBuildingPixels(catalog: RenderCatalog, stationId: string) {
 const variant: Variant = { season: 'spring', night: false };
 const cache = new RecipeImageCache(), stock = catalog.renderRecipes.find(r => r.handler === 'train-composition')!;
 const d = stationProfile.definitions.find(entry => entry.reference.recipeId === stationId);
 if (!d) throw new Error(`Unknown station definition: ${stationId}`);
 const space = new WorldSpace(24, 48, 6);
 const location = space.location({ h: 8, v: 20, z: 2 }), trackX = location.x + d.sizeX;
 const focus = space.project({ x: trackX, y: location.y + Math.floor(d.sizeY / 2), z: location.z });
 const width = 160, height = 160, view = { x: 80 - focus.x, y: 80 - focus.y, zoom: 1 };
 const canvas = new OffscreenCanvas(width, height), reference = new OffscreenCanvas(width, height);
 const paint = canvas.getContext('2d', { willReadFrequently: true })! as unknown as CanvasRenderingContext2D;
 const ref = reference.getContext('2d', { willReadFrequently: true })! as unknown as CanvasRenderingContext2D;
 const definition = (id: string) => ({ packId: catalog.packId, recipeId: id, contributionId: id });
 let compared = 0, occluded = 0;
 for (const trackZ of [location.z, location.z + d.height - 1]) for (const heading of [0, 4]) {
  const read = trainSceneFixture(source as Snapshot, catalog, stock, false, 24, 48), mixed = read.mixed!, train = mixed.fleet!.trains[0];
  const car = train.cars[0];
  train.cars = [car];
  const yStart = location.y + 1, count = 4;
  Object.assign(car.state, { location: { x: trackX, y: yStart + 1, z: trackZ }, heading });
  const template = structuredClone(mixed.voxels[0]), entityTemplate = structuredClone(read.entities![0]);
  mixed.voxels = []; read.entities = [];
  for (let i = 0; i < count; i++) {
   const id = String(i + 1), position = { x: trackX, y: yStart + i, z: trackZ };
   const v = structuredClone(template);
   v.ownerId = id; v.position = position;
   v.traffic!.rail = { ...v.traffic!.rail!, pattern: 10, definition: definition('system:pattern/10') };
   v.traffic!.car = i === 1 ? { trainId: train.id, carId: car.id, definition: car.definition } : null;
   mixed.voxels.push(v);
   read.entities.push({ ...structuredClone(entityTemplate), id, anchor: position });
  }
  const footprint = [];
  for (let x = 0; x < d.sizeX; x++) for (let y = 0; y < d.sizeY; y++) for (let z = 0; z < d.height; z++)
   footprint.push({ offset: { x, y, z }, transparent: false });
  const log = () => ({ today: 0, yesterday: 0, thisWeek: 0, lastWeekPerDay: 0 });
  read.entities.push({ id: '40', revision: '0', definition: d.reference, anchor: location, owned: true, silentlyReclaimable: false, value: '0', footprint });
  mixed.stationGraph = {
   nextStationName: 2, nextPlatformName: 1, platforms: [], passages: [], listeners: [], listenerMemberships: [],
   buildings: [{ id: '40', revision: '0', definition: d.reference, location, name: 'Station', children: [],
    passengers: { gone: 0, accumulatedLoaded: 0, accumulatedUnloaded: 0 }, imports: log(), exports: log(), trains: log(), hourTimer: null, dayTimer: null }],
  };
  mixed.nextEntityId = '50';
  const scene = await TerrainScene.prepare(read, catalog, cache, variant, 5);
  const original = scene.operations.find(o => o.target.kind === 'train')!;
  const building = scene.operations.filter(o => o.target.kind === 'station');
  const base = scene.operations.filter(o => o !== original && !building.includes(o));
  const compositor = new TrainCompositor();
  const raster = { view, width, height, index: new TerrainOperationIndex(scene, scene.operations) };
  const recipe = catalog.renderRecipes.find(r => r.id === car.definition.recipeId)!;
  for (let i = 0; i < count - 1; i++) for (const progress of [0, .25, .49, .5, .51, .55, .75, 1]) {
   const a = { x: trackX, y: yStart + (heading === 4 ? i : i + 1), z: trackZ };
   const b = { x: trackX, y: yStart + (heading === 4 ? i + 1 : i), z: trackZ };
   const moving = { trainId: train.id, carId: car.id, from: { position: a, heading, outgoing: heading, reversed: false }, to: { position: b, heading, outgoing: heading, reversed: false }, progress };
   const sprite = { target: original.target, layer: movingCarLayer(recipe, moving, space.centerX) };
   paint.fillStyle = ref.fillStyle = scene.backgroundColor;
   paint.fillRect(0, 0, width, height); ref.fillRect(0, 0, width, height);
   scene.draw(paint, view, width, height);
   compositor.draw(paint, view, width, height, scene, scene.operations, catalog, [moving], space.horizontalSize, space.centerX, raster);
   const order = [...base, sprite, ...building];
   scene.paintOperations(ref, view, width, height, order);
   const actual = paint.getImageData(0, 0, width, height).data, expected = ref.getImageData(0, 0, width, height).data;
   const box = scene.boundsFor(sprite);
   const x0 = Math.max(0, Math.floor(view.x + box.left) - 1), x1 = Math.min(width, Math.ceil(view.x + box.right) + 1);
   const y0 = Math.max(0, Math.floor(view.y + box.top) - 1), y1 = Math.min(height, Math.ceil(view.y + box.bottom) + 1);
   for (let y = y0; y < y1; y++) for (let x = x0; x < x1; x++) {
    const p = { x: x + .5, y: y + .5 };
    if (!scene.pickOperations(p, view, [sprite])) continue;
    compared++;
    if (scene.pickOperations(p, view, building)) occluded++;
    const idx = 4 * (y * width + x);
    if (!actual.subarray(idx, idx + 4).every((value, j) => value === expected[idx + j]) ||
        JSON.stringify(compositor.pick(p, view)) !== JSON.stringify(scene.pickOperations(p, view, order)))
     throw new Error(`Near station building at z=${trackZ}/${heading}/${i}/${progress}/${x},${y}`);
   }
  }
 }
 return { compared, occluded };
}

/** Replay the native platform passes over the full sprite, with authority ahead
 * of the animation. Check the painted image and picks from the same fixture. */
export async function trainPlatformPixels(catalog:RenderCatalog,variant:Variant,buildings=false) {
 const cache=new RecipeImageCache(),stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!;
 const space=new WorldSpace(16,32,6),anchor=space.location({h:6,v:14,z:2});
 const point=space.project(anchor),view={x:64-point.x,y:48-point.y,zoom:1},width=144,height=112;
 const canvas=document.createElement('canvas'),reference=document.createElement('canvas');
 canvas.width=reference.width=width;canvas.height=reference.height=height;
 const paint=canvas.getContext('2d',{willReadFrequently:true})!,ref=reference.getContext('2d',{willReadFrequently:true})!;
 let frames=0,overlaps=0,buildingOverlaps=0;
 for(const direction of [0,2,4,6])for(const kind of ['roof','bridge','wide'] as const) {
  const s=trainSceneFixture(source as Snapshot,catalog,stock),m=s.mixed!,train=m.fleet!.trains[0];
  const step=offset(direction),at=(i:number)=>({...anchor,x:anchor.x+i*step.x,y:anchor.y+i*step.y});
  const side=offset((direction+2)%8);
  const definition=(recipeId:string)=>({packId:catalog.packId,contributionId:recipeId,recipeId});
  const platform:StationPlatform={id:'31',revision:'0',kind:kind==='wide'?'wide':'thin',
   location:kind==='wide'?{...anchor,x:anchor.x-side.x,y:anchor.y-side.y}:anchor,
   direction,length:2,name:'Platform',roof:kind==='roof',lane0:true,lane1:false,
   bell:stationProfile.bells[0],hostId:null,children:[],dayTimer:null,yards:[]};
  m.nextEntityId='32';
  m.stationGraph={nextStationName:1,nextPlatformName:2,buildings:[],platforms:[platform],passages:[],listeners:[],listenerMemberships:[]};
  if(kind==='wide')s.entities!.push({id:platform.id,revision:'0',anchor:platform.location,
   definition:definition(`system:fat-${direction/2%2}`),owned:true,silentlyReclaimable:false,value:'0',
   footprint:[{offset:{x:0,y:0,z:0},transparent:false},{offset:{...step,z:0},transparent:false}]});
  train.cars=[train.cars[0]];const car=train.cars[0];car.state.location=at(2);car.state.heading=direction;
  const pattern=direction%4===0?10:4;
  for(const [i,voxel] of m.voxels.entries()) {
   voxel.position=at(i);s.entities![i].anchor=voxel.position;
   voxel.traffic!.car=i===2?{definition:car.definition,trainId:train.id,carId:car.id}:null;
   Object.assign(voxel.traffic!.rail!,{pattern,definition:definition(`system:pattern/${pattern}`)});
   if(i===2)continue;
   voxel.traffic!.platform=definition(kind==='wide'?'system:yard':`system:thin-${direction+(kind==='roof'?1:0)}`);
   platform.yards.push({trafficOwnerId:voxel.ownerId,location:voxel.position,lane:0,index:i,roof:platform.roof,
    outlook:{kind:kind==='bridge'?'passage':'plain',material:'concrete',bridge:kind==='bridge',upward:false}});
  }
  // Station buildings beside the yards. Cells on the near side of the track
  // stay in front of the car; cells on the far side stay behind it.
  const near=new Set<string>();
  if(buildings) {
   const d=stationProfile.definitions.find(d=>d.sizeX===1&&d.sizeY===1&&d.height===2)!;
   for(const o of kind==='wide'?[side,{x:-2*side.x,y:-2*side.y}]:[side,{x:-side.x,y:-side.y}])for(let i=0;i<3;i++) {
    const location={...anchor,x:anchor.x+i*step.x+o.x,y:anchor.y+i*step.y+o.y},id=m.nextEntityId;
    s.entities!.push({id,revision:'0',definition:d.reference,anchor:location,owned:true,silentlyReclaimable:false,value:'0',
     footprint:[{offset:{x:0,y:0,z:0},transparent:false},{offset:{x:0,y:0,z:1},transparent:false}]});
    const log=()=>({today:0,yesterday:0,thisWeek:0,lastWeekPerDay:0});
    m.stationGraph!.buildings.push({id,revision:'0',definition:d.reference,location,name:'Station',children:[],
     passengers:{gone:0,accumulatedLoaded:0,accumulatedUnloaded:0},imports:log(),exports:log(),trains:log(),hourTimer:null,dayTimer:null});
    m.nextEntityId=String(BigInt(id)+1n);
    if(o.y-o.x>0)near.add(id);
   }
  }
  const recipe=catalog.renderRecipes.find(r=>r.id===car.definition.recipeId)!;
  const scene=await TerrainScene.prepare(s,catalog,cache,variant,5),compositor=new TrainCompositor();
  const raster={view,width,height,index:new TerrainOperationIndex(scene,scene.operations)};
  const original=scene.operations.find(o=>o.target.kind==='train')!;
  const staticOps=scene.operations.filter(o=>o!==original);
  const foregrounds=staticOps.filter(o=>o.target.kind==='railway'&&o.target.component==='platform'&&'layer' in o&&
   (o.layer.frame.stage===40||o.target.id===platform.id&&(direction===0||direction===6))||o.target.kind==='station'&&near.has(o.target.id));
  const backgrounds=staticOps.filter(o=>!foregrounds.includes(o));
  for(const yard of [0,1])for(const heading of [direction,(direction+4)%8])for(const progress of [0,.25,.49,.5,.51,.75,1]) {
   const forward=heading===direction;
   const from={position:at(yard+Number(!forward)),heading,outgoing:heading,reversed:false};
   const to={...from,position:at(yard+Number(forward))};
   const moving={trainId:train.id,carId:car.id,from,to,progress};
   const sprite={target:original.target,layer:movingCarLayer(recipe,moving,space.centerX)};
   paint.fillStyle=ref.fillStyle=scene.backgroundColor;
   paint.fillRect(0,0,width,height);ref.fillRect(0,0,width,height);
   scene.draw(paint,view,width,height);
   compositor.draw(paint,view,width,height,scene,scene.operations,catalog,[moving],16,space.centerX,raster);
   const expected=[...backgrounds,sprite,...foregrounds];
   scene.paintOperations(ref,view,width,height,expected);
   const actualPixels=paint.getImageData(0,0,width,height).data,wantedPixels=ref.getImageData(0,0,width,height).data;
   for(let y=24;y<88;y++)for(let x=24;x<120;x++) {
    const p={x:x+.5,y:y+.5};
    if(!scene.pickOperations(p,view,[sprite]))continue;
    const wanted=scene.pickOperations(p,view,expected);
    const actual=compositor.pick(p,view),i=4*(y*width+x);
    const matches=actualPixels.subarray(i,i+4).every((value,j)=>value===wantedPixels[i+j]);
    if(!matches||JSON.stringify(actual)!==JSON.stringify(wanted))throw new Error(`Platform ${kind}/${direction}/${yard}/${heading}/${progress}${buildings?' with buildings':''} at ${x},${y}: ${JSON.stringify(actual)} != ${JSON.stringify(wanted)}`);
    if(wanted?.kind==='railway'&&wanted.component==='platform')overlaps++;
    if(wanted?.kind==='station')buildingOverlaps++;
   }
   frames++;
  }
 }
 return {frames,overlaps,buildingOverlaps};
}

export async function poseGallery(catalog:RenderCatalog,variant:Variant) {
 const cache=new RecipeImageCache(),key=variantKey(variant),recipes=catalog.renderRecipes.filter(r=>['train-car','reverse-train-car'].includes(r.handler));
 const images=new Map<string,HTMLImageElement>();
 const image=async(url:string)=>{let i=images.get(url);if(!i){i=new Image();i.src=url;await i.decode();images.set(url,i);}return i;};
 const tiles=[];
 for(const recipe of recipes){
  const family=recipe.fields.asymmetric===true?'asymmetric':recipe.id==='{6E5E12DD-69CB-4DF2-B4F0-2BCDA703CBB0}'?'color':'symmetric';
  const rows=fixtures.groups.rendering.cases.filter(c=>c.input.family===family&&c.input.wrapper===(recipe.handler==='reverse-train-car'));
  for(const row of rows){
   const i=row.input,e=row.expected;
   const layer=trainCarLayer(recipe,recipe.id,[0,0,0],i.heading,i.isReversed,'outgoing' in i?i.outgoing:i.heading,
    i.kind==='slope'?{climb:i.climb,level:i.level}:undefined);
   tiles.push({recipe,row,layer});
  }
 }
 const ready=await cache.ready(catalog,tiles.map(t=>t.layer),variant),gallery=document.createElement('canvas');gallery.width=16*48;gallery.height=Math.ceil(tiles.length/16)*48;
 const contact=gallery.getContext('2d')!,actual=new OffscreenCanvas(48,48),expected=new OffscreenCanvas(48,48),a=actual.getContext('2d')!,e=expected.getContext('2d')!;
 let pixels=0,picks=0;
 for(const [n,t] of tiles.entries()){
  a.clearRect(0,0,48,48);e.clearRect(0,0,48,48);
  ready.paintNormal(a as unknown as CanvasRenderingContext2D,{x:8,y:20,zoom:1},t.layer);
  const frame=t.layer.frame,sheet=await image(catalog.surfaceSets[frame.surfaceSet!][key].image.url),[sx,sy,w,h]=t.row.expected.rectangle,[dx,dy]=t.row.expected.offset;
  e.drawImage(sheet,sx,sy,w,h,8+dx,20+dy,w,h);
  const got=a.getImageData(0,0,48,48).data,want=e.getImageData(0,0,48,48).data;
  for(let p=0;p<got.length;p++)if(got[p]!==want[p])throw new Error(`Pixel mismatch ${t.recipe.id}/${t.row.id}/${key}/${p}`);
  pixels+=48*48;
  for(let y=0;y<48;y++)for(let x=0;x<48;x++){
   const hit=ready.pick(x+.5,y+.5,{x:8,y:20,zoom:1},[t.layer]);
   if(!!hit!==(want[(y*48+x)*4+3]>0)||hit&&hit.entityId!==t.recipe.id)throw new Error(`Alpha pick mismatch ${t.recipe.id}/${t.row.id}/${x},${y}`);
   picks++;
  }
  const tx=n%16*48,ty=Math.floor(n/16)*48;
  contact.fillStyle=n%2?'#c2cfc0':'#d8e5d9';contact.fillRect(tx,ty,48,48);contact.drawImage(actual,tx,ty);
 }
 return {png:gallery.toDataURL(),tiles:tiles.length,recipes:recipes.length,pixels,picks};
}

export async function infrastructureGallery(catalog:RenderCatalog,variant:Variant) {
 const cache=new RecipeImageCache(),stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,tiles=[];
 const bindings=railwayProfile.bindings.filter(b=>['bridge','girder','tunnel','garage','signal'].includes(b.handler));
 const poles=railwayProfile.bindings.filter(b=>b.handler==='pole');
 for(const b of bindings){
  const recipe=catalog.renderRecipes.find(r=>r.id===b.reference.recipeId)!;
  const choices=[...new Set(recipe.frames.map(f=>b.handler==='signal'?f.selector.direction:f.selector.index))];
  for(const choice of choices)for(const pole of [undefined,...poles]){
   const s=trainSceneFixture(source as Snapshot,catalog,stock),v=s.mixed!.voxels[0],p=v.position,r=v.traffic!.rail!,car=s.mixed!.fleet!.trains[0].cars[0];
   r.definition=b.reference;r.variant=b.handler==='signal'?0:choice as number;r.direction=b.handler==='signal'?choice as number:0;
   r.pattern=(b.handler==='signal'?choice as number%4===0:choice as number%2===1)?10:4;
   car.state.heading=r.pattern===10?0:2;
   if(pole)v.traffic!.accessory={definition:pole.reference,direction:r.pattern===10?1:0};
   const plan=new RailwayRenderPlan(s,catalog,variant),st=new WorldSpace(16,32,6).storage(p);
   const ops=plan.operations(st.v*16+st.h,5,0,true,2).filter(o=>'layer' in o&&o.target.position.z===2);
   const layers=ops.map(o=>{if(!('layer' in o))throw new Error('Missing art');return {...o.layer,position:[0,0,0] as [number,number,number]};});
   const order=ops.map(o=>o.target.kind==='train'?30:o.target.component==='accessory'?((('layer' in o?o.layer.frame.stage:0)??20)>=30?50:10):((('layer' in o?o.layer.frame.stage:0)??20)>=30?40:20));
   if(order.some((n,i)=>i>0&&order[i-1]>n)||!order.includes(30))throw new Error('Traffic order mismatch');
   tiles.push({layers,id:b.handler+'/'+choice+'/'+(pole?.reference.recipeId??'none')});
  }
 }
 const ready=await cache.ready(catalog,tiles.flatMap(t=>t.layers),variant),gallery=document.createElement('canvas');gallery.width=16*64;gallery.height=Math.ceil(tiles.length/16)*64;
 const paint=gallery.getContext('2d')!;
 for(const [i,t] of tiles.entries()){
  paint.fillStyle=i%2?'#c2cfc0':'#d8e5d9';paint.fillRect(i%16*64,Math.floor(i/16)*64,64,64);
  ready.draw(paint,{x:i%16*64+16,y:Math.floor(i/16)*64+30,zoom:1},{kind:'normal'},t.layers);
 }
 return {png:gallery.toDataURL(),tiles:tiles.length,poles:poles.length};
}

export async function localMovementPixels(catalog:RenderCatalog) {
 const cache=new RecipeImageCache(),stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,s=trainSceneFixture(source as Snapshot,catalog,stock,false,200,100);
 // A vacant rail at the next head position; all other rail stays in place.
 const vacant=structuredClone(s.mixed!.voxels[0]);vacant.ownerId='4';vacant.position={...vacant.position,y:vacant.position.y-1};vacant.traffic!.car=null;
 s.mixed!.voxels.push(vacant);s.entities!.push({...structuredClone(s.entities![0]),id:'4',anchor:vacant.position});
 const variant:Variant={season:'spring',night:false},before=await TerrainScene.prepare(s,catalog,cache,variant,5),viewport=new TerrainViewport(before);
 const p=new WorldSpace(200,100,6).project(s.mixed!.fleet!.trains[0].cars[0].state.location!),view={x:200-p.x,y:140-p.y,zoom:1};
 const canvas=document.createElement('canvas');canvas.width=400;canvas.height=300;const ctx=canvas.getContext('2d')!;
 const settle=(v:TerrainViewport)=>{for(let n=0;n<10000;n++){ctx.clearRect(0,0,400,300);const result=v.draw(ctx,view,400,300,1);if(!result.pending)return result;}throw new Error('Viewport never completed');};
 settle(viewport);const initial=canvas.toDataURL();
 const next=structuredClone(s),train=next.mixed!.fleet!.trains[0],positions=[vacant.position,...train.cars.map(c=>c.state.location!)];
 for(const [i,c] of train.cars.entries())c.state.location={...positions[i]};
 for(const v of next.mixed!.voxels){const car=train.cars.find(c=>c.state.location!.x===v.position.x&&c.state.location!.y===v.position.y);v.traffic!.car=car?{definition:car.definition,trainId:train.id,carId:car.id}:null;}
 next.revision='7';next.mixed!.geometryRevision='7';
 const moved=await TerrainScene.prepare(next,catalog,cache,variant,5,before);viewport.setScene(moved);const result=settle(viewport),patched=canvas.toDataURL();
 if(result.updateKind!=='local'||patched===initial)throw new Error('Movement did not patch visible pixels');
 settle(new TerrainViewport(await TerrainScene.prepare(next,catalog,cache,variant,5)));
 if(canvas.toDataURL()!==patched)throw new Error('Clipped movement differs from a full render');
 // Every visible target in the patch must agree with a fresh full render.
 const fresh=await TerrainScene.prepare(next,catalog,cache,variant,5),full=new TerrainViewport(fresh);settle(full);
 let picks=0;
 for(let y=80;y<200;y++)for(let x=100;x<300;x++){
  if(JSON.stringify(viewport.pick({x:x+.5,y:y+.5},view))!==JSON.stringify(full.pick({x:x+.5,y:y+.5},view)))throw new Error('Patched pick differs from full render');picks++;
 }
 return {png:patched,picks,columns:moved.changedColumns(before)};
}

export async function tunnelMovementPixels(catalog:RenderCatalog,variant:Variant) {
 const cache=new RecipeImageCache(),stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,s=trainSceneFixture(source as Snapshot,catalog,stock);
 const train=s.mixed!.fleet!.trains[0];train.cars=[train.cars[0]];train.cars[0].state.heading=4;
 const tunnel=railwayProfile.bindings.find(b=>b.handler==='tunnel')!;
 for(const [i,v] of s.mixed!.voxels.entries()){
  v.traffic!.car=i===0?v.traffic!.car:null;
  Object.assign(v.traffic!.rail!,{definition:tunnel.reference,variant:1,terrainBackup:{ne:0,se:0,sw:0,nw:0}});
 }
 const p=new WorldSpace(16,32,6).project(train.cars[0].state.location!),view={x:100-p.x,y:80-p.y,zoom:1};
 const canvas=document.createElement('canvas');canvas.width=240;canvas.height=180;const ctx=canvas.getContext('2d')!;
 const before=await TerrainScene.prepare(s,catalog,cache,variant,5);before.draw(ctx,view,240,180);const png=canvas.toDataURL();
 const next=structuredClone(s);next.mixed!.fleet!.trains[0].cars[0].state.location={...next.mixed!.voxels[1].position};
 next.mixed!.voxels[1].traffic!.car=next.mixed!.voxels[0].traffic!.car;next.mixed!.voxels[0].traffic!.car=null;
 const after=await TerrainScene.prepare(next,catalog,cache,variant,5,before);ctx.clearRect(0,0,240,180);after.draw(ctx,view,240,180);
 if(canvas.toDataURL()!==png)throw new Error('Continuous S/W tunnel exposed a moving interior car');
 let picks=0;
 for(let y=0;y<180;y++)for(let x=0;x<240;x++){
  if(before.pick({x:x+.5,y:y+.5},view)?.kind==='train'||after.pick({x:x+.5,y:y+.5},view)?.kind==='train')throw new Error('Hidden tunnel car is pickable');picks++;
 }
 return {png,picks};
}

export async function smoothMovementPixels(catalog:RenderCatalog,variant:Variant) {
 const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,cache=new RecipeImageCache();
 const gallery=document.createElement('canvas');gallery.width=5*240;gallery.height=3*180;const contact=gallery.getContext('2d')!;
 let picks=0,frames=0,hidden=0;
 for(const [row,handler] of ['normal','bridge','tunnel'].entries()){
  const s=trainSceneFixture(source as Snapshot,catalog,stock),t=s.mixed!.fleet!.trains[0];t.cars=[t.cars[0]];t.cars[0].state.heading=4;
  for(const [i,v] of s.mixed!.voxels.entries()){
   v.traffic!.car=i===1?{definition:t.cars[0].definition,trainId:t.id,carId:t.cars[0].id}:null;
   if(handler!=='normal')Object.assign(v.traffic!.rail!,{definition:railwayProfile.bindings.find(b=>b.handler===handler)!.reference,variant:1,terrainBackup:handler==='tunnel'?{ne:0,se:0,sw:0,nw:0}:null});
  }
  const from={position:{...s.mixed!.voxels[0].position},heading:4,outgoing:4,reversed:false},to={...from,position:{...s.mixed!.voxels[1].position}};t.cars[0].state.location=to.position;
  const scene=await TerrainScene.prepare(s,catalog,cache,variant,5),space=new WorldSpace(16,32,6),p=space.project(from.position),view={x:100-p.x,y:80-p.y,zoom:1};
  const compositor=new TrainCompositor(),canvas=document.createElement('canvas');canvas.width=240;canvas.height=180;const paint=canvas.getContext('2d')!;
  const staticOps=scene.operations.filter(o=>o.target.kind!=='train'),original=scene.operations.find(o=>o.target.kind==='train')!;
  const recipe=catalog.renderRecipes.find(r=>r.id===t.cars[0].definition.recipeId)!;
  for(const [column,progress] of [0,.25,.5,.75,1].entries()){
   const car={trainId:t.id,carId:t.cars[0].id,from,to,progress};
   paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,240,180);scene.draw(paint,view,240,180);
   compositor.draw(paint,view,240,180,scene,scene.operations,catalog,[car],16,15);
   const dynamic={target:original.target,layer:movingCarLayer(recipe,car,15)};
   // Independent full operation replay at the containing source voxel.
   const position=progress<.5?from.position:to.position,storage=space.storage(position),index=storage.v*16+storage.h;
   const expected=handler==='tunnel'?[...scene.operations]:[...staticOps];let insert=expected.findIndex(o=>scene.columnIndex(o)>index||scene.columnIndex(o)===index&&(o.target.position.z>position.z||o.target.kind==='railway'&&'layer' in o&&(o.layer.frame.stage??20)>=30));
   if(insert<0)insert=expected.length;if(handler!=='tunnel')expected.splice(insert,0,dynamic);
   const reference=document.createElement('canvas');reference.width=240;reference.height=180;const ref=reference.getContext('2d')!;ref.fillStyle=scene.backgroundColor;ref.fillRect(0,0,240,180);compositor.paintOperations(ref,view,240,180,expected);
   const a=paint.getImageData(0,0,240,180).data,b=ref.getImageData(0,0,240,180).data;
   for(let i=0;i<a.length;i++)if(a[i]!==b[i])throw new Error(`Smooth ${handler}/${progress}: damaged pixel differs at ${i}`);
   let hits=0;
   for(let y=45;y<125;y++)for(let x=60;x<180;x++){
    const p={x:x+.5,y:y+.5},actual=compositor.pick(p,view);
    const car=expected.indexOf(dynamic),carHit=handler!=='tunnel'&&scene.pickOperations(p,view,[dynamic]);
    const visible=carHit?expected.filter((op,i)=>!(i>car&&op.target.position.z===dynamic.target.position.z&&
     (op.target.kind==='terrain'&&op.target.surface==='ground'||op.target.kind==='railway'&&op.target.component==='rail'&&'layer' in op&&(op.layer.frame.stage??20)<30))):expected;
    const wanted=scene.pickOperations(p,view,visible);
    if(JSON.stringify(actual)!==JSON.stringify(wanted))throw new Error(`Smooth ${handler}/${progress}: alpha pick differs at ${x},${y}`);
    if(actual?.kind==='train')hits++;picks++;
   }
   if(handler==='tunnel'){if(hits)throw new Error('Intermediate tunnel car became pickable at '+progress+' hits='+hits);hidden++;}
   contact.drawImage(canvas,column*240,row*180);frames++;
  }
 }
 return {png:gallery.toDataURL(),frames,picks,hidden};
}

/** Independent tunnel oracle: whole cars over the static scene, alpha-clipped
 * by every solid interior and portal foreground, without voxel ownership. */
export async function trainTunnelPixels(catalog:RenderCatalog,variant:Variant,measure=false) {
 const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,cache=new RecipeImageCache();
 const tunnel=railwayProfile.bindings.find(b=>b.handler==='tunnel')!;
 const space=new WorldSpace(32,48,6),anchor=space.location({h:15,v:24,z:2});
 const phases=[0,.25,.49,.5,.51,.75,1],gallery=document.createElement('canvas');
 gallery.width=phases.length*260;gallery.height=8*200;const contact=gallery.getContext('2d')!;
 let frames=0,picks=0,visible=0,hidden=0,row=0,paintCalls=0,totalPaintCalls=0;const frameTimes:number[]=[];
 for(const heading of [0,2,4,6])for(const reversed of [false,true]) {
  const [dx,dy]=[[0,-1],[1,0],[0,1],[-1,0]][heading/2];
  const position=(k:number)=>({x:anchor.x+k*dx,y:anchor.y+k*dy,z:2});
  const s=trainSceneFixture(source as Snapshot,catalog,stock,reversed,32,48),train=s.mixed!.fleet!.trains[0];
  const template=structuredClone(s.mixed!.voxels[0]),entity=structuredClone(s.entities![0]);
  const pattern=heading%4===0?10:4,portal=dy>0||dx<0?3:0;
  s.entities=[];s.mixed!.voxels=[];s.mixed!.nextEntityId='54';
  // Authority is beyond the exit while presentation is still entering.
  for(const [i,c] of train.cars.entries())c.state={kind:'inside',location:position(7-i),heading,countdown:null};
  for(let k=-5;k<=8;k++) {
   const v=structuredClone(template),id=String(k+45);v.ownerId=id;v.position=position(k);
   const car=train.cars.find(c=>JSON.stringify(c.state.location)===JSON.stringify(v.position));
   v.traffic!.car=car?{definition:car.definition,trainId:train.id,carId:car.id}:null;
   v.traffic!.rail!.pattern=pattern;
   v.traffic!.rail!.definition=k>=0&&k<=3?tunnel.reference:{...v.traffic!.rail!.definition,contributionId:`system:pattern/${pattern}`,recipeId:`system:pattern/${pattern}`};
   v.traffic!.rail!.variant=k>=0&&k<=3&&heading%4===0?1:0;
   v.traffic!.rail!.terrainBackup=k>=0&&k<=3?{ne:0,se:0,sw:0,nw:0}:null;
   s.mixed!.voxels.push(v);s.entities.push({...structuredClone(entity),id,anchor:v.position});
  }
  const scene=await TerrainScene.prepare(s,catalog,cache,variant,5),compositor=new TrainCompositor();
  if(measure){const paint=scene.paintOperations.bind(scene);scene.paintOperations=(...args)=>{paintCalls++;return paint(...args);};}
  const p=space.project(position(2)),view={x:130-p.x,y:100-p.y,zoom:1};
  const staticOps=scene.operations.filter(o=>o.target.kind!=='train');
  const originals=new Map(scene.operations.filter(o=>o.target.kind==='train').map(o=>[o.target.kind==='train'?o.target.carId:'',o]));
  const blockers=staticOps.filter(o=>o.target.kind==='railway'&&o.target.definition.recipeId===tunnel.reference.recipeId&&'layer' in o&&
   ((o.layer.frame.stage??20)>=30||JSON.stringify(o.target.position)!==JSON.stringify(position(portal))));
  const canvas=document.createElement('canvas'),reference=document.createElement('canvas'),sprites=document.createElement('canvas');
  canvas.width=reference.width=sprites.width=260;canvas.height=reference.height=sprites.height=200;
  const paint=canvas.getContext('2d')!,ref=reference.getContext('2d')!,ink=sprites.getContext('2d')!;
  for(let step=-2;step<=6;step++)for(const [column,progress] of phases.entries()) {
   const cars=train.cars.map((c,i)=>({trainId:train.id,carId:c.id,
    from:{position:position(step-i),heading,outgoing:heading,reversed},
    to:{position:position(step+1-i),heading,outgoing:heading,reversed},progress}));
   paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,260,200);scene.draw(paint,view,260,200);
   const start=performance.now(),calls=paintCalls;
   compositor.draw(paint,view,260,200,scene,scene.operations,catalog,cars,32,space.centerX);
   if(measure){frameTimes.push(performance.now()-start);totalPaintCalls+=paintCalls-calls;frames++;continue;}
   const dynamic=cars.map(car=>({target:originals.get(car.carId)!.target,
    layer:movingCarLayer(catalog.renderRecipes.find(r=>r.id===train.cars.find(c=>c.id===car.carId)!.definition.recipeId)!,car,space.centerX)}));
   dynamic.sort((a,b)=>compareTrainLayers(a.layer,b.layer));
   ref.fillStyle=scene.backgroundColor;ref.fillRect(0,0,260,200);scene.paintOperations(ref,view,260,200,staticOps);
   ink.clearRect(0,0,260,200);scene.paintOperations(ink,view,260,200,dynamic);
   ink.globalCompositeOperation='destination-out';scene.paintOperations(ink,view,260,200,blockers);ink.globalCompositeOperation='source-over';
   ref.drawImage(sprites,0,0);
   const a=paint.getImageData(0,0,260,200).data,b=ref.getImageData(0,0,260,200).data;
   for(let i=0;i<a.length;i++)if(a[i]!==b[i]){
    const point={x:(i/4|0)%260+.5,y:Math.floor((i/4|0)/260)+.5};
    const hits=[...staticOps,...dynamic].filter(o=>scene.pickOperations(point,view,[o])).map(o=>({target:o.target,...('layer' in o?{frame:o.layer.frame.key,tunnel:'tunnel' in o?o.tunnel:undefined,position:o.layer.position}:{})}));
    throw new Error(`Tunnel pixels: ${heading}/${reversed}/${step}/${progress} at ${i/4|0}, actual=${JSON.stringify([...a.slice(i-i%4,i-i%4+4)])}, expected=${JSON.stringify([...b.slice(i-i%4,i-i%4+4)])}, hits=${JSON.stringify(hits)}`);
   }
   let hits=0;
   for(let y=30;y<170;y+=4)for(let x=20;x<240;x+=4) {
    const point={x:x+.5,y:y+.5},blocked=scene.pickOperations(point,view,blockers);
    const expected=(!blocked&&scene.pickOperations(point,view,dynamic))||scene.pickOperations(point,view,staticOps);
    const actual=compositor.pick(point,view);
    if(JSON.stringify(actual)!==JSON.stringify(expected))throw new Error(`Tunnel pick: ${heading}/${reversed}/${step}/${progress} at ${x},${y}`);
    if(actual?.kind==='train')hits++;picks++;
   }
   if(hits)visible++;else hidden++;
   if(step===3)contact.drawImage(canvas,column*260,row*200);frames++;
  }
  row++;
 }
 return {png:gallery.toDataURL(),frames,picks,visible,hidden,frameTimes,paintCalls:totalPaintCalls};
}

/** Flat-track oracle: render every rail/ground pixel first, then whole cars.
 * Audit both ends of a three-car consist in all eight directions. */
export async function trainTrackOverlayPixels(catalog:RenderCatalog,variant:Variant) {
 const offsets=[[0,-1],[1,-1],[1,0],[1,1],[0,1],[-1,1],[-1,0],[-1,-1]];
 const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,cache=new RecipeImageCache(),space=new WorldSpace(16,32,6),anchor=space.location({h:7,v:16,z:2});
 const gallery=document.createElement('canvas');gallery.width=5*260;gallery.height=16*200;const contact=gallery.getContext('2d')!;
 let frames=0,carPixels=0;
 for(const reversed of [false,true])for(let heading=0;heading<8;heading++) {
  const s=trainSceneFixture(source as Snapshot,catalog,stock,reversed),train=s.mixed!.fleet!.trains[0],[dx,dy]=offsets[heading];
  const position=(k:number)=>({x:anchor.x+dx*k,y:anchor.y+dy*k,z:2});
  const pattern=Array.from({length:12},(_,i)=>i).find(i=>normalPorts(`normal${i}`)!.includes(heading)&&normalPorts(`normal${i}`)!.includes((heading+4)%8))!;
  const template=structuredClone(s.mixed!.voxels[0]),entity=structuredClone(s.entities![0]);
  for(const [i,c] of train.cars.entries())c.state={kind:'inside',location:position(1-i),heading,countdown:null};
  s.entities=[];s.mixed!.voxels=[];
  for(let k=-3;k<=5;k++) {
   const v=structuredClone(template),id=String(k+4);v.position=position(k);v.ownerId=id;
   const car=train.cars.find(c=>c.state.location!.x===v.position.x&&c.state.location!.y===v.position.y);
   v.traffic!.car=car?{definition:car.definition,trainId:train.id,carId:car.id}:null;
   v.traffic!.rail!.pattern=pattern;v.traffic!.rail!.definition={...v.traffic!.rail!.definition,contributionId:`system:pattern/${pattern}`,recipeId:`system:pattern/${pattern}`};
   s.mixed!.voxels.push(v);s.entities.push({...structuredClone(entity),id,anchor:v.position});
  }
  const scene=await TerrainScene.prepare(s,catalog,cache,variant,5),p=space.project(anchor),view={x:130-p.x,y:100-p.y,zoom:1};
  const original=new Map(scene.operations.filter(o=>o.target.kind==='train').map(o=>[o.target.kind==='train'?o.target.carId:'',o]));
  const compositor=new TrainCompositor(),canvas=document.createElement('canvas'),reference=document.createElement('canvas');canvas.width=reference.width=260;canvas.height=reference.height=200;
  const paint=canvas.getContext('2d')!,ref=reference.getContext('2d')!,staticOps=scene.operations.filter(o=>o.target.kind!=='train');
  for(const [column,progress] of [0,.25,.5,.75,1].entries()) {
   const cars=train.cars.map((c,i)=>({trainId:train.id,carId:c.id,from:{position:position(-i),heading,outgoing:heading,reversed},to:{position:position(1-i),heading,outgoing:heading,reversed},progress}));
   paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,260,200);scene.draw(paint,view,260,200);
   compositor.draw(paint,view,260,200,scene,scene.operations,catalog,cars,16,space.centerX);
   const dynamic=cars.map(car=>({target:original.get(car.carId)!.target,layer:movingCarLayer(catalog.renderRecipes.find(r=>r.id===train.cars.find(c=>c.id===car.carId)!.definition.recipeId)!,car,space.centerX)}));
   const index=(op:typeof dynamic[number])=>{const p=space.storage({x:Math.round(op.layer.position[0]+space.centerX),y:Math.round(op.layer.position[1]),z:2});return p.v*16+p.h;};dynamic.sort((a,b)=>index(a)-index(b));
   ref.fillStyle=scene.backgroundColor;ref.fillRect(0,0,260,200);scene.paintOperations(ref,view,260,200,[...staticOps,...dynamic]);
   const a=paint.getImageData(0,0,260,200).data,b=ref.getImageData(0,0,260,200).data;
   for(let i=0;i<a.length;i++)if(a[i]!==b[i])throw new Error(`Track covers car: heading=${heading}, reversed=${reversed}, progress=${progress}, pixel=${i/4|0}`);
   for(let y=40;y<160;y++)for(let x=40;x<220;x++) {
    const p={x:x+.5,y:y+.5},expected=scene.pickOperations(p,view,dynamic);if(!expected)continue;
    const actual=compositor.pick(p,view);if(JSON.stringify(actual)!==JSON.stringify(expected))throw new Error(`Track picks over car: ${heading}/${reversed}/${progress} at ${x},${y}`);carPixels++;
   }
   contact.drawImage(canvas,column*260,((reversed?8:0)+heading)*200);frames++;
  }
 }
 return {png:gallery.toDataURL(),frames,carPixels};
}

/** Continuous-depth oracle for adjacent cars entering/exiting a tight bend. */
export async function trainTurnBlendPixels(catalog:RenderCatalog,variant:Variant) {
 const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,cache=new RecipeImageCache();
 const gallery=document.createElement('canvas');gallery.width=8*240;gallery.height=8*180;const contact=gallery.getContext('2d')!;
 const phases=[0,.01,.25,.43,.49,.5,.51,.57,.75,.99,1];
 let frames=0,overlapPicks=0;
 for(let rotation=0;rotation<8;rotation++)for(const turn of [-1,1])for(const reversed of [false,true]) {
  const route=trainTurnScene(source as Snapshot,catalog,stock,rotation,turn,reversed),p=route.space.project(route.pose(5).position),view={x:120-p.x,y:90-p.y,zoom:1};
  let previous:TerrainScene|undefined;
  const compositor=new TrainCompositor(),canvas=document.createElement('canvas'),reference=document.createElement('canvas');canvas.width=reference.width=240;canvas.height=reference.height=180;
  const paint=canvas.getContext('2d')!,ref=reference.getContext('2d')!;
  for(let step=3;step<11;step++) {
   const s=route.snapshot(step),train=s.mixed!.fleet!.trains[0],scene=await TerrainScene.prepare(s,catalog,cache,variant,5,previous);previous=scene;
   const original=new Map(scene.operations.filter(o=>o.target.kind==='train').map(o=>[o.target.kind==='train'?o.target.carId:'',o]));
   const staticOps=scene.operations.filter(o=>o.target.kind!=='train');
   for(const progress of phases) {
    const cars=train.cars.map((c,i)=>({trainId:train.id,carId:c.id,from:route.pose(step-i),to:route.pose(step-i+1),progress}));
    paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,240,180);scene.draw(paint,view,240,180);
    compositor.draw(paint,view,240,180,scene,scene.operations,catalog,cars,32,route.space.centerX);
    const dynamic=cars.map(car=>({target:original.get(car.carId)!.target,layer:movingCarLayer(catalog.renderRecipes.find(r=>r.id===train.cars.find(c=>c.id===car.carId)!.definition.recipeId)!,car,route.space.centerX)}));
    // Independent isometric depth: continuous V, continuous H, then height/ID.
    // Integer voxel ownership never determines which overlapping car is visible.
    dynamic.sort((a,b)=>{const [x,y,z]=a.layer.position,[xx,yy,zz]=b.layer.position;for(const d of [(y-x)-(yy-xx),(x+y)-(xx+yy),z-zz])if(Math.abs(d)>1e-8)return d;return a.layer.entityId.localeCompare(b.layer.entityId);});
    ref.fillStyle=scene.backgroundColor;ref.fillRect(0,0,240,180);scene.paintOperations(ref,view,240,180,[...staticOps,...dynamic]);
    const a=paint.getImageData(0,0,240,180).data,b=ref.getImageData(0,0,240,180).data;
    for(let i=0;i<a.length;i++)if(a[i]!==b[i])throw new Error(`Bend car blending: rotation=${rotation}, turn=${turn}, reversed=${reversed}, step=${step}, progress=${progress}, pixel=${i/4|0}`);
    for(let i=0;i<dynamic.length;i++)for(let j=i+1;j<dynamic.length;j++) {
     const a=scene.boundsFor(dynamic[i]),b=scene.boundsFor(dynamic[j]);
     const left=Math.max(0,Math.ceil(view.x+Math.max(a.left,b.left))),right=Math.min(240,Math.floor(view.x+Math.min(a.right,b.right)));
     const top=Math.max(0,Math.ceil(view.y+Math.max(a.top,b.top))),bottom=Math.min(180,Math.floor(view.y+Math.min(a.bottom,b.bottom)));
     for(let y=top;y<bottom;y+=2)for(let x=left;x<right;x+=2) {
      const p={x:x+.5,y:y+.5};if(!scene.pickOperations(p,view,[dynamic[i]])||!scene.pickOperations(p,view,[dynamic[j]]))continue;
      const actual=compositor.pick(p,view),expected=scene.pickOperations(p,view,dynamic);
      if(JSON.stringify(actual)!==JSON.stringify(expected))throw new Error(`Bend overlap pick: ${rotation}/${turn}/${reversed}/${step}/${progress} at ${x},${y}`);overlapPicks++;
     }
    }
    if(rotation===0&&turn===-1&&!reversed&&[0,.25,.49,.5,.51,.75,.99,1].includes(progress))contact.drawImage(canvas,[0,.25,.49,.5,.51,.75,.99,1].indexOf(progress)*240,(step-3)*180);
    frames++;
   }
  }
 }
 return {png:gallery.toDataURL(),frames,overlapPicks};
}

/** Surface-ramp oracle: terrain and rail beds under whole, depth-sorted cars. */
export async function trainSlopePixels(catalog:RenderCatalog,variant:Variant) {
 const stock=catalog.renderRecipes.find(r=>r.handler==='train-composition')!,cache=new RecipeImageCache();
 const gallery=document.createElement('canvas');gallery.width=7*260;gallery.height=16*200;const contact=gallery.getContext('2d')!;
 const phases=[0,.25,.49,.5,.51,.75,1];let frames=0,carPixels=0,row=0;
 for(const climb of [0,2,4,6] as const)for(const downhill of [false,true])for(const reversed of [false,true]) {
  const route=trainSlopeScene(source as Snapshot,catalog,stock,climb,downhill,reversed),p=route.space.project(route.pose(3).position),view={x:130-p.x,y:100-p.y,zoom:1};
  const compositor=new TrainCompositor(),canvas=document.createElement('canvas'),reference=document.createElement('canvas');canvas.width=reference.width=260;canvas.height=reference.height=200;
  const paint=canvas.getContext('2d')!,ref=reference.getContext('2d')!;let previous:TerrainScene|undefined;
  for(let step=0;step<7;step++) {
   // Authority is several voxels ahead of presentation, as with coalesced moves.
   const s=route.snapshot(Math.min(7,step+3)),train=s.mixed!.fleet!.trains[0],scene=await TerrainScene.prepare(s,catalog,cache,variant,5,previous);previous=scene;
   const original=new Map(scene.operations.filter(o=>o.target.kind==='train').map(o=>[o.target.kind==='train'?o.target.carId:'',o]));
   const beds=scene.operations.filter(o=>o.target.kind!=='train');
   for(const [column,progress] of phases.entries()) {
    const cars=train.cars.map((c,i)=>({trainId:train.id,carId:c.id,from:route.pose(step-i),to:route.pose(step+1-i),progress}));
    paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,260,200);scene.draw(paint,view,260,200);
    compositor.draw(paint,view,260,200,scene,scene.operations,catalog,cars,32,route.space.centerX);
    const dynamic=cars.map(car=>({target:original.get(car.carId)!.target,layer:movingCarLayer(catalog.renderRecipes.find(r=>r.id===train.cars.find(c=>c.id===car.carId)!.definition.recipeId)!,car,route.space.centerX)}));
    dynamic.sort((a,b)=>compareTrainLayers(a.layer,b.layer));
    ref.fillStyle=scene.backgroundColor;ref.fillRect(0,0,260,200);scene.paintOperations(ref,view,260,200,[...beds,...dynamic]);
    const a=paint.getImageData(0,0,260,200).data,b=ref.getImageData(0,0,260,200).data;
    for(let i=0;i<a.length;i++)if(a[i]!==b[i]){
     const point={x:(i/4|0)%260+.5,y:Math.floor((i/4|0)/260)+.5};
     const hits=[...beds,...dynamic].filter(o=>scene.pickOperations(point,view,[o])).map(o=>({target:o.target,...('layer' in o?{recipe:o.layer.recipeId,position:o.layer.position}: {})}));
     throw new Error(`Slope pixels: ${climb}/${downhill}/${reversed}/${step}/${progress} at ${i/4|0}, actual=${JSON.stringify(compositor.pick(point,view))}, hits=${JSON.stringify(hits)}`);
    }
    for(let y=30;y<170;y+=2)for(let x=30;x<230;x+=2) {
     const point={x:x+.5,y:y+.5},expected=scene.pickOperations(point,view,dynamic);if(!expected)continue;
     if(JSON.stringify(compositor.pick(point,view))!==JSON.stringify(expected))throw new Error(`Slope pick: ${climb}/${downhill}/${reversed}/${step}/${progress} at ${x},${y}`);carPixels++;
    }
    if(step===3)contact.drawImage(canvas,column*260,row*200);frames++;
   }
  }
  row++;
 }
 return {png:gallery.toDataURL(),frames,carPixels};
}

// P5-25: browser-only exports for independent palette/crop/mask verification.
export {TrainColorCatalog,defaultTrainColors,colorTestCarId} from '../../src/lib/train-colors.ts';
export {RecipeImageCache,instantiate} from '../../src/lib/content-recipes.ts';

function gridFixture(catalog:RenderCatalog,pattern?:number):Snapshot {
 const s=structuredClone(mixedSource) as Snapshot;
 s.map={width:3,height:5,levels:6,coordinateSystem:'hv'};s.entities=[];
 s.terrain={...s.terrain!,geometryRevision:'0',nextEntityId:'1',waterLevel:0,occupants:[],cells:Array.from({length:15},()=>({ground:1,surface:'cut'}))};
 const request=JSON.parse(s.terrain.provenance.requestJson);request.Dimensions={H:3,V:5,Z:6};s.terrain.provenance.requestJson=JSON.stringify(request);
 s.mixed={geometryRevision:'0',nextEntityId:'1',voxels:[],slopes:[],accounts:{initialCash:s.cash,bankruptcyIncrement:'10000000000',transactions:[]}};
 const space=new WorldSpace(3,5,6),p=space.location({h:0,v:0,z:1}),id='1';
 const definition={packId:'fto-bundled',contributionId:'{{98619BD4-46C3-4B90-1703d-kokakyo2}-E',recipeId:'{{98619BD4-46C3-4B90-1703d-kokakyo2}-E'};
 s.entities.push({id,revision:'0',definition,anchor:p,footprint:[{offset:{x:0,y:0,z:0},transparent:true}],owned:true,silentlyReclaimable:false,value:'0'});
 s.mixed.nextEntityId='2';s.mixed.voxels.push({position:p,ownerId:id,kind:'stationary',traffic:null,definition,sprite:0,drawGroundBelow:true,drawGroundAbove:true,supportedOwnerId:null});
 if(pattern!==undefined) {
  s.entities[0].definition={packId:catalog.packId,contributionId:'system:traffic',recipeId:'geometry:traffic-components-1'};
  const v=s.mixed.voxels[0];v.kind='traffic';v.definition=null;
  const definition={packId:catalog.packId,contributionId:`system:pattern/${pattern}`,recipeId:`system:pattern/${pattern}`};
  v.traffic={rail:{definition,pattern,variant:0,direction:0,controllerId:null,terrainBackup:null},road:null,accessory:null,car:null,platform:null};
 }
 return s;
}

export async function structureGridPixels(catalog:RenderCatalog,pattern?:number) {
 const s=gridFixture(catalog,pattern);
 let checked=0;
 for(const night of [false,true]) {
  const scene=await TerrainScene.prepare(s,catalog,new RecipeImageCache(),{season:'spring',night},5);
  const structure=scene.operations.filter(o=>o.target.kind==='railway'),grids=scene.operations.filter(o=>'points' in o&&o.target.kind==='terrain'&&o.target.surface==='ground'&&o.color==='transparent');
  for(const cached of [false,true])for(const dpr of [1,2])for(const zoom of [.75,1,2,4]) {
   const width=320,height=240,view={x:80.25,y:100.5,zoom};
   const a=new OffscreenCanvas(width*dpr,height*dpr),b=new OffscreenCanvas(width*dpr,height*dpr),ctx=a.getContext('2d')!,expected=b.getContext('2d')!;
   for(const c of [ctx,expected]){c.setTransform(dpr,0,0,dpr,0,0);scene.paintOperations(c as unknown as CanvasRenderingContext2D,view,width,height,structure);}
   const Canvas=globalThis.OffscreenCanvas;
   try {
    if(!cached)Reflect.set(globalThis,'OffscreenCanvas',undefined);
    scene.paintOperations(ctx as unknown as CanvasRenderingContext2D,view,width,height,grids);
   }finally{Reflect.set(globalThis,'OffscreenCanvas',Canvas);}
   const actual=ctx.getImageData(0,0,a.width,a.height).data,reference=expected.getImageData(0,0,b.width,b.height).data;
   for(let i=0;i<actual.length;i+=4)if(reference[i+3]===255) {
    checked++;if(actual.slice(i,i+4).some((v,j)=>v!==reference[i+j]))throw new Error(`Grid painted structure at zoom ${zoom}, DPR ${dpr}, pixel ${i/4}`);
   }
  }
 }
 return {checked};
}


export async function diagonalTrackPixels(catalog:RenderCatalog) {
 let checked=0,hidden=0;
 for(const pattern of [1,7]) {
  const s=gridFixture(catalog,pattern),space=new WorldSpace(3,5,6),template=s.mixed!.voxels[0],owner=s.entities![0];
  s.mixed!.voxels=[];s.entities=[];
  for(let i=0;i<3;i++) {
   const position=space.location({h:pattern===1?1:i,v:pattern===1?i*2:2,z:1}),id=String(i+1);
   s.mixed!.voxels.push({...structuredClone(template),position,ownerId:id});
   s.entities.push({...structuredClone(owner),id,anchor:position});
  }
  s.mixed!.nextEntityId='4';
  for(const night of [false,true]) {
   const scene=await TerrainScene.prepare(s,catalog,new RecipeImageCache(),{season:'spring',night},5);
   const rails=scene.operations.filter(o=>o.target.kind==='railway');
   for(const mode of ['direct','fallback','viewport'])for(const dpr of [1,2])for(const zoom of [.75,1,4]) {
    const width=480,height=300,view={x:80,y:100,zoom};
    const a=new OffscreenCanvas(width*dpr,height*dpr),b=new OffscreenCanvas(width*dpr,height*dpr),ctx=a.getContext('2d')!,ref=b.getContext('2d')!;
    ctx.setTransform(dpr,0,0,dpr,0,0);ref.setTransform(dpr,0,0,dpr,0,0);
    scene.paintOperations(ref as unknown as CanvasRenderingContext2D,view,width,height,rails);
    const Canvas=globalThis.OffscreenCanvas;
    try {
     if(mode==='fallback')Reflect.set(globalThis,'OffscreenCanvas',undefined);
     if(mode==='viewport') {
      const viewport=new TerrainViewport(scene);let settled=false;
      for(let n=0;n<1000;n++)if(!viewport.draw(ctx as unknown as CanvasRenderingContext2D,view,width,height,dpr).pending){settled=true;break;}
      if(!settled)throw new Error('Diagonal track viewport did not settle');
     }else scene.paintOperations(ctx as unknown as CanvasRenderingContext2D,view,width,height,scene.operations);
    }finally{Reflect.set(globalThis,'OffscreenCanvas',Canvas);}
    const actual=ctx.getImageData(0,0,a.width,a.height).data,expected=ref.getImageData(0,0,b.width,b.height).data;
    for(let i=0;i<actual.length;i+=4)if(expected[i+3]===255) {
     checked++;if(actual.slice(i,i+4).some((v,j)=>v!==expected[i+j]))throw new Error(`Ground broke diagonal ${pattern}, ${mode}, zoom ${zoom}, DPR ${dpr}, pixel ${i/4}`);
    }
   }
   // A raised neighboring tile still covers rail: protection is same-level only.
   const raised=structuredClone(s);raised.terrain!.cells[3].ground=2;
   const high=await TerrainScene.prepare(raised,catalog,new RecipeImageCache(),{season:'spring',night},5);
   const a=new OffscreenCanvas(160,120),b=new OffscreenCanvas(160,120),ctx=a.getContext('2d')!,ref=b.getContext('2d')!,view={x:16,y:48,zoom:1};
   high.paintOperations(ctx as unknown as CanvasRenderingContext2D,view,160,120,high.operations);
   scene.paintOperations(ref as unknown as CanvasRenderingContext2D,view,160,120,rails);
   const actual=ctx.getImageData(0,0,160,120).data,expected=ref.getImageData(0,0,160,120).data;
   for(let i=0;i<actual.length;i+=4)if(expected[i+3]===255&&actual.slice(i,i+3).some((v,j)=>v!==expected[i+j]))hidden++;
  }
 }
 if(!hidden)throw new Error('Raised terrain must still obscure lower track');
 return {checked,hidden};
}

/** A panned image copies the pixels it shares with the last one. Every image it
 * publishes must match one painted whole at the same place, also after an edit. */
export async function pannedMapPixels(catalog:RenderCatalog,zoom:number,dpr:number) {
 const width=320,height=200,images=new RecipeImageCache(),variant:Variant={season:'spring',night:false},read=cityScene(200,100);
 const tall=(size:number)=>fixedDefinitions.filter(d=>d.sizeX===size&&d.sizeY===size).sort((a,b)=>b.minimumHeight-a.minimumHeight)[0];
 for(let v=12,n=0;v<92;v+=8)for(let h=6;h<194;h+=7,n++)addCity(read,tall(1+n%2),h,v,n%5===4?0:undefined);
 // Steps in the ground: cliffs are painted by polygons, which clip differently.
 read.terrain!.cells.forEach((cell,i)=>{if(i%200>90&&i%200<100&&i/200%16<8)cell.ground=1;});
 let scene=await TerrainScene.prepare(read,catalog,images,variant,31),viewport=new TerrainViewport(scene),last:unknown,published=0,copied=0;
 const canvas=new OffscreenCanvas(width*dpr,height*dpr),ctx=canvas.getContext('2d')! as unknown as CanvasRenderingContext2D;
 const camera={x:width/2-3200*zoom,y:height/2-400*zoom,zoom};
 const compare=()=>{
  const {view,width:w,height:h}=viewport.presentation!,raster=Reflect.get(viewport,'raster') as {image:OffscreenCanvas},fresh=new OffscreenCanvas(w,h),paint=fresh.getContext('2d',{willReadFrequently:true})!;
  paint.imageSmoothingEnabled=false;paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,w,h);
  scene.paintOperations(paint as unknown as CanvasRenderingContext2D,view,w,h,[...scene.viewportOperations(view,w,h)].flat());
  const flat=new OffscreenCanvas(w,h),copy=flat.getContext('2d',{willReadFrequently:true})!;copy.drawImage(raster.image,0,0);
  const a=new Uint32Array(copy.getImageData(0,0,w,h).data.buffer),b=new Uint32Array(paint.getImageData(0,0,w,h).data.buffer);
  for(let i=0;i<a.length;i++)if(a[i]!==b[i])throw new Error(`Image ${published} at zoom ${zoom}, DPR ${dpr} differs at ${i%w},${Math.floor(i/w)} of ${w}x${h}: ${a[i].toString(16)} != ${b[i].toString(16)}`);
 };
 const frame=()=>{
  const state=viewport.draw(ctx,camera,width,height,dpr),now=viewport.presentation;
  if(now&&now.view!==last){last=now.view;if(published++)copied++;compare();}
  return state;
 };
 const settle=()=>{for(let n=0;n<20000;n++)if(!frame().pending)return;throw new Error('Panned map did not settle');};
 settle();
 const finished=new Set(read.mixed!.city!.structures.filter(b=>!b.construction.length).map(b=>b.id));
 let edits=0,patched=0;
 for(const [dx,dy,frames] of [[-5,0,30],[-61,0,8],[37.3,3.7,12],[0,-7.5,14],[3.1,9,14]]) {
  // Wait between steps, so that the camera moves at a real speed.
  for(let n=0;n<frames;n++){camera.x+=dx;camera.y+=dy;frame();await new Promise(resolve=>setTimeout(resolve,8));}
  // Demolish a building in the middle of the image.
  const buildings=viewport.presentation!.operations.filter(op=>finished.has(op.target.id)),id=buildings[buildings.length>>1].target.id;
  const city=read.mixed!.city!,revision=String(BigInt(read.revision)+BigInt(++edits));
  const next:Snapshot={...read,revision,entities:read.entities!.filter(e=>e.id!==id),mixed:{...read.mixed!,geometryRevision:revision,
   city:{...city,structures:city.structures.filter(b=>b.id!==id),producers:city.producers.filter(p=>p.ownerId!==id)}}};
  scene=await TerrainScene.prepare(next,catalog,images,variant,31,scene);viewport.setScene(scene);
  // An edit too large to patch leaves the old image until the refill.
  if(viewport.presentation!.scene===scene){patched++;compare();}
  settle();
 }
 return {published,copied,edits,patched};
}
