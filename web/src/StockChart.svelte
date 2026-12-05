<script lang="ts">
 // P8-16 price chart: ExAV TimeVariedChart with its 日足/月足 scale switch
 // (XAxisStyle.DAILY/MONTHLY, YAxisStyle.AUTOSCALE). Bounded: at most the 31 ring
 // slots, a fixed view box and a padded value axis from the drawn candles only.
 // Accessible: the SVG is one labelled image with a text summary, and the same
 // candles are available as a table.
 import {messages,type Locale} from './lib/localization.ts';
 import {chartCandles,chartRange,companyLabel,slotDate,type ChartScale,type StockCompany} from './lib/stock-market.ts';
 let {company,locale,minute,testid='shares-chart'}:{company:StockCompany;locale:Locale;minute:string;testid?:string}=$props();
 const text=$derived(messages[locale]);
 let scale=$state<ChartScale>('daily');
 const candles=$derived(chartCandles(company,scale));
 const range=$derived(chartRange(candles));
 const width=320,height=140,left=40,right=6,top=6,bottom=16;
 const slot=$derived((width-left-right)/Math.max(candles.length,1));
 const y=(v:number)=>top+(height-top-bottom)*(range.high-v)/(range.high-range.low);
 const number=(v:number)=>new Intl.NumberFormat(locale).format(v);
 const label=(age:number)=>{const d=slotDate(minute,scale,age);return d.day?`${d.month}/${d.day}`:`${d.year}/${d.month}`;};
 const name=$derived(companyLabel(company.id,locale));
 const summary=$derived(candles.length?text.sharesChartSummary.replace('{company}',name)
  .replace('{scale}',scale==='daily'?text.sharesChartDaily:text.sharesChartMonthly).replace('{count}',String(candles.length))
  .replace('{first}',number(candles[0].start)).replace('{last}',number(candles[candles.length-1].end))
  .replace('{high}',number(Math.max(...candles.map(k=>k.high)))).replace('{low}',number(Math.min(...candles.map(k=>k.low)))):text.sharesChartEmpty);
 const id=$derived(`${testid}-${company.id}`);
</script>
<figure class="shares-chart" data-testid={testid} data-scale={scale} data-count={candles.length}>
 <div class="scale" role="radiogroup" aria-label={text.sharesChart}>
  {#each ['daily','monthly'] as const as s (s)}
   <label class:checked={scale===s}><input type="radio" name={`${id}-scale`} value={s} data-testid={`${testid}-${s}`} checked={scale===s}
    onchange={()=>{scale=s;}}/>{s==='daily'?text.sharesChartDaily:text.sharesChartMonthly}</label>
  {/each}
 </div>
 <svg viewBox={`0 0 ${width} ${height}`} role="img" aria-labelledby={`${id}-title ${id}-desc`} preserveAspectRatio="xMidYMid meet">
  <title id={`${id}-title`}>{text.sharesChart}: {name}</title>
  <desc id={`${id}-desc`} data-testid={`${testid}-summary`}>{summary}</desc>
  <line class="axis" x1={left} y1={top} x2={left} y2={height-bottom}/>
  <line class="axis" x1={left} y1={height-bottom} x2={width-right} y2={height-bottom}/>
  <text class="tick" x={left-3} y={top+4} text-anchor="end">{number(range.high)}</text>
  <text class="tick" x={left-3} y={height-bottom} text-anchor="end">{number(range.low)}</text>
  {#each candles as k,i (k.age)}
   {@const cx=left+slot*(i+0.5)}
   {@const up=k.end>=k.start}
   <g class:up class:down={!up} data-age={k.age}>
    <line x1={cx} x2={cx} y1={y(k.high)} y2={y(k.low)}/>
    <rect x={cx-Math.max(1,slot*0.3)} width={Math.max(2,slot*0.6)} y={Math.min(y(k.start),y(k.end))} height={Math.max(1,Math.abs(y(k.start)-y(k.end)))}/>
   </g>
  {/each}
  {#if candles.length}
   <text class="tick" x={left} y={height-3}>{label(candles[0].age)}</text>
   <text class="tick" x={width-right} y={height-3} text-anchor="end">{label(candles[candles.length-1].age)}</text>
  {/if}
 </svg>
 <details>
  <summary>{text.sharesChartTable}</summary>
  {#if candles.length}
   <table data-testid={`${testid}-table`}>
    <thead><tr><th scope="col">{text.sharesChartPeriod}</th><th scope="col">{text.sharesChartOpen}</th><th scope="col">{text.sharesChartHigh}</th>
     <th scope="col">{text.sharesChartLow}</th><th scope="col">{text.sharesChartClose}</th></tr></thead>
    <tbody>
     {#each [...candles].reverse() as k (k.age)}
      <tr data-age={k.age}><th scope="row">{label(k.age)}</th><td>{number(k.start)}</td><td>{number(k.high)}</td><td>{number(k.low)}</td><td>{number(k.end)}</td></tr>
     {/each}
    </tbody>
   </table>
  {:else}<p>{text.sharesChartEmpty}</p>{/if}
 </details>
</figure>
<style>
 .shares-chart{margin:.5rem 0}
 .scale{display:flex;gap:.75rem}
 .scale label{display:inline-flex;align-items:center;gap:.25em;min-height:var(--target,32px);white-space:nowrap}
 .scale input{width:16px;min-height:16px;margin:0;flex:none}
 .scale label.checked{font-weight:700}
 svg{display:block;width:100%;max-width:32rem;height:auto;max-height:14rem}
 .axis{stroke:currentColor;stroke-width:1;opacity:.6}
 .tick{font-size:9px;fill:currentColor}
 g line{stroke:currentColor;stroke-width:1}
 g.up rect{fill:var(--chart-up,#2563eb);stroke:var(--chart-up,#2563eb)}
 g.down rect{fill:var(--chart-down,#dc2626);stroke:var(--chart-down,#dc2626)}
 table{border-collapse:collapse;font-variant-numeric:tabular-nums}
 th,td{padding:.1rem .4rem;text-align:end}
 th[scope="row"]{text-align:start}
</style>
