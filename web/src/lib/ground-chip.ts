// Flat ground as ExAV's EmptyChip.bmp and EmptyChip_n.bmp show it, drawn without a bitmap.
import type {Point} from './map-geometry.ts';
export type GroundKind='spring'|'winter'|'water'|'surface'|'underground';
/** A pattern of holes at a map position: '1' keeps what is already drawn there. */
export type TerrainMask={left:number;top:number;rows:readonly string[];key:string};
export type ChipShape={points:Point[];color:string;terrainMasks:readonly TerrainMask[]};
/** The top face of a voxel, relative to its projected corner. */
export const diamond:readonly Point[]=[{x:16,y:0},{x:32,y:8},{x:16,y:16},{x:0,y:8}];
// Neighboring chips meet pixel by pixel. The fill reaches past the chip and the mask cuts it
// back, so no antialiased rim shines through to the background or tints a neighbor's road.
const reach:readonly Point[]=[{x:16,y:-2},{x:36,y:8},{x:16,y:19},{x:-4,y:8}];
/** Holes around the chip's 15 rows, each shortened by `inset` pixels at both ends. */
const around=(inset:number)=>Array.from({length:23},(_,i)=>{
  const start=2*Math.abs(i-3-8)+inset,width=Math.max(0,32-2*start);
  return width?'1'.repeat(5+start)+'0'.repeat(width)+'1'.repeat(5+start):'1'.repeat(42);
});
const face=around(0),inside=around(1);
// Fill and outline by day and night. The surface chips have no outline: the map draws its grid over them.
const colors:Record<GroundKind,readonly [day:readonly [string,string?],night:readonly [string,string?]]>={
  spring:[['#dbc383'],['#373121']],
  winter:[['#ffffff'],['#404040']],
  water:[['#606a91','#000080'],['#181b24','#000000']],
  surface:[['#0072bc'],['#001c2f']],
  underground:[['#878fa3','#808080'],['#222429','#404040']],
};
const solid=Array.from({length:16},(_,y)=>face[y+3].slice(5,37).replace(/[01]/g,c=>c==='1'?'0':'1'));
/** The pixels a chip fills, which a neighbor's grid lines leave alone. */
export const chipPixels=(q:Point):TerrainMask=>({left:q.x,top:q.y,rows:solid,key:'chip-pixels'});
/** The shapes of one chip whose voxel projects to `q`, in drawing order. */
export function groundChip(kind:GroundKind,night:boolean,q:Point,protect:readonly TerrainMask[]=[]):ChipShape[] {
  const [fill,outline]=colors[kind][night?1:0];
  const shape=(color:string,rows:readonly string[],key:string):ChipShape=>({points:reach.map(p=>({x:q.x+p.x,y:q.y+p.y})),color,
    terrainMasks:[{left:q.x-5,top:q.y-3,rows,key},...protect]});
  return outline?[shape(outline,face,'chip'),shape(fill,inside,'chip-inside')]:[shape(fill,face,'chip')];
}
