import type { View } from './content-recipes.ts';
import type { Point } from './map-geometry.ts';
import type { TerrainOperation, TerrainScene } from './terrain-renderer.ts';
import type { RailwayPickPolicy } from './railway-renderer.ts';
import {TerrainOperationIndex} from './terrain-operation-index.ts';

// Physical-pixel scales keep sprite phases reusable even with fractional DPR or
// a reduced backing resolution on large windows.
const scales=[.125,.1875,.25,.375,.5,.75,1,1.5,2,3,4,6,8,12,16];
const maximumPixels=16_777_216;
// Half a viewport on each horizontal side, a full viewport above and below.
// Refresh after using half of the margin in either direction.
const overscanX=.5,overscanY=1;
// Zoom-out reveals new terrain before paying for the full panning buffer.
const revealOverscan=.125;
export function terrainRasterZoom(zoom:number):number {
  return scales.reduce((best,scale)=>Math.abs(Math.log(scale/zoom))<Math.abs(Math.log(best/zoom))?scale:best);
}
type Raster={image:OffscreenCanvas;scene:TerrainScene;view:View;cameraZoom:number;width:number;height:number;operations:readonly TerrainOperation[];index:TerrainOperationIndex;drawn:number;ranges:number;lastRange?:Bounds};
type Region={view:View;width:number;height:number};
type Bounds={left:number;top:number;right:number;bottom:number};
type Work=Region&{key:string;publication:number;scene:TerrainScene;image:OffscreenCanvas;steps:Generator<void,Raster>};

/**
 * GlobalOptions.drawBoundingBox (P9-06, P9-D009): QuarterViewDrawer.draw outlines each redrawn region,
 * rectClient.Inflate(-1,-1) then drawBox, in the retained offscreen buffer, so outlines stay until that
 * area is drawn again. Corrected: drawBox is GDI Rectangle on a fresh DC, whose default WHITE_BRUSH also
 * fills the region white and hides the map it just drew (P9-06-F001); the port strokes the 1 px black
 * outline (the default BLACK_PEN) only. GDI excludes the right and bottom edges.
 */
export function outlineDrawRange(paint:Pick<CanvasRenderingContext2D,'save'|'restore'|'setTransform'|'strokeRect'|'lineWidth'|'strokeStyle'>,r:Bounds) {
  const left=r.left+1,top=r.top+1,right=r.right-1,bottom=r.bottom-1;
  if(right-left<1||bottom-top<1)return false;
  paint.save();paint.setTransform(1,0,0,1,0,0);paint.lineWidth=1;paint.strokeStyle='#000000';
  paint.strokeRect(left+.5,top+.5,right-left-1,bottom-top-1);paint.restore();
  return true;
}

const envelope=(a:Bounds,b:Bounds):Bounds=>({left:Math.min(a.left,b.left),top:Math.min(a.top,b.top),right:Math.max(a.right,b.right),bottom:Math.max(a.bottom,b.bottom)});
// Regions this close are cheaper to repaint together than to query and clip twice.
const damageGap=8;
// A dense construction update can fit the area budget but require thousands
// of clips to rasterize changed ground. Defer that work to the sliced reveal.
const maximumPatchMasks=6144;
/** Merges overlapping or nearly adjacent raster rectangles until all are disjoint.
 * Distant damage stays separate, so its repaint cost follows the changed area. */
export function mergeDamage(regions:readonly Bounds[]):Bounds[] {
  const merged=[...regions];
  for(let again=true;again;) {
    again=false;
    for(let i=0;i<merged.length;i++)for(let j=i+1;j<merged.length;) {
      const a=merged[i],b=merged[j];
      if(a.left<=b.right+damageGap&&b.left<=a.right+damageGap&&a.top<=b.bottom+damageGap&&b.top<=a.bottom+damageGap) {
        // A grown rectangle may now reach one already passed: scan again.
        merged[i]=envelope(a,b);merged.splice(j,1);j=i+1;again=true;
      }else j++;
    }
  }
  return merged;
}

function covers(region:Region,view:View,width:number,height:number,insetX=0,insetY=0) {
  const scale=region.view.zoom/view.zoom;
  const left=region.view.x-view.x*scale,top=region.view.y-view.y*scale;
  const xInset=width*scale*insetX,yInset=height*scale*insetY;
  return left>=xInset&&top>=yInset&&left+width*scale<=region.width-xInset&&top+height*scale<=region.height-yInset;
}

function visible(b:Bounds,v:View,width:number,height:number) {
  return v.x+b.right*v.zoom>=0&&v.y+b.bottom*v.zoom>=0&&v.x+b.left*v.zoom<=width&&v.y+b.top*v.zoom<=height;
}

