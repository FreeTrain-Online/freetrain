import { creditFor, loadEnabledContent, type PluginPack } from '../src/lib/optional-content.ts';
import { sha256 } from '../src/lib/content-recipes.ts';
function assert(value:unknown):asserts value {if(!value)throw new Error('Assertion failed');}
const hex='a'.repeat(64),url=`/api/content/synthetic/${hex}/catalog.json`;
const catalog={schemaVersion:2,packId:'synthetic',version:'1',source:{revision:'synthetic'},renderRecipes:[],surfaceSets:{},masks:{}};
const bytes=new TextEncoder().encode(JSON.stringify(catalog));
async function pack():Promise<PluginPack>{return {id:'synthetic',version:'1',hash:hex,catalogHash:await sha256(bytes),catalogUrl:url,profile:'synthetic',sourceRevision:'synthetic',
  credits:{defaultLocale:'ja',locales:{en:{button:'Credits',title:'Credits',text:'Original fixture'},ja:{button:'謝辞',title:'謝辞',text:'検証用'}}},notices:[]};}
Deno.test('enabled catalogs are hash-verified and credits follow the selected locale with pack fallback',async()=>{
  const p=await pack(),original=globalThis.fetch;
  globalThis.fetch=async input=>new Response(String(input)==='/api/content'?JSON.stringify({setHash:hex,packs:[p]}):bytes);
  try{const c=await loadEnabledContent(hex,new AbortController().signal);assert(c.packs.length===1);assert(creditFor(c.packs[0],'en').text==='Original fixture');assert(creditFor(c.packs[0],'en-AU').text==='Original fixture');assert(creditFor(c.packs[0],'fr').text==='検証用');}
  finally{globalThis.fetch=original;}
});
Deno.test('descriptor drift, stale catalog bytes, foreign URLs and duplicate identities reject the complete set',async()=>{
  for(const mutation of ['descriptor','bytes','url','duplicate','credits']){
    const p=await pack(),original=globalThis.fetch;
    const descriptor={setHash:mutation==='descriptor'?'b'.repeat(64):hex,packs:mutation==='duplicate'?[p,p]:[p]};
    if(mutation==='url')p.catalogUrl='https://example.org/catalog.json';
    if(mutation==='credits')delete p.credits.locales.ja;
    globalThis.fetch=async input=>new Response(String(input)==='/api/content'?JSON.stringify(descriptor):mutation==='bytes'?'{}':bytes);
    let rejected=false;
    try{await loadEnabledContent(hex,new AbortController().signal);}catch{rejected=true;}finally{globalThis.fetch=original;}
    assert(rejected);
  }
});
Deno.test('base-only descriptor exposes no optional credits or catalog requests',async()=>{
  const original=globalThis.fetch;let calls=0;
  globalThis.fetch=async()=>{calls++;return new Response(JSON.stringify({setHash:hex,packs:[]}));};
  try{const c=await loadEnabledContent(hex,new AbortController().signal);assert(c.packs.length===0&&c.music.length===0&&calls===1);}finally{globalThis.fetch=original;}
});

Deno.test('optional music is admitted with its catalog and exact MIDI recording binding', async () => {
  const mediaRoot = url.slice(0, -'catalog.json'.length);
  const source = {url: mediaRoot + 'source.mid', bytes: 42, sha256: hex};
  const recording = {id: 'song', url: mediaRoot + 'song.opus', bytes: 200, sha256: hex,
    sourceSha256: source.sha256, periodFrames: 48000, marginFrames: 4800};
  const contribution = {id: 'song', pluginId: 'music', type: 'bgm', sourcePath: 'plugins/music/plugin.xml',
    declaration: {children: [{tag: 'name', text: 'Song'}, {tag: 'author', text: 'Author'}, {tag: 'href', text: 'source.mid'}]}};
  for (const change of ['none', 'foreign', 'source'] as const) {
    const audio = {...recording};
    if (change === 'foreign') audio.url = '/api/content/foreign/' + hex + '/song.opus';
    if (change === 'source') audio.sourceSha256 = 'b'.repeat(64);
    const fixture = {...catalog, contributions: [contribution], musicTracks: [audio],
      assets: [{path: 'plugins/music/source.mid', native: source}]};
    const data = new TextEncoder().encode(JSON.stringify(fixture));
    const p = {...await pack(), catalogHash: await sha256(data)};
    const original = globalThis.fetch;
    globalThis.fetch = async input => new Response(String(input) === '/api/content'
      ? JSON.stringify({setHash: hex, packs: [p]}) : data);
    try {
      const result = await loadEnabledContent(hex, new AbortController().signal).catch(() => undefined);
      if (change === 'none') {
        assert(result?.music.length === 1);
        assert(result.music[0].name === 'Song' && result.music[0].author === 'Author');
        assert(result.music[0].track.packId === p.id && result.music[0].track.url === recording.url);
      } else {
        assert(result === undefined);
      }
    } finally { globalThis.fetch = original; }
  }
});
