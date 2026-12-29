// Original synthetic optional plugin sets for playwright.optional.config.ts; no sibling checkout or non-free art.
// Replaces the retired scripts/tests/test_optional_preparation.py --write-fixtures.
// The sets keep that writer's IDs, credits, notice, dependencies and 3x2 picture, adapted
// to current authoring rules: UTF-8 declarations, RGB8 PNG art instead of BMP, and a land category.
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { crc32, deflateSync } from 'node:zlib';

type RGB=readonly [number,number,number];

// Independent 3x2 picture: magenta key, a special night light and opaque RGB.
const PIXELS:readonly (readonly RGB[])[]=[[[255,0,255],[8,0,0],[100,80,60]],[[0,8,0],[0,0,8],[255,0,255]]];

function chunk(type:string,data:Uint8Array):Uint8Array {
  const out=new Uint8Array(12+data.length),view=new DataView(out.buffer);
  view.setUint32(0,data.length);out.set(new TextEncoder().encode(type),4);out.set(data,8);
  view.setUint32(8+data.length,crc32(out.subarray(4,8+data.length))>>>0);
  return out;
}

export function syntheticPng(pixels:readonly (readonly RGB[])[]=PIXELS):Uint8Array {
  const width=pixels[0].length,height=pixels.length,header=new Uint8Array(13),view=new DataView(header.buffer);
  view.setUint32(0,width);view.setUint32(4,height);header.set([8,2,0,0,0],8); // 8-bit RGB, no interlace
  const raw=Uint8Array.from(pixels.flatMap(row=>[0,...row.flat()]));
  const parts=[Uint8Array.from([0x89,0x50,0x4e,0x47,0x0d,0x0a,0x1a,0x0a]),chunk('IHDR',header),
    chunk('IDAT',new Uint8Array(deflateSync(raw))),chunk('IEND',new Uint8Array())];
  const out=new Uint8Array(parts.reduce((n,p)=>n+p.length,0));let at=0;
  for(const part of parts){out.set(part,at);at+=part.length;}
  return out;
}

export function writeOptionalPluginSet(parent:string,identity='fixture-one',plugin='synthetic-one',dependency='system',extra=''):string {
  const root=join(parent,identity),directory=join(root,'plugins',plugin);
  const name=identity.replace(/^fixture-/, '');
  mkdirSync(directory,{recursive:true});
  writeFileSync(join(root,'notice.txt'),'Original synthetic fixture, freely usable.\n');
  writeFileSync(join(root,'plugin-set.xml'),`<?xml version="1.0" encoding="utf-8"?>
<plugin-set schemaVersion="1" id="${identity}" version="1" profile="synthetic-v2">
 <plugins root="plugins" discovery="immediate-children"/>
 <credits defaultLocale="ja">
  <locale lang="en"><title>Fixture set ${name}</title><text>Original synthetic fixture.\nSecond paragraph.</text></locale>
  <locale lang="ja"><title>検証セット ${name}</title><text>検証用の画像。</text></locale>
 </credits><notice path="notice.txt"/>
</plugin-set>`);
  writeFileSync(join(directory,'sheet.png'),syntheticPng());
  writeFileSync(join(directory,'plugin.xml'),`<?xml version="1.0" encoding="utf-8"?>
<plug-in><title>Synthetic</title><author>Fixture author</author><depend on="${dependency}"/>
<contribution type="picture" id="${identity}-picture"><picture src="sheet.png"/></contribution>
<contribution type="land" id="${identity}-land"><class name="freetrain.contributions.land.StaticLandBuilder"/>
<sprite origin="0,0" size="3,2" offset="0"><picture ref="${identity}-picture"/></sprite><category byid="3001"/></contribution>${extra}</plug-in>`);
  return root;
}

// An opaque sheet that holds a road accessory's four sprites (two directions, behind and in front of traffic).
const ROAD_SHEET:readonly (readonly RGB[])[]=Array.from({length:128},()=>Array.from({length:128},()=>[200,40,40] as const));
export const ROAD_ACCESSORY='fixture-bus-stop';

// fixture-one also carries a fixed terrain map and a road accessory; fixture-two depends on fixture-one's plugin.
export function writeOptionalPluginSets(parent:string):{one:string,two:string} {
  mkdirSync(parent,{recursive:true});
  const map='<contribution type="terrainOnlyNewGame" id="fixture-map"><name>Prepared terrain</name><author>Fixture author</author>'
    +'<description>Original synthetic fixed map</description><image href="sheet.png"/><size>3,2</size><height>6</height><waterLevel>1</waterLevel></contribution>';
  const accessory='<contribution type="picture" id="fixture-road-picture"><picture src="road.png"/></contribution>'
    +`<contribution type="roadAccessory" id="${ROAD_ACCESSORY}"><name>Fixture bus stop</name><sprite><picture ref="fixture-road-picture"/></sprite></contribution>`;
  const localizations='<localizations schemaVersion="1" sourceLocale="en"><locale lang="ja">'
    +'<text field="title" source="Synthetic">検証プラグイン</text><text field="author" source="Fixture author">検証用の作者</text>'
    +'</locale></localizations>';
  const one=writeOptionalPluginSet(parent,'fixture-one','synthetic-one','system',map+accessory+localizations);
  writeFileSync(join(one,'plugins','synthetic-one','road.png'),syntheticPng(ROAD_SHEET));
  return {one,
    two:writeOptionalPluginSet(parent,'fixture-two','synthetic-two','synthetic-one')};
}
