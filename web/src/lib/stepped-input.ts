// STRETCH-STEPPED-INPUT: steps that grow with the amount, after NeoFT's
// NonLinearUpDownControl (2007). `stepAmount` is its FirstDigitStep (1,000 -> 2,000,
// 10,000 -> 20,000) and `leapAmount` its GeometricStep by ten. Differences from the source:
// - FirstDigitStep.UpButton adds `Increment - mod`, so 1,500 steps to 1,001; here an
//   uneven amount goes up to the next even one (2,000), as its other two styles do.
// - The source takes the logarithm of 0 and casts to Int32; money is Int64 and starts at 0.
//   Amounts below `floor` step straight between 0 and `floor`.
// - Stepping up never lowers an amount typed above the maximum: the review clamps it
//   with the source message, as before.
export type StepDirection=1|-1;
export interface StepRange {floor:bigint;max:bigint}

// The largest power of ten not above v (v > 0).
const magnitude=(v:bigint)=>10n**BigInt(v.toString().length-1);
const bounded=(value:bigint,next:bigint,direction:StepDirection,{max}:StepRange)=>
 direction===1?(value>=max?value:next>max?max:next):next;

export function stepAmount(value:bigint,direction:StepDirection,range:StepRange):bigint {
 const {floor}=range;
 if(direction===1){
  const unit=value<floor?floor:magnitude(value);
  return bounded(value,value-value%unit+unit,direction,range);
 }
 if(value<=floor)return 0n;
 const unit=magnitude(value),rest=value%unit;
 // An exact power of ten steps down by the smaller unit: 1,000 -> 900.
 const next=rest?value-rest:value===unit?value-unit/10n:value-unit;
 return next<floor?floor:next;
}

export function leapAmount(value:bigint,direction:StepDirection,range:StepRange):bigint {
 const {floor}=range;
 if(direction===1)return bounded(value,value<floor?floor:magnitude(value)*10n,direction,range);
 if(value<=floor)return 0n;
 const unit=magnitude(value),next=value===unit?unit/10n:unit;
 return next<floor?floor:next;
}
