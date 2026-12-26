// The credit roll uses the same names in every UI language, with a romanization after Japanese names.
import type { Messages } from './localization.ts';

export type CreditName = string | { ja: string; roman: string };
export interface CreditSection { title: string; names: CreditName[] }

export function creditSections(text: Pick<Messages,
  'freeTrainTeam' | 'freeTrainExAvTeam' | 'freeTrainSeTeam' | 'freeTrainOnlineTeam'
>): CreditSection[] {
  return [
    // Developer rosters follow the order on https://w.atwiki.jp/freetrain-exav/pages/97.html
    { title: text.freeTrainTeam, names: [
      { ja: '川口耕介', roman: 'Kohsuke Kawaguchi' },
      'C477',
      { ja: '暇', roman: 'Hima' },
      '915',
      { ja: '名無しさんの野望', roman: 'Nanashi-san no Yabo' },
      { ja: '絵師見習い', roman: 'EshiMinarai' },
      { ja: '旅行の友', roman: 'Ryokounotomo' },
      { ja: '鐘声', roman: 'Syosei' },
      { ja: '後援者Ａ', roman: 'Kouensya A' },
      { ja: 'ミハ', roman: 'Miha' },
      'ima',
      'Min',
      { ja: '綾瀬ヒロ', roman: 'Hiro Ayase' },
      { ja: '花菱烈火', roman: 'HanabishiRekka' },
      { ja: 'テハ', roman: 'T.Hara' },
      { ja: '白線の内側', roman: 'Shirosen no Uchigawa' },
      'qra_ra',
      'Blue Phoenix',
      { ja: '大不況', roman: 'Daifukyo' },
      { ja: '駝', roman: 'Semushi' },
      'HEUER',
      { ja: 'しかしか', roman: 'Shikashika' },
      { ja: 'いっちー', roman: 'Itchy' },
      { ja: 'たいふ～ん', roman: 'Typhoon' },
      { ja: '白川郷の人', roman: 'Shirakawago no Hito' },
      { ja: 'ホリタケ', roman: 'Horitake' },
      'nanashi',
      'MP',
    ] },
    { title: text.freeTrainExAvTeam, names: [
      { ja: '暇', roman: 'Hima' },
      { ja: '花菱烈火', roman: 'HanabishiRekka' },
      { ja: 'いっちー', roman: 'Itchy' },
      'HEUER',
      { ja: '白川郷の人', roman: 'Shirakawago no Hito' },
      { ja: 'ホリタケ', roman: 'Horitake' },
      'nanashi',
      'Yz',
      { ja: '北の汽車屋', roman: 'Kita no Kisha-ya' },
      'Noz',
      { ja: 'モガミ', roman: 'Mogami' },
      { ja: 'りおりお', roman: 'Riorio' },
      'toaru',
      'ngs',
      'foobarbazer',
      'T.Umezawa',
    ] },
    { title: text.freeTrainSeTeam, names: [
      'Charles Goodwin',
      'Daniel Markstedt',
      'C477',
      'Steven Hoefel',
      'Dave Hudson',
      'Ari Mustonen',
      'R. White',
    ] },
    { title: text.freeTrainOnlineTeam, names: [
      'Daniel Markstedt',
    ] },
  ];
}

export function specialThanks(text: Pick<Messages, 'specialThanks' | 'thanksATrainThread' | 'thanksDevelopmentThread' | 'thanksEverybody'>) {
  return {
    title: text.specialThanks,
    paragraphs: [
      text.thanksATrainThread,
      text.thanksDevelopmentThread,
      text.thanksEverybody,
    ],
  };
}
