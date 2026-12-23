import {landPropertyArt,landPropertyRecipe} from './land-property-art.ts';
// Stable ExAV PThreeDimStructure.VoxelImpl.draw, Commercial.heightCutColor,
// ConstructionSite.VoxelImpl.draw and QuarterViewDrawer. LGPL-2.1-or-later.
import type {Definition,Position} from '../generated/contracts.ts';
import type {ReadState} from './session-client.ts';
import {WorldSpace,type Point} from './map-geometry.ts';
import { instantiate, missingArtRecipes, variableFrames, variantKey, type Layer, type RecipeOptions, type RenderCatalog, type Variant } from './content-recipes.ts';
import {cityProfile,cityStructure,cityStructureByRecipe} from './city-state.ts';
import {constructionParts} from './construction-renderer.ts';
import {fenceLayer} from './fence-edit.ts';
export type CityTarget = {kind:'building';id:string;position:Position;definition:Definition} | {kind:'terrain';id:string;position:Position;surface:'ground'};
export type FenceTarget={kind:'fence';id:string;hostOwnerId:string;position:Position;side:number};
type FenceOperation={target:FenceTarget;layer:Layer};
export type CityOperation={target:CityTarget;layer:Layer;halfHeight?:number}|{target:CityTarget;points:Point[];color:string};
const key=(p:Position)=>`${p.x},${p.y},${p.z}`;
/** Live reads are deeply frozen and keep unchanged rows, so the same frozen row
 * has the same contents. A mutable fixture row is never trusted by identity. */
