import {readFileSync} from 'node:fs';
import {registry} from '../../src/lib/game-ui.ts';
import {test,expect,type Page} from './fixtures.ts';
import {openPanel,ready,openTask,expectTask,expectTaskDisabled,closePanel,localManual} from './browser-helpers.ts';
const texts:Record<string,string>[]=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
// RegisteredBookingTests writes the bookings world (FREETRAIN_REGISTERED_BOOKINGS_OUTPUT):
// the P7-29 commands-built mixed city after a P5 purchase and resale, three days of
// service and the removal of each completed catalog structure and of a road stub.
// doc/parity/registered-contributions.json holds the closure of every registered
// contribution and, for this save, each genre's sums with the genre re-derived from
// every entry's source call site.
const record=JSON.parse(readFileSync('../doc/parity/registered-contributions.json','utf8'));
const save=readFileSync('tests/fixtures/registered-bookings-v16.json');
type Periods=Record<string,string>;
const report:Record<string,{sales:Periods;expenditures:Periods}>=record.bookings.scenario.report;
const genres=[['RailService','{AC30BB0B-044C-4784-A83D-FCB1F60B3CF2}'],['RoadService','{CC00A6D1-D078-4D3C-AFB2-EDC6CB9F4CB3}'],
 ['Subsidiaries','{2A666F1A-9F40-4F67-98F4-DEAC1E55296D}']] as const;
const money=(v:string|bigint)=>{const n=BigInt(v);return `${n<0n?'-':''}¥${(n<0n?-n:n).toLocaleString('en-US')}`;};
const tabs={today:'accountPeriodToday',thisYear:'accountPeriodThisYear'} as const;

// Resolve routes when this test runs so a stale destination fails here with its route ID.
function registeredRoutes() {
 const routes: { id: string; closure: string; destinations?: string[] }[] = record.routes;
 const implemented = routes.filter(route => route.closure === 'runtime' || route.closure === 'empty-extension');
 const destinations = implemented.flatMap(route => (route.destinations ?? []).map(destination => {
  if (!Object.hasOwn(registry, destination)) {
   throw new Error(`Unknown browser destination "${destination}" in registered route "${route.id}"`);
  }
  return registry[destination as keyof typeof registry];
 }));
 const panels = [...new Set(destinations.flatMap(entry => entry.kind === 'panel' ? [entry.panel] : []))]
  .filter(panel => panel !== 'inspector' && panel !== 'catalog' && panel !== 'help');
 const tools = [...new Set(destinations.flatMap(entry => entry.kind === 'tool' ? [entry.tool] : []))];
 return { panels, tools };
}

async function expectReport(p:Page,t:Record<string,string>){
 const panel=p.getByTestId('account-summary');
 for(const [period,key] of Object.entries(tabs)){
  await panel.getByRole('tab',{name:t[key],exact:true}).click();
  for(const [genre,id] of genres){
   const row=p.locator(`[data-testid="account-table"] tr[data-genre="${id}"]`);
   const {sales,expenditures}=report[genre];
   await expect(row.locator('[data-column="sales"]')).toHaveText(money(sales[period]));
   await expect(row.locator('[data-column="expenditures"]')).toHaveText(money(expenditures[period]));
   await expect(row.locator('[data-column="balance"]')).toHaveText(money(BigInt(sales[period])-BigInt(expenditures[period])));
  }
 }
}

// Every panel opens for every role; tools are selectable for the Owner and present
// but disabled for an Observer (role restriction, not a missing route), except the
// read-only Inspect tool.
async function tour(p:Page,t:Record<string,string>,language:'en'|'ja',owner:boolean,{panels,tools}:ReturnType<typeof registeredRoutes>){
 for(const panel of panels){
  await openPanel(p,panel,language);
  await expect(p.locator('#primary-panel h2')).toHaveText(t[registry[panel].labelKey]);
 }
 await closePanel(p);
 // Online help is a dialog around the stand-alone manual site, not a panel.
 await localManual(p);await openPanel(p,'help',language);
 await expect(p.frameLocator('dialog.decision-dialog iframe').locator('h1')).toBeVisible();await closePanel(p);
 for(const tool of tools){
  // Tasks are found by id, not label (Inspect is 確認 or 調査, the track tool Track
  // or Rail); grouped and menu-only tasks open from their menu item (P9-03-A11).
  if(!owner&&tool!=='inspect'){await expectTaskDisabled(p,tool);continue;}
  await openTask(p,tool);await expectTask(p,tool);
  // In a railway world the building catalog opens beside the map with its tool.
  if(tool==='city')await expect(p.locator('#building-catalog h2')).toHaveText(t.buildings);
  await p.keyboard.press('Escape');
 }
}

test('P8-22 registered contributions: EN Owner and JA narrow Observer reach every implemented route and read P4-P7 bookings and the P5 resale in their source genres',
 async({page,browser,baseURL,sessions})=>{
 test.setTimeout(240000);const [en,ja]=texts;
 const routes = registeredRoutes();
 expect(routes.panels.length).toBeGreaterThanOrEqual(15);
 expect(routes.tools.length).toBeGreaterThanOrEqual(15);
 const errors:string[]=[];page.on('pageerror',e=>errors.push(String(e)));
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true});
 const peer=await context.newPage();peer.on('pageerror',e=>errors.push(String(e)));
 try{
  const owner=await sessions.observe(page,'owner');
  await page.goto('/');await ready(page);
  await sessions.replaceSave(owner,save,'P8-22 bookings world');
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');

  // The sales report shows railway (fares, operating costs, purchase and resale),
  // road and subsidiary bookings at the sums the source genres give.
  await openPanel(page,'accounts');await openPanel(peer,'accounts','ja');
  await expect(page.getByTestId('account-observed')).toHaveAttribute('data-minute',String(record.bookings.scenario.minute));
  await expectReport(page,en);await expectReport(peer,ja);
  await page.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/registered-bookings-en.png`});
  await peer.screenshot({path:`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/registered-bookings-ja-narrow.png`});

  // Every panel and tool an implemented route names opens: the EN desktop Owner,
  // the same Owner in Japanese at 390 px, and the JA narrow touch Observer.
  await tour(page,en,'en',true,routes);
  await openPanel(page,'settings');
  await page.getByLabel('Language',{exact:true}).selectOption('ja');
  await page.setViewportSize({width:390,height:844});
  await tour(page,ja,'ja',true,routes);
  await tour(peer,ja,'ja',false,routes);
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
