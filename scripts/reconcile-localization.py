#!/usr/bin/env python3
"""P9-15 English/Japanese localization closure over the immutable P9-01 workflow review.

The P9-01 review leaves 809 source text candidates in 149 files to P9-15 (P9-03..P9-14 named a
consumer for 212 of them, by file). This script classifies every one of them, key by key, into
exactly one class:

  presentation  shown to a player; bound to reviewed EN/JA locale keys of the web client
  invariant     shown literally in both languages (proper names, copyright lines, URLs)
  technical     never shown: designer names, manifest/XML selectors, resource names, assembly metadata
  diagnostic    developer or failure output (Debug/Trace, exceptions, loader messages)
  inactive      presentation with no reachable port surface (deferred, excluded, retired or a placeholder)

Rules are ordered; the first rule that matches a candidate classifies it. Every candidate must
match, every rule must match something, and every presentation binding must name EN and JA
messages that exist and are non-empty. A binding is 'exact' (the Japanese message equals the
source text, ignoring mnemonics and a trailing colon), 'contains' (the Japanese message contains
it) or 'adapted' (the note names the adaptation). The glossary (web/src/locales/glossary.json,
enforced by web/scripts/check-locales.ts) is re-checked here and copied into the overlay.

The overlay reads files only; it runs nothing and credits no runtime.

  python3 scripts/reconcile-localization.py --write
  python3 scripts/reconcile-localization.py --check
"""
import argparse
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'doc/parity/localization-overlay.json'
REVIEW = 'doc/parity/workflow-review.json'
ACTIONS = 'doc/parity/exav-action-review.json'
EN = 'web/src/locales/en/app.json'
JA = 'web/src/locales/ja/app.json'
GLOSSARY = 'web/src/locales/glossary.json'
CLASSES = ('presentation', 'invariant', 'technical', 'diagnostic', 'inactive')


def read(path):
    return json.loads((ROOT / path).read_bytes())


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


def R(rule, cls, path, key=None, text=None, note='', bind=None, match=None):
    return {'id': rule, 'class': cls, 'path': path, 'key': key, 'text': text, 'note': note, 'bind': bind, 'match': match}


ASM = r'AssemblyInfo\.cs$'
DESIGNER = r'^(literal:this\.([A-Za-z0-9_]+\.)?Name =|resx:\$this\.[Nn]ame$)'