/** Bounded, overscanned viewport images. Camera motion presents the last completed image
 * immediately; replacement work yields between ordered build/paint batches.
 * Only a complete image and its matching pick operations are published. */
export class TerrainViewport {
  private raster?:Raster;
  private spare?:OffscreenCanvas;
  private work?:Work;
  // Order publications locally: sprite and height-cut changes can share a world revision.
  private publication=0;
  private displayed=0;
  private revealUpdate=false;
  private completedKey='';
  private updateKind='full';
  private drawRanges=false;
  constructor(private scene:TerrainScene) {}

  /** Toggling repaints the whole buffer, so outlines appear or disappear at once. */
  setDrawRanges(on:boolean) {
    if(this.drawRanges===on)return;
    this.drawRanges=on;this.completedKey='';
  }

  setScene(scene:TerrainScene) {
    const old=this.raster,columns=old&&scene.changedColumns(old.scene);
    // A large compatible diff can be too expensive to patch, but cancelling its
    // rebuild on each publication would prevent any new pixels reaching the screen.
    if(this.work) {
      const pending=this.work.scene===old?.scene?columns:scene.changedColumns(this.work.scene);
      if(!pending){this.spare=this.work.image;this.work=undefined;}
    }
    this.scene=scene;this.publication++;
    const patched=old&&columns&&this.patch(old,scene,columns);
    this.updateKind=patched?'local':'full';
    this.revealUpdate=!!columns&&!patched;
    if(patched) {
      this.raster=patched;this.displayed=this.publication;
      scene.retainViewportOperations(patched.operations);
    }
  }

  private patch(old:Raster,scene:TerrainScene,columns:readonly number[]):Raster|undefined {
    if(columns.length>2048)return;
    if(!columns.length){old.index.replace(scene,new Map());return {...old,scene};}
    const changed=new Map<number,readonly TerrainOperation[]>();let drawn=old.drawn;
    const v=old.view;
    // Each changed column damages its own raster rectangle: old AND new bounds,
    // so lowered/removed art is cleared. Unioning every column into a single box
    // made distant changes (several trains or construction sites) repaint most
    // of the viewport, or abandon the patch for a full rebuild.
    const regions:Bounds[]=[];
    let masks=0;
    for(const i of columns){
      let left=Infinity,top=Infinity,right=-Infinity,bottom=-Infinity;
      const damage=(b:Bounds)=>{
        left=Math.min(left,b.left);top=Math.min(top,b.top);right=Math.max(right,b.right);bottom=Math.max(bottom,b.bottom);
      };
      for(const op of old.index.column(i)){
        const b=old.scene.boundsFor(op);
        if(visible(b,v,old.width,old.height)){damage(b);drawn--;}
      }
      let columnMasks=0;
      const ops=scene.columnOperations(i).filter(op=>{
        const b=scene.boundsFor(op);
        if(!visible(b,v,old.width,old.height))return op.target.kind==='train';
        columnMasks+=op.terrainMasks?.length??0;
        damage(b);drawn++;return true;
      });
      if(columnMasks&&!scene.sameMaskedGround(i,old.scene)){
        masks+=columnMasks;
        if(masks>maximumPatchMasks)return;
      }
      changed.set(i,ops);
      if(left===Infinity)continue;
      const clip={left:Math.max(0,Math.floor(v.x+left*v.zoom)-2),top:Math.max(0,Math.floor(v.y+top*v.zoom)-2),
        right:Math.min(old.width,Math.ceil(v.x+right*v.zoom)+2),bottom:Math.min(old.height,Math.ceil(v.y+bottom*v.zoom)+2)};
      if(clip.right>clip.left&&clip.bottom>clip.top)regions.push(clip);
    }
    const clips=mergeDamage(regions);
    if(clips.reduce((n,c)=>n+(c.right-c.left)*(c.bottom-c.top),0)>old.width*old.height/3)return;
    // Past all budget checks, patch pixels and index together synchronously.
    old.index.replace(scene,changed);
    const patched={...old,scene,operations:old.index.operations,drawn};
    if(!clips.length)return patched;
    const paint=old.image.getContext('2d')!;paint.setTransform(1,0,0,1,0,0);paint.imageSmoothingEnabled=false;
    // Merged regions are disjoint, so each pixel is cleared and replayed once.
    // Repaint all overlapping layers, including unchanged forests/cliffs, in source order.
    for(const clip of clips) {
      paint.save();paint.beginPath();paint.rect(clip.left,clip.top,clip.right-clip.left,clip.bottom-clip.top);paint.clip();
      paint.fillStyle=scene.backgroundColor;paint.fillRect(clip.left,clip.top,clip.right-clip.left,clip.bottom-clip.top);
      const operations=old.index.query({left:(clip.left-v.x)/v.zoom,top:(clip.top-v.y)/v.zoom,right:(clip.right-v.x)/v.zoom,bottom:(clip.bottom-v.y)/v.zoom});
      scene.paintOperations(paint as unknown as CanvasRenderingContext2D,v,old.width,old.height,operations,[clip]);paint.restore();
    }
    if(this.drawRanges) {
      // Outline after every region is painted, so a neighbor's repaint cannot cover it.
      // The reported range is the envelope of this publication's outlined regions.
      const outlined=clips.filter(clip=>outlineDrawRange(paint as unknown as CanvasRenderingContext2D,clip));
      if(outlined.length){patched.ranges+=outlined.length;patched.lastRange=outlined.reduce(envelope);}
    }
    return patched;
  }

