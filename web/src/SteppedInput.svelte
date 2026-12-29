<script lang="ts">
 // STRETCH-STEPPED-INPUT: a free-text amount with steps that grow with its value
 // (lib/stepped-input.ts). Up/Down step the first digit and Page Up/Page Down go to the
 // next power of ten; − and + step by click, and repeat while held. Typing is as before:
 // the text is not reformatted or limited here, and the panel's review still decides.
 import {messages} from './lib/localization.ts';
 import {formatMoney} from './lib/account-report.ts';
 import {parseAmount} from './lib/bank-counter.ts';
 import {leapAmount,stepAmount,type StepDirection} from './lib/stepped-input.ts';
 import type {ShellState} from './lib/shell-model.ts';
 let {id,label,value=$bindable(),max,floor,locale,onedit}:{id:string;label:string;value:string;max:bigint;
  /** The first step up from zero. */
  floor:bigint;locale:ShellState['locale'];onedit:()=>void}=$props();
 const text=$derived(messages[locale]);
 const amount=$derived(parseAmount(value)),limit=$derived(max>0n?max:0n);
 const after=(direction:StepDirection,by=stepAmount)=>by(amount??0n,direction,{floor,max:limit});
 // Text that is not an amount counts as zero, as the stock market's step buttons do.
 const canUp=$derived(after(1)!==(amount??0n)),canDown=$derived(after(-1)!==(amount??0n));
 function step(direction:StepDirection,by=stepAmount):boolean{
  const next=after(direction,by);
  if(next===(amount??0n))return false;
  value=next.toString();onedit();return true;
 }
 function key(event:KeyboardEvent){
  if(event.isComposing||event.altKey||event.ctrlKey||event.metaKey||event.shiftKey)return;
  const direction=event.key==='ArrowUp'||event.key==='PageUp'?1:event.key==='ArrowDown'||event.key==='PageDown'?-1:undefined;
  if(!direction)return;
  event.preventDefault();step(direction,event.key.startsWith('Page')?leapAmount:stepAmount);
 }
 // A press steps on click, so a scroll that starts on a button changes nothing.
 // Holding repeats instead, and the click that ends the hold is then ignored.
 let timer:ReturnType<typeof setTimeout>|undefined,held=false;
 function release(){clearTimeout(timer);timer=undefined;}
 function press(event:PointerEvent,direction:StepDirection){
  release();held=false;if(event.button!==0)return;
  const repeat=()=>{held=true;timer=step(direction)?setTimeout(repeat,120):undefined;};
  timer=setTimeout(repeat,450);
 }
 function click(event:MouseEvent,direction:StepDirection){
  release();const ended=held&&event.detail>0;held=false;
  if(!ended)step(direction);
 }
 $effect(()=>release);
</script>
{#snippet button(direction:StepDirection,enabled:boolean)}
 <!-- As a native spin button, not a Tab stop: the arrow keys do the same. Screen readers and touch still reach it. -->
 <button type="button" tabindex="-1" data-testid={`${id}-${direction===1?'up':'down'}`} disabled={!enabled}
  aria-label={(direction===1?text.amountIncrease:text.amountDecrease).replace('{field}',label)}
  onpointerdown={event=>press(event,direction)} onpointerup={release} onpointerleave={release} onpointercancel={release}
  oncontextmenu={event=>event.preventDefault()} onclick={event=>click(event,direction)}>{direction===1?'+':'−'}</button>
{/snippet}
<div class="stepped">
 {@render button(-1,canDown)}
 <input {id} data-testid={id} role="spinbutton" inputmode="numeric" autocomplete="off" bind:value oninput={onedit} onkeydown={key}
  aria-valuemin="0" aria-valuemax={amount!==undefined&&amount<=limit?Number(limit):undefined}
  aria-valuenow={amount===undefined?undefined:Number(amount)} aria-valuetext={amount===undefined?undefined:formatMoney(amount,locale)}/>
 {@render button(1,canUp)}
</div>
<style>
 .stepped{display:flex;gap:2px}
 .stepped input{flex:1 1 auto;font-variant-numeric:tabular-nums;text-align:end}
 .stepped button{flex:none;font-weight:700;touch-action:manipulation;user-select:none;-webkit-user-select:none}
</style>