# Ordered rules. Specific presentation rules come first; the generic technical and diagnostic
# patterns close the remainder.
RULES = [
    # ---- presentation: bound to reviewed EN/JA keys -------------------------------------------------
    R('P01', 'presentation', r'core/controllers/land/BulldozeController\.cs$', r'^literal:this\.Text =',
      note='ExAV\'s ブルドーザー tool window is the Remove tool (P9-03-A03).', bind=['removeTool'], match='adapted'),
    R('P02', 'presentation', r'core/world/Direction\.cs$', r'^literal:new Direction\(',
      note='Direction names are the eight heading labels.',
      bind={'北': 'headingNorth', '北東': 'headingNorthEast', '東': 'headingEast', '南東': 'headingSouthEast',
            '南': 'headingSouth', '南西': 'headingSouthWest', '西': 'headingWest', '北西': 'headingNorthWest'}, match='exact'),
    R('P03', 'presentation', r'core/res/balanceSheet\.html$', None, r'^(資産評価|資金|負債)$',
      note='The balance sheet template\'s row captions are the computed Balance sheet rows (P8-21).',
      bind={'資産評価': 'balanceAssets', '資金': 'balanceCash', '負債': 'balanceLiabilities'}, match='exact'),
    R('P04', 'presentation', r'foobarbazer\.Mountain2/src/Mountain2Contribution\.cs$', r'^literal:return',
      note='The Mountain2 description is the catalog card description.', bind=['catalogMountainDescription'], match='exact'),
    R('P05', 'presentation', r'terrain\.terrace/src/TerraceContributionImpl\.cs$', r'^literal:return',
      note='The terrace description is the catalog card description.', bind=['catalogTerraceDescription'], match='exact'),
    R('P06', 'presentation', r'foobarbazer\.Mountain2/src/Mountain2Controller\.cs$', r'(showError|statusText)',
      note='The "[x:y] - 障害物があります" / "修正しました" status fragments: the port reviews the rectangle first and lists '
           'skipped cells and the repair result in the tool (P3).', bind=['rectangleHelp'], match='adapted'),
    R('P07', 'presentation', r'tools\.terrainloader/src/LoadDialog\.cs$', r'openFileDialog\.Filter',
      note='The image filter is the heightmap import\'s accepted formats (PNG, JPEG, BMP or GIF; P3 terrain import).',
      bind=['heightmapHelp'], match='adapted'),
    R('P08', 'presentation', r'core/contributions/others/NewWorldDialog\.cs$', r'^literal:this\.size[XYZ]\.Text =',
      note='The empty world defaults 30 × 30 × 6: the form starts at the port\'s stored 30 × 42 × 6, and the help states the size limits.',
      bind=['emptyWorldHelp'], match='adapted'),
    R('P09', 'presentation', r'core/framework/AboutDialog\.cs$', r'^literal:this\.label2\.Text =',
      note='Version： is About\'s Version row.', bind=['aboutBuild'], match='adapted'),
    R('P10', 'presentation', r'core/framework/AboutDialog\.cs$', r'^literal:this\.Text =',
      note='About FreeTrain EX Av is About FreeTrain Online (P9-13-A04).', bind=['menuAbout'], match='adapted'),
    R('P11', 'presentation', r'core/framework/(AboutDialog|ErrorMessageBox|plugin/PluginListDialog)\.cs$', r'(okButton|button1)\.Text =',
      note='&OK is the dialog\'s OK button.', bind=['messageOk'], match='adapted'),
    R('P12', 'presentation', r'core/framework/ErrorMessageBox\.cs$', r'^literal:this\.(msg\.)?Text =',
      note='The error window\'s title and message (P9-08).', bind={'エラーが発生しました': 'errorOccurred', 'エラー': 'errorTitle'}, match='exact'),
    R('P13', 'presentation', r'core/framework/ErrorMessageBoxPartial\.cs$', r'^literal:detail\.Text',
      note='The detail line breaks join message, stack and causes in the copyable Error details (P9-08-A03).',
      bind=['errorDetailsLabel'], match='adapted'),
    R('P14', 'presentation', r'core/framework/plugin/PluginListDialog\.cs$', r'(Column|pluginName|pluginDir)\.Text =|^literal:this\.Text =',
      note='Installed plugins\' title and columns (P9-13); プラグインディレクトリ becomes the content set column (P9-13-A02).',
      bind={'名前': 'pluginColumnTitle', '製作者': 'pluginColumnAuthor', '連絡先': 'pluginColumnHomepage', 'プラグイン名': 'pluginColumnId',
            'プラグインディレクトリ': 'pluginColumnSet', 'Ver.': 'pluginColumnVersion', 'インストールされているプラグイン': 'installedPluginsTitle'},
      match='adapted'),
    R('P15', 'presentation', r'core/views/map/MapView\.cs$', r'(menuItem1|menuItem_heightCut|menuItem_heightCutWnd|menuItem_trainTracking)\.Text =|^literal:this\.Text =:1$',
      note='The map window\'s menu: 表示 is the View launcher; ハイトカット and its window are the View panel\'s Height cut (P9-D007); '
           '列車追跡 is Train tracking; マップ is View → Map.',
      bind={'表示(&V)': 'view', 'ハイトカット(&H)': 'heightCut', 'ハイトカットウィンドウ': 'heightCut', '列車追跡(&T)': 'menuTrainTracking', 'マップ': 'menuMap'},
      match='adapted'),
    R('P16', 'presentation', r'core/views/map/MapView\.cs$', r'(this\.Text =:2|h==0)',
      note='The height-cut labels なし and 地表 (P9-06).', bind={'なし': 'heightCutNone', '地表': 'heightCutSurface'}, match='exact'),
    R('P17', 'presentation', r'tools\.stationlist/src/StationList(PlugIn)?\.cs$', r'(this\.Text =|item\.Text =)',
      note='駅一覧 is the Station list panel and its menu item (P9-12).', bind=['stationList'], match='exact'),
    R('P18', 'presentation', r'core/res/about\.html$', None, r'^FreeTrain is a free software',
      note='The free-software sentence is carried by the LGPL notice in About (P9-13).', bind=['licenseFreeSoftware'], match='adapted'),

    # ---- invariant: shown literally in both languages ---------------------------------------------
    R('I01', 'invariant', r'core/res/about\.html$', None, r'^(FreeTrain|FreeTrainEx|FreeTrainEx-Av|Kohsuke Kawaguchi|C477|FreeTrainEx Aver Project|&copy;Copyright by|et al,[\s\S]*|http://\S+)$',
      note='About\'s lineage: product names, holders, years and homepages are shown as written (P9-13).'),

    # ---- inactive: presentation with no reachable port surface ------------------------------------
    R('N01', 'inactive', r'core/res/about\.html$', None, r'^(Magic UI Library|is used to build FreeTrain\.)$',
      note='The Magic UI sentence is not shown: the port does not use that library (P9-13-A05).'),
    R('N02', 'inactive', r'core/framework/AboutDialog\.cs$', r'(label3|label4|size|displayMode|label_version)\.Text =|format\(dd\.availableVideoMemory\)|^literal:return value\+',
      note='VRAM and screen-mode rows and their designer placeholders: native-only, not shown (P9-D006).'),
    R('N03', 'inactive', r'core/framework/BGMManager\.cs$', r'(this\.Text =|^literal::1$|musicMenu)',
      note='Music menu items and the playback error: BGM is deferred and user files are excluded (P9-D015).'),
    R('N04', 'inactive', r'core/util/controls/ToolBarCustomizerUI\.cs$', None,
      note='Toolbar docking menu: browser layout replaces docking (P9-D012).'),
    R('N05', 'inactive', r'core/framework/ErrorMessageBox\.cs$', r'(detail\.Text =|linkLabel1\.(Text|TargetUrl) =|^literal::1$)',
      note='The designer detail placeholder (replaced by the report) and the hidden bug-report link with its wiki URL (P9-08).'),
    R('N06', 'inactive', r'core/framework/plugin/PluginListDialog\.cs$', r'^literal::1$',
      note='The designer "test" placeholder row, cleared on Load.'),
    R('N07', 'inactive', r'core/framework/plugin/Plugin\.cs$', None, r'^不明$',
      note='loadFailSafe placeholders for a manifest that failed to load; the port refuses such content at preparation (P2-03).'),
    R('N08', 'inactive', r'core/views/map/PreviewForm\.cs$', r'^literal:this\.Text =',
      note='The preview-world form has no consumer (P9-D014).'),
    R('N09', 'inactive', r'core/framework/Splash\.cs$', r'^literal:this\.Text =',
      note='The splash form caption is never shown; the port has no splash window.'),
    R('N10', 'inactive', r'core/res/balanceSheet\.html$', None, r'^(123|500,000,000|111|Y|誰かHTMLをいじってデザインをかっこよくしてください！)$',
      note='Template sample values and the "please restyle this HTML" note: the port computes the balance sheet rows (P8-21).'),
    R('N11', 'inactive', r'(core/contributions/others/NewWorldDialog|core/framework/NewWorldDialog|tools\.terrainloader/src/LoadDialog)\.cs$', r'\.Text =',
      note='Empty designer initial text of input boxes, replaced at runtime.'),
    R('N12', 'inactive', r'(EmptyNewGameContributionImpl|terrainloader/src/PluginImpl)\.cs$', r'author',
      note='The "-" author of built-in new-game sources; the port\'s New world panel names sources without an author row.'),

    # ---- diagnostic: developer or failure output --------------------------------------------------
    R('D01', 'diagnostic', r'core/framework/Core\.cs$', None,
      note='Plugin loading errors and their summary dialog: the port fails closed at content preparation naming the manifest (P2-03).'),
    R('D02', 'diagnostic', r'core/framework/sound/SoundEffectManager\.cs$', r'(MessageBox\.Show|Debug\.Print)',
      note='DirectAudio initialisation failure and trace: the browser audio policy reports unavailable audio instead (P9-09).'),
    R('D03', 'diagnostic', r'core/framework/plugin/(Plugin|PluginUtil|Contribution|DynamicContributionFactory)\.cs$', None,
      r'(プラグイン\{0\}|指定された|コントリビューション|\{0\} is incorrect|がみつかりません|を含むプラグイン)',
      note='Plugin loader exceptions: the port\'s preparation fails closed (P2-03, P9-13).'),
    R('D04', 'diagnostic', r'core/framework/graphics/Picture\.cs$', r'FormatException',
      note='Unknown picture override format (the trailing literal is mojibake in the pinned source): manifest validation in preparation.'),
    R('D05', 'diagnostic', r'core/world/RRCrossing\.cs$', r'Trace\.WriteLine',
      note='Level-crossing sprite trace.'),
    R('D06', 'diagnostic', r'core/views/map/MapView\.cs$', r'Debug\.WriteLine',
      note='Map click trace.'),
    R('D07', 'diagnostic', r'core/framework/sound/RepeatableSoundEffectImpl\.cs$', None,
      note='Repeat-queue trace (P9-09).'),
    R('D08', 'diagnostic', r'.', r'^literal:(.*\b(Debug\.(WriteLine|Print|Fail)|Trace\.WriteLine)\b|throw new [A-Za-z]*Exception|.*throw new [A-Za-z]*Exception)',
      note='Debug/Trace output and exception messages.'),

    # ---- technical: never shown --------------------------------------------------------------------
    R('T01', 'technical', ASM, None, note='Assembly metadata attributes (title, company, copyright, version, GUID); not shown in the game.'),
    R('T02', 'technical', r'core/Properties/Resources\.Designer\.cs$', None, note='Generated resource accessor attributes.'),
    R('T03', 'technical', r'.', DESIGNER, note='Windows Forms designer control and form names.'),
    R('T04', 'technical', r'(core/res/(about|balanceSheet)\.html)$', None, r'^\s*(\.caption|body)\s*\{',
      note='Style sheet of the source HTML page.'),
    R('T05', 'technical', r'.', None, r'(\.(bmp|gif|png|dll|wav|xml|html|options|log|ftgt|dat)$|^\{[0-9A-Fa-f-]{36}\}:?$|^\{COLORLIB-NULL\}$|^res\\\\$|core\\\\res\\\\$|^about:blank$|errorreport_|errordata_)',
      note='Resource file names, contribution GUIDs, paths and URLs used as identifiers.'),
    R('T06', 'technical', r'(core/framework/(AboutDialog|plugin/PluginListDialog|Splash)\.cs)$', r'(resources\.GetObject|SetKeyName|new System\.Drawing\.Font|Icon)',
      note='Designer resource and font identifiers.'),
    R('T07', 'technical', r'core/framework/FontOptions\.cs$', None,
      note='The default font family name; the port maps it to its generic family (P9-14, FONT_FAMILIES).'),
    R('T08', 'technical', r'(core/framework/MenuItemConstants|core/framework/plugin/Plugin|core/framework/plugin/PluginUtil)\.cs$', None,
      note='Menu ids, manifest element names, encodings and markup delimiters.'),
    R('T09', 'technical', r'.', r'(selectSingleNode|SelectSingleNode|SelectNodes|Attributes\[|\.Equals\(|^literal:case:|info\.AddValue|GetValue|SetValue|'
                                 r'DisplayMember|DataBindings|base\(|DataObject|GetData|DllImport|RegisterCommandExecutor|loadSystem|loadPicture|loadStream|'
                                 r'PictureManager\.get|getContribution|otherObjects|StartsWith|IndexOf|Arguments|OpenSubKey|null_id|stem|Stem|'
                                 r'^literal:if\( from|^literal:else if\(from|^literal:if\(value|^literal:if\(type==|ExecutablePath|string id =|DefaultExt|'
                                 r'^literal::1$|^literal:return( value)?:?[0-9]?$|^literal:_author =|^literal:_version =|^literal:this\._version =|^literal:string (homepage|title|author|version) =|'
                                 r'^literal:this\.Text =|Debug\.WriteLine\(title|Navigate|^literal:return new Picture|menuItem4\.Text|Path\.Combine|new MenuItem\("-"\)|'
                                 r'Uri\(|singleton|Encoding\.GetEncoding|extractNodeText|stationHashList|^literal:if \(\(st\.name|TempBGMContribution|'
                                 r'^literal:loader =|ResourceManager)',
      note='Manifest/XML selectors, serialization and registry names, separators and other internal literals.'),
]


