import { RecipeImageCache, instantiate, traversal, type Layer, type RenderCatalog, type Variant } from './content-recipes.ts';
import { groundChip } from './ground-chip.ts';
import { groundGridColor, terrainColor } from './terrain-renderer.ts';
import {cityCatalogChoice,fixedCityDefinition,type CityCatalogChoice} from './fixed-city-edit.ts';
import { bundledCatalog } from './bundled-catalog.ts';
import { withRecipes } from './pack-catalogs.ts';
import type { SignalDirection } from './building-catalog.ts';
import {fenceLayer} from './fence-edit.ts';
import {roadCatalogLayers} from './road-art.ts';
import {speedIcons,speedLimitCatalog,speedLimitFrame} from './speed-limit-display.ts';
import {roadCarCardColor} from './road-cars.ts';

const cache = new RecipeImageCache();
const previews = new Map<string, Promise<string>>();

// Previews draw with the map's shown appearance (P9-05; ExAV updatePreview shares the map pictures).
type PreviewLight = Pick<Variant,'season'|'night'>;
const spring: PreviewLight = { season: 'spring', night: false };

/** The preview's size on screen. It is wider than ExAV's 184×72 picture, so the frame crops it to fit. */
export const trainPreviewSize = { width: 640, height: 144, zoom: 2 } as const;
// TrainContribution.createPreview: per car, its voxel, 16-step angle and pixel offset on the curve.
const previewCarPoses = [
  { x: -2, y: 0, angle: 12, dx: 0, dy: 0 }, { x: -1, y: 0, angle: 12, dx: 0, dy: 0 }, { x: 0, y: 0, angle: 13, dx: 4, dy: 2 },
  { x: 1, y: 1, angle: 14, dx: 0, dy: 0 }, { x: 2, y: 2, angle: 14, dx: 0, dy: 0 },
] as const;

/** The map's ground and grid behind a picture whose origin voxel is at `view`, or open water. */
export function drawPreviewGround(ctx: CanvasRenderingContext2D, view: { x: number; y: number; zoom: number }, light: PreviewLight, water = false): void {
  const { width, height } = ctx.canvas, { zoom } = view;
  if (water) { ctx.fillStyle = terrainColor([0, 114, 188], light.night); ctx.fillRect(0, 0, width, height); return; }
  ctx.fillStyle = groundChip(light.season === 'winter' ? 'winter' : 'spring', light.night, { x: 0, y: 0 })[0].color; ctx.fillRect(0, 0, width, height);
  ctx.strokeStyle = groundGridColor(light); ctx.lineWidth = zoom; ctx.beginPath();
  // Grid lines run two pixels across for each one down, through the origin voxel's left corner.
  const cornerY = view.y + 8 * zoom, step = 16 * zoom, first = Math.floor((-cornerY - (width + Math.abs(view.x)) / 2) / step), last = Math.ceil((height - cornerY + (width + Math.abs(view.x)) / 2) / step);
  for (let k = first; k <= last; k++) for (const slope of [.5, -.5]) {
    const at = (x: number) => cornerY + k * step + (x - view.x) * slope;
    ctx.moveTo(0, at(0)); ctx.lineTo(width, at(width));
  }
  ctx.stroke();
}

/** TrainContribution.createPreview: the train on a curve of track over the map's ground and grid. */
export async function trainPreview(ids: readonly string[], light: PreviewLight = spring): Promise<string> {
  const content = await withRecipes(await bundledCatalog(), ids);
  const part = (id: string, entity: string, x: number, y: number, angle?: number): Layer => {
    const recipe = content.renderRecipes.find(recipe => recipe.id === id);
    const layer = recipe && instantiate(recipe, entity, [x, y, 0], { angle: recipe.fields.asymmetric === true ? angle : (angle ?? 0) & 7 })[0];
    if (layer?.frame.status !== 'ready') throw new Error('Train preview unavailable');
    return layer;
  };
  // Rail patterns: 4 is west–east, 6 west–southeast and 7 northwest–southeast.
  const layers = Array.from({ length: 21 }, (_, i) => i - 10).map(x => part(`system:pattern/${x < 0 ? 4 : x === 0 ? 6 : 7}`, `rail/${x}`, x, Math.max(0, x)));
  // The rear car first, so that each car covers the one behind it.
  for (let i = Math.min(ids.length, previewCarPoses.length) - 1; i >= 0; i--) {
    const { x, y, angle, dx, dy } = previewCarPoses[i], layer = part(ids[i], `car/${i}`, x, y, angle), [ax, ay] = layer.frame.anchor!;
    layers.push({ ...layer, frame: { ...layer.frame, anchor: [ax - dx, ay - dy + 9] } });
  }
  const ready = await cache.ready(content, layers, { season: light.season, night: light.night });
  const { width, height, zoom } = trainPreviewSize, canvas = document.createElement('canvas'); canvas.width = width; canvas.height = height;
  const ctx = canvas.getContext('2d')!;
  // PreviewDrawer: the view's origin centers a 1×3 voxel object.
  const originX = (width / zoom - 64) / 2, originY = (height / zoom - 32) / 2;
  drawPreviewGround(ctx, { x: originX * zoom, y: originY * zoom, zoom }, light);
  ready.draw(ctx, { x: originX * zoom, y: originY * zoom, zoom }, { kind: 'normal' }, layers);
  return canvas.toDataURL();
}

