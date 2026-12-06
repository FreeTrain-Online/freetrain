import {readFileSync,mkdtempSync,writeFileSync,truncateSync,rmSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
import {test,expect,type Page} from './fixtures.ts';
import {openPanel,closePanel,ready} from './browser-helpers.ts';
import {assertSaveBytes} from './assertions.ts';
import {browserFixture} from './generated-fixtures.ts';

const texts=['en','ja'].map(l=>JSON.parse(readFileSync(`src/locales/${l}/app.json`,'utf8')));
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;
const download=async(p:Page)=>(await p.request.get('/api/saves/download')).body();
const minute=(save:any)=>BigInt(save.clock.absoluteMinute);
const money=(v:string|number|bigint,locale='en')=>{const n=BigInt(v);return `${n<0n?'-':''}¥${new Intl.NumberFormat(locale).format(n<0n?-n:n)}`;};
const cashOf=(save:any)=>save.mixed.accounts.transactions.at(-1).cashAfter as string;
const stadium=(save:any)=>save.mixed.economy.stadiums[0] as {matches:number;base:number;entering:number};

// EconomyContinuationTests writes two scenes of the P8-23 integrated city
// (FREETRAIN_ECONOMY_CONTINUATION_OUTPUT), each the minute before an economy event,
// the event minute and the uninterrupted hour after it, all of them the production run
// that doc/parity/economy-integrated-scenario.json predicts: the first game of the
// stadium (19:00, its audience returning an hour later) and the April 1 fiscal year end.
const scenes=[
 {name:'first game',event:'game',files:['','.site.json','.expected.json']},
 {name:'fiscal year end',event:'april',files:['.april.json','.april.site.json','.april.expected.json']},
] as const;

test('P8-25 EN owner and JA narrow observer keep the integrated economy exact through backup, rejected inputs, graceful restart, crash recovery and restore',async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(600000);const [en]=texts;
 const path=browserFixture('economyContinuation');
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 const errors:string[]=[];for(const p of [page,peer])p.on('pageerror',e=>errors.push(String(e)));
 const owner=await sessions.observe(page,'owner'),observer=await sessions.observe(peer,'observer');
 const peers=[{session:owner,secret:''},{session:observer,secret:'observer-test'}];
 const button=(name:string)=>page.getByRole('button',{name,exact:true});
 let serial=0;
 const step=async(phase:string)=>{const s=await owner.ready();
  const r=await owner.command({type:'command',requestId:`p8-25-${++serial}`,expectedWorldEpoch:s.worldEpoch,payload:{kind:'step'}});
  expect(r.type).toBe('accepted');
  const target=await owner.publication(r);expect(BigInt(target.tick)).toBe(BigInt(s.tick)+1n);
  await sessions.converge(target,phase);};
 // Both browsers hold the server's exact state; the download is the oracle's exact save;
 // both peers read its cash from the sales report.
 const exact=async(bytes:Buffer,phase:string)=>{
  await assertSaveBytes(await download(page),bytes,{phase,peer:'owner'});
  const target=await sessions.checkpoint(owner,phase);
  await expect.poll(async()=>(await observer.ready()).tick).toBe(target.tick);
  const cash=cashOf(JSON.parse(bytes.toString()));
  await openPanel(page,'accounts');await expect(page.getByTestId('account-cash')).toHaveText(money(cash,'en'));
  await openPanel(peer,'accounts','ja');await expect(peer.getByTestId('account-cash')).toHaveText(money(cash,'ja'));
  await closePanel(page);await closePanel(peer);
 };
 try{
  await page.goto('/');await ready(page);
  expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
  await peer.goto('/');await ready(peer,'ja');

  for(const [index,scene] of scenes.entries()) await test.step(`Scene: ${scene.name}`,async()=>{
   const [beforeBytes,siteBytes,expectedBytes]=scene.files.map(f=>readFileSync(path+f));
   const before=JSON.parse(beforeBytes.toString()),site=JSON.parse(siteBytes.toString()),expected=JSON.parse(expectedBytes.toString());
   expect(minute(site)).toBe(minute(before)+1n);expect(minute(expected)).toBe(minute(site)+60n);
   if(scene.event==='game'){
    // The event minute plays the stadium's first game; the audience has gone home an hour later.
    expect(stadium(before).matches).toBe(0);expect(stadium(site).matches).toBe(1);expect(stadium(expected).matches).toBe(1);
    expect(stadium(expected).entering).not.toBe(stadium(site).entering);
   }else{
    // The year before the event minute is still this year; after it the new year holds only its first charges.
    expect(String(minute(site)%525600n)).toBe(String(90n*1440n));
   }
   await sessions.replaceSave(owner,beforeBytes,`${scene.name}: baseline`);await ready(page);await ready(peer,'ja');
   await exact(beforeBytes,`${scene.name}: baseline`);
   const epoch=(await owner.ready()).worldEpoch;

   await test.step('Back up to a named slot and download exact bytes',async()=>{
    await openPanel(page,'saves');await page.getByLabel(en.saveSlot,{exact:true}).selectOption('slot2');
    await button(en.saveGame).click();await expect(page.getByTestId('save-feedback')).toHaveText(en.saved);
    const file=page.waitForEvent('download');await button(en.downloadSave).click();
    await assertSaveBytes(readFileSync((await (await file).path())!),beforeBytes,{phase:`${scene.name}: backup download`,peer:'owner'});
    await closePanel(page);
   });

   if(index===0)await test.step('Reject corrupt, incompatible, broken-economy and oversized uploads',async()=>{
    const edit=(f:(n:any)=>void)=>{const n=JSON.parse(beforeBytes.toString());f(n);return Buffer.from(JSON.stringify(n));};
    const rejected:[Buffer,string][]=[
     [beforeBytes.subarray(0,beforeBytes.length>>1),en.invalidSave],
     [edit(n=>{n.requiredPacks[0].catalogHash='0'.repeat(64);}),en.incompatibleSave],
     [edit(n=>{n.mixed.economy.bank.deposits[0].dueCallback.handlerId='economy/bank/deposit/99/due';}),en.invalidSave],
     [edit(n=>{n.mixed.economy.stadiums[0].ownerId='999999';}),en.invalidSave],
     [edit(n=>{n.mixed.economy.stocks.nextEventDays=[1,2,3];}),en.invalidSave],
     [edit(n=>{const p=n.mixed.queue.pending;p.splice(p.findIndex((a:any)=>a.handlerId.startsWith('economy/')),1);}),en.invalidSave],
    ];
    await openPanel(page,'saves');
    for(const [buffer,message] of rejected){
     const upload=page.getByLabel(en.uploadSave,{exact:true});await expect(upload).toBeEnabled();
     await upload.setInputFiles({name:'rejected-economy.json',mimeType:'application/json',buffer});
     await expect(page.getByTestId('save-feedback')).toContainText(message);
     await expect(page.locator('.decision-dialog')).toHaveCount(0);
     expect((await owner.ready()).worldEpoch).toBe(epoch);
    }
    const directory=mkdtempSync(join(tmpdir(),'economy-oversize-')),large=join(directory,'large.json');
    try{
     writeFileSync(large,'x');truncateSync(large,256*1024*1024+1);
     const upload=page.getByLabel(en.uploadSave,{exact:true});await expect(upload).toBeEnabled();await upload.setInputFiles(large);
     await expect(page.getByTestId('save-feedback')).toHaveText(en.saveTooLarge);
    }finally{rmSync(directory,{recursive:true,force:true});}
    await closePanel(page);
    await exact(beforeBytes,'rejections keep the world');
   });

   await test.step('Graceful restart keeps the exact event minute',async()=>{
    await step(`${scene.name}: event minute`);
    await exact(siteBytes,`${scene.name}: event minute`);
    await sessions.restartCheckpoint(worldServer,peers,`${scene.name}: graceful restart`);
    await ready(page);await ready(peer,'ja');
    await exact(siteBytes,`${scene.name}: after graceful restart`);
   });

   await test.step('A killed server recovers from its last checkpoint and replays the lost minutes',async()=>{
    await step(`${scene.name}: minute after the event`);
    const checkpointed=(await owner.ready()).tick;
    expect((await page.request.post(`/api/saves/checkpoint/save?expectedWorldEpoch=${(await owner.ready()).worldEpoch}`)).ok()).toBe(true);
    await step(`${scene.name}: lost minute 1`);await step(`${scene.name}: lost minute 2`);
    const lost=(await owner.ready()).tick;
    await sessions.restartCheckpoint(worldServer,peers,`${scene.name}: crash recovery`,true);
    await ready(page);await ready(peer,'ja');
    // Periodic checkpoints may have kept a later minute; never an earlier one.
    const recovered=BigInt((await owner.ready()).tick);
    test.info().annotations.push({type:'crash-recovery',description:`${scene.name}: checkpointed ${checkpointed}, killed at ${lost}, recovered ${recovered}`});
    expect(recovered).toBeGreaterThanOrEqual(BigInt(checkpointed));expect(recovered).toBeLessThanOrEqual(BigInt(lost));
    await peer.screenshot({path:evidence(`economy-continuation-${scene.event}-ja-recovered`)});
    for(let t=recovered;t<minute(expected);t++)await step(`${scene.name}: continuation minute ${t+1n}`);
    await exact(expectedBytes,`${scene.name}: uninterrupted hour after the crash`);
   });

   await test.step('The backup restores independently and replays the event minute',async()=>{
    await openPanel(page,'saves');await page.getByLabel(en.saveSlot,{exact:true}).selectOption('slot2');
    const replaced=String(BigInt((await owner.ready()).worldEpoch)+1n);
    await button(en.loadGame).click();await button(en.confirmLoad).click();
    await expect.poll(async()=>(await owner.ready()).worldEpoch).toBe(replaced);
    await closePanel(page);await ready(page);await ready(peer,'ja');
    await exact(beforeBytes,`${scene.name}: restored backup`);
    await step(`${scene.name}: restored event minute`);
    await exact(siteBytes,`${scene.name}: restored event minute`);
    await page.screenshot({path:evidence(`economy-continuation-${scene.event}-en-restored`)});
   });
  });
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
