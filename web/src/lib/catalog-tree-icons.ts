// The category tree's node icons, drawn from the 建物類別一覧 strips of the generic
// plugin (jp.co.tripod.chiname.lib.generic icons.bmp / icons_sp.bmp).
//
// ExAV (StructCategory.cs, pinned 883cf7d): each CategoryTree.xml <category> may name
// <icon src="icons.png" index="n"/>; the strips are 16×15 per icon with white as the
// transparent colour (ImageBaseInt), a category without <icon> takes its parent's
// (iconIdx = Parent.iconIdx), and the code-made root 未分類 is icons index 0.
//
// The port's tree is the catalog's (P9-11-A01: menu › category › source group), not
// ExAV's 252-category taxonomy, so each node is given the icon of the ExAV category
// it corresponds to. The ExAV category each entry is taken from is noted beside it.
// Nodes without an entry inherit, as in ExAV.
import { catalogNodeId, type CatalogCategory, type CatalogTreeNode } from './building-catalog.ts';

export const catalogIconSheets = { icons: '/assets/catalog/icons.png', icons_sp: '/assets/catalog/icons_sp.png' } as const;
export type CatalogIconSheet = keyof typeof catalogIconSheets;
export const catalogIconSize = { width: 16, height: 15 } as const;
/** An icon as CategoryTree.xml writes it: <icon src index>. */
export interface CatalogIcon { src: CatalogIconSheet; index: number }
const icon = (src: CatalogIconSheet, index: number): CatalogIcon => ({ src, index });
const group = (category: CatalogCategory, value: string, subgroup?: string) =>
  catalogNodeId(category, { group: value, subgroup: subgroup ?? '*' });

export const catalogTreeIcons: Readonly<Record<string, CatalogIcon>> = {
  'menu:rail': icon('icons', 14),                     // 80 鉄道付属物
  // ExAV gives 81 道路関連物 the same icon as 80; its 8101 駐車場 icon keeps Road distinct.
  'menu:road': icon('icons_sp', 19),                  // 8101 駐車場
  'menu:construction': icon('icons', 15),             // 82 土木
  car: icon('icons', 6),                              // 29 物流
  city: icon('icons_sp', 1),                          // 0104 分譲集合住宅
  [group('city', '')]: icon('icons', 0),              // 未分類 (root)
  [group('city', 'Convenience store')]: icon('icons', 2),               // 101002 コンビニ (10 店舗)
  [group('city', 'Office building (A)')]: icon('icons', 3),             // 1101 貸事務所 (11 オフィス)
  [group('city', 'Office building (B)')]: icon('icons', 3),
  [group('city', 'Office building (2×2)')]: icon('icons', 3),
  [group('city', 'Office building with heliport')]: icon('icons', 3),
  [group('city', 'Shinjuku Mitsui Building')]: icon('icons', 3),
  [group('city', 'Shinjuku Sumitomo Building')]: icon('icons', 3),
  [group('city', 'Half-voxel buildings')]: icon('icons', 1),            // 01 住宅
  [group('city', 'Half-voxel buildings', 'Old houses')]: icon('icons_sp', 0), // 0101 一戸建て
  [group('city', 'Detached house')]: icon('icons_sp', 0),               // 0101 一戸建て
  [group('city', 'Apartment building (small)')]: icon('icons_sp', 1),   // 0104 分譲集合住宅
  [group('city', 'Apartment building (medium)')]: icon('icons_sp', 1),
  [group('city', 'Apartment building (large)')]: icon('icons_sp', 1),
  [group('city', 'Port facilities (container terminal)')]: icon('icons_sp', 6), // 2801 港湾
  [group('city', 'Port facilities (railway pier)')]: icon('icons_sp', 6),
  [group('city', 'Port facilities (passenger terminal)')]: icon('icons_sp', 6),
  [group('city', 'Warehouse')]: icon('icons', 6),                       // 2901 倉庫 (29 物流)
  [group('city', 'Yoshinoya')]: icon('icons', 9),                       // 4011 チェーン飲食店 (40 飲食)
  [group('city', 'Factory')]: icon('icons', 5),                         // 21 工場
  [group('city', 'Osaka Castle')]: icon('icons', 12),                   // 5901 史跡 (59 観光)
  [group('city', 'Multistory parking garage')]: icon('icons_sp', 19),   // 8101 駐車場
  ground: icon('icons_sp', 13),                       // 85 自然物
  [group('ground', 'vinyl')]: icon('icons_sp', 7),    // 3001 食料農場
  [group('ground', 'farmland')]: icon('icons_sp', 7),
  [group('ground', 'mixed')]: icon('icons_sp', 7),
  [group('ground', 'rice')]: icon('icons_sp', 7),
  [group('ground', 'creek')]: icon('icons_sp', 21),   // 8520 水辺
};
/** A node's icon: its own, else its parent's (StructCategory: iconIdx = Parent.iconIdx). */
export const catalogNodeIcon = (node: CatalogTreeNode, inherited?: CatalogIcon): CatalogIcon | undefined =>
  catalogTreeIcons[node.id] ?? inherited;

let sheets: Promise<Record<CatalogIconSheet, string>> | undefined;
/** Each strip as a data URL with white made transparent (ImageList.TransparentColor = White). */
export function catalogIconSheetUrls(): Promise<Record<CatalogIconSheet, string>> {
  return sheets ??= (async () => {
    const entries = await Promise.all((Object.keys(catalogIconSheets) as CatalogIconSheet[]).map(async src => {
      const image = new Image();
      image.src = catalogIconSheets[src];
      await image.decode();
      const width = image.naturalWidth, height = image.naturalHeight;
      const canvas = document.createElement('canvas');
      canvas.width = width; canvas.height = height;
      const paint = canvas.getContext('2d', { willReadFrequently: true })!;
      paint.drawImage(image, 0, 0);
      const pixels = paint.getImageData(0, 0, width, height);
      for (let i = 0; i < pixels.data.length; i += 4)
        if (pixels.data[i] === 255 && pixels.data[i + 1] === 255 && pixels.data[i + 2] === 255) pixels.data[i + 3] = 0;
      paint.putImageData(pixels, 0, 0);
      return [src, canvas.toDataURL('image/png')] as const;
    }));
    return Object.fromEntries(entries) as Record<CatalogIconSheet, string>;
  })().catch(error => { sheets = undefined; throw error; });
}