def normalize(text):
    text = re.sub(r'\(&[A-Za-z]\)', '', text).replace('&', '')
    return text.rstrip('：:').strip()


def build():
    review, actions = read(REVIEW), read(ACTIONS)
    en, ja, glossary = read(EN), read(JA), read(GLOSSARY)
    entries = {(e['path'].removeprefix('trunk/'), e['key']): e for e in actions['translationEntries']}
    step = review['steps']['P9-15']
    groups = [t for t in review['texts'] if t['disposition'] == 'p9-residue' and t.get('step') == 'P9-15']
    candidates = []
    for group in groups:
        for key in group['keys']:
            e = entries.get((group['path'], key))
            if e is None:
                raise ValueError(f'Text candidate missing from the action review: {group["path"]} {key}')
            candidates.append((group, key, e))
    if len(candidates) != step['texts'] or sum(g['count'] for g in groups) != step['texts']:
        raise ValueError(f'P9-15 denominator changed: {len(candidates)} != {step["texts"]}')
    compiled = [(r, re.compile(r['path']), r['key'] and re.compile(r['key']), r['text'] and re.compile(r['text'])) for r in RULES]
    used, texts, unclassified = {}, [], []
    for group, key, e in candidates:
        original = e.get('originalText') or ''
        rule = next((r for r, p, k, t in compiled if p.search(group['path']) and (not k or k.search(key)) and (not t or t.search(original))), None)
        if rule is None:
            unclassified.append(f'{group["path"]} {key} {original!r}')
            continue
        used[rule['id']] = used.get(rule['id'], 0) + 1
        row = {'path': group['path'], 'key': key, 'text': original, 'originalTextSha256': e['originalTextSha256'],
               'class': rule['class'], 'rule': rule['id']}
        if group.get('consumer'):
            row['consumer'] = group['consumer']
        if rule['class'] == 'presentation':
            bind = rule['bind']
            keys = bind if isinstance(bind, list) else [bind.get(original)] if bind.get(original) else None
            if not keys:
                raise ValueError(f'{rule["id"]}: no binding for {original!r}')
            for k in keys:
                if not en.get(k, '').strip() or not ja.get(k, '').strip():
                    raise ValueError(f'{rule["id"]}: missing EN/JA message {k}')
                if rule['match'] == 'exact' and ja[k] != normalize(original):
                    raise ValueError(f'{rule["id"]}: {k} Japanese {ja[k]!r} is not the source {original!r}')
                if rule['match'] == 'contains' and normalize(original) not in ja[k]:
                    raise ValueError(f'{rule["id"]}: {k} Japanese does not contain {original!r}')
            row['keys'] = keys
            row['match'] = rule['match']
            row['en'] = [en[k] for k in keys]
            row['ja'] = [ja[k] for k in keys]
        texts.append(row)
    if unclassified:
        raise ValueError(f'{len(unclassified)} unclassified text candidates:\n  ' + '\n  '.join(unclassified))
    unused = [r['id'] for r in RULES if r['id'] not in used]
    if unused:
        raise ValueError('Rule matches nothing: ' + ', '.join(unused))
    if len({r['id'] for r in RULES}) != len(RULES) or any(r['class'] not in CLASSES for r in RULES):
        raise ValueError('Rule ids must be unique and classes known')
    # A candidate the P0 inventory marked Japanese is shown text unless a rule says why not; it may never be technical.
    for row in texts:
        e = entries[(row['path'], row['key'])]
        if e.get('classification') == 'Japanese-text-candidate' and row['class'] == 'technical' and row['rule'] != 'T07':
            raise ValueError(f'Japanese text classified technical: {row["path"]} {row["key"]}')
    check_glossary(glossary, en, ja)
    by_class = {c: sum(r['class'] == c for r in texts) for c in CLASSES}
    consumers = {}
    for row in texts:
        if 'consumer' in row:
            consumers[row['consumer']] = consumers.get(row['consumer'], 0) + 1
    if sum(consumers.values()) != sum(g['count'] for g in groups if g.get('consumer')):
        raise ValueError('Consumer texts changed')
    bound = sorted({k for r in texts for k in r.get('keys', [])})
    return {
        'schemaVersion': 1,
        'step': 'P9-15',
        'title': step['title'],
        'status': 'delivered',
        'deliveredOn': '2026-12-09',
        'scope': 'bundled browser/portable',
        'classes': {
            'presentation': 'Shown to a player; bound to reviewed EN/JA locale keys.',
            'invariant': 'Shown literally in both languages (proper names, copyright lines, URLs).',
            'technical': 'Never shown (designer names, selectors, resource names, assembly metadata).',
            'diagnostic': 'Developer or failure output (Debug/Trace, exceptions, loader messages).',
            'inactive': 'Presentation with no reachable port surface (deferred, excluded, retired or a placeholder).',
        },
        'counts': {'texts': len(texts), 'files': len(groups), 'byClass': by_class, 'consumerTexts': consumers,
                   'boundLocaleKeys': len(bound), 'glossaryTerms': len(glossary['terms'])},
        'rules': [{'id': r['id'], 'class': r['class'], 'count': used[r['id']], 'note': r['note'],
                   **({'match': r['match']} if r['match'] else {})} for r in RULES],
        'glossary': glossary['terms'],
        'rows': [{'id': 'MAN-O12', 'status': 'narrowed', 'remaining': ['P9-HELP'],
                  'evidence': 'Glossary terms resolved in web/src/locales/glossary.json (height cut, signals, land/ground, plugins, '
                              'Follow clock / Always day / Always night, world levels fixed at creation, Bus/バス) and enforced by '
                              'check:locales; the manual chapter stays with P9-HELP.'}],
        'texts': texts,
        # Live locale files are not pinned (P7-33 policy): the bound EN/JA texts above re-prove closure,
        # so unrelated message edits do not make the overlay stale (P9-18-F003).
        'inputs': [{'path': p, 'sha256': sha(p)} for p in (REVIEW, GLOSSARY)],
    }


