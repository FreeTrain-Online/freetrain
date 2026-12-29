import assert from 'node:assert/strict';
import {leapAmount,stepAmount,type StepDirection} from '../src/lib/stepped-input.ts';

const range={floor:1_000n,max:9_223_372_036_854_775_807n};
const walk=(from:bigint,direction:StepDirection,count:number,by=stepAmount,r=range)=>{
 const seen:bigint[]=[];let v=from;for(let i=0;i<count;i++)seen.push(v=by(v,direction,r));return seen;
};
Deno.test('STRETCH-STEPPED-INPUT: steps follow the first digit and reverse exactly', () => {
 assert.deepEqual(walk(0n,1,12),[1_000n,2_000n,3_000n,4_000n,5_000n,6_000n,7_000n,8_000n,9_000n,10_000n,20_000n,30_000n]);
 assert.deepEqual(walk(30_000n,-1,12),[20_000n,10_000n,9_000n,8_000n,7_000n,6_000n,5_000n,4_000n,3_000n,2_000n,1_000n,0n]);
 assert.equal(stepAmount(0n,-1,range),0n);
});
Deno.test('STRETCH-STEPPED-INPUT: an uneven amount goes to the nearest even one each way', () => {
 // NeoFT's FirstDigitStep.UpButton gave 1,001 here (Increment - mod).
 assert.equal(stepAmount(1_500n,1,range),2_000n);
 assert.equal(stepAmount(1_500n,-1,range),1_000n);
 assert.equal(stepAmount(9_999n,1,range),10_000n);
 assert.equal(stepAmount(400n,1,range),1_000n);
 assert.equal(stepAmount(400n,-1,range),0n);
});
Deno.test('STRETCH-STEPPED-INPUT: the maximum bounds a step, and up never lowers a typed amount', () => {
 const r={floor:1_000n,max:4_321n};
 assert.equal(stepAmount(4_000n,1,r),4_321n);
 assert.equal(stepAmount(4_321n,1,r),4_321n);
 assert.equal(stepAmount(4_321n,-1,r),4_000n);
 assert.equal(stepAmount(9_000n,1,r),9_000n);
 assert.equal(leapAmount(9_000n,1,r),9_000n);
 assert.equal(stepAmount(0n,1,{floor:1_000n,max:0n}),0n);
 assert.equal(stepAmount(0n,1,{floor:1_000n,max:300n}),300n);
 assert.equal(stepAmount(9_000_000_000_000_000_000n,1,range),range.max);
});
Deno.test('STRETCH-STEPPED-INPUT: Page Up and Page Down go to the next power of ten', () => {
 assert.deepEqual(walk(0n,1,3,leapAmount),[1_000n,10_000n,100_000n]);
 assert.deepEqual(walk(30_000n,-1,3,leapAmount),[10_000n,1_000n,0n]);
 assert.equal(leapAmount(30_000n,1,range),100_000n);
});
