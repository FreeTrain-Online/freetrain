<script lang="ts">
 // P8-16 price chart: ExAV TimeVariedChart over ChartControl. The plot has PlotArea's
 // grid (30 periods by 30 steps, a stronger line every ten), four value labels and the
 // 30/20/10/0 periods-ago axis, with the DAILY/MONTHLY switch under it. A period that
 // rose is an outline and one that fell is filled, as drawData draws them; the colors
 // are the port's. The value axis fits the drawn candles instead of starting at 0
 // (ChartControl.adjustScale), so a day's movement stays visible. Without a company the
 // empty grid is shown, as in the source. Bounded: at most the 31 ring slots.
 // Accessible: the SVG is one labelled image with a text summary, and the same
 // candles are available as a table.
 import ScrollFrame from './ScrollFrame.svelte';
 import {messages,type Locale} from './lib/localization.ts';
 import {chartCandles,chartRange,companyLabel,slotDate,type ChartScale,type StockCompany} from './lib/stock-market.ts';
 let {company,locale,minute,testid='shares-chart'}:{company?:StockCompany;locale:Locale;minute:string;testid?:string}=$props();
 const text=$derived(messages[locale]);
 let scale=$state<ChartScale>('daily');
 // The view box follows the drawn width, so labels keep their size on every screen. The
 // drawn height is fixed: were it to follow the view box, each measurement would resize
 // the plot and raise a ResizeObserver loop error.
 let drawn=$state(560);
 const width=$derived(Math.max(240,drawn)),height=230,left=52,right=8,top=8,bottom=20;
 const candles=$derived(company?chartCandles(company,scale):[]);
 const range=$derived(chartRange(candles));
 const slot=$derived((width-left-right)/31);
 const x=(age:number)=>width-right-slot*(age+0.5);
 const y=(v:number)=>top+(height-top-bottom)*(range.high-v)/(range.high-range.low);
 const steps=Array.from({length:31},(_,i)=>i);
 const number=(v:number)=>new Intl.NumberFormat(locale).format(v);
 // Pre-market periods can lie before Year 1, which has no date: they show their age.
 const label=(age:number)=>{const d=slotDate(minute,scale,age);return d.year<1?`−${age}`:d.day?`${d.month}/${d.day}`:`${d.year}/${d.month}`;};
 const name=$derived(company?companyLabel(company.id,locale):'');
 const title=$derived(name?`${text.sharesChart}: ${name}`:text.sharesChart);
 const summary=$derived(candles.length?text.sharesChartSummary.replace('{company}',name)
  .replace('{scale}',scale==='daily'?text.sharesChartDaily:text.sharesChartMonthly).replace('{count}',String(candles.length))
  .replace('{first}',number(candles[0].start)).replace('{last}',number(candles[candles.length-1].end))
  .replace('{high}',number(Math.max(...candles.map(k=>k.high)))).replace('{low}',number(Math.min(...candles.map(k=>k.low)))):text.sharesChartEmpty);
 const id=$derived(`${testid}-${company?.id??'none'}`);
</script>
<figure class="shares-chart" data-testid={testid} data-scale={scale} data-count={candles.length}>
 <div class="plot" bind:clientWidth={drawn}>
  <svg viewBox={`0 0 ${width} ${height}`} role="img" aria-label={title} aria-describedby={`${id}-desc`}>
   <title>{title}</title>
   <desc id={`${id}-desc`} data-testid={`${testid}-summary`}>{summary}</desc>
   {#each steps as i (i)}
    {@const gy=top+(height-top-bottom)*i/30}
    <line class="grid" class:major={i%10===0} x1={x(i)} x2={x(i)} y1={top} y2={height-bottom}/>
    <line class="grid" class:major={i%10===0} x1={left} x2={width-right} y1={gy} y2={gy}/>
   {/each}
   {#each [0,1,2,3] as i (i)}
    {@const v=range.low+(range.high-range.low)*i/3}
    {#if candles.length}<text class="tick" x={left-5} y={y(v)+4} text-anchor="end">{number(v)}</text>{/if}
    <text class="tick" x={x(i*10)} y={height-5} text-anchor="middle">{i*10}</text>
   {/each}
   {#each candles as k (k.age)}
    {@const cx=x(k.age)}
    {@const up=k.end>k.start}
    {@const high=Math.min(y(k.start),y(k.end))}
    {@const low=Math.max(y(k.start),y(k.end))}
    <g class:up class:down={k.end<k.start} data-age={k.age}>
     <line x1={cx} x2={cx} y1={y(k.high)} y2={high}/><line x1={cx} x2={cx} y1={low} y2={y(k.low)}/>
     <rect x={cx-slot*0.35} width={slot*0.7} y={high} height={Math.max(1,low-high)}/>
    </g>
   {/each}
  </svg>
 </div>
 <div class="scale" role="radiogroup" aria-label={text.sharesChart}>
  {#each ['daily','monthly'] as const as s (s)}
   <label class:checked={scale===s}><input type="radio" name={`${testid}-scale`} value={s} data-testid={`${testid}-${s}`} checked={scale===s}
    onchange={()=>{scale=s;}}/>{s==='daily'?text.sharesChartDaily:text.sharesChartMonthly}</label>
  {/each}
 </div>
 {#if candles.length}<details>
  <summary>{text.sharesChartTable}</summary>
  <ScrollFrame><div class="prices"><table data-testid={`${testid}-table`}>
    <thead><tr><th scope="col">{text.sharesChartPeriod}</th><th scope="col">{text.sharesChartOpen}</th><th scope="col">{text.sharesChartHigh}</th>
     <th scope="col">{text.sharesChartLow}</th><th scope="col">{text.sharesChartClose}</th></tr></thead>
    <tbody>
     {#each [...candles].reverse() as k (k.age)}
      <tr data-age={k.age}><th scope="row">{label(k.age)}</th><td>{number(k.start)}</td><td>{number(k.high)}</td><td>{number(k.low)}</td><td>{number(k.end)}</td></tr>
     {/each}
    </tbody>
   </table></div></ScrollFrame>
 </details>{/if}
</figure>
<style>
 .shares-chart{margin:0}
 .plot{border:1px solid var(--border);background:#fff}
 svg{display:block;width:100%;height:230px}
 .scale{display:flex;justify-content:center;gap:16px}
 .scale label{display:inline-flex;align-items:center;gap:4px;min-height:var(--target);white-space:nowrap}
 .scale input{width:16px;min-height:16px;margin:0;flex:none}
 .scale label.checked{font-weight:700}
 .grid{stroke:#e3e6e2;stroke-width:1}
 .grid.major{stroke:#a9b0aa}
 .tick{font-size:11px;fill:currentColor}
 g line,g rect{stroke:currentColor;stroke-width:1;fill:currentColor}
 g.up line,g.up rect{stroke:var(--chart-up,#2563eb)}
 g.up rect{fill:#fff}
 g.down line,g.down rect{stroke:var(--chart-down,#dc2626);fill:var(--chart-down,#dc2626)}
 .prices{max-height:12rem;overflow:auto;border:1px solid var(--border);background:#fff}
 table{border-collapse:collapse;font-variant-numeric:tabular-nums}
 th,td{padding:2px 6px;text-align:end}
 thead th{position:sticky;inset-block-start:0;background:var(--ui-window-background)}
 th[scope="row"]{text-align:start}
</style>
