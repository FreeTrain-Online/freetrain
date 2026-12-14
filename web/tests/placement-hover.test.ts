import assert from 'node:assert/strict';
import {createPlacementHover,placementKey,type PlacementHoverHost} from '../src/lib/placement-hover.ts';
import type {Position} from '../src/generated/contracts.ts';

function host(placing=true){
  const log:string[]=[];
  const state={key:'',ready:false,placing};
  const h:PlacementHoverHost={
    placing:()=>state.placing,key:()=>state.key,
    clear:()=>{state.key='';state.ready=false;log.push('clear');},
    quote:(p,key,place)=>{state.key=key;state.ready=false;log.push(`${place?'place':'quote'} ${placementKey(p)}`);},
    ready:()=>state.ready,commit:()=>log.push('commit'),
  };
  return {h,log,state};
}
const at=(x:number,y:number,z=2):Position=>({x,y,z});

Deno.test('hover quotes each new voxel once and clears on leave', () => {
  const {h,log}=host(),hover=createPlacementHover(h);
  hover.hover(at(1,2));hover.hover(at(1,2));hover.hover(at(3,2));hover.hover();
  assert.deepEqual(log,['quote 1,2,2','quote 3,2,2','clear']);
});

Deno.test('click builds a ready legal hover quote, otherwise quotes and builds', () => {
  const {h,log,state}=host(),hover=createPlacementHover(h);
  hover.hover(at(1,2));state.ready=true;assert.equal(hover.place(at(1,2)),true);
  assert.equal(hover.place(at(4,4)),true);
  assert.deepEqual(log,['quote 1,2,2','commit','place 4,4,2']);
});

Deno.test('leaving keeps a typed or tapped quote and resume re-shows the ghost', () => {
  const {h,log,state}=host(),hover=createPlacementHover(h);
  hover.hover(at(1,2));state.key='';hover.hover();
  assert.deepEqual(log,['quote 1,2,2']);
  hover.resume();assert.deepEqual(log,['quote 1,2,2']);
  hover.place(at(5,5));state.key='';hover.resume();
  assert.deepEqual(log,['quote 1,2,2','place 5,5,2','quote 5,5,2']);
});

Deno.test('nothing is quoted or built while not placing', () => {
  const {h,log}=host(false),hover=createPlacementHover(h);
  hover.hover(at(1,2));assert.equal(hover.place(at(1,2)),false);hover.resume();
  assert.deepEqual(log,[]);
});

Deno.test('a two-point task picks its anchor, then quotes the aligned end under its own key', () => {
  const {h,log,state}=host(false);
  let anchor:Position|undefined;
  const aligned=(p:Position)=>Math.abs(p.x-anchor!.x)>=Math.abs(p.y-anchor!.y)?{...p,y:anchor!.y}:{...p,x:anchor!.x};
  const hover=createPlacementHover(h,p=>anchor?placementKey(aligned(p)):placementKey(p));
  hover.hover(at(1,1));
  // Not placing yet: the caller picks the anchor as for touch.
  assert.equal(hover.place(at(1,1)),false);anchor=at(1,1);state.placing=true;
  hover.hover(at(5,2));hover.hover(at(5,1));hover.hover(at(5,3));
  assert.deepEqual(log,['quote 5,2,2']);
  hover.hover();assert.deepEqual(log.at(-1),'clear');
});