function sameFrozenRows(a:unknown,b:unknown):boolean {
  if(!Array.isArray(a)||!Array.isArray(b))return a===b&&(typeof a!=='object'||a===null||Object.isFrozen(a));
  if(a===b&&Object.isFrozen(a))return true;
  return a.length===b.length&&a.every((row,i)=>row===b[i]&&Object.isFrozen(row));
}
export class CityRenderPlan {
  readonly layers:Layer[]=[];
  readonly columnIndices=new Set<number>();
  private columns=new Map<number,{operations:CityOperation[];bases:CityTarget[]}>();
  private fences=new Map<number,FenceOperation[]>();
  private halves=new Set<string>();
  private tops=new Map<string,number>();
  private colors=new Map<string,string>();
  private occupied=new Set<string>();
  private signatures=new Map<number,string>();
  private space:WorldSpace;
  private catalog:RenderCatalog;
  private inputs:readonly unknown[];
  /** The previous plan for the same catalog when every other input is the same
   * value or the same frozen rows. */
  static prepare(read:ReadState,catalog:RenderCatalog,variant:Variant,previous?:CityRenderPlan):CityRenderPlan {
    const inputs=CityRenderPlan.inputs(read,variant);
    return previous&&previous.catalog===catalog&&previous.inputs.every((v,i)=>sameFrozenRows(v,inputs[i]))?previous:new CityRenderPlan(read,catalog,variant);
  }
  private static inputs(read:ReadState,variant:Variant):readonly unknown[] {
    const city=read.mixed?.city;
    // Terrain cells give a construction site its ground level.
    return [variantKey(variant),read.map.width,read.map.height,read.map.levels,city?.structures,city?.ground,city?.properties,city?.fences,read.terrain?.cells];
  }
  constructor(read:ReadState,catalog:RenderCatalog,variant:Variant) {
    this.catalog=catalog;this.inputs=CityRenderPlan.inputs(read,variant);
    catalog=landPropertyArt(catalog);
    const space=this.space=new WorldSpace(read.map.width,read.map.height,read.map.levels),recipes=new Map(catalog.renderRecipes.map(r=>[r.id,r]));
    const placeholderLayer=(id:string,recipeId:string,p:Position):Layer=>({entityId:id,recipeId,frame:{key:'placeholder',cell:[0,0,0],status:'invalid-source-crop',selector:{}},position:[p.x-space.centerX,p.y,p.z]});
    const checked=(id:string,packId?:string)=>{
      const r=recipes.get(id);
      if(!r){
        if(catalog[missingArtRecipes]?.has(id))return undefined;
        throw new Error('City recipe unavailable: '+id);
      }
      const allowDiagnostic=!!packId&&packId!==catalog.packId&&r.status==='source-diagnostic';
      if(!r.frames.length||r.frames.some(f=>f.status!=='invisible'&&!(allowDiagnostic&&f.status==='invalid-source-crop')&&(f.status!=='ready'||!f.masks?.[variantKey(variant)]||!catalog.masks[f.masks[variantKey(variant)]])))throw new Error('City recipe unavailable: '+id);
      return r;
    };
    for(const b of read.mixed?.city?.structures??[]) {
      const d=cityStructure(b.definition);
      if(!d)throw new Error('Unknown city definition');
      if(d.kind==='half'){
        const p=b.location,s=space.storage(p),index=s.v*space.horizontalSize+s.h;
        this.halves.add(b.id);this.occupied.add(key(p));this.columnIndices.add(index);
        const target:CityTarget={kind:'building',id:b.id,position:p,definition:b.definition};
        const column=this.columns.get(index)??{operations:[] as CityOperation[],bases:[] as CityTarget[]};column.bases.push(target);this.columns.set(index,column);
        const add=(recipe:NonNullable<ReturnType<typeof checked>>,halfHeight?:number)=>{
          for(const layer of instantiate(recipe,b.id,[p.x-space.centerX,p.y,p.z])){this.layers.push(layer);column.operations.push({target,layer,halfHeight});}
        };
        add(checked('system:ground/spring')!);
        // Source paints Back before Fore; recipe Side uses Fore=0, Back=1.
        for(const half of [...b.halves].sort((a,b)=>(a.side==='back'?0:1)-(b.side==='back'?0:1))){
          const recipe=checked(half.definition.recipeId,half.definition.packId),height=cityStructureByRecipe(half.definition.recipeId)!.minimumHeight;
          if(!recipe){const layer=placeholderLayer(b.id,half.definition.recipeId,p);this.layers.push(layer);column.operations.push({target,layer,halfHeight:height});continue;}
          const frames=recipe.frames.filter(f=>f.selector.direction===half.direction&&f.selector.side===(half.side==='fore'?0:1)&&f.selector.color===half.color);
          if(recipe.handler!=='half-voxel'||frames.length!==1)throw new Error('Half recipe unavailable');
          add({...recipe,handler:'fixed-3d',frames},height);
        }
        continue;
      }
      const recipe=checked(b.definition.recipeId,b.definition.packId),constructing=b.construction.length>0;
      if(recipe&&recipe.handler!==(d.kind==='variable'?'variable-height':'fixed-3d'))throw new Error('City footprint recipe unavailable: '+b.definition.recipeId);
      const expanded=recipe?(d.kind==='variable'?variableFrames(recipe,b.height):recipe.frames):undefined;
      const construction=new Map(b.construction.map(c=>[key(c.offset),c.cell]));
      this.tops.set(b.id,b.location.z+b.height);this.colors.set(b.id,d.kind==='variable'?'#808080':d.kind==='stadium'?'#3373b3':'#b37333'); // StadiumStructure.hcColor (51,115,179)
      for(let x=0;x<d.sizeX;x++)for(let y=0;y<d.sizeY;y++)for(let z=0;z<b.height;z++) {
        const p={x:b.location.x+x,y:b.location.y+y,z:b.location.z+z},s=space.storage(p),index=s.v*space.horizontalSize+s.h;
        this.occupied.add(key(p));this.columnIndices.add(index);
        const column=this.columns.get(index)??{operations:[],bases:[]};this.columns.set(index,column);
        const target:CityTarget={kind:'building',id:b.id,position:p,definition:b.definition};
        const add=(r:NonNullable<typeof recipe>)=>{for(const layer of instantiate(r,b.id,[p.x-space.centerX,p.y,p.z])){this.layers.push(layer);column.operations.push({target,layer});}};
        if(constructing){
          for(const part of constructionParts(x,y,d.sizeX,d.sizeY,p.z===read.terrain!.cells[index].ground,construction.get(key({x,y,z}))!))add(checked(`system:construction/${part}`)!);
        }else if(!recipe){
          if(z===0)column.bases.push(target);
          const layer=placeholderLayer(b.id,b.definition.recipeId,p);this.layers.push(layer);column.operations.push({target,layer});
        }else{
          const frames=expanded!.filter(f=>f.cell[0]===x&&f.cell[1]===y&&f.cell[2]===z);
          if(!frames.length)throw new Error('City cell unavailable: '+b.definition.recipeId);
          if(z===0)column.bases.push(target);
          add({...recipe,handler:'fixed-3d',frames:frames.map(f=>({...f,cell:[0,0,0]}))});
        }
      }
    }
    for(const ground of read.mixed?.city?.ground??[]){
      const d=cityProfile.ground.find(d=>d.reference.recipeId===ground.definition.recipeId);
      if(!d||!['land-0d','rice','vinyl'].includes(d.handler))continue;
      const p=ground.location,hv=space.storage(p),index=hv.v*space.horizontalSize+hv.h;
      const target:CityTarget={kind:'terrain',id:ground.id,position:p,surface:'ground'};
      // LandVoxel.transparent: QuarterViewDrawer draws the ground chip first, so
      // the land sprite's keyed holes show ground, not the map backdrop.
      this.columnIndices.add(index);
      const column=this.columns.get(index)??{operations:[],bases:[]};this.columns.set(index,column);
      const options:RecipeOptions=d.handler==='rice'?{selectors:{x:Math.floor(ground.variant/3),y:ground.variant%3}}:
        d.handler==='vinyl'?{selectors:{index:ground.variant}}:{};
      const recipe=checked(ground.definition.recipeId,ground.definition.packId);
      if(!recipe){const layer=placeholderLayer(ground.id,ground.definition.recipeId,p);this.layers.push(layer);column.operations.push({target,layer});}
      else for(const layer of instantiate(recipe,ground.id,[p.x-space.centerX,p.y,p.z],options)){this.layers.push(layer);column.operations.push({target,layer});}
    }
    for(const property of read.mixed?.city?.properties??[]){
      const p=property.location,hv=space.storage(p),index=hv.v*space.horizontalSize+hv.h;
      const target:CityTarget={kind:'terrain',id:property.id,position:p,surface:'ground'};
      this.columnIndices.add(index); // LandPropertyVoxel is a transparent LandVoxel too.
      const column=this.columns.get(index)??{operations:[],bases:[]};this.columns.set(index,column);
      for(const layer of instantiate(checked(landPropertyRecipe)!,property.id,[p.x-space.centerX,p.y,p.z])){this.layers.push(layer);column.operations.push({target,layer});}
    }
    for(const fence of read.mixed?.city?.fences??[]){
      const p=fence.location,s=space.storage(p),index=s.v*space.horizontalSize+s.h;
      const id=`${fence.hostOwnerId}/${key(p)}/${fence.side}`;
      const target:FenceTarget={kind:'fence',id,hostOwnerId:fence.hostOwnerId,position:p,side:fence.side};
      const recipe=checked(fence.definition.recipeId,fence.definition.packId);
      const column=this.fences.get(index)??[];
      this.fences.set(index,column);
      if(!recipe){
        const layer=placeholderLayer(id,fence.definition.recipeId,p);
        column.push({target,layer});this.layers.push(layer);this.columnIndices.add(index);
      }else{
        const layer=fenceLayer(recipe,id,p,space.centerX,fence.side);
        if(recipe.handler!=='fence'||!layer)throw new Error('Fence recipe unavailable: '+recipe.id);
        column.push({target,layer});this.layers.push(layer);this.columnIndices.add(index);
      }
    }
    for(const index of this.columnIndices){
      const column=this.columns.get(index),fences=this.fences.get(index);
      fences?.sort((a,b)=>a.target.position.z-b.target.position.z||a.target.side-b.target.side);
      this.signatures.set(index,JSON.stringify([column,column?.bases.map(t=>this.tops.get(t.id)),fences]));
    }
  }
  fenceOperations(index:number,cut:number,water:number,full:boolean):FenceOperation[]{
    return (this.fences.get(index)??[]).filter(({target:{position}})=>position.z<=cut&&(!full||position.z>=water));
  }
  /** Opaque city voxels only; transparent land voxels keep their ground chip. */
  contains(p:Position):boolean{return this.occupied.has(key(p));}
  signature(index:number):string|undefined{return this.signatures.get(index);}
  changedColumns(previous:CityRenderPlan):number[]{return [...new Set([...this.columnIndices,...previous.columnIndices])].filter(i=>this.signature(i)!==previous.signature(i));}
  operations(index:number,cut:number,water:number,full:boolean):CityOperation[]{
    const column=this.columns.get(index);if(!column)return [];
    const halfOps:CityOperation[]=[];
    for(const target of column.bases)if(this.halves.has(target.id)&&target.position.z<=cut&&(!full||target.position.z>=water)){
      if(!full){const q=this.space.project(target.position);halfOps.push({target,points:[{x:16,y:0},{x:32,y:8},{x:16,y:16},{x:0,y:8}].map(p=>({x:q.x+p.x,y:q.y+p.y})),color:'#925e2a'});}
      halfOps.push(...column.operations.filter(op=>op.target.id===target.id&&'layer' in op&&(full||op.halfHeight!==undefined&&op.halfHeight<cut-target.position.z)));
    }

    const normal=(id:string)=>full||cut>=this.tops.get(id)!;
    // Construction ignores heightCutDiff; it draws every traversed voxel.
    const built=new Set(column.bases.map(t=>t.id));
    const result=column.operations.filter(op=>!this.halves.has(op.target.id)&&(!built.has(op.target.id)||normal(op.target.id))&&op.target.position.z<=cut&&(!full||op.target.position.z>=water));
    for(const target of column.bases)if(!this.halves.has(target.id)&&!normal(target.id)&&target.position.z<=cut){
      const q=this.space.project(target.position);
      result.push({target,points:[{x:16,y:0},{x:32,y:8},{x:16,y:16},{x:0,y:8}].map(p=>({x:q.x+p.x,y:q.y+p.y})),color:this.colors.get(target.id)!});
    }
    return [...halfOps,...result].sort((a,b)=>a.target.position.z-b.target.position.z);
  }
}
