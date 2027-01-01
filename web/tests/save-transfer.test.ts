import { downloadSave, importLines, saveRequest, SaveError } from '../src/lib/save-transfer.ts';
function assert(value:unknown):asserts value {if(!value)throw new Error('Assertion failed');}
async function rejects(action:()=>Promise<unknown>,code:string) {
  try {await action();throw new Error('Unsupported save accepted');}
  catch(error){assert(error instanceof SaveError&&error.code===code);}
}
Deno.test('unsupported save and unavailable writer codes reach the presentation layer intact',async()=>{
  const original=globalThis.fetch;
  try {
    globalThis.fetch=()=>Promise.resolve(Response.json({code:'incompatibleSave'},{status:400}));
    await rejects(()=>saveRequest('upload','1',new File(['{"saveVersion":1}'],'old.json')),'incompatibleSave');
    globalThis.fetch=()=>Promise.resolve(Response.json({code:'savingUnavailable'},{status:409}));
    await rejects(()=>downloadSave('slot1'),'savingUnavailable');
    globalThis.fetch=url=>Promise.resolve(Response.json({code:url==='/api/saves/slot2/download'?'missingSave':'other'},{status:404}));
    await rejects(()=>downloadSave('slot2'),'missingSave');
    globalThis.fetch=()=>Promise.resolve(Response.json({code:'savingUnavailable'},{status:409}));
    await rejects(()=>saveRequest('slot1/save','1'),'savingUnavailable');
    globalThis.fetch=()=>Promise.resolve(Response.json({code:'invalidSave',detail:'Invalid city identity graph.'},{status:400}));
    await saveRequest('slot1/load','1').then(()=>assert(false),error=>assert(error.code==='invalidSave'&&error.detail==='Invalid city identity graph.'));
    globalThis.fetch=()=>Promise.resolve(Response.json({code:'mapTooLarge',maximumCells:65536},{status:413}));
    await rejects(()=>saveRequest('slot1/load','1'),'mapTooLarge');
    globalThis.fetch=()=>Promise.resolve(Response.json({code:'outOfMemory'},{status:503}));
    await rejects(()=>saveRequest('upload','1',new File(['{}'],'city.json')),'outOfMemory');
  } finally {globalThis.fetch=original;}
});
Deno.test('oversized save input is rejected before a transfer begins',async()=>{
  const original=globalThis.fetch;let calls=0;
  try {
    globalThis.fetch=()=>{calls++;throw new Error('Unexpected transfer');};
    await rejects(()=>saveRequest('upload','1',Object.defineProperty(new File(['x'],'large.json'),'size',{value:256*1024*1024+1})),'saveTooLarge');
    assert(calls===0);
  } finally {globalThis.fetch=original;}
});
Deno.test('import progress lines are taken only when complete, across partial responses',()=>{
  const first=importLines('{"progress":{"phase":"read","fraction":0}}\n{"progress":{"ph',0);
  assert(first.lines.length===1&&(first.lines[0].progress as {phase:string}).phase==='read');
  const text='{"progress":{"phase":"read","fraction":0}}\n{"progress":{"phase":"map","fraction":0.1}}\n\n{"result":{"digest":"x"}}\n';
  const rest=importLines(text,first.offset);
  assert(rest.lines.length===2&&(rest.lines[0].progress as {phase:string}).phase==='map'&&(rest.lines[1].result as {digest:string}).digest==='x');
  assert(rest.offset===text.length&&importLines(text,rest.offset).lines.length===0);
});