def check_glossary(glossary, en, ja):
    seen = set()
    for t in glossary['terms']:
        if t['id'] in seen:
            raise ValueError('Duplicate glossary term ' + t['id'])
        seen.add(t['id'])
        forms = [f.lower() for f in t['enForms']]
        for k in t['keys']:
            if k not in en or t['ja'] not in ja[k] or not any(f in en[k].lower() for f in forms):
                raise ValueError(f'Glossary {t["id"]}: {k} does not carry the term')
        if t.get('exact'):
            for k, v in ja.items():
                if v == t['ja'] and en[k] not in t['enForms']:
                    raise ValueError(f'Glossary {t["id"]}: {k} reads {en[k]!r}')


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument('--write', action='store_true')
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args(argv)
    record = build()
    data = json.dumps(record, ensure_ascii=False, indent=2) + '\n'
    if args.write:
        OUTPUT.write_text(data, encoding='utf-8')
    elif args.check and (not OUTPUT.exists() or OUTPUT.read_text(encoding='utf-8') != data):
        raise SystemExit('localization-overlay.json is stale; run --write')
    c = record['counts']
    print(f"P9-15: {c['texts']} texts in {c['files']} files: " + ', '.join(f'{k} {v}' for k, v in c['byClass'].items()) +
          f"; {c['boundLocaleKeys']} locale keys bound; {c['glossaryTerms']} glossary terms")


if __name__ == '__main__':
    main()
