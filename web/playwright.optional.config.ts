import { browserArtifacts, failureArtifacts } from './tests/browser/artifact-config.ts';
import { writeOptionalPluginSets } from './tests/helpers/optional-plugin-sets.ts';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { defineConfig } from '@playwright/test';
const fixtureRoot=mkdtempSync(join(tmpdir(),'freetrain-optional-browser-'));
const sets=writeOptionalPluginSets(fixtureRoot);
// Dependency order: server startup prepares source sets in --plugin-dir order and fixture-two depends on fixture-one.
let selected=[sets.one,sets.two];
if(process.env.FREETRAIN_ONLINE_OPTIONAL_PREPARED==='1') {
  // Prepare offline with the managed converter, then serve only the prepared output (sources removed).
  const printed=execFileSync('dotnet',['run','--project','../src/FreeTrain.Online.Plugins.Cli','-c','Release','--no-build','--no-restore','--',
    'prepare',...selected,'--output',join(fixtureRoot,'distribution')],{encoding:'utf8'});
  selected=[...printed.matchAll(/^Prepared \S+ .* -> (.+)$/gm)].map(m=>m[1]);
  if(selected.length!==2) throw new Error(`expected two prepared optional sets:\n${printed}`);
  rmSync(sets.one,{recursive:true});rmSync(sets.two,{recursive:true});
}
const port=Number(process.env.FREETRAIN_ONLINE_OPTIONAL_TEST_PORT??'5092');
const serverURL=`http://127.0.0.1:${port}`, webURL=`http://127.0.0.1:${port+1}`;
export default defineConfig({...browserArtifacts(),
  testDir:'./tests/browser',testMatch:'optional-content.spec.ts',workers:1,use:{...failureArtifacts,baseURL:webURL,viewport:{width:600,height:800}},
  webServer:[
    {command:`deno run -A scripts/log-browser-process.ts optional-backend -- dotnet run --project ../src/FreeTrain.Online.Server -c Release --no-build --no-restore --no-launch-profile -- --urls ${serverURL} --plugin-dir "${selected[0]}" --plugin-dir "${selected[1]}"`,
     env:{FreeTrainOnline__Saves__Directory:join(fixtureRoot,'saves'),FREETRAIN_PLUGIN_CACHE:join(fixtureRoot,'plugin-cache')},url:`${serverURL}/health`,reuseExistingServer:false},
    {command:`deno run -A scripts/log-browser-process.ts optional-preview -- deno task preview --port ${port+1} --strictPort`,env:{FREETRAIN_ONLINE_API_TARGET:serverURL},url:webURL,reuseExistingServer:false},
  ],
});
