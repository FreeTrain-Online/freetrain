import { parse } from 'svelte/compiler';

// Player-visible text written into a Svelte template instead of coming from a locale catalog: element text, labelling
// attributes, and string literals an expression shows. Names, tests and call arguments are not text.
const labelling = /^(aria-label|aria-description|aria-roledescription|aria-valuetext|title|placeholder|alt|label)$/;
const words = /\p{L}{2,}/u;
// deno-lint-ignore no-explicit-any
type Node = any;
export function templateText(source: string): { line: number; text: string }[] {
  const found: { line: number; text: string }[] = [];
  const add = (node: Node, text: string) => { if (words.test(text)) found.push({ line: source.slice(0, node.start).split('\n').length, text: text.trim() }); };
  const children = (node: Node, visit: (child: Node) => void, skip: string[] = []) => {
    for (const [key, value] of Object.entries(node)) if (!['type', 'start', 'end', 'loc', 'name_loc', 'metadata', ...skip].includes(key) && value && typeof value === 'object')
      for (const child of Array.isArray(value) ? value : [value]) if (child && typeof child === 'object') visit(child);
  };
  const literals = (at: Node, node: Node): void => {
    if (['CallExpression', 'MemberExpression', 'ArrowFunctionExpression', 'ObjectExpression'].includes(node.type)) return;
    if (node.type === 'BinaryExpression' && node.operator !== '+') return;
    if (node.type === 'Literal' && typeof node.value === 'string') add(at, node.value);
    if (node.type === 'TemplateElement') add(at, node.value.cooked);
    children(node, child => literals(at, child), node.type === 'ConditionalExpression' ? ['test'] : []);
  };
  const walk = (node: Node): void => {
    if (node.type === 'Text') return add(node, node.data);
    if (node.type === 'ExpressionTag') return literals(node, node.expression);
    if (node.type === 'Attribute') {
      if (labelling.test(node.name) && node.value !== true) for (const part of [node.value].flat()) walk(part);
      return;
    }
    children(node, walk, ['expression', 'test', 'context', 'key']);
  };
  walk(parse(source, { modern: true }).fragment);
  return found;
}
/** Source code without its comments, line numbers kept. */
export const withoutComments = (source: string) =>
  source.replace(/\/\*[\s\S]*?\*\/|<!--[\s\S]*?-->|(^|[^:'"`\\])\/\/[^\n]*/g, (match, before = '') => before + match.replace(/[^\n]/g, ''));