/** Use the same prepared frames and selected stack/half as the map. */
export function catalogPreviewLayers(content:RenderCatalog,id:string,direction?:SignalDirection,choice?:CityCatalogChoice) {
  // SpeedLimit icons are plugin pictures, not recipes; draw the map's own frame (P9-10).
  const speed=(Object.keys(speedIcons) as (keyof typeof speedIcons)[]).find(s=>speedIcons[s].id===id);
  if(speed)return [{entityId:id,recipeId:id,position:[0,0,0] as [number,number,number],frame:speedLimitFrame(speed)}];
  const recipe=content.renderRecipes.find(recipe=>recipe.id===id);
  if(!recipe)throw new Error('Catalog preview unavailable');
  if(recipe.handler==='road')return roadCatalogLayers(recipe);
  // DummyCarContribution.createPreview: the N–S sprite in the chosen colour; a
  // catalog card, which has no chosen colour, uses roadCarCardColor.
  if(recipe.handler==='dummy-car')return traversal(instantiate(recipe,id,[0,0,0],{selectors:{color:roadCarCardColor(id),axis:0}}));
  // RoadAccessoryContribution.createPreview: both E–W sprites on bare ground.
  if(recipe.handler==='road-accessory')return traversal(instantiate(recipe,id,[0,0,0],{selectors:{axis:0}}));
  if(recipe.handler==='fence'){
    const layers=[];
    for(let i=0;i<=3;i++)layers.push(
      fenceLayer(recipe,id,{x:i,y:0,z:0},0,0),fenceLayer(recipe,id,{x:i,y:3,z:0},0,2),
      fenceLayer(recipe,id,{x:0,y:i,z:0},0,3),fenceLayer(recipe,id,{x:3,y:i,z:0},0,1));
    return traversal(layers);
  }
  if(recipe.handler==='creek')return traversal(Array.from({length:9},(_,y)=>instantiate(recipe,id,[0,y,0],{selectors:{connections:10}})).flat());
  if(recipe.handler==='vinyl')return traversal(Array.from({length:9},(_,i)=>{
    const x=i%3,y=Math.floor(i/3);
    return instantiate(recipe,id,[x,y,0],{selectors:{index:recipe.fields.axis==='x'?2-x:y}});
  }).flat());
  if(recipe.handler==='rice')return traversal(Array.from({length:9},(_,i)=>instantiate(recipe,id,[Math.floor(i/3),i%3,0],{selectors:{x:Math.floor(i/3),y:i%3}})).flat());
  if(recipe.handler==='random-land'){
    const ids=recipe.fields.lands as string[],width=Math.ceil(Math.sqrt(ids.length));
    return traversal(ids.flatMap((id,i)=>{const r=content.renderRecipes.find(r=>r.id===id);if(r?.handler!=='land-0d')throw new Error('Mixed ground preview unavailable');return instantiate(r,id,[i%width,Math.floor(i/width),0]);}));
  }
  const d=fixedCityDefinition(id),selected=choice??(d?cityCatalogChoice(id):undefined);
  const half=d?.kind==='half';
  if(half&&!d.halfVariants.some(v=>v.direction===selected!.direction&&v.side===(selected!.side==='fore'?1:0)&&v.color===selected!.color))throw new Error('Unsupported half selection');
  const layers=traversal(instantiate(recipe,id,[0,0,0],
    half?{selectors:{direction:selected!.direction,side:selected!.side==='fore'?0:1,color:selected!.color}}:
    d?.kind==='variable'?{height:selected!.height}:
    ['train-car','reverse-train-car'].includes(recipe.handler)?{angle:4}:
    direction===undefined?{}:{selectors:{direction}}));
  if(!layers.length||layers.some(layer=>layer.frame.status!=='ready'))throw new Error('Catalog preview unavailable');
  return layers;
}
export function catalogPreview(id: string, direction?: SignalDirection, choice?:CityCatalogChoice, light: PreviewLight = spring): Promise<string> {
  const key = JSON.stringify([id, direction ?? 0,choice,light.season,light.night]);
  let pending = previews.get(key);
  if (!pending) {
    pending = (async () => {
      // An optional pack's recipe loads with its plugin's shard; a random land may select other recipes.
      const composed = await bundledCatalog();
      let base = await withRecipes(composed, [id]);
      const lands = base.renderRecipes.find(r => r.id === id)?.fields.lands;
      if (Array.isArray(lands)) base = await withRecipes(composed, [id, ...lands as string[]]);
      const layers = catalogPreviewLayers(base,id,direction,choice);
      const content = speedLimitCatalog(base);
      const bounds = layers.map(({ position: [x, y, z], frame }) => ({
        x: 16 * (x + y) - frame.anchor![0], y: 8 * (y - x) - 16 * z - frame.anchor![1],
        w: frame.rectangle![2], h: frame.rectangle![3],
      }));
      const left = Math.min(...bounds.map(b => b.x)), top = Math.min(...bounds.map(b => b.y));
      const width = Math.max(...bounds.map(b => b.x + b.w)) - left;
      const height = Math.max(...bounds.map(b => b.y + b.h)) - top;
      const zoom = Math.min(2, 88 / width, 72 / height);
      const ready = await cache.ready(content, layers, { season: light.season, night: light.night });
      const canvas = document.createElement('canvas'); canvas.width = 96; canvas.height = 80;
      const ctx = canvas.getContext('2d')!; ctx.imageSmoothingEnabled = false;
      ready.draw(ctx, { x: (96 - width * zoom) / 2 - left * zoom, y: (80 - height * zoom) / 2 - top * zoom, zoom });
      return canvas.toDataURL();
    })().catch(error => { previews.delete(key); throw error; });
    previews.set(key, pending);
  }
  return pending;
}
