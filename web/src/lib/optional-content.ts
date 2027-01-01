import { IncompatibleWorldError } from './world-identity.ts';
import { matchLocale } from './locale-matching.ts';
import { PluginContentError, sha256, validateCatalog, type RenderCatalog } from './content-recipes.ts';
import { consumeInitialContentIndex } from './content-profiles.ts';
import { rememberBrowse } from './pack-catalogs.ts';
import { catalogMusic, type MusicEntry } from './bgm.ts';

export interface PluginCredit { title: string; text: string }
export interface PluginPack {
  id: string; version: string; hash: string; catalogHash: string; catalogUrl: string;
  sourceRevision: string; profile: string;
  /** A loader-prepared pack's browse document: what a browser needs without the full catalog. */
  browseUrl?: string | null; browseHash?: string | null;
  credits: { defaultLocale: string; locales: Record<string,PluginCredit> };
  notices: { path: string; url: string; sha256: string }[];
}
export interface EnabledContent { setHash: string; packs: PluginPack[]; music: MusicEntry[] }
export function pluginSetTitle(credits: PluginPack['credits'], locale: string): string {
  return credits.locales[matchLocale(locale, Object.keys(credits.locales)) ?? credits.defaultLocale].title;
}

type ContentLoadStage = 'index-fetch'|'index-parse'|'index-validation'|'descriptor-validation'|'catalog-fetch'|'catalog-hash'|'catalog-parse'|'catalog-validation'|'notice-validation'|'music-validation';
function reportContentLoadFailure(setHash:string, packId:string|undefined, stage:ContentLoadStage, error:unknown) {
  if(error instanceof DOMException && error.name==='AbortError')return;
  const reason=error instanceof Error?error.message:String(error);
  // Best effort only: the original failure remains authoritative, and reporting must
  // never delay reconnect. The server bounds, binds to its current set and
  // deduplicates these reports before writing them to the operator terminal.
  const pluginId=error instanceof PluginContentError?error.pluginId:undefined;
  const contributionId=error instanceof PluginContentError?error.contributionId:undefined;
  void fetch('/api/content/client-failure',{method:'POST',credentials:'same-origin',cache:'no-store',keepalive:true,
    headers:{'Content-Type':'application/json'},body:JSON.stringify({setHash,packId,pluginId,contributionId,stage,reason}),signal:AbortSignal.timeout(2000)}).catch(()=>{});
}

/** The server's bootstrap pins the complete selected set. The browser cannot add local packs. */
export async function loadEnabledContent(expectedHash: string, signal: AbortSignal): Promise<EnabledContent> {
  let stage:ContentLoadStage='index-fetch',content:EnabledContent;
  try {
    const cached = consumeInitialContentIndex(expectedHash);
    if (cached) {
      content = cached as EnabledContent;
    } else {
      const response = await fetch('/api/content', {signal, credentials:'same-origin',cache:'no-store'});
      if(!response.ok) throw new Error('Enabled content unavailable');
      stage='index-parse'; content=await response.json();
    }
    stage='index-validation';
    if(!/^[0-9a-f]{64}$/.test(expectedHash) || content.setHash!==expectedHash || !Array.isArray(content.packs)) throw new IncompatibleWorldError('Enabled content changed');
  } catch(error) {
    reportContentLoadFailure(expectedHash,undefined,stage,error);throw error;
  }
  const ids=new Set<string>();
  const music = await Promise.all(content.packs.map(async pack=>{
    let packStage:ContentLoadStage='descriptor-validation';
    try {
      if(!/^[a-z0-9][a-z0-9._-]{0,95}$/.test(pack.id) || ids.has(pack.id) || !/^[0-9a-f]{64}$/.test(pack.hash) || !/^[0-9a-f]{64}$/.test(pack.catalogHash) ||
         !new RegExp(`^/api/content/${pack.id.replaceAll('.', '\\.')}/[0-9a-f]{64}/catalog\\.json$`).test(pack.catalogUrl) || /[?#%\\]|(^|\/)\.\.?($|\/)/.test(pack.catalogUrl))
        throw new IncompatibleWorldError('Invalid enabled pack');
      ids.add(pack.id);
      for(const locale of ['en','ja',pack.credits.defaultLocale]) {
        const c=pack.credits.locales[locale];
        if(!c || !c.title?.trim() || !c.text?.trim()) throw new IncompatibleWorldError('Incomplete plugin credits');
      }
      packStage='catalog-fetch';
      // C1: a pack's browse document replaces its catalog (172 MB for AdditionalPluginSet); recipe
      // shards load on first use and are validated then (pack-catalogs.ts).
      const browse=!!pack.browseUrl;
      if(browse&&(!pack.browseHash||!/^[0-9a-f]{64}$/.test(pack.browseHash)||!pack.browseUrl!.startsWith(pack.catalogUrl.slice(0,-'catalog.json'.length))||/[?#%\\]|(^|\/)\.\.?($|\/)/.test(pack.browseUrl!)))
        throw new IncompatibleWorldError('Invalid enabled pack');
      const catalogResponse=await fetch(browse?pack.browseUrl!:pack.catalogUrl,{signal,credentials:'same-origin'});
      if(!catalogResponse.ok) throw new Error('Enabled catalog unavailable');
      const bytes=new Uint8Array(await catalogResponse.arrayBuffer());
      packStage='catalog-hash';
      if(await sha256(bytes)!==(browse?pack.browseHash:pack.catalogHash)) throw new IncompatibleWorldError('Enabled catalog hash mismatch');
      packStage='catalog-parse';
      const catalog:RenderCatalog=JSON.parse(new TextDecoder().decode(bytes));
      packStage='catalog-validation';
      if(browse){
        if(catalog.schemaVersion!==1||catalog.packId!==pack.id||catalog.version!==pack.version) throw new IncompatibleWorldError('Invalid enabled browse document');
        rememberBrowse(pack, catalog);
      }else validateCatalog(catalog,pack,content.packs.map(p=>p.catalogUrl.slice(0,-'catalog.json'.length)));
      packStage='notice-validation';
      for(const notice of pack.notices) if(!notice.url.startsWith(pack.catalogUrl.slice(0,-'catalog.json'.length)) || /[?#%\\]|(^|\/)\.\.?($|\/)/.test(notice.url)) {
        const plugin=catalog.plugins?.find(candidate=>notice.path.startsWith(`plugins/${candidate.id}/`));
        throw new PluginContentError('Invalid plugin notice',plugin?.id);
      }
      packStage='music-validation';
      return catalogMusic(catalog, pack.catalogUrl.slice(0, -'catalog.json'.length));
    } catch(error) {
      reportContentLoadFailure(expectedHash,typeof pack.id==='string'?pack.id:undefined,packStage,error);throw error;
    }
  }));
  return { setHash: content.setHash, packs: content.packs, music: music.flat() };
}
