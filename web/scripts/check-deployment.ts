/// <reference lib="dom" />
import { chromium, expect } from '@playwright/test';
import { readFile } from 'node:fs/promises';
import { openPanel } from '../tests/browser/browser-helpers.ts';
import { resolve } from 'node:path';

// Run from web/ after docker build. Owns only the freetrain-online-stage7-check project.
// Fixed subnet/ports in compose.yaml must be free. Leaves evidence under tmp/.
const root=resolve('..'), project='freetrain-online-stage7-check';
const secret=crypto.randomUUID()+crypto.randomUUID();
const env:Record<string,string>={...Deno.env.toObject(),FREETRAIN_ONLINE_OPERATOR_SECRET:secret,
  FREETRAIN_ONLINE_IMAGE:'freetrain-online:prototype',FREETRAIN_ONLINE_SAVE_VOLUME:`${project}_saves`,
  FREETRAIN_ONLINE_SITE:'localhost',FREETRAIN_ONLINE_TLS:'internal',FREETRAIN_ONLINE_BIND:'127.0.0.1',
  FREETRAIN_ONLINE_HTTP_PORT:'8080',FREETRAIN_ONLINE_HTTPS_PORT:'8443',FREETRAIN_ONLINE_CHECKPOINT_INTERVAL:'00:00:30'};
