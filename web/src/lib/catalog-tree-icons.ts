// The category tree's node icons, drawn from the 建物類別一覧 strips of the generic
// plugin (jp.co.tripod.chiname.lib.generic icons.bmp / icons_sp.bmp).
//
// ExAV (StructCategory.cs, pinned 883cf7d): each CategoryTree.xml <category> may name
// <icon src="icons.png" index="n"/>; the strips are 16×15 per icon with white as the
// transparent colour (ImageBaseInt), a category without <icon> takes its parent's
// (iconIdx = Parent.iconIdx), and the code-made root 未分類 is icons index 0.
//
// The populated ExAV taxonomy is the catalog's top-level navigation.
import { catalogTaxonomyIcons, type CatalogTreeNode } from './building-catalog.ts';

export const catalogIconSheets = { icons: '/ui/catalog-icons.png', icons_sp: '/ui/catalog-icons-sp.png' } as const;
export type CatalogIconSheet = keyof typeof catalogIconSheets;
export const catalogIconSize = { width: 16, height: 15 } as const;
/** An icon as CategoryTree.xml writes it: <icon src index>. */
export interface CatalogIcon { src: CatalogIconSheet; index: number }
const icon = (src: CatalogIconSheet, index: number): CatalogIcon => ({ src, index });

export const catalogTreeIcons: Readonly<Record<string, CatalogIcon>> = {
  'tax:00': icon('icons',0),
  tools: icon('icons',0),
  station: icon('icons',14), stationary: icon('icons',14), signal: icon('icons',14),
  pole: icon('icons',14), specialRail: icon('icons',14), road: icon('icons_sp',19),
  car: icon('icons',6), accessory: icon('icons',14), city: icon('icons',0), ground: icon('icons_sp',13),
  fence: icon('icons',15), structure: icon('icons',15),
};
/** Each taxonomy node uses its declared icon or inherits its parent's. */
export const catalogNodeIcon = (node: CatalogTreeNode, inherited?: CatalogIcon): CatalogIcon | undefined =>
  (node.filter?.group.startsWith('tax:') ? catalogTaxonomyIcons[node.id] as CatalogIcon | undefined : undefined)
  ?? catalogTreeIcons[node.id] ?? inherited;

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
