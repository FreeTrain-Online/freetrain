/** Values recorded as immutable throughout. Long arrays are recorded here instead of
 * frozen: Safari visits every element each time Object.isFrozen reads a frozen array,
 * and it reads the elements themselves more slowly. */
const recorded=new WeakSet<object>();
export const isRecorded=(value:object):boolean=>recorded.has(value);
/** The caller vouches that every member is immutable already. */
export function recordImmutable<T extends object>(value:T):T {
 recorded.add(value);
 return Array.isArray(value)?value:Object.freeze(value);
}
/** Whether the value never changes. Use this for data from a read, never Object.isFrozen,
 * which does not know the recorded arrays. */
export const isImmutable=(value:unknown):boolean=>Array.isArray(value)&&recorded.has(value)||Object.isFrozen(value);
/** Reuse only equal immutable data. Incoming records are compared recursively,
 * never trusted merely because their revision matches. Inputs are not mutated. */
export function retainUnchanged<T>(before:unknown,after:T):T {
 if(Object.is(before,after))return after;
 if(!before||!after||typeof before!=='object'||typeof after!=='object'||!isImmutable(before)||Array.isArray(before)!==Array.isArray(after))return after;
 if(Array.isArray(before))return retainRows(before,after as unknown[]) as T;
 const a=before as Record<string,unknown>,b=after as Record<string,unknown>;
 const keys=Object.keys(b),old=Object.keys(a);
 if(keys.length!==old.length||keys.some(k=>!Object.hasOwn(a,k)))return after;
 let equal=true,result:Record<string,unknown>|undefined;
 for(const key of keys){
  const child=retainUnchanged(a[key],b[key]);
  if(!Object.is(child,a[key]))equal=false;
  if(!Object.is(child,b[key])){
   result??={...b};
   result[key]=child;
  }
 }
 return equal?before as T:(result as T|undefined)??after;
}
// Most rows of a successor are the predecessor's own, so compare them in place.
function retainRows(before:readonly unknown[],after:unknown[]):readonly unknown[] {
 if(before.length!==after.length)return after;
 let equal=true,result:unknown[]|undefined;
 for(let i=0;i<after.length;i++){
  if(Object.is(before[i],after[i]))continue;
  const child=retainUnchanged(before[i],after[i]);
  if(!Object.is(child,before[i]))equal=false;
  if(!Object.is(child,after[i]))(result??=after.slice())[i]=child;
 }
 return equal?before:result??after;
}
/** The predecessor itself when every member is its own. For values assembled from
 * parts that already retain what is equal. */
export function retainWhole<T extends object>(before:T,after:T):T {
 if(Array.isArray(before)&&Array.isArray(after))return before.length===after.length&&before.every((row,i)=>Object.is(row,after[i]))?before:after;
 const keys=Object.keys(after) as (keyof T)[];
 return keys.length===Object.keys(before).length&&keys.every(k=>Object.hasOwn(before,k)&&Object.is(before[k],after[k]))?before:after;
}
/** The rows that are not the other array's own objects. A row listed twice is fresh the
 * second time; a mere change of order is not reported. */
export function rowChanges<T extends object>(before:readonly T[]|undefined,after:readonly T[]|undefined):{gone:T[];fresh:T[]} {
 const a=before??[],b=after??[];if(a===b)return {gone:[],fresh:[]};
 let start=0,i=a.length,j=b.length;
 while(start<i&&start<j&&a[start]===b[start])start++;
 while(i>start&&j>start&&a[i-1]===b[j-1]){i--;j--;}
 const gone=new Set(a.slice(start,i)),fresh:T[]=[];
 for(let n=start;n<j;n++)if(!gone.delete(b[n]))fresh.push(b[n]);
 return {gone:[...gone],fresh};
}
/** Whether two rows have the same JSON apart from some members. Members that are
 * the same object are never serialized. */
export function sameExcept<T extends object>(a:T,b:T,...skipped:(keyof T)[]):boolean {
 if(a===b)return true;
 const keys=Object.keys(a) as (keyof T)[];
 return keys.length===Object.keys(b).length&&keys.every(k=>Object.hasOwn(b,k)&&
  (skipped.includes(k)||Object.is(a[k],b[k])||JSON.stringify(a[k])===JSON.stringify(b[k])));
}