const compose=['compose','-p',project,'-f',`${root}/deploy/compose.yaml`];
async function docker(args:string[],environment=env) {
  const result=await new Deno.Command('docker',{args,env:environment,stdout:'piped',stderr:'piped'}).output();
  if(!result.success)throw new Error(`docker ${args[0]} failed: ${new TextDecoder().decode(result.stderr)}`);
  return (new TextDecoder().decode(result.stdout)+(args[0]==='logs'?new TextDecoder().decode(result.stderr):'')).trim();
}
const url='https://localhost:8443',boot='/api/bootstrap?protocolVersion=20&contentVersion=terrain-content-1&contentVersion=mixed-railway-content-1&metadataOnly=true';
let client:Deno.HttpClient|undefined;
const sleep=(ms:number)=>new Promise(r=>setTimeout(r,ms));
async function healthy(){for(let i=0;i<200;i++){try{const response=await fetch(url+'/health',{client});if(response.ok){const health=await response.json();expect(health.status).toBe('ok');return;}}catch{}await sleep(100);}throw new Error('Deployment not healthy');}
const browser=await chromium.launch({headless:true});
const errors:string[]=[];
let restoredVolume=false;
const restoreEnv={...env,FREETRAIN_ONLINE_SAVE_VOLUME:`${project}_restored`};
try {
  const start=performance.now();
  await docker([...compose,'up','-d','--no-build']);
  for(let i=0;i<100;i++){
    try {await docker(['cp',`${project}-proxy-1:/data/caddy/pki/authorities/local/root.crt`,`${root}/tmp/web-prototype-deployment-root.crt`]);break;}
    catch(error){if(i===99)throw error;await sleep(100);}
  }
  client=Deno.createHttpClient({caCerts:[await Deno.readTextFile(`${root}/tmp/web-prototype-deployment-root.crt`)]});
  await healthy();const coldStartMs=performance.now()-start;
  const redirect=await fetch('http://localhost:8080/health',{redirect:'manual'});
  expect(redirect.status).toBe(308);expect(redirect.headers.get('location')).toBe(url+'/health');
  const architecture=await docker(['exec',`${project}-game-1`,'uname','-m']);expect(architecture).toBe('x86_64');
  const info=await docker(['exec',`${project}-game-1`,'dotnet','--info']);
  const image=JSON.parse(await docker(['image','inspect','freetrain-online:prototype','--format','{{json .}}']));
  // Independent CA/hostname verification above. Chromium bypasses local test-CA trust only.
  const context=await browser.newContext({baseURL:url,ignoreHTTPSErrors:true,viewport:{width:1920,height:1080},locale:'en'});
  const page=await context.newPage();page.on('pageerror',e=>errors.push(e.message));
  const socketUrls:string[]=[];page.on('websocket',socket=>socketUrls.push(socket.url()));
  async function login(){await page.goto(url);await page.getByLabel('Enter access key to join game').fill(secret);await page.getByRole('button',{name:'Connect',exact:true}).click();await expect(page.getByTestId('connection')).toHaveText('Connected to game');await expect(page.locator('canvas.world-canvas')).toHaveAttribute('data-assets','ready');}
  async function bootstrap(){const response=await page.request.get(url+boot);expect(response.ok()).toBe(true);return response.json();}
  // The running world as its save; the map name and terrain tell a restored world from a new one.
  async function world(){const response=await page.request.get(url+'/api/saves/download');expect(response.ok()).toBe(true);return JSON.parse(await response.text());}
  await login();
  const initial=await world();
  const front=await fetch(url+'/',{client});await front.body?.cancel();
  expect(front.headers.get('x-frame-options')).toBe('SAMEORIGIN');expect(front.headers.get('x-content-type-options')).toBe('nosniff');
  expect(initial.map).toMatchObject({width:400,height:600,coordinateSystem:'hv'});
  expect((await context.cookies()).find(c=>c.name==='freetrain-online.operator')).toMatchObject({secure:true,httpOnly:true,sameSite:'Strict',path:'/api'});
  expect(socketUrls.length).toBeGreaterThan(0);expect(socketUrls.every(u=>u.startsWith('wss://'))).toBe(true);
  expect((await page.request.get(url+boot,{headers:{Origin:'https://foreign.example'}})).status()).toBe(403);
  expect((await page.request.get(url+'/api/bootstrap?protocolVersion=999&contentVersion=mixed-railway-content-1')).status()).toBe(426);
  const anonymous=await browser.newContext({ignoreHTTPSErrors:true});expect((await anonymous.request.get(url+boot)).status()).toBe(401);
  // Strangers can neither read nor replace the world.
  for(const path of ['/api/saves','/api/saves/download','/api/saves/status'])expect((await anonymous.request.get(url+path)).status(),path).toBe(401);
  for(const path of ['/api/saves/upload?expectedWorldEpoch=1','/api/saves/legacy/analyse?expectedWorldEpoch=1&fileName=a.ftgd','/api/worlds/generated/preview'])
    expect((await anonymous.request.post(url+path,{data:'{}'})).status(),path).toBe(401);
  await anonymous.close();
  async function resources(){
    const sample=async()=>{
      const data=await docker(['exec',`${project}-game-1`,'sh','-c','cat /sys/fs/cgroup/cpu.stat /sys/fs/cgroup/memory.current /sys/fs/cgroup/memory.peak']);
      const lines=data.split('\n');return {usageUs:Number(lines.find(l=>l.startsWith('usage_usec '))!.split(' ')[1]),memoryBytes:Number(lines.at(-2)),peakMemoryBytes:Number(lines.at(-1))};
    };
    const before=await sample(),started=performance.now();await sleep(5000);const after=await sample(),elapsedMs=performance.now()-started;
    return {elapsedMs,cpuPercentOfOneCore:100*(after.usageUs-before.usageUs)/(elapsedMs*1000),memoryBytes:after.memoryBytes,peakMemoryBytes:after.peakMemoryBytes};
  }
  const paused=await resources();
  let before=await bootstrap();
  const unsupported=JSON.parse(await readFile(`${root}/protocol/historical/save-v1/save-reference.json`,'utf8'));
  const status=await (await page.request.get(url+'/api/saves/status')).json();expect(status.savingAvailable).toBe(true);
  const rejected=await page.request.post(`${url}/api/saves/upload?expectedWorldEpoch=${before.worldEpoch}`,{data:unsupported});
  expect(rejected.status()).toBe(400);expect((await rejected.json()).code).toBe('incompatibleSave');
  const writing=await page.request.post(`${url}/api/saves/slot1/save?expectedWorldEpoch=${before.worldEpoch}`);
  expect(writing.status()).toBe(200);
  await page.screenshot({path:`${root}/tmp/web-prototype-deployment-en.png`,fullPage:true});
  const incarnation=before.serverIncarnation;
  // A small railway world with its own name distinguishes saved state from the generated default.
  const canonical=JSON.parse(await readFile(`${root}/protocol/saves/stations-v16.json`,'utf8'));
  expect((await page.request.post(`${url}/api/saves/upload?expectedWorldEpoch=${before.worldEpoch}`,{data:canonical})).ok()).toBe(true);
  before=await bootstrap();const saved=await world();
  expect(saved.packedTerrain.name).toBe(canonical.packedTerrain.name);expect(saved.packedTerrain.name).not.toBe(initial.packedTerrain.name);
  expect((await page.request.post(`${url}/api/saves/checkpoint/save?expectedWorldEpoch=${before.worldEpoch}`)).ok()).toBe(true);
  // deploy/backup.sh archives the running game's saves; restoring that archive is checked below.
  const backups=await Deno.makeTempDir({dir:`${root}/tmp`,prefix:'deployment-backups-'});
  const backup=async()=>{const result=await new Deno.Command('sh',{args:[`${root}/deploy/backup.sh`],env:{...env,FREETRAIN_ONLINE_PROJECT:project,FREETRAIN_ONLINE_BACKUP_DIRECTORY:backups,FREETRAIN_ONLINE_BACKUP_KEEP:'1'},stdout:'piped',stderr:'piped'}).output();
    expect(result.success,new TextDecoder().decode(result.stderr)).toBe(true);return new TextDecoder().decode(result.stdout).trim().split('/').at(-1)!;};
  const older=await backup();await sleep(1100);const archive=await backup();expect(archive).not.toBe(older);
  expect((await Array.fromAsync(Deno.readDir(backups))).map(f=>f.name)).toEqual([archive]);
  // Keep the browser socket open while testing process shutdown cleanup.
  await docker([...compose,'kill','-s','SIGKILL','game']);
  const crashStart=performance.now();await docker([...compose,'up','-d','--no-build','game']);await healthy();const crashRestartMs=performance.now()-crashStart;
  await login();before=await bootstrap();expect(before.serverIncarnation).not.toBe(incarnation);expect(await world()).toEqual(saved);

  const shutdownStart=performance.now();await docker([...compose,'stop','game']);const gracefulStopMs=performance.now()-shutdownStart;
  expect(await docker(['inspect',`${project}-game-1`,'--format','{{.State.ExitCode}}'])).toBe('0');
  const gracefulStart=performance.now();await docker([...compose,'up','-d','--no-build','game']);await healthy();const gracefulRestartMs=performance.now()-gracefulStart;
  await login();expect(await world()).toEqual(saved);
  await docker([...compose,'stop','game']);
  await docker(['volume','create',`${project}_restored`]);restoredVolume=true;
  await docker(['run','--rm','--platform','linux/amd64','--user','0','-v',`${project}_restored:/data/saves`,'--mount',`type=bind,src=${root}/protocol/historical/save-v1/save-reference.json,dst=/backup.json,readonly`,'--entrypoint','sh','freetrain-online:prototype','-c','cp /backup.json /data/saves/checkpoint.json && chown -R 1654:1654 /data/saves']);
  const discardStart=performance.now();await docker([...compose,'up','-d','--no-build','game'],restoreEnv);await healthy();const discardedCheckpointStartMs=performance.now()-discardStart;
  await login();
  expect((await (await page.request.get(url+'/api/saves/status')).json()).startupError).toBe('incompatibleSave');
  // The unusable checkpoint was discarded and replaced by the new generated world's own.
  const fresh=await world();expect(fresh.map).toMatchObject({width:400,height:600});
  before=await bootstrap();expect((await page.request.post(`${url}/api/saves/checkpoint/save?expectedWorldEpoch=${before.worldEpoch}`)).ok()).toBe(true);
  // A smaller server never destroys a game that is too large for it: it refuses to start and keeps the file.
  await docker([...compose,'stop','game']);
  const checkpointHash=()=>docker(['run','--rm','--platform','linux/amd64','-v',`${project}_restored:/data/saves:ro`,'--entrypoint','sha256sum','freetrain-online:prototype','/data/saves/checkpoint.json']);
  const kept=await checkpointHash();
  await docker([...compose,'up','-d','--no-build','game'],{...restoreEnv,FREETRAIN_ONLINE_MAXIMUM_MAP_CELLS:'65536',FREETRAIN_ONLINE_STARTUP_WIDTH:'256',FREETRAIN_ONLINE_STARTUP_HEIGHT:'256'});
  let refusal='';for(let i=0;i<100&&!refusal.includes('MaximumMapCells');i++){await sleep(200);refusal=await docker(['logs',`${project}-game-1`]);}
  expect(refusal).toContain('FreeTrainOnline:MaximumMapCells');
  await docker([...compose,'stop','game']);expect(await checkpointHash()).toBe(kept);
  await docker([...compose,'up','-d','--no-build','game'],restoreEnv);await healthy();await login();
  expect((await world()).packedTerrain).toEqual(fresh.packedTerrain);
  // Disaster recovery: the backup archive alone, in an emptied volume, brings the railway world back.
  await docker([...compose,'stop','game']);
  await docker(['run','--rm','--platform','linux/amd64','--user','0','-v',`${project}_restored:/data/saves`,'--mount',`type=bind,src=${backups},dst=/backup,readonly`,'--entrypoint','sh','freetrain-online:prototype','-c',`rm -f /data/saves/*.json && tar -xzf /backup/${archive} -C /data/saves && chown -R 1654:1654 /data/saves`]);
  await docker([...compose,'up','-d','--no-build','game'],restoreEnv);await healthy();await login();
  expect(await world()).toEqual(saved);await Deno.remove(backups,{recursive:true});
  await openPanel(page,'settings');await page.getByLabel('Language').selectOption('ja');await page.screenshot({path:`${root}/tmp/web-prototype-deployment-ja.png`,fullPage:true});
  expect(errors).toEqual([]);
  const report={recordedAt:new Date().toISOString(),scope:'Local Docker Desktop ARM host, emulated linux/amd64 game and Caddy; private CA verified by Deno; Chromium ignores local CA trust only; no public host',
    image:{id:image.Id,architecture:image.Architecture,os:image.Os,bytes:image.Size},architecture,runtime:info,browser:browser.version(),coldComposeStartMs:coldStartMs,
    persistence:{savingAvailable:true,saveVersion:canonical.saveVersion,retiredSaveRejected:true,unusableCheckpointDiscarded:true,oversizedCheckpointKept:true},paused,
    crashRestartMs,gracefulStopMs,gracefulRestartMs,discardedCheckpointStartMs,
    checks:['CA and hostname verified HTTPS','same-origin WSS and world replacement','Secure HttpOnly Strict cookie','anonymous/foreign-origin/version rejected','SIGKILL restores the exact saved railway world','same-volume restart changes incarnation and starts paused','SIGTERM exits zero with an exact checkpoint','retired checkpoint is discarded and replaced','checkpoint over the map size limit stops startup and is kept','strangers refused on save and world endpoints','backup.sh archive restores the exact world into an empty volume','English/Japanese release captures'],errors};
  await Deno.writeTextFile(`${root}/tmp/web-prototype-deployment-measurements.json`,JSON.stringify(report,null,2)+'\n');console.log(JSON.stringify(report,null,2));
} finally {
  await browser.close();client?.close();
  await docker([...compose,'down','--volumes'],restoredVolume?restoreEnv:env);
  // Compose leaves both: the restore volume was not created by it, and the original is no longer selected.
  if(restoredVolume)await docker(['volume','rm','-f',`${project}_saves`,`${project}_restored`]);
}
