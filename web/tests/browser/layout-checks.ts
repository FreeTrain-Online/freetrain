import type { Locator } from '@playwright/test';

// Elements that spill past the surface or the viewport, or whose own box clips their text. Descendants of a
// horizontal scroller inside the surface (a wide table) may extend it; visually hidden text is ignored.
export async function overflow(surface: Locator) {
  return surface.evaluate((root: Element) => {
    const out: string[] = [];
    const box = root.getBoundingClientRect(), right = Math.min(box.right, document.documentElement.clientWidth), left = Math.max(box.left, 0);
    const scroller = (el: Element) => {
      for (let p = el.parentElement; p && p !== root; p = p.parentElement) if (['auto', 'scroll'].includes(getComputedStyle(p).overflowX)) return true;
      return false;
    };
    const name = (el: Element) => `${el.tagName.toLowerCase()}${el.className && typeof el.className === 'string' ? '.' + el.className.split(' ')[0] : ''} "${(el.textContent ?? '').trim().slice(0, 40)}"`;
    for (const el of root.querySelectorAll<HTMLElement>('*')) {
      const s = getComputedStyle(el), b = el.getBoundingClientRect();
      if (!b.width || !b.height || s.visibility === 'hidden' || s.display === 'contents' || el.closest('[hidden], [aria-hidden="true"]')) continue;
      if (s.position === 'absolute' && b.width <= 1 && b.height <= 1) continue; // visually hidden text
      if (scroller(el)) continue;
      if (b.right > right + 1 || b.left < left - 1) out.push(`spills: ${name(el)} [${Math.round(b.left)}, ${Math.round(b.right)}] outside [${Math.round(left)}, ${Math.round(right)}]`);
      if (['hidden', 'clip'].includes(s.overflowX) && el.scrollWidth > el.clientWidth + 1 && s.textOverflow !== 'ellipsis' && el.children.length === 0)
        out.push(`clipped: ${name(el)} ${el.scrollWidth} > ${el.clientWidth}`);
      if (s.overflowX === 'visible' && parseFloat(s.borderInlineEndWidth) > 0 && el.children.length === 0 && el.scrollWidth > el.clientWidth + 1)
        out.push(`outside its box: ${name(el)} ${el.scrollWidth} > ${el.clientWidth}`);
    }
    // A Latin word or number broken across lines (a squeezed flex item or overflow-wrap: anywhere). Japanese may
    // break between any two characters; a run of Latin letters, digits and % may not.
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const parent = node.parentElement;
      if (!parent || !parent.getClientRects().length || parent.closest('[hidden], [aria-hidden="true"]') || getComputedStyle(parent).visibility === 'hidden') continue;
      const text = node.textContent ?? '';
      for (const m of text.matchAll(/[\p{Script=Latin}0-9]{2,}%?|[0-9]%/gu)) {
        // Hashes and paths/URLs are meant to break anywhere.
        const chunk = text.slice(text.lastIndexOf(' ', m.index) + 1).split(/\s/)[0];
        if (/^[0-9a-f]{24,}$/i.test(m[0]) || /[/:@]/.test(chunk)) continue;
        const range = document.createRange(); range.setStart(node, m.index); range.setEnd(node, m.index + m[0].length);
        const tops = new Set([...range.getClientRects()].filter(r => r.width > 0).map(r => Math.round(r.top)));
        if (tops.size > 1) out.push(`split word: "${m[0]}" in ${name(parent)}`);
      }
    }
    if (!['auto', 'scroll'].includes(getComputedStyle(root).overflowX) && root.scrollWidth > root.clientWidth + 1) out.push(`surface scrolls: ${root.scrollWidth} > ${root.clientWidth}`);
    if (document.documentElement.scrollWidth > innerWidth) out.push(`page scrolls: ${document.documentElement.scrollWidth} > ${innerWidth}`);
    return out;
  });
}
