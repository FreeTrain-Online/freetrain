import {strict as assert} from 'node:assert';
import {directionArrow} from '../src/lib/direction-arrow.ts';

// ExAV 883cf7d Arrows.bmp, 32×16 per heading from north clockwise: the arrow's tip, measured from the
// middle (16,8) of each picture.
const tips=[[-11,-6],[0,-7],[11,-6],[14,0],[11,5],[0,6],[-11,5],[-14,0]];
Deno.test('the direction arrow points as the source picture does for every heading',()=>{
  for(const [heading,[x,y]] of tips.entries()) {
    const points=directionArrow(heading),tip=points[0];
    assert.ok(Math.abs(tip.x-x)<=2&&Math.abs(tip.y-y)<=2,`heading ${heading}: ${tip.x},${tip.y}`);
    // It fits the source's 32×16 picture and the tip is its furthest point forward.
    for(const p of points)assert.ok(Math.abs(p.x)<=16&&Math.abs(p.y)<=8,`heading ${heading}: ${p.x},${p.y}`);
    const along=(p:{x:number;y:number})=>p.x*tip.x/256+p.y*tip.y/64;
    assert.ok(points.slice(1).every(p=>along(p)<along(tip)));
  }
});
