import assert from 'node:assert/strict';
import {parseMessageValue} from '../src/lib/protocol.ts';
import {snapshotRead} from '../src/lib/live-mixed-state.ts';
import {validSnapshot} from '../src/lib/world-identity.ts';
import {gameDay,gameScore,investedLevel,nameBasis,opponentCount,opponentName,publishedStadium,recentGames,renameCommand,sameBasis,
 seasonRecord,stadiumNameValue,upcomingGames} from '../src/lib/stadium-properties.ts';
import overlay from '../../content/localization/exav-stable-bundled/stadium-en.json' with {type:'json'};
import en from '../src/locales/en/app.json' with {type:'json'};
import ja from '../src/locales/ja/app.json' with {type:'json'};
import type {Snapshot} from '../src/generated/contracts.ts';
import type {ReadState} from '../src/lib/session-client.ts';

// StadiumPropertiesTests: the P8-17 stadium (owner 3) after its third game.
const raw=JSON.parse(await Deno.readTextFile(new URL('./fixtures/stadium-properties-v14.json.snapshot.json',import.meta.url)));
const fresh=()=>snapshotRead(parseMessageValue(structuredClone(raw)) as Snapshot) as Snapshot&ReadState;
// OpponentTeam.OPPONENTS in source order (stable ExAV 883cf7d).
const source=['ペカルタ泉台','モソデティオ山岳','古都ミサンガ','湘北ベルマーレ','ナイビレックス新形','小宮アルジャジーラ','ガンバレ太阪','ヴィッセル榊戸',
 '横濱Fマノリス','サソルッチェ狭島','ジュピロ磐口','ツヨイゾ太阪','州崎アカンターレ','鹿鳥アントラーズ','名護屋クランハス','FC束京','浦和ブルース','清氷エスプリズ'];

Deno.test('opponents are the 18 source teams: Japanese as written, English city parodies (ECON-T010)',()=>{
 assert.equal(opponentCount,source.length);
 assert.deepEqual(source.map((_,i)=>opponentName(i,'ja')),source);
 const english=source.map((_,i)=>opponentName(i,'en'));
 assert.deepEqual(english,['Sendai Stargazers','Yamagata Mountaineers','Kyoto Dharma','Shonan Bellevue','Niigata White Birds',
  'Omiya Squirrels','Osaka Gophers','Whistle Kobe','Yokohama Sailors','Sunflash Hiroshima','Iwata Jewels','Cerise Osaka',
  'Kawasaki Front','Kashima Juniors','Nagoya Dolphins','Metropolitan FC','Urawa Mets','Shimizu Spurs']);
 assert.equal(new Set(english).size,english.length);
 assert.throws(()=>opponentName(18,'en'),RangeError);assert.throws(()=>opponentName(-1,'ja'),RangeError);assert.throws(()=>opponentName(1.5,'ja'),RangeError);
});

Deno.test('the dialog lists the record (earliest first) and the unplayed fixtures with the source date, score and record',()=>{
 const s=fresh();assert(validSnapshot(s));
 const stadium=publishedStadium(s,'3')!;
 assert.equal(publishedStadium(s,'4'),undefined);
 // Game.createListItem: month/day; the score from the stadium's side; audience.
 assert.deepEqual(recentGames(stadium).map(g=>[gameDay(g.dateMinute),opponentName(g.opponent,'ja'),gameScore(g),g.result!.audience]),
  [['3/12','サソルッチェ狭島','1-0',24677],['3/19','浦和ブルース','4-2',29056],['3/26','ジュピロ磐口','4-4',24098]]);
 assert.deepEqual(upcomingGames(stadium).map(g=>[g.id,gameDay(g.dateMinute),opponentName(g.opponent,'en')]),
  [['4','4/2','Nagoya Dolphins'],['5','4/9','Osaka Gophers'],['6','4/16','Iwata Jewels'],['7','4/23','Urawa Mets']]);
 // labelwinlose: Loses = maches - wins - draws.
 assert.deepEqual(seasonRecord(stadium),{wins:2,losses:0,draws:1});
 assert.equal(en.stadiumSeasonRecord.replace('{wins}','2').replace('{losses}','0').replace('{draws}','1'),'This season: 2 won, 0 lost, 1 drawn');
 assert.equal(ja.stadiumSeasonRecord.replace('{wins}','2').replace('{losses}','0').replace('{draws}','1'),'今シーズン対戦成績　 2勝 0敗 1分');
 // A loss shows the opponent's goals first (s2-s1).
 assert.equal(gameScore({...stadium.games[0],result:{score:{home:0,away:3},audience:1,returningAudience:10}}),'0-3');
 assert.equal(gameScore(stadium.games[3]),'');
 assert.deepEqual([investedLevel(26),investedLevel(95),investedLevel(100)],[36,100,100]);
});

Deno.test('names follow StadiumSeason.StadiumName and the rename is fenced on the confirmed names',()=>{
 assert.deepEqual(stadiumNameValue('  Riverside Park　'),{valid:true,value:'Riverside Park'});
 assert.deepEqual(stadiumNameValue(' \t '),{valid:true,value:null});
 assert.deepEqual(stadiumNameValue('x'.repeat(256)),{valid:true,value:'x'.repeat(256)});
 assert.equal(stadiumNameValue('x'.repeat(257)).valid,false);
 assert.equal(stadiumNameValue('a\u0007b').valid,false);assert.equal(stadiumNameValue('a\u009fb').valid,false);
 const s=fresh(),stadium=publishedStadium(s,'3')!,basis=nameBasis(stadium);
 assert.deepEqual(basis,{stadiumName:null,teamName:null});
 assert.deepEqual(renameCommand('3',basis,' Park ',''),{kind:'renameStadium',ownerId:'3',expectedStadiumName:null,expectedTeamName:null,stadiumName:' Park ',teamName:''});
 // Game phases change strength, entering and the record, never the basis.
 assert(sameBasis(basis,nameBasis({...stadium,entering:10,matches:4,popularity:29})));
 assert(!sameBasis(basis,nameBasis({...stadium,teamName:'Peer FC'})));
});

Deno.test('every stadium source string is presented with its reviewed English and its Japanese source wording',()=>{
 const entries=overlay.entries as Record<string,{original:string;text:string;status:string;appKey?:string;ja?:string}>;
 assert.equal(Object.keys(entries).length,40);
 const messages={en:en as Record<string,string>,ja:ja as Record<string,string>};
 for(const [key,e] of Object.entries(entries)){
  assert.equal(e.status,'wording-reviewed',key);
  if(key.startsWith('opponent/'))continue;
  assert.equal(messages.en[e.appKey!],e.text,key);
  assert.equal(messages.ja[e.appKey!],e.ja,key);
 }
 // The Japanese keeps the source text apart from mnemonics, colons and half-width kana.
 assert.equal(messages.ja.stadiumPublicize,'チームPR強化 (10,000,000)');
 assert.equal(messages.ja.stadiumCancel,'キャンセル');
});
