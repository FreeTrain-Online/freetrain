/** Stable content rendering independent of gameplay/profile activation. */
import { failureReason, MediaLoadError, missingAssets } from './missing-assets.ts';
import { getActiveBundledPack, type BundledPackInfo } from './content-profiles.ts';
export type Vec3 = [number, number, number];
export interface Media { url: string; sha256: string; bytes: number }
export interface Frame {
  key: string; cell: Vec3; status: 'ready' | 'invisible' | 'invalid-source-crop';
  rectangle?: [number,number,number,number]; anchor?: [number,number];
  pictureId?: string; surfaceSet?: string; baseSurfaceSet?: string; masks?: Record<string,string>;
  stage?: number; selector: Record<string,number|boolean>;
}
export interface Recipe {
  id: string; pluginId: string; handler: string; sourcePath?: string;
  fields: Record<string,unknown>; frames: Frame[]; status: string;
}
export interface Binding { image: Media; width: number; height: number; sourcePath: string }
export const runtimeSurfaces=Symbol('runtimeSurfaces');
/** Recipes a derived catalog already knows it cannot draw (P10-10); every scene draws them as placeholders. */
export const missingArtRecipes=Symbol('missingArtRecipes');
export interface RenderCatalog {
  [runtimeSurfaces]?:Map<string,SpriteImage>;
  [missingArtRecipes]?:ReadonlySet<string>;
  pictures?:{id:string;variants:{season:string;day:{image:Media;path:string};night:{image:Media;path:string}}[]}[];
  schemaVersion: number; packId: string; version: string; contentKey?: string;
  /** A composed catalog's packs: the base pack and every enabled optional pack merged into it. */
  packIds?: readonly string[];
  source: { revision: string };
  renderRecipes: Recipe[];
  musicTracks?: (Media & {
    id: string; pluginId: string; periodFrames: number; marginFrames: number;
    renderer?: string | null; rendererVersion?: string | null; bank?: string | null;
  })[];
  plugins?: {id:string;title?:string;author:unknown}[];
  localizations?: Record<string, {packId:string;sourceRevision:string;sourceLocale:string;locales:Record<string,Record<string,{source:string;text:string}>>}>;
  assets?: {path:string;author:unknown;credits:unknown;notices:unknown;mediaType?:string;native?:Media}[];
  contributions?: {
    id: string; pluginId: string; type: string; sourcePath: string;
    name?: string | null; group?: string | null; subgroup?: string | null;
    description?: string | null; author?: string | null;
    href?: string; soundHref?: string;
    style?: string; sidewalk?: string; lanes?: number; corners?: string; diagonal?: boolean;
    playerCannotBuild?: boolean; computerCannotBuild?: boolean;
    generatedFrom?: string;
    categories?: { byid: string; hide: boolean }[];
    declaration?: { children: { tag: string; text: string; attributes: Record<string, string> }[] };
  }[];
  surfaceSets: Record<string,Record<string,Binding>>;
  masks: Record<string,string[]>;
}
export interface Variant { season: 'spring'|'summer'|'autumn'|'winter'; night: boolean; drawPoles?:boolean; drawSpeedLimits?:boolean; hideTrees?:boolean }
/** A catalog error whose owner can be verified against the selected pack. */
export class PluginContentError extends Error {
  constructor(message:string, readonly pluginId?:string, readonly contributionId?:string) { super(message); }
}
export const variantKey = (v:Variant) => `${v.season}/${v.night?'night':'day'}`;
export const catalogURL = '/content/bundled-v2/catalog.json';
export async function sha256(bytes: Uint8Array): Promise<string> {
  return [...new Uint8Array(await crypto.subtle.digest('SHA-256', bytes as BufferSource))].map(b=>b.toString(16).padStart(2,'0')).join('');
}
function safeMedia(media:Media) {
  if (!(media.url.startsWith('/content/bundled-v2/') || /^\/api\/content\/[a-z0-9][a-z0-9._-]{0,95}\/[0-9a-f]{64}\//.test(media.url)) || /[?#\\%]|(^|\/)\.\.?($|\/)/.test(media.url) ||
      !/^[0-9a-f]{64}$/.test(media.sha256) || !Number.isSafeInteger(media.bytes) || media.bytes<0)
    throw new Error('Invalid bundled media descriptor');
}
export function validateCatalog(c:RenderCatalog, enabled?:{id:string;version:string;catalogUrl:string}, mediaRoots?:string[]): RenderCatalog {
  if (c.schemaVersion!==2 || (enabled ? c.packId!==enabled.id || c.version!==enabled.version :
      c.packId!=='fto-bundled' || c.version!=='2' || c.source.revision!=='883cf7d81cf49db25ff38cd3a25d0f140afe31a0')) throw new Error('Unsupported render catalog');
  const ids=new Set<string>(),surfaceOwners=new Map<string,{pluginId:string;contributionId:string}>();
  const validatedMasks=new Map<string,number>();
  for(const recipe of c.renderRecipes) {
    const owner={pluginId:recipe.pluginId,contributionId:recipe.id};
    if(ids.has(recipe.id)) throw new PluginContentError('Duplicate render recipe',owner.pluginId,owner.contributionId); ids.add(recipe.id);
    for(const frame of recipe.frames) {
      if(frame.status==='invisible') continue;
      if(typeof frame.surfaceSet==='string'&&!surfaceOwners.has(frame.surfaceSet))surfaceOwners.set(frame.surfaceSet,owner);
      if(typeof frame.baseSurfaceSet==='string'&&!surfaceOwners.has(frame.baseSurfaceSet))surfaceOwners.set(frame.baseSurfaceSet,owner);
      const rect=frame.rectangle, anchor=frame.anchor;
      if(!rect || !anchor || rect.length!==4 || anchor.length!==2 || frame.cell.length!==3 ||
         ![...rect,...anchor,...frame.cell].every(Number.isSafeInteger) ||
         !frame.surfaceSet || !c.surfaceSets[frame.surfaceSet] || !frame.baseSurfaceSet || !c.surfaceSets[frame.baseSurfaceSet] || !frame.masks)
        throw new PluginContentError('Invalid render frame',owner.pluginId,owner.contributionId);
      const w=rect[2], h=rect[3], expectedDim=w*16777216+h;
      for(const [key,maskId] of Object.entries(frame.masks)) {
        const binding=c.surfaceSets[frame.surfaceSet][key];
        if(!binding) throw new PluginContentError('Invalid render mask',owner.pluginId,owner.contributionId);
        const seen=validatedMasks.get(maskId);
        if(seen!==undefined) {
          if(seen!==expectedDim) throw new PluginContentError('Invalid render mask',owner.pluginId,owner.contributionId);
          continue;
        }
        const mask=c.masks[maskId];
        if(!mask || mask.length!==h) throw new PluginContentError('Invalid render mask',owner.pluginId,owner.contributionId);
        for(let i=0;i<h;i++) {
          const row=mask[i];
          if(row.length!==w) throw new PluginContentError('Invalid render mask',owner.pluginId,owner.contributionId);
          for(let j=0;j<w;j++) {
            const ch=row.charCodeAt(j);
            if(ch!==48 && ch!==49) throw new PluginContentError('Invalid render mask',owner.pluginId,owner.contributionId);
          }
        }
        validatedMasks.set(maskId,expectedDim);
      }
    }
  }
  for(const [setId,set] of Object.entries(c.surfaceSets)) for(const binding of Object.values(set)) {
    const consumer=surfaceOwners.get(setId);
    const sourcePlugin=c.plugins?.find(plugin=>binding.sourcePath.startsWith(`plugins/${plugin.id}/`))?.id;
    const owner=sourcePlugin?{pluginId:sourcePlugin,contributionId:sourcePlugin===consumer?.pluginId?consumer.contributionId:undefined}:consumer;
    try { safeMedia(binding.image); }
    catch { throw new PluginContentError('Invalid bundled media descriptor',owner?.pluginId,owner?.contributionId); }
    if(enabled && !(mediaRoots??[enabled.catalogUrl.slice(0,-'catalog.json'.length)]).some(root=>binding.image.url.startsWith(root)) && !binding.image.url.startsWith('/content/bundled-v2/'))
      throw new PluginContentError('Foreign pack media',owner?.pluginId,owner?.contributionId);
  }
  return c;
}
export async function loadRenderCatalog(expectedHash?: string, signal?: AbortSignal, bundledOverride?: BundledPackInfo): Promise<RenderCatalog> {
  let bundled: BundledPackInfo | null = bundledOverride ?? getActiveBundledPack();
  if (!bundled) {
    const indexRes = await fetch('/api/content', { signal, credentials: 'same-origin', cache: 'no-store' });
    if (!indexRes.ok) throw new Error('Bundled content index unavailable');
    const index = await indexRes.json() as { bundled?: BundledPackInfo };
    if (!index.bundled) throw new Error('Bundled pack descriptor missing');
    bundled = index.bundled;
  }
  const response = await fetch(bundled.catalogUrl, { signal, credentials: 'same-origin' });
  if (!response.ok) throw new Error('Bundled catalog unavailable');
  const bytes = new Uint8Array(await response.arrayBuffer());
  const hash = expectedHash ?? bundled.catalogHash;
  if (await sha256(bytes) !== hash) throw new Error('Bundled catalog hash mismatch');
  return validateCatalog(JSON.parse(new TextDecoder().decode(bytes)));
}

export interface SpriteImage { image: CanvasImageSource; width:number; height:number }
export type Decoder = (media:Media)=>Promise<SpriteImage>;
async function browserDecode(media:Media):Promise<SpriteImage> {
  safeMedia(media);
  const response=await fetch(media.url); if(!response.ok) throw new MediaLoadError('unavailable','Bundled image unavailable: '+media.url);
  const bytes=new Uint8Array(await response.arrayBuffer());
  if(bytes.length!==media.bytes || await sha256(bytes)!==media.sha256) throw new MediaLoadError('mismatch','Bundled image hash mismatch');
  const blob=new Blob([bytes],{type:'image/png'});
  if(typeof createImageBitmap==='function') {
    try {
      const bitmap=await createImageBitmap(blob);
      return {image:bitmap,width:bitmap.width,height:bitmap.height};
    } catch { throw new MediaLoadError('decode','Bundled image decode failed: '+media.url); }
  }
  const url=URL.createObjectURL(blob);
  try {
    const image=new Image(); image.src=url;
    try { await image.decode(); } catch { throw new MediaLoadError('decode','Bundled image decode failed: '+media.url); }
    return {image,width:image.naturalWidth,height:image.naturalHeight};
  } finally { URL.revokeObjectURL(url); }
}
const nameLimit=65536,names=new Map<string,number>(),pairs=new Map<number,number>(),phases=new Map<number,Map<number,number>>();
let nextName=0,nextPhase=0,phaseCount=0;
/** A whole number for a raster's description. A zoomed-out map looks up some
 * 300,000 rasters, and hashing a newly joined string each time took longer than
 * drawing. Numbers are never reused, so forgetting one only repeats a raster. */
export function rasterName(description:string):number {
  let name=names.get(description);
  if(name===undefined){if(names.size>=nameLimit)names.clear();names.set(description,name=++nextName);}
  return name;
}
/** A name for two named things drawn together. */
export function rasterPair(a:number,b:number):number {
  const key=a*2**26+b;let name=pairs.get(key);
  if(name===undefined){if(pairs.size>=nameLimit)pairs.clear();pairs.set(key,name=++nextName);}
  return name;
}
/** The cache key of a named raster at a scale and a phase from pixelPhase. */
export function rasterKey(name:number,scale:number,fx:number,fy:number):number {
  let known=phases.get(scale);
  if(!known)phases.set(scale,known=new Map());
  const at=Math.round(fx*1e7)*2**24+Math.round(fy*1e7);
  let phase=known.get(at);
  if(phase===undefined) {
    if(phaseCount>=nameLimit){phases.clear();phaseCount=0;phases.set(scale,known=new Map());}
    known.set(at,phase=++nextPhase);phaseCount++;
  }
  return name*2**26+phase;
}
/** Rasters by key within a byte budget. A raster used since the last eviction
 * reached it gets another round, so the ones evicted are not in recent use. */
export class RasterCache {
  private rasters=new Map<string|number,{image:OffscreenCanvas;bytes:number;used:boolean}>();
  private bytes=0;
  constructor(private budget=64*1024*1024) {}
  /** Undefined for a single raster above 16 MiB: the caller paints directly. */
  get(key:string|number,width:number,height:number,draw:(paint:OffscreenCanvasRenderingContext2D)=>void):OffscreenCanvas|undefined {
    const cached=this.rasters.get(key);
    if(cached){cached.used=true;return cached.image;}
    const bytes=width*height*4;if(bytes>16*1024*1024)return;
    while(this.bytes+bytes>this.budget&&this.rasters.size) {
      const [first,raster]=this.rasters.entries().next().value!;this.rasters.delete(first);
      if(raster.used){raster.used=false;this.rasters.set(first,raster);}
      else this.bytes-=raster.bytes;
    }
    // CPU-backed on purpose. Chrome accelerates only large 2D canvases, so crops
    // would land on either side by size. Drawing a GPU raster into a CPU-backed
    // target (small compositor scratch and mask canvases) reads it back per
    // call, about 35x slower; CPU rasters are cheap into either kind.
    const image=new OffscreenCanvas(width,height);draw(image.getContext('2d',{willReadFrequently:true})!);
    this.rasters.set(key,{image,bytes,used:false});this.bytes+=bytes;return image;
  }
}
/** Concurrent requests share a decode; failed get() loads can be retried. Owned by a
 * catalog consumer, so a replaced world/catalog cannot reuse stale readiness.
 *
 * P10-10: ready() never fails a scene for missing media. When a surface cannot be
 * loaded, every recipe (contribution) that uses it is drawn as a placeholder, a red
 * X across each voxel the object occupies (owner direction, 17 December). The
 * object stays pickable, and the failure is reported to missingAssets for
 * Help → Plugin list. ExAV throws from the first draw instead
 * (BitmapSurfaceLoader.load, see missing-assets.ts). The failure is remembered for
 * this cache's lifetime, so scenes prepared per publication do not refetch it; a
 * new world or catalog makes a new cache and retries. */
export class RecipeImageCache {
  private pending=new Map<string,Promise<SpriteImage>>();
  private missing=new Map<string,unknown>();
  /** Scaled sprite crops at subpixel phases, shared by every ReadyScene made
   * here. Each publication prepares a new scene; sharing keeps the crops it
   * would otherwise rasterize again on its first frames. Keys carry image
   * identity, so variants and catalog extensions cannot collide. */
  private crops=new RasterCache();
  constructor(private decode:Decoder=browserDecode) {}
  get(media:Media):Promise<SpriteImage> {
    safeMedia(media); const key=media.url+'#'+media.sha256;
    let promise=this.pending.get(key);
    if(!promise) {
      promise=this.decode(media).then(image=>{missingAssets.loaded(media.url);return image;},error=>{this.pending.delete(key);throw error;});
      this.pending.set(key,promise);
    }
    return promise;
  }
  async ready(catalog:RenderCatalog, layers:readonly Layer[], variant:Variant):Promise<ReadyScene> {
    const key=variantKey(variant), images=new Map<string,SpriteImage>();
    // Thousands of terrain layers can share one sheet. Resolve and check each
    // variant binding once while keeping every layer in its original order.
    const surfaces=new Set<string>();
    for(const {frame} of layers){
      if(frame.status!=='ready'||!frame.masks?.[key])continue;
      surfaces.add(frame.surfaceSet!);
      if(frame.baseSurfaceSet!==undefined)surfaces.add(frame.baseSurfaceSet);
    }
    const failed=new Map<string,unknown>();
    await Promise.all([...surfaces].map(async id=>{
      const binding=catalog.surfaceSets[id][key], runtime=catalog[runtimeSurfaces]?.get(`${id}/${key}`);
      const mediaKey=binding.image.url+'#'+binding.image.sha256;
      if(!runtime&&this.missing.has(mediaKey)){failed.set(id,this.missing.get(mediaKey));return;}
      try {
        const loaded=runtime??await this.get(binding.image);
        if(loaded.width!==binding.width || loaded.height!==binding.height) throw new MediaLoadError('mismatch','Bundled image extent mismatch');
        images.set(id,loaded);
      } catch(error) {
        if(!runtime)this.missing.set(mediaKey,error);
        failed.set(id,error);
      }
    }));
    const placeholders=new Set(catalog[missingArtRecipes]);
    if(failed.size) {
      const recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
      for(const {frame,recipeId} of layers) {
        if(frame.status==='invisible'||!frame.masks?.[key])continue;
        for(const id of new Set([frame.surfaceSet!,frame.baseSurfaceSet!])) {
          if(!failed.has(id))continue;
          placeholders.add(recipeId);
          missingAssets.report({kind:'picture',packId:catalog.packId,pluginId:recipes.get(recipeId)?.pluginId,contributionId:recipeId,
            url:catalog.surfaceSets[id][key].image.url,reason:failureReason(failed.get(id))});
        }
      }
    }
    return new ReadyScene(catalog,layers,variant,images,this.crops,placeholders);
  }
}
export interface RecipeOptions { height?:number; angle?:number; slope?:number; selectors?:Record<string,number|boolean> }
export interface Layer { entityId:string; recipeId:string; frame:Frame; position:Vec3 }
export function variableFrames(recipe:Recipe,height:number):Frame[] {
    const min=Number(recipe.fields.minHeight),max=Number(recipe.fields.maxHeight);
    if(!Number.isInteger(height) || height<min || height>max) throw new Error('Invalid building height');
    const tops=Number(recipe.fields.topCount),bottoms=Number(recipe.fields.bottomCount);
    return Array.from({length:height},(_,z)=>{
      const prefix=z>=height-tops?`top/${height-z-1}/`:z<bottoms?`bottom/${z}/`:'middle/';
      const prefixes=[prefix];
      if(recipe.fields.overlay&&z===bottoms-1){
        if(prefix.startsWith('top/'))prefixes.unshift(`bottom/${z}/`);
        else prefixes.push('middle/');
      }
      return prefixes.flatMap(p=>recipe.frames.filter(f=>f.key.startsWith(p)).map(f=>({...f,cell:[f.cell[0],f.cell[1],z] as Vec3})));
    }).flat();
}
export function creekArtConnection(mask:number):number {
  if(mask===2||mask===8)return 10;
  if(mask===1||mask===4)return 5;
  return mask;
}
export function instantiate(recipe:Recipe, entityId:string, position:Vec3, options:RecipeOptions={}):Layer[] {
  let frames=recipe.frames;
  if(recipe.handler==='variable-height')frames=variableFrames(recipe,options.height??Number(recipe.fields.minHeight));
  if(['train-car','reverse-train-car'].includes(recipe.handler)) {
    frames=frames.filter(f=>options.slope===undefined ? f.selector.angle===(options.angle??0) : f.selector.slope===options.slope);
  }
  const defaults:Record<string,Record<string,number|boolean>>={
    road:{connections:1},fence:{direction:0},forest:{pattern:0},creek:{connections:0},rice:{x:0,y:0},
    vinyl:{index:1},signal:{direction:0},'electric-pole':{axis:0},'road-accessory':{axis:0},
    'half-voxel':{direction:0,side:0,color:0},'special-rail':{index:0},
  };
  const selectors={...defaults[recipe.handler],...options.selectors};
  if(recipe.handler==='creek')selectors.connections=creekArtConnection(Number(selectors.connections));
  if(Object.keys(selectors).length) frames=frames.filter(f=>Object.entries(selectors).every(([k,v])=>f.selector[k]===v || (recipe.handler==='forest' && f.key==='ground')));
  return frames.filter(f=>f.status!=='invisible').map(frame=>({entityId,recipeId:recipe.id,frame,
    position:[position[0]+frame.cell[0],position[1]+frame.cell[1],position[2]+frame.cell[2]]}));
}
export function composeTrain(catalog:RenderCatalog,id:string,length:number):string[] {
  if(!Number.isSafeInteger(length) || length<1 || length>1024) throw new Error('Invalid train length');
  const recipe=catalog.renderRecipes.find(r=>r.id===id);
  if(recipe?.handler!=='train-composition') throw new Error('Unknown train composition');
  const comp=recipe.fields.composition as Record<string,string>, cars=Array<string>(length).fill(comp.body);
  if(comp.head) cars[0]=comp.head;
  if(comp.tail) cars[length-1]=comp.tail; // Source tail wins for length one.
  return cars;
}
export function traversal(layers:readonly Layer[], heightCut=Infinity):Layer[] {
  return layers.filter(l=>l.position[2]<=heightCut).sort((a,b)=>{
    const [x,y,z]=a.position,[xx,yy,zz]=b.position;
    return (y-x)-(yy-xx) || ((x+y)>>1)-((xx+yy)>>1) || z-zz || (a.frame.stage??20)-(b.frame.stage??20);
  });
}
export interface View { x:number; y:number; zoom:number; heightCut?:number }
function placement(layer:Layer,view:View) {
  const [x,y,z]=layer.position, anchor=layer.frame.anchor!;
  return {x:view.x+(16*(x+y)-anchor[0])*view.zoom,y:view.y+(8*(y-x)-16*z-anchor[1])*view.zoom};
}
/** Native RGB888 bltAlpha: halve channels separately before adding. */
export function halfBlend(source:readonly number[],destination:readonly number[]):number[] {
  return source[3]===0 ? [...destination] : [0,1,2].map(i=>(source[i]>>1)+(destination[i]>>1)).concat(destination[3]);
}
export type DrawEffect = {kind:'normal'} | {kind:'shape';color:string} | {kind:'alpha'};
/** Splits a physical-pixel coordinate into its whole pixel and a subpixel phase
 * rounded so that float noise from different camera arithmetic agrees. */
export function pixelPhase(p:number):[whole:number,phase:number] {
  const whole=Math.floor(p+1e-7);return [whole,Math.max(0,Math.round((p-whole)*1e7)/1e7)];
}
const imageIds=new WeakMap<object,number>();let nextImageId=0;
/** P10-10 placeholder for art the browser lacks: the outline of the voxel's projected cube with a red X
 * across it. A layer at (x,y,z) projects to 16(x+y), 8(y−x)−16z, and its ground diamond is centred 16,8
 * from there, so the cube spans 32×32 starting 16 px above that point. */
export const placeholderColor='#e00000';
const placeholderOutline:readonly (readonly [number,number])[]=[[16,-16],[32,-8],[32,8],[16,16],[0,8],[0,-8]];
/** The placeholder's extent relative to the layer's projected point. */
export const placeholderBounds={left:0,top:-16,right:32,bottom:16};
function voxelOrigin(l:Layer,view:View) {
  const [x,y,z]=l.position;return {x:view.x+16*(x+y)*view.zoom,y:view.y+(8*(y-x)-16*z)*view.zoom};
}
export class ReadyScene {
  private normalImages=new Map<string,CanvasImageSource>();
  private spriteNames=new Map<string,WeakMap<object,number>>();
  constructor(private catalog:RenderCatalog, readonly layers:readonly Layer[], readonly variant:Variant, private images:Map<string,SpriteImage>,private crops=new RasterCache(),
    /** Recipes whose media failed (P10-10): their layers draw and pick as placeholders. */
    readonly placeholders:ReadonlySet<string>=new Set()) {}
  /** True when the layer's art is missing in this browser and it draws as a placeholder. */
  lacksArt(l:Layer):boolean {return l.frame.status==='invalid-source-crop'||this.placeholders.size>0&&this.placeholders.has(l.recipeId);}
  /** Draws the placeholder for a layer's voxel. With `seen`, an object's voxel is drawn once per pass,
   * however many frames it has there. */
  paintPlaceholder(ctx:CanvasRenderingContext2D,view:View,l:Layer,seen?:Set<string>) {
    if(seen){const key=l.entityId+'|'+l.position.join(',');if(seen.has(key))return;seen.add(key);}
    const o=voxelOrigin(l,view),at=([px,py]:readonly [number,number]):[number,number]=>[o.x+px*view.zoom,o.y+py*view.zoom];
    ctx.save();ctx.strokeStyle=placeholderColor;ctx.lineWidth=Math.max(1,1.5*view.zoom);ctx.lineJoin='round';ctx.lineCap='round';
    ctx.beginPath();placeholderOutline.forEach((p,i)=>i?ctx.lineTo(...at(p)):ctx.moveTo(...at(p)));ctx.closePath();
    ctx.moveTo(...at([0,-8]));ctx.lineTo(...at([32,8]));ctx.moveTo(...at([32,-8]));ctx.lineTo(...at([0,8]));
    ctx.stroke();ctx.restore();
  }
  /** Hit test inside the placeholder's hexagon. */
  private hitsPlaceholder(x:number,y:number,view:View,l:Layer):boolean {
    const o=voxelOrigin(l,view),px=(x-o.x)/view.zoom,py=(y-o.y)/view.zoom;
    return px>=0&&px<=32&&Math.abs(py)<=8+(16-Math.abs(px-16))/2;
  }
  private normalImage(id:string):CanvasImageSource {
    let image=this.normalImages.get(id);
    if(!image){image=this.images.get(id)?.image;if(!image)throw new Error('Scene assets not ready');this.normalImages.set(id,image);}
    return image;
  }
  /** The decoded sheet that holds a layer's sprite. */
  sheet(l:Layer):SpriteImage {
    const sheet=this.images.get(l.frame.surfaceSet!);if(!sheet)throw new Error('Scene assets not ready');
    return sheet;
  }
  /** Names a layer's source pixels. Rasters keyed by it can outlive this scene,
   * so it includes the decoded image's identity, not just its surface set id. */
  spriteName(l:Layer):number {
    // Placed frames are often copies with their own anchor, but share the rectangle.
    const {surfaceSet,rectangle}=l.frame;
    let known=this.spriteNames.get(surfaceSet!);
    if(!known)this.spriteNames.set(surfaceSet!,known=new WeakMap());
    let name=known.get(rectangle!);
    if(name===undefined) {
      const image=this.normalImage(surfaceSet!);
      let id=imageIds.get(image);if(id===undefined){id=++nextImageId;imageIds.set(image,id);}
      known.set(rectangle!,name=rasterName(surfaceSet!+'/'+rectangle!.join(',')+'#'+id));
    }
    return name;
  }
  /** Draws a layer's crop into a raster at a subpixel phase, as paintNormal's
   * pixel-stable path caches it. */
  rasterize(paint:OffscreenCanvasRenderingContext2D,l:Layer,fx:number,fy:number,scale:number) {
    const [sx,sy,w,h]=l.frame.rectangle!;
    paint.imageSmoothingEnabled=false;paint.drawImage(this.normalImage(l.frame.surfaceSet!),sx,sy,w,h,fx,fy,w*scale,h*scale);
  }
  /** `density` is the context's own scale. Reading it for each of thousands of sprites is slow. */
  paintNormal(ctx:CanvasRenderingContext2D,view:View,l:Layer,pixelStable=false,density?:number) {
    if(this.lacksArt(l)){this.paintPlaceholder(ctx,view,l);return;}
    const f=l.frame,[x,y,z]=l.position,[ax,ay]=f.anchor!,[sx,sy,w,h]=f.rectangle!;
    const left=view.x+(16*(x+y)-ax)*view.zoom,top=view.y+(8*(y-x)-16*z-ay)*view.zoom;
    if(pixelStable&&typeof OffscreenCanvas!=='undefined') {
      // Rasterize a crop at its subpixel phase once, then copy physical pixels.
      // This avoids GPU nearest-neighbor tie rounding changing as the same
      // scaled sprite moves across a large canvas, and makes scroll reuse exact.
      const dpr=density??ctx.getTransform().a,scale=view.zoom*dpr,[ix,fx]=pixelPhase(left*dpr),[iy,fy]=pixelPhase(top*dpr);
      const width=Math.ceil(w*scale+fx),height=Math.ceil(h*scale+fy);
      const crop=this.crops.get(rasterKey(this.spriteName(l),scale,fx,fy),width,height,paint=>this.rasterize(paint,l,fx,fy,scale));
      if(crop){ctx.drawImage(crop,ix/dpr,iy/dpr,width/dpr,height/dpr);return;}
    }
    ctx.drawImage(this.normalImage(f.surfaceSet!),sx,sy,w,h,left,top,w*view.zoom,h*view.zoom);
  }
  draw(ctx:CanvasRenderingContext2D,view:View, effect:DrawEffect={kind:'normal'}, ordered=traversal(this.layers,view.heightCut)) {
    if(!Number.isFinite(view.zoom)||view.zoom<=0) throw new Error('Invalid sprite zoom');
    const key=variantKey(this.variant), seen=new Set<string>(); ctx.imageSmoothingEnabled=false;
    for(const l of ordered) {
      if(this.lacksArt(l)){this.paintPlaceholder(ctx,view,l,seen);continue;}
      const f=l.frame; if(!f.masks?.[key]) continue;
      const [sx,sy,w,h]=f.rectangle!,p=placement(l,view), binding=this.catalog.surfaceSets[effect.kind==='normal'?f.surfaceSet!:(f.baseSurfaceSet??f.surfaceSet!)][key];
      const image=this.images.get(effect.kind==='normal'?f.surfaceSet!:(f.baseSurfaceSet??f.surfaceSet!)); if(!image) throw new Error('Scene assets not ready');
      if(effect.kind==='normal') {
        ctx.drawImage(image.image,sx,sy,w,h,p.x,p.y,w*view.zoom,h*view.zoom);
      } else {
        const temporary=new OffscreenCanvas(Math.ceil(w*view.zoom),Math.ceil(h*view.zoom)),paint=temporary.getContext('2d')!;
        paint.imageSmoothingEnabled=false;paint.drawImage(image.image,sx,sy,w,h,0,0,w*view.zoom,h*view.zoom);
        if(effect.kind==='shape') {
          paint.globalCompositeOperation='source-in';paint.fillStyle=effect.color;paint.fillRect(0,0,temporary.width,temporary.height);
          ctx.drawImage(temporary,p.x,p.y);
        } else {
          // Match the integer source blend, including odd channel truncation.
          const x=Math.round(p.x),y=Math.round(p.y),source=paint.getImageData(0,0,temporary.width,temporary.height);
          const destination=ctx.getImageData(x,y,temporary.width,temporary.height);
          for(let i=0;i<source.data.length;i+=4) {
            if(source.data[i+3]===0)continue;
            for(let channel=0;channel<3;channel++)destination.data[i+channel]=(source.data[i+channel]>>1)+(destination.data[i+channel]>>1);
          }
          ctx.putImageData(destination,x,y);
        }
      }
    }
  }
  pick(x:number,y:number,view:View, ordered=traversal(this.layers,view.heightCut)):Layer|undefined {
    const key=variantKey(this.variant);
    for(let i=ordered.length-1;i>=0;i--) {
      const l=ordered[i],f=l.frame;
      if(this.lacksArt(l)){if(this.hitsPlaceholder(x,y,view,l))return l;continue;}
      const mask=f.masks?.[key]; if(!mask) continue;
      const p=placement(l,view),ix=Math.floor((x-p.x)/view.zoom),iy=Math.floor((y-p.y)/view.zoom);
      if(ix>=0 && iy>=0 && this.catalog.masks[mask][iy]?.[ix]==='1') return l;
    }
  }
}
