import {readFileSync,mkdtempSync,writeFileSync,truncateSync,rmSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
import {test,expect,type Page} from './fixtures.ts';
import {canonicalState as state,liveMixed,openPanel,closePanel,ready} from './browser-helpers.ts';
import {assertExact,assertSaveBytes} from './assertions.ts';
import {browserFixture} from './generated-fixtures.ts';

const en=JSON.parse(readFileSync('src/locales/en/app.json','utf8'));
const evidence=(name:string)=>`${process.env.FREETRAIN_ONLINE_BROWSER_EVIDENCE}/${name}.png`;
const download=async(p:Page)=>(await p.request.get('/api/saves/download')).body();
const minute=(save:any)=>BigInt(save.clock.absoluteMinute);

test('P7-31 EN owner and JA narrow observer keep the mixed city exact through backup, rejected inputs, graceful restart, crash recovery and restore',async({page,browser,baseURL,worldServer,sessions})=>{
 test.setTimeout(300000);
 const path=browserFixture('cityContinuation'),before=readFileSync(path),siteBytes=readFileSync(path+'.site.json'),expectedBytes=readFileSync(path+'.expected.json');
 const base=JSON.parse(before.toString()),site=JSON.parse(siteBytes.toString()),expected=JSON.parse(expectedBytes.toString());
 expect(minute(site)).toBe(minute(base)+1n);expect(minute(expected)).toBe(minute(site)+60n);
 // The fixture's build minute starts the automated development site.
 expect(base.mixed.city.structures.some((s:any)=>s.caller==='automated')).toBe(false);
 expect(site.mixed.city.structures.some((s:any)=>s.caller==='automated'&&s.construction.length>0)).toBe(true);
 const context=await browser.newContext({baseURL,locale:'ja-JP',viewport:{width:430,height:860},isMobile:true,hasTouch:true}),peer=await context.newPage();
 const errors:string[]=[];for(const p of [page,peer])p.on('pageerror',e=>errors.push(String(e)));
 const owner=await sessions.observe(page,'owner'),observer=await sessions.observe(peer,'observer');
 const peers=[{session:owner,secret:''},{session:observer,secret:'observer-test'}];
 const button=(name:string)=>page.getByRole('button',{name,exact:true});
 let serial=0;
 const step=async(phase:string)=>{const s=await owner.ready();
  const r=await owner.command({type:'command',requestId:`p7-31-${++serial}`,expectedWorldEpoch:s.worldEpoch,payload:{kind:'step'}});
  expect(r.type).toBe('accepted');
  const target=await owner.publication(r);expect(BigInt(target.tick)).toBe(BigInt(s.tick)+1n);
  await sessions.converge(target,phase);};
 // Both browsers hold exactly the oracle's live state; the download is its exact save.
 const exact=async(bytes:Buffer,save:any,phase:string)=>{
  await assertSaveBytes(await download(page),bytes,{phase,peer:'owner'});
  const target=await sessions.checkpoint(owner,phase);
  await assertExact(target.mixed,liveMixed(save.mixed),phase);
  await expect.poll(async()=>(await state(peer)).tick).toBe(target.tick);
  await assertExact((await state(peer)).mixed,liveMixed(save.mixed),phase+' (JA observer)');
 };
 try{
  await test.step('Load the city one minute before the development build',async()=>{
   await page.goto('/');await ready(page);
   expect((await peer.request.post('/api/access',{data:{secret:'observer-test'}})).ok()).toBe(true);
   await peer.goto('/');await ready(peer,'ja');
   await sessions.replaceSave(owner,before,'city baseline');await ready(page);await ready(peer,'ja');
   await exact(before,base,'baseline');
  });
  const epoch=(await owner.ready()).worldEpoch;

  await test.step('Back up to a named slot and download exact bytes',async()=>{
   await openPanel(page,'saves');await page.getByLabel(en.saveSlot,{exact:true}).selectOption('slot2');
   await button(en.saveGame).click();await expect(page.getByTestId('save-feedback')).toHaveText(en.saved);
   const file=page.waitForEvent('download');await button(en.downloadSave).click();
   await assertSaveBytes(readFileSync((await (await file).path())!),before,{phase:'backup download',peer:'owner'});
  });

  await test.step('Reject corrupt, incompatible, broken city and oversized uploads',async()=>{
   const pack=JSON.parse(before.toString());pack.requiredPacks[0].catalogHash='0'.repeat(64);
   const producer=JSON.parse(before.toString());producer.mixed.city.producers[0].ownerId='999999';
   const timer=JSON.parse(before.toString());timer.mixed.city.heatCallback.dueMinute=String(BigInt(timer.mixed.city.heatCallback.dueMinute)+1n);
   for(const [buffer,message] of [[before.subarray(0,before.length>>1),en.invalidSave],[Buffer.from(JSON.stringify(pack)),en.incompatibleSave],
    [Buffer.from(JSON.stringify(producer)),en.invalidSave],[Buffer.from(JSON.stringify(timer)),en.invalidSave]] as const){
    const upload=page.getByLabel(en.uploadSave,{exact:true});await expect(upload).toBeEnabled();
    await upload.setInputFiles({name:'rejected-city.json',mimeType:'application/json',buffer:Buffer.from(buffer)});
    await expect(page.getByTestId('save-feedback')).toContainText(message);
    await expect(page.locator('.decision-dialog')).toHaveCount(0);
    expect((await owner.ready()).worldEpoch).toBe(epoch);
   }
   const directory=mkdtempSync(join(tmpdir(),'city-oversize-')),large=join(directory,'large.json');
   try{
    writeFileSync(large,'x');truncateSync(large,256*1024*1024+1);
    const upload=page.getByLabel(en.uploadSave,{exact:true});await expect(upload).toBeEnabled();await upload.setInputFiles(large);
    await expect(page.getByTestId('save-feedback')).toHaveText(en.saveTooLarge);
   }finally{rmSync(directory,{recursive:true,force:true});}
   await closePanel(page);
   await exact(before,base,'rejections keep the world');
  });

  await test.step('Graceful restart keeps the exact development build minute',async()=>{
   await step('development build minute');
   await exact(siteBytes,site,'build minute');
   await sessions.restartCheckpoint(worldServer,peers,'graceful restart');
   await ready(page);await ready(peer,'ja');
   await exact(siteBytes,site,'after graceful restart');
  });

  await test.step('A killed server recovers from its last checkpoint and replays the lost minutes',async()=>{
   await step('minute after the build');
   const checkpointed=(await owner.ready()).tick;
   expect((await page.request.post(`/api/saves/checkpoint/save?expectedWorldEpoch=${(await owner.ready()).worldEpoch}`)).ok()).toBe(true);
   await step('lost minute 1');await step('lost minute 2');
   const lost=(await owner.ready()).tick;
   await sessions.restartCheckpoint(worldServer,peers,'crash recovery',true);
   await ready(page);await ready(peer,'ja');
   // Periodic checkpoints may have kept a later minute; never an earlier one.
   const recovered=BigInt((await owner.ready()).tick);
   test.info().annotations.push({type:'crash-recovery',description:`checkpointed ${checkpointed}, killed at ${lost}, recovered ${recovered}`});
   expect(recovered).toBeGreaterThanOrEqual(BigInt(checkpointed));expect(recovered).toBeLessThanOrEqual(BigInt(lost));
   await peer.screenshot({path:evidence('city-continuation-ja-recovered')});
   for(let t=recovered;t<minute(expected);t++)await step(`continuation minute ${t+1n}`);
   await exact(expectedBytes,expected,'uninterrupted hour after the crash');
  });

  await test.step('The backup restores independently and replays the build minute',async()=>{
   await openPanel(page,'saves');await page.getByLabel(en.saveSlot,{exact:true}).selectOption('slot2');
   const replaced=String(BigInt((await owner.ready()).worldEpoch)+1n);
   await button(en.loadGame).click();await button(en.confirmLoad).click();
   await expect.poll(async()=>(await owner.ready()).worldEpoch).toBe(replaced);
   await closePanel(page);await ready(page);await ready(peer,'ja');
   await exact(before,base,'restored backup');
   await step('restored build minute');
   await exact(siteBytes,site,'restored build minute');
   await page.screenshot({path:evidence('city-continuation-en-restored')});
  });
  expect(errors).toEqual([]);
 }finally{await context.close();}
});
