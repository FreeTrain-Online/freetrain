import assert from 'node:assert/strict';
import {diagramTarget,junctionArrows,junctionHeading,junctionVoxels} from '../src/lib/diagram-map.ts';
import {fleetRailPorts} from '../src/lib/fleet-state.ts';
import {signalTypes} from '../src/lib/building-catalog.ts';
import type {ReadState} from '../src/lib/session-client.ts';

const at=(x:number)=>({x,y:0,z:1});
const rail=(x:number,pattern:number,contributionId='rail')=>({position:at(x),traffic:{rail:{pattern,definition:{contributionId}}}});
const read={mixed:{
  voxels:[rail(1,12),rail(2,0),rail(3,0,signalTypes[0].id),rail(4,0),rail(5,0)],
  stationGraph:{buildings:[{id:'9',name:'Central',location:at(50)}],
    platforms:[{id:'7',hostId:'8',yards:[{location:at(4)}]},{id:'8',hostId:'9',yards:[]},{id:'6',hostId:null,yards:[{location:at(5)}]}]},
}} as unknown as ReadState;
const picked=(value:unknown)=>value as Parameters<typeof diagramTarget>[1];

Deno.test('a map click finds the junction, signal or station whose settings it opens',()=>{
  const junction={kind:'junction',object:'junction',location:at(1)},station={kind:'harbor',object:'station',name:'Central',location:at(50)};
  assert.deepEqual(diagramTarget(read,picked({kind:'railway',component:'rail',id:'1',position:at(1)}),undefined),junction);
  // Under a train, or behind a building.
  assert.deepEqual(diagramTarget(read,picked({kind:'train',id:'1',position:at(2)}),at(1)),junction);
  assert.deepEqual(diagramTarget(read,undefined,at(3)),{kind:'harbor',object:'signal',location:at(3)});
  // Every platform of a station, through the platform that connects it, stands for the station building.
  assert.deepEqual(diagramTarget(read,picked({kind:'station',id:'9',position:at(51)}),undefined),station);
  assert.deepEqual(diagramTarget(read,picked({kind:'railway',component:'platform',platformId:'7',id:'1',position:at(4)}),undefined),station);
  assert.deepEqual(diagramTarget(read,undefined,at(4)),station);
  assert.equal(diagramTarget(read,undefined,at(5)),'disconnected');
  assert.equal(diagramTarget(read,undefined,at(2)),undefined);assert.equal(diagramTarget(read,undefined,undefined),undefined);
});
Deno.test('junction arrows follow ExAV straightDirection and curveDirection for all sixteen patterns',()=>{
  for(let pattern=12;pattern<28;pattern++){
    const ports=fleetRailPorts(pattern),straight=junctionHeading(pattern,'straight'),curve=junctionHeading(pattern,'curve');
    assert.ok(ports.includes(straight)&&ports.includes((straight+4)%8),`${pattern}: straight on`);
    assert.ok(ports.includes(curve)&&!ports.includes((curve+4)%8),`${pattern}: curve`);
    assert.ok([1,7].includes((curve-straight+8)%8),`${pattern}: the curve leaves beside the straight route`);
  }
});
Deno.test('junction arrows show the default route and mark rules',()=>{
  const junctions=junctionVoxels(read.mixed!.voxels);assert.equal(junctions.length,1);
  const [straight,curve]=(['straight','curve'] as const).map(route=>junctionHeading(12,route));
  assert.deepEqual(junctionArrows(junctions,{junctions:[]}),[{position:at(1),heading:straight,ruled:false}]);
  assert.deepEqual(junctionArrows(junctions,{junctions:[{location:at(1),defaultRoute:'curve',rules:[{}]}]}),[{position:at(1),heading:curve,ruled:true}]);
});