  private complete(work:Work,candidate:Raster) {
    const front=this.raster;
    let publication=work.publication;
    if(publication!==this.publication) {
      const columns=this.scene.changedColumns(candidate.scene);
      const latest=columns&&this.patch(candidate,this.scene,columns);
      if(latest) {
        candidate=latest;publication=this.publication;
      }else if(front&&publication<this.displayed) {
        // A local patch advanced the front during a camera rebuild. Salvage
        // its new coverage only if we can at least match the displayed scene.
        const diff=front.scene!==this.scene&&front.scene.changedColumns(candidate.scene);
        const current=diff&&this.patch(candidate,front.scene,diff);
        if(!current){this.spare=candidate.image;return;}
        candidate=current;publication=this.displayed;
      }
    }
    this.spare=front?.image;this.raster=candidate;this.displayed=publication;
    this.completedKey=work.key;this.revealUpdate=publication!==this.publication;
    candidate.scene.retainViewportOperations(candidate.operations);
  }

  private *render(scene:TerrainScene,image:OffscreenCanvas,view:View,width:number,height:number,dpr:number,cameraZoom:number):Generator<void,Raster> {
    const paint=image.getContext('2d')!;
    paint.setTransform(dpr,0,0,dpr,0,0);paint.imageSmoothingEnabled=false;
    paint.fillStyle=scene.backgroundColor;paint.fillRect(0,0,width,height);
    yield;
    const operations:TerrainOperation[]=[];
    // A complete scene yields the entire map in one batch. Only index the
    // raster's contents, plus car sources that may interpolate into the view.
    for(const batch of scene.viewportOperations(view,width,height)) {
      for(let i=0;i<batch.length;i++) {
        const op=batch[i];
        if(op.target.kind==='train'||visible(scene.boundsFor(op),view,width,height))operations.push(op);
        if(i%512===511)yield;
      }
      yield;
    }
    let drawn=0;
    for(let i=0;i<operations.length;i+=64) {
      drawn+=scene.paintOperations(paint as unknown as CanvasRenderingContext2D,view,width,height,operations.slice(i,i+64));
      yield;
    }
    const whole={left:0,top:0,right:width,bottom:height},ranges=this.drawRanges&&outlineDrawRange(paint as unknown as CanvasRenderingContext2D,whole)?1:0;
    return {image,scene,view,cameraZoom,width,height,operations,index:new TerrainOperationIndex(scene,operations),drawn,ranges,lastRange:ranges?whole:undefined};
  }
  draw(ctx:CanvasRenderingContext2D,view:View,width:number,height:number,dpr:number) {
    // The nearest-scale ratio squared is at most 1.5. Reserve that headroom
    // once per window so effective sprite scale stays fixed throughout a gesture.
    const paddedWidth=width*(1+2*overscanX),paddedHeight=height*(1+2*overscanY);
    const density=Math.min(dpr,Math.sqrt(maximumPixels/(paddedWidth*paddedHeight*1.5)));
    let zoom=terrainRasterZoom(view.zoom*density);
    while(paddedWidth*paddedHeight*(zoom/view.zoom)**2>maximumPixels)zoom/=2;
    const ratio=zoom/view.zoom;
    // Translation is handled by coverage, so small pans keep the same work.
    const key=JSON.stringify([view.zoom,width,height,dpr,zoom]);
    const outdated=this.displayed!==this.publication;
    // A background refill of the same or an older scene can delay fresh
    // visible pixels. Keep work that advances the front or restores coverage.
    const obsolete=this.work&&outdated&&this.work.publication<=this.displayed&&this.raster&&
      key===this.completedKey&&covers(this.raster,view,width,height);
    if(!outdated&&key===this.completedKey&&this.raster&&covers(this.raster,view,width,height,overscanX/2,overscanY/2)) {
      // Returning to the safe interior cancels an obsolete edge refresh too.
      if(this.work){this.spare=this.work.image;this.work=undefined;}
    }else if(!this.work||obsolete||key!==this.work.key||!covers(this.work,view,width,height)) {
      // Reveal newly exposed terrain before filling the much larger panning
      // buffer. This matters for cold views and long pans as well as zoom-out.
      const reveal=this.revealUpdate||!this.raster||view.zoom!==this.raster.cameraZoom||!covers(this.raster,view,width,height);
      const renderWidth=reveal?width*(1+2*revealOverscan):paddedWidth;
      const renderHeight=reveal?height*(1+2*revealOverscan):paddedHeight;
      const pixelWidth=Math.max(1,Math.floor(renderWidth*ratio)),pixelHeight=Math.max(1,Math.floor(renderHeight*ratio));
      const target={x:view.x*ratio+(pixelWidth-width*ratio)/2,y:view.y*ratio+(pixelHeight-height*ratio)/2,zoom};
      const image=this.work?.image??this.spare??new OffscreenCanvas(pixelWidth,pixelHeight);
      this.spare=undefined;
      if(image.width!==pixelWidth)image.width=pixelWidth;
      if(image.height!==pixelHeight)image.height=pixelHeight;
      this.work={key,publication:this.publication,scene:this.scene,image,view:target,width:pixelWidth,height:pixelHeight,steps:this.render(this.scene,image,target,pixelWidth,pixelHeight,1,view.zoom)};
      // Give the camera's first frame to the cached image before doing refinement.
    }else if(this.work) {
      // Leave half a 60 Hz frame for presentation and incoming publications.
      const deadline=performance.now()+8;
      do {
        const step=this.work.steps.next();
        if(step.done) {
          this.complete(this.work,step.value);this.work=undefined;
          break;
        }
      }while(performance.now()<deadline);
    }
    const raster=this.raster;
    if(raster) {
      const scale=view.zoom/raster.view.zoom;
      ctx.imageSmoothingEnabled=false;
      ctx.drawImage(raster.image,view.x-raster.view.x*scale,view.y-raster.view.y*scale,raster.width*scale,raster.height*scale);
    }
    // A completed reveal still needs frames to expand into the panning buffer.
    const needsBuffer=raster&&!covers(raster,view,width,height,overscanX/2,overscanY/2);
    const settled=!!raster&&this.completedKey===key&&this.displayed===this.publication&&covers(raster,view,width,height);
    // The last outlined range in canvas CSS pixels, for diagnostics and tests.
    const range=raster?.lastRange,scale=raster?view.zoom/raster.view.zoom:1,ox=raster?view.x-raster.view.x*scale:0,oy=raster?view.y-raster.view.y*scale:0;
    const drawRange=range&&{left:ox+range.left*scale,top:oy+range.top*scale,right:ox+range.right*scale,bottom:oy+range.bottom*scale,scale};
    return {ready:!!raster,settled,pending:!!this.work||!!needsBuffer||!settled,drawn:raster?.drawn??0,renderZoom:(raster?.view.zoom??zoom)/dpr,updateKind:this.updateKind,drawRanges:raster?.ranges??0,drawRange};
  }
  get presentation() {return this.raster?{scene:this.raster.scene,operations:this.raster.operations,index:this.raster.index,view:this.raster.view,width:this.raster.width,height:this.raster.height}:undefined;}
  pick(p:Point,view:View) {
    const raster=this.raster;if(!raster)return;
    const scale=view.zoom/raster.view.zoom,x=(p.x-view.x)/scale+raster.view.x,y=(p.y-view.y)/scale+raster.view.y;
    // Newly exposed background has no visible terrain yet. Do not pick an
    // offscreen overhang retained in the old image's operation array.
    if(x<0||y<0||x>=raster.width||y>=raster.height)return;
    return raster.scene.pickOperations(p,view,raster.operations);
  }
  pickLocation(p:Point,view:View,policy:RailwayPickPolicy) {
    const raster=this.raster;if(!raster)return;
    const scale=view.zoom/raster.view.zoom,x=(p.x-view.x)/scale+raster.view.x,y=(p.y-view.y)/scale+raster.view.y;
    if(x<0||y<0||x>=raster.width||y>=raster.height)return;
    return raster.scene.pickLocation(p,view,policy);
  }
}
