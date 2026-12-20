import {build} from 'vite';
import { bundledProfilesData } from '../tests/helpers/prepared-content.ts';

const serverBundle = Deno.args[1] === 'cjs';
// Use the installed/pinned bundler. No test harness is shipped in web/dist.
const result=await build({configFile:false,logLevel:'error',
 define: serverBundle ? {} : { __FREETRAIN_TEST_PROFILES__: JSON.stringify(bundledProfilesData()) },
 build:{write:false,minify:false,
 lib:{entry:Deno.args[0]??'tests/helpers/train-rendering-harness.ts',formats:[serverBundle?'cjs':'es']}}});
const outputs=Array.isArray(result)?result:[result];
for(const output of outputs)if('output' in output)for(const chunk of output.output)if(chunk.type==='chunk'&&chunk.isEntry)console.log(chunk.code);
