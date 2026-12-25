// The credit roll's names, the same in every UI language: a Japanese name first, then its romanization.
// The section for the author and the Special Thanks are worded per language in locales/*/app.json.
import { appName } from './localization.ts';

export type CreditName = string | { ja: string; roman: string };
export interface CreditSection { title: string; names: CreditName[] }

export const originalAuthor: CreditName = { ja: '川口耕介', roman: 'Kohsuke Kawaguchi' };

export const creditSections: CreditSection[] = [
  { title: 'FreeTrain / EX / EX A-version', names: [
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
    { ja: 'テハ', roman: 'T.Hara' },
    { ja: '白線の内側', roman: 'Shirosen no Uchigawa' },
    'qra_ra',
    'Blue Phoenix',
    { ja: '大不況', roman: 'Daifukyo' },
    { ja: '駝', roman: 'Semushi' },
    'HEUER',
    { ja: '白川郷の人', roman: 'Shirakawago no Hito' },
    { ja: 'ホリタケ', roman: 'Horitake' },
    'nanashi',
    'MP',
    { ja: '永吉屋駅前店', roman: 'Nagayoshiya Ekimaeten' },
    'romulanWarbird',
    'PC-9801FA',
    { ja: 'プレミア好き', roman: 'Premier Suki' },
    { ja: 'いっちー', roman: 'Itchy' },
    'cozy@E.G.R.',
    'nokto',
    { ja: 'その他の名無し', roman: 'Sonota no Nanashi' },
    { ja: 'ばんかれ', roman: 'Bankare' },
    { ja: 'りおりお', roman: 'Riorio' },
    { ja: 'モガミ', roman: 'Mogami' },
    'YZ',
  ] },
  { title: 'FreeTrain SE', names: [
    'Charles Goodwin',
    'Daniel Markstedt',
    'C477',
    'Steven Hoefel',
    'Dave Hudson',
    'Ari Mustonen',
    'R. White',
  ] },
  { title: appName, names: [
    'Daniel Markstedt',
  ] },
];
