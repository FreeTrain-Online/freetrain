import {offset} from './map-geometry.ts';

type Point={x:number;y:number};
/** Direction.drawArrow: ExAV's Arrows.bmp holds one white arrow for each heading, lying flat on the
 * ground plane. This is the same shape as an outline, so that it stays sharp at every zoom: points in
 * map pixels from the middle of a voxel, tip first. */
export function directionArrow(heading:number):Point[] {
  const f=offset(heading),length=Math.hypot(f.x,f.y),forward={x:f.x/length,y:f.y/length},side={x:-forward.y,y:forward.x};
  return ([[.65,0],[.2,.45],[.2,.16],[-.5,.16],[-.5,-.16],[.2,-.16],[.2,-.45]] as const).map(([along,across])=>{
    const x=forward.x*along+side.x*across,y=forward.y*along+side.y*across;
    return {x:16*(x+y),y:8*(y-x)};
  });
}
/** TrainPlacementController.drawAfter draws the arrow 12 pixels above the middle of the head car's voxel;
 * TATModalController.drawVoxel 2 pixels above a junction's, dark where the junction has rules. */
export function drawDirectionArrow(ctx:CanvasRenderingContext2D,heading:number,x:number,y:number,zoom:number,{lift=12,dark=false}:{lift?:number;dark?:boolean}={}):void {
  drawArrow(ctx,directionArrow(heading).map(p=>({x:x+p.x*zoom,y:y+(p.y-lift)*zoom})),zoom,dark);
}
/** An upright arrow standing on its tip. */
export function drawDownArrow(ctx:CanvasRenderingContext2D,x:number,y:number,zoom:number):void {
  drawArrow(ctx,[[0,0],[-8,-6],[-3,-6],[-3,-13],[3,-13],[3,-6],[8,-6]].map(([dx,dy])=>({x:x+dx*zoom,y:y+dy*zoom})),zoom,false);
}
function drawArrow(ctx:CanvasRenderingContext2D,points:readonly Point[],zoom:number,dark:boolean):void {
  ctx.save();ctx.beginPath();
  for(const p of points)ctx.lineTo(p.x,p.y);
  ctx.closePath();ctx.lineJoin='round';
  // The source shades two sides in black; an outline keeps the arrow visible on snow and pale trains.
  ctx.strokeStyle=dark?'#ffffff':'#000000';ctx.lineWidth=2*zoom;ctx.stroke();ctx.fillStyle=dark?'#303030':'#ffffff';ctx.fill();ctx.restore();
}
