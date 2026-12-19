#!/usr/bin/env python3
"""Prepare reviewed stable bundled content; default builds need no Git/archive/desktop tree.

--source-root explicitly refreshes checked-in inputs from pinned Git blobs. It
never reads dirty archive working files or discovers an optional/sibling pack.
"""
import argparse
import copy
from functools import lru_cache
import hashlib
import html
import importlib.util
import json
from pathlib import Path, PurePosixPath
import re
import sys
import xml.etree.ElementTree as ET

from content_bitmap import decode, decode_png, surface, png, png_master
from content_recipes import Compiler, transform_pixel
import content_stock_market
import plugin_localizations
import invert_plugin_localizations

ROOT = Path(__file__).resolve().parents[1]
INPUT = ROOT / 'content/bundled-v2'
PLUGINS = ROOT / 'plugins'
# Port-generated BGM recordings sit beside their source MIDI files. They are
# checked by render-bgm.py and are not part of the frozen ExAV source inventory.
BGM_OVERLAYS = {'source/trunk/plugins/org.kohsuke.freetrain.music/' + name for name in
                ('map.opus', 'S_JUTAKU.opus', 'TOSHI.opus', 'NOTICE.txt', 'soundfont-recordings.json')}
# Port-original plugins (STRETCH-ROAD-CARS): canonical PNG masters and expanded
# UTF-8 manifests authored for this project, not ExAV archive blobs. They share
# the bundled pack and recipe compiler; their provenance is recorded separately.
ORIGINAL = PLUGINS
ORIGINAL_PLUGINS = {'online.freetrain.road.cars': dict(
    dependencies=['jp.co.tripod.chiname.lib'], generator='scripts/road-cars-art.py',
    author='FreeTrain Online contributors←C477@2両目', license='LGPL-2.1-or-later', notice='trunk/doc/COPYING.txt')}
# Factory implementations an original declaration may name by its type.
ORIGINAL_TYPES = {'picture': dict(name='freetrain.contributions.common.PictureContribution', codebase=None),
                  'DummyCar': dict(name='freetrain.world.road.dummycar.DummyCarContribution', codebase='DummyCars.DLL')}
OUTPUT = ROOT / 'web/public/content/bundled-v2'
CATALOG = ROOT / 'src/FreeTrain.Online.Content/bundled-v2.json'
PIN = '883cf7d81cf49db25ff38cd3a25d0f140afe31a0'
PACK = 'exav-stable-bundled'
URL = '/content/bundled-v2/'
RETIRED_PLUGINS = {'jp.co.tripod.chiname.lib.generic'}


def retained(rows):
    """Keep the frozen review as evidence while omitting retired runtime plugins."""
    return [row for row in rows if not any(plugin in json.dumps(row, ensure_ascii=False)
                                      for plugin in RETIRED_PLUGINS)]


def digest(data):
    return hashlib.sha256(data).hexdigest()


def dump(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + '\n').encode('utf-8')


def safe_path(path):
    if (not isinstance(path, str) or not path or '\\' in path or ':' in path
            or path.startswith('/') or any(p in ('', '.', '..') for p in path.split('/'))):
        raise ValueError('Unsafe content path: ' + str(path))
    return path


def checked_read(root, path):
    path = safe_path(path)
    target = root / path
    if not target.resolve().is_relative_to(root.resolve()) or target.is_symlink():
        raise ValueError('Content path escapes input root: ' + path)
    return target.read_bytes()


def input_path(path, root=INPUT):
    """Map stable ExAV inventory paths to the maintained plugin layout."""
    if path.startswith('source/trunk/plugins/'):
        _, _, _, plugin, *relative = path.split('/')
        if not relative:
            raise ValueError('Missing plugin file: ' + path)
        return PLUGINS.joinpath(plugin, *relative)
    return root / path


def canonical_input_path(path):
    """The review keeps archive BMP identities; maintained plugin sheets are PNG."""
    if path.startswith('source/trunk/plugins/') and path.lower().endswith('.bmp'):
        if path.endswith('/jp.sourceforge.freetrain-exav.plugin.tools.stationlist/StationList_Icon.bmp'):
            return path + '.png'  # The same plugin already owns StationList_Icon.png.
        return path[:-4] + '.png'
    return path


def read_input(path, root=INPUT):
    target = input_path(canonical_input_path(safe_path(path)), root)
    base = PLUGINS if path.startswith('source/trunk/plugins/') else root
    if not target.resolve().is_relative_to(base.resolve()) or target.is_symlink():
        raise ValueError('Content path escapes input root: ' + path)
    return target.read_bytes()


def xml_tree(node):
    return dict(tag=node.tag, attributes=dict(node.attrib), text=(node.text or '').strip(),
                children=[xml_tree(c) for c in node])


def children(node, tag):
    return [c for c in node['children'] if c['tag'] == tag]


def contribution_category_nodes(contribution, valid_ids, label):
    declared = contribution.findall('category')
    if not declared or len(list(contribution.iter('category'))) != len(declared):
        raise ValueError('Missing direct category byid: ' + label)
    for node in declared:
        if set(node.attrib) - {'byid', 'hide'} or node.get('byid') not in valid_ids:
            raise ValueError('Invalid category byid: ' + label)
    return [xml_tree(node) for node in declared]


def unique(rows, key, label):
    result = {}
    for row in rows:
        identity = row[key]
        if identity in result:
            raise ValueError('Duplicate ' + label + ': ' + identity)
        result[identity] = row
    return result


def plugin_order(plugins):
    by_id = unique(plugins, 'id', 'plugin')
    order, visiting, done = [], set(), set()
    def visit(identity):
        if identity in visiting:
            raise ValueError('Cyclic plugin dependency: ' + identity)
        if identity not in by_id:
            raise ValueError('Missing plugin dependency: ' + identity)
        if identity in done:
            return
        visiting.add(identity)
        for dependency in sorted(by_id[identity]['dependencies']):
            visit(dependency)
        visiting.remove(identity)
        done.add(identity)
        order.append(identity)
    for identity in sorted(by_id):
        visit(identity)
    return order


def refresh(source_root, check=False):
    # Reuse the bounded, source-reviewed XML parser only during explicit refresh.
    spec = importlib.util.spec_from_file_location('inventory', ROOT / 'scripts/inventory-parity.py')
    inventory = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(inventory)
    baseline = json.loads((ROOT / 'doc/parity/exav-baseline.json').read_text())
    review_bytes = (ROOT / 'doc/parity/exav-content-review.json').read_bytes()
    ledger_bytes = (ROOT / 'doc/parity/exav-ledger.json').read_bytes()
    review, ledger = json.loads(review_bytes), json.loads(ledger_bytes)
    if baseline['revision'] != PIN or review['source']['revision'] != PIN or ledger['source']['revision'] != PIN:
        raise ValueError('Bundled source pin differs from reviewed stable baseline')
    tree = inventory.Tree(source_root, PIN, 'trunk')
    files = {r['baselinePath']: r for r in ledger['fileInventory']}
    paths = ({r['baselinePath'] for r in review['manifests'] + review['assets']}
             | {r['path'] for r in review['referencedFiles'] + review['notices']}
             | {path for r in review['recipes'] for path in r['effectiveImplementation'].get('sources', [])}
             | {'trunk/lib/DirectXWraper/AlphaBlender.cpp'})
    # The reviewed recipes retain source paths and hashes, but executable C#
    # source is archived outside this repository after the parity port.
    paths = {path for path in paths if not path.endswith('.cs')}
    paths = {path for path in paths if not any('/' + plugin + '/' in path for plugin in RETIRED_PLUGINS)}
    payload = {}
    records = []
    for path in sorted(paths):
        safe_path(path)
        raw = tree.read(path.removeprefix('trunk/'))
        if digest(raw) != files[path]['sha256']:
            raise ValueError('Reviewed source hash mismatch: ' + path)
        data, normalization = raw, 'none'
        if path.endswith('/plugin.xml'):
            text = raw.decode('cp932' if re.search(br'encoding=[\'"](?:Shift_JIS|CP932)', raw, re.I) else 'utf-8-sig')
            text = re.sub(r'(<\?xml[^>]*encoding=)[\'"][^\'"]+[\'"]', r'\1"utf-8"', text, count=1)
            data, normalization = text.encode('utf-8'), 'EXAV-ENC-001'
            maintained = input_path('source/' + path)
            block = re.search(br'(?ms)^  <localizations\b.*?^  </localizations>\r?\n',
                              maintained.read_bytes()) if maintained.exists() else None
            parsed = inventory.manifest(data)[0]
            expanded = ET.tostring(parsed, encoding='utf-8', xml_declaration=True) + b'\n'
            if block:
                data = invert_plugin_localizations.apply_english_source(data, block.group())
                expanded = invert_plugin_localizations.apply_english_source(expanded, block.group())
            data = re.sub(rb'(?i)\.bmp\b', b'.png', data)
            expanded = re.sub(rb'(?i)\.bmp\b', b'.png', expanded)
            payload['source/' + path] = expanded
            data = expanded
        elif path.startswith('trunk/plugins/') and path.lower().endswith('.bmp'):
            width, height, pixels = decode(raw)
            data = png_master(width, height, pixels)
            normalization = 'EXAV-PNG-001'
            payload['source/' + path] = data
        elif path.startswith('trunk/plugins/') and path.lower().endswith('.xml'):
            data = re.sub(rb'(?i)\.bmp\b', b'.png', raw).replace(b'\r\n', b'\n')
            data = b'\n'.join(line.rstrip(b' \t') for line in data.split(b'\n'))
            normalization = 'EXAV-PNG-REF-001' if data != raw else 'none'
            payload['source/' + path] = data
        else:
            payload['source/' + path] = data
        records.append(dict(path=path, canonicalPath=canonical_input_path('source/' + path).removeprefix('source/'),
                            sourceSha256=digest(raw), sha256=digest(data), bytes=len(data),
                            normalization=normalization,
                            expandedSha256=digest(expanded) if path.endswith('/plugin.xml') else None))
    selected = dict(source=review['source'], sourceId=review['sourceId'],
                    reviewSha256=digest(review_bytes), ledgerSha256=digest(ledger_bytes),
                    plugins=[dict(id=p['pluginId'], path=p['baselinePath'], dependencies=p['dependencies'],
                                  scope=p['scope'], title=p['title'], author=p['author']) for p in retained(ledger['plugins'])],
                    recipes=retained(review['recipes']), generatedChildren=retained(review['generatedChildren']), assets=retained(review['assets']),
                    pictures=retained(review['pictureRegistrations']), aliases=retained(review['aliases']), notices=review['notices'],
                    resourceDiagnostics=review['resourceDiagnostics'], embeddedResources=review['embeddedResources'],
                    translations=retained(review['translationEntries']),
                    geometry={k:v for k,v in json.loads((ROOT / 'doc/parity/exav-geometry.json').read_bytes()).items() if k in ('patterns','sourceHashes')},
                    geometryGallery={k:v for k,v in json.loads((ROOT / 'doc/parity/exav-geometry-gallery.json').read_bytes()).items() if k in ('recipes','sourceHashes')})
    review_data = dump(selected)
    index = dict(schemaVersion=1, packId=PACK, version='1', source=review['source'],
                 reviewSha256=digest(review_data), files=records,
                 adaptations=['EXAV-ENC-001: UTF-8 manifests with identical expanded declarations',
                              'EXAV-DIR-001: SOUTH is the portable parser token; source metadata remains literal',
                              'EXAV-PNG-001: literal RGB sprite sheets converted losslessly to canonical PNG; original BMP hashes remain source evidence',
                              'EXAV-PNG-REF-001: maintained plugin XML image references use PNG sheet names'])
    payload['review.json'], payload['source-index.json'] = review_data, dump(index)
    expected_paths = {canonical_input_path(path) for path in payload}
    actual_paths = {p.relative_to(INPUT).as_posix() for p in INPUT.rglob('*') if p.is_file()}
    plugin_ids = {r['path'].split('/')[2] for r in records if r['path'].startswith('trunk/plugins/')}
    actual_paths.update('source/trunk/plugins/' + p.relative_to(PLUGINS).as_posix()
                        for p in PLUGINS.rglob('*') if p.is_file() and p.relative_to(PLUGINS).parts[0] in plugin_ids)
    # Validate everything before publishing; --check is fully read-only.
    if check:
        if actual_paths - BGM_OVERLAYS != expected_paths:
            raise ValueError('Pinned source input set drift: ' + str(sorted((actual_paths - BGM_OVERLAYS) ^ expected_paths)))
        for path, data in payload.items():
            if read_input(path) != data:
                raise ValueError('Pinned source input drift: ' + path)
    else:
        for path, data in payload.items():
            target = input_path(canonical_input_path(path))
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
        for path in actual_paths - expected_paths - BGM_OVERLAYS:
            input_path(path).unlink()


def load_inputs(root=INPUT):
    index_data = checked_read(root, 'source-index.json')
    index = json.loads(index_data)
    if (index['schemaVersion'] != 1 or index['packId'] != PACK or index['version'] != '1'
            or index['source']['revision'] != PIN or index['source']['subtree'] != 'trunk'):
        raise ValueError('Unsupported prepared bundled source identity')
    review_data = checked_read(root, 'review.json')
    if digest(review_data) != index['reviewSha256']:
        raise ValueError('Prepared source review drift')
    review = json.loads(review_data)
    files, expected = {}, {'source-index.json', 'review.json'}
    unique(index['files'], 'path', 'source path')
    for record in index['files']:
        path = safe_path(record['path'])
        if path.endswith('.cs'):
            raise ValueError('Archived C# source must not be a bundled input: ' + path)
        canonical = safe_path(record.get('canonicalPath', path))
        if canonical != canonical_input_path('source/' + path).removeprefix('source/'):
            raise ValueError('Unexpected canonical path: ' + canonical)
        raw = read_input('source/' + path, root)
        if record['expandedSha256'] is not None:
            # The pinned hashes are audit evidence. The maintained manifest is
            # the editable input; generated-output checks catch catalog drift.
            if len(raw) > 32 * 1024 * 1024 or b'<!DOCTYPE' in raw or b'<!ENTITY' in raw:
                raise ValueError('Unsafe maintained manifest: ' + path)
        elif len(raw) != record['bytes'] or digest(raw) != record['sha256']:
            raise ValueError('Prepared source drift: ' + path)
        files[path] = raw
        expected.add('source/' + canonical)
    actual = {p.relative_to(root).as_posix() for p in root.rglob('*') if p.is_file()}
    bundled_ids = {r['path'].split('/')[2] for r in index['files'] if r['path'].startswith('trunk/plugins/')}
    for plugin in bundled_ids:
        for file in (PLUGINS / plugin).rglob('*'):
            if file.is_file():
                name = file.relative_to(PLUGINS / plugin).as_posix()
                actual.add('source/trunk/plugins/' + plugin + '/' + name)
    if actual - BGM_OVERLAYS != expected:
        raise ValueError('Unexpected/missing bundled source inputs: ' + str(sorted(actual ^ expected)))
    return index, review, files, digest(index_data)


def load_original(review, root=ORIGINAL):
    """Merge port-original plugins into the reviewed rows; returns (review, files, records)."""
    files, records = {}, []
    plugins, recipes, assets, pictures = [], [], [], []
    notices = {n['path']: n for n in review['notices']}
    expected = set()
    for identity, meta in sorted(ORIGINAL_PLUGINS.items()):
        directory = 'original/plugins/' + identity
        manifest_path = directory + '/plugin.xml'
        raw = checked_read(root, identity + '/plugin.xml')
        if b'<!DOCTYPE' in raw or b'<!ENTITY' in raw:
            raise ValueError('Original manifests must be expanded: ' + manifest_path)
        node = ET.fromstring(raw)
        if node.tag != 'plug-in' or [d.attrib.get('on') for d in node.findall('depend')] != meta['dependencies']:
            raise ValueError('Original manifest identity drift: ' + manifest_path)
        files[manifest_path] = raw
        records.append(dict(path=manifest_path, sha256=digest(raw), bytes=len(raw), generator=meta['generator']))
        expected.add(identity + '/plugin.xml')
        plugins.append(dict(id=identity, path=manifest_path, dependencies=meta['dependencies'], scope='in-scope',
                            title=node.findtext('title'), author=node.findtext('author')))
        credits = []
        for index, contribution in enumerate(node.findall('contribution')):
            kind, ident = contribution.attrib['type'], contribution.attrib['id']
            if kind not in ORIGINAL_TYPES:
                raise ValueError('Unsupported original contribution type: ' + kind)
            coverage = f'original:contribution:{identity}:{index}:{ident}'
            implementation = dict(ORIGINAL_TYPES[kind], resolution='original-plugin-factory', sources=[])
            recipes.append(dict(coverageId=coverage, contributionId=ident, pluginId=identity, scope='in-scope',
                                contributionType=kind, effectiveImplementation=implementation,
                                declaration=xml_tree(contribution), ruleIds=['original-content']))
            credits.append(dict(coverageId=coverage, author=meta['author']))
            if kind == 'picture':
                pictures.append(dict(owner=coverage, pictureId=ident, source='manifest-picture',
                                     declaration=xml_tree(contribution.find('picture'))))
        for picture in node.iter('picture'):
            if 'src' not in picture.attrib:
                continue
            relative = safe_path(picture.attrib['src'])
            path = directory + '/' + relative
            if path in files:
                continue
            raw = checked_read(root, identity + '/' + relative)
            files[path] = raw
            expected.add(identity + '/' + relative)
            records.append(dict(path=path, sha256=digest(raw), bytes=len(raw), generator=meta['generator']))
            if meta['notice'] not in notices:
                raise ValueError('Unknown original notice: ' + meta['notice'])
            assets.append(dict(coverageId='original:asset:' + path, baselinePath=path, sha256=digest(raw), bytes=len(raw),
                               mediaType='png', scope='in-scope', declaredPluginAuthor=meta['author'],
                               directContributionCredits=credits, notices=[notices[meta['notice']]],
                               reachability='original-plugin', license=meta['license']))
    actual = {p.relative_to(root).as_posix() for identity in ORIGINAL_PLUGINS
              for p in (root / identity).rglob('*') if p.is_file()} if root.exists() else set()
    if actual != expected:
        raise ValueError('Unexpected/missing original inputs: ' + str(sorted(actual ^ expected)))
    merged = dict(review, plugins=review['plugins'] + plugins, recipes=review['recipes'] + recipes,
                  assets=review['assets'] + assets, pictures=review['pictures'] + pictures)
    return merged, files, records


def resolve_resource(files, directory, reference):
    # Legacy case-insensitive paths are resolved exactly once into canonical paths.
    reference = reference.replace('\\', '/')
    safe_path(reference)
    path = directory + '/' + reference
    matches = [p for p in files if p.casefold() == path.casefold()]
    if len(matches) != 1:
        raise ValueError('Missing/ambiguous resource: ' + path)
    return matches[0]


def picture_variants(declaration, directory, files, resolver=resolve_resource):
    def day(node):
        return dict(path=resolver(files, directory, node['attributes']['src']), treatment='authored')
    def night(node):
        overrides = children(node, 'override')
        return day(overrides[0]) if overrides and overrides[0]['attributes'].get('when') == 'night' else None
    specified = [[None, None] for _ in range(4)]
    specified[0] = [day(declaration), night(declaration)]
    for node in children(declaration, 'override'):
        when = node['attributes']['when']
        if when == 'night':
            continue
        if when not in ('spring', 'summer', 'autumn', 'fall', 'winter'):
            raise ValueError('Unknown picture override: ' + when)
        season = {'spring': 0, 'summer': 1, 'autumn': 2, 'fall': 2, 'winter': 3}[when]
        if 'src' in node['attributes']:
            specified[season][0] = day(node)
        specified[season][1] = night(node)
    result = []
    for season, (authored_day, authored_night) in enumerate(specified):
        effective_day = authored_day or result[0]['day']
        effective_night = authored_night or (dict(path=effective_day['path'], treatment='automatic-night-rgb888-v1')
                                            if authored_day else result[0]['night'])
        result.append(dict(season=('spring', 'summer', 'autumn', 'winter')[season], day=effective_day, night=effective_night))
    return result


def system_recipes(catalog, review):
    """Promote P0's source-reviewed rail crop tables into runtime records."""
    compiler = Compiler(catalog)
    result = []
    pictures_by_path = {}
    for picture in catalog['pictures']:
        for v in picture.get('variants',[]):
            pictures_by_path.setdefault(v['day']['path'],picture['id'])
    # Geometry gallery includes explicit platform/stair constructors and aliases.
    rows = list(review['geometryGallery']['recipes'])
    # EXAV-GAL-001: correct the prepared crop, retaining the pinned source witness.
    # The authored roofed partner of x256 is x288 (32px stride), not source x388.
    rows = [dict(row, rectangle=[288,4,32,36], sourceCorrection=dict(
                issue='EXAV-GAL-001', originalRectangle=row['rectangle'],
                reason='Authored roofed partner at x288; source x388 exceeds sheet bounds.'))
            if row['id'] in {m+'-stair-23' for m in ('concrete','brown','green')}
            else row for row in rows]
    for p in review['geometry']['patterns']:
        rows.append(dict(id='pattern/'+str(p['id']), path='core/res/'+p['sheet'],
                         rectangle=p['rectangle'],anchor=p['anchor'],sourceSymbol='RailPattern'))
    def system(key, resource, rect, anchor, symbol):
        rows.append(dict(id=key,path='core/res/'+resource,rectangle=rect,anchor=anchor,sourceSymbol=symbol))
    # P4-10: pinned BridgePierVoxel.cs slopeNESprite; S/W ramps use this
    # second crop while N/E retain the gallery's default system:pier.
    system('pier/slopeNE','BridgePier.bmp',[32,0,32,32],[0,16],'BridgePierVoxel.slopeNESprite')
    for side in range(2):
        for left in range(5):
            for right in range(5):
                system(f'cliff/{side}/{left}/{right}','Cliff.bmp',[side*16+right*32,left*24,16,24],[0,8], 'MountainVoxel.initCliffSprites')
    for direction in range(4):
        for door in range(2):
            index=direction+2 if door and direction>=2 else direction
            system(f'construction/fence/{direction}/{door}','ConstructionFence.bmp',[index*32,0,32,32],[0,16],'ConstructionSite.VoxelImpl')
    ground=[([96,1,32,16],[0,0]),([64,17,32,16],[0,0]),([96,17,32,16],[0,0]),
            ([64,0,32,17],[0,1]),([0,0,32,47],[0,31]),([32,0,32,47],[0,31]),([96,33,32,24],[0,8])]
    for i,(rect,anchor) in enumerate(ground):
        system(f'construction/ground/{i}','ConstructionGround.bmp',rect,anchor,'ConstructionSite.VoxelImpl')
    codes=['0011','1011','1001','0000','0111','1111','1101','0101','0110','1110','1100','1010','0010','0100','1000','0001']
    for level in range(3):
        for i,code in enumerate(codes):
            system(f'construction/bones/{level}/{code}','ConstructionBones.bmp',[level*128+(i%4)*32,(i//4)*32,32,32],[0,16],'ConstructionSite.VoxelImpl')
    for i,(rect,anchor) in enumerate([([0,0,16,32],[0,16]),([16,0,16,32],[-16,16]),([16,32,16,32],[-16,16]),([0,32,16,32],[0,16])]):
        system(f'construction/wall/{i}','ConstructionWall.bmp',rect,anchor,'ConstructionSite.VoxelImpl')
    for i,name in enumerate(('spring','winter','water','underground')):
        system('ground/'+name,'EmptyChip.bmp',[i*32,0,32,16],[0,0],'ResourceUtil.groundChips')
    system('cursor','cursorChip.bmp',[0,0,32,16],[0,0],'ResourceUtil.removerChip')
    for row in rows:
        path='trunk/'+row['path']
        matches=[p for p in pictures_by_path if p.casefold()==path.casefold()]
        if len(matches)==1:
            path=matches[0]
        if path not in pictures_by_path:
            # Every train crop is already supplied by its contribution recipe.
            if row['id'].startswith('car-'):
                continue
            raise ValueError('Unbound system recipe path: '+path)
        compiler.frames=[]
        compiler.add(row['id'],pictures_by_path[path],row['rectangle'],row['anchor'])
        result.append(dict(id='system:'+row['id'],pluginId='system',sourcePath=path,
            handler='source-geometry',sourceSymbol=row['sourceSymbol'],fields={},frames=compiler.frames,
            status='source-diagnostic' if compiler.frames[0]['status']!='ready' else 'ready'))
        if 'sourceCorrection' in row:
            result[-1]['sourceCorrection'] = row['sourceCorrection']
    return result


def prepared_bitmap(path, raw):
    width, height, pixels = decode_png(raw) if raw.startswith(b'\x89PNG\r\n\x1a\n') else decode(raw)
    # Web ground art: flatten the land and snow diamonds while retaining their
    # exact transparency footprints and the water/underground source tiles.
    if path in ('trunk/core/res/EmptyChip.bmp', 'trunk/core/res/EmptyChip_n.bmp'):
        colors = ((219, 195, 131), (255, 255, 255)) if path.endswith('/EmptyChip.bmp') else ((55, 49, 33), (64, 64, 64))
        key = pixels[0]
        for y in range(16):
            for x in range(64):
                i = y * width + x
                if pixels[i] != key:
                    pixels[i] = colors[x // 32]
    # The suburban Yoshinoya source has 11 stray near-magenta background pixels.
    # Restore the exact color key before day/night conversion; keep archive bytes.
    if path == 'trunk/plugins/org.kohsuke.freetrain.structure.eshi/yosinoya2.bmp':
        for x, y in ((37, 15), (38, 15), (37, 16), (38, 16), (37, 17), (38, 17),
                     (28, 18), (28, 19), (28, 21), (28, 22), (38, 40)):
            pixels[y * width + x] = pixels[0]
    return width, height, pixels


def render_surfaces(catalog, files, artifact):
    """Bake source effects once per sheet; hash/mask caches follow real variants."""
    pictures={p['id']:p for p in catalog['pictures']}
    assets={a['path']:a for a in catalog['assets']}
    sets, masks, surface_cache, mask_cache = {}, {}, {}, {}

    @lru_cache(maxsize=32)
    def bitmap(path):
        return prepared_bitmap(path, files[path])

    @lru_cache(maxsize=32)
    def opacity(path, automatic):
        return bytes(48 if pixel[3] == 0 else 49 for pixel in surface(bitmap(path)[2], automatic))

    for recipe in catalog['renderRecipes']:
        for frame in recipe['frames']:
            if frame['status']=='invisible':
                continue
            picture=pictures[frame['pictureId']]
            settings=frame['effect']
            set_id=digest(dump(dict(picture=frame['pictureId'],effect=settings)))
            if set_id not in sets:
                bindings={}
                for variant in picture['variants']:
                    for mode in ('day','night'):
                        v=variant[mode]; path=v['path']; automatic=v['treatment']=='automatic-night-rgb888-v1'
                        cache_key=(path,automatic,dump(settings),mode)
                        if cache_key not in surface_cache:
                            if settings['kind']!='simple':
                                w, h, pixels = bitmap(path)
                                rgba = surface(pixels, automatic)
                                rgba=[transform_pixel(p,settings,mode=='night') for p in rgba]
                                output=artifact(png(w,h,rgba),'png',path,'effect-'+digest(dump(dict(effect=settings,night=mode=='night',automatic=automatic)))[:16])
                                assets[path].setdefault('derivatives',[]).append(dict(image=output,effect=settings,
                                    treatment=v['treatment'],light=mode))
                            else:
                                output=v['image']
                            surface_cache[cache_key] = output
                        asset = assets[path]
                        bindings[variant['season']+'/'+mode] = dict(image=surface_cache[cache_key],
                            width=asset['width'], height=asset['height'], sourcePath=path)
                sets[set_id]=bindings
            frame['surfaceSet']=set_id
            # ColorMappedSprite/HueTransformSprite override draw only. Their
            # inherited drawAlpha/drawShape use the original picture surface.
            base_id=digest(dump(dict(picture=frame['pictureId'],effect=dict(kind='simple'))))
            if base_id not in sets:
                sets[base_id]={variant['season']+'/'+mode:dict(image=variant[mode]['image'],
                    width=assets[variant[mode]['path']]['width'],height=assets[variant[mode]['path']]['height'],
                    sourcePath=variant[mode]['path']) for variant in picture['variants'] for mode in ('day','night')}
            frame['baseSurfaceSet']=base_id
            frame['masks']={}
            x,y,w,h=frame['rectangle']
            for key,binding in sets[set_id].items():
                if key in frame.get('invalidVariants',[]):
                    continue
                variant=next(v for v in picture['variants'] if v['season']==key.split('/')[0])
                mode=key.split('/')[1]; v=variant[mode]
                opacity_key=(v['path'],v['treatment']=='automatic-night-rgb888-v1')
                crop_key=(opacity_key,tuple(frame['rectangle']))
                if crop_key not in mask_cache:
                    alpha = opacity(*opacity_key)
                    sheet_width = binding['width']
                    start = y * sheet_width + x
                    rows = [alpha[row:row+w].decode('ascii') for row in range(start, start + h * sheet_width, sheet_width)]
                    mask_id=digest(dump(rows)); masks[mask_id]=rows; mask_cache[crop_key]=mask_id
                frame['masks'][key]=mask_cache[crop_key]
    catalog['surfaceSets'],catalog['masks']=sets,masks


def prepare(root=INPUT, original_root=ORIGINAL):
    index, review, files, index_hash = load_inputs(root)
    pinned = {key: len(review[key]) for key in ('plugins', 'recipes')}
    review, original_files, original_records = load_original(review, original_root)
    files = dict(files, **original_files)
    # Category membership is maintained in editable plugin.xml files. The
    # reviewed declarations stay pinned; only this presentation metadata is
    # overlaid, with strict IDs from the ExAV category tree.
    category_ids = {row['id'] for row in json.loads(
        (ROOT / 'web/src/generated/exav-category-tree.json').read_text())}
    source_ids = {node.get('id') for node in ET.parse(
        ROOT / 'attic/plugins/jp.co.tripod.chiname.lib.generic/CategoryTree.xml').iter('category')}
    if category_ids != source_ids:
        raise ValueError('Generated ExAV category tree differs from the source IDs')
    category_ids.add('00')
    category_types = {'commercial', 'varHeightBuilding', 'HalfVoxelStructure',
                      'station', 'railStationary', 'railSignal', 'electricPole',
                      'specialRail', 'road', 'DummyCar', 'land', 'specialStructure'}
    categories = {}
    for plugin in review['plugins']:
        if plugin['scope'] != 'in-scope':
            continue
        manifest = ET.fromstring(files[plugin['path']])
        for contribution in manifest.findall('contribution'):
            if contribution.get('type') not in category_types:
                continue
            ident = contribution.get('id')
            categories[ident] = contribution_category_nodes(contribution, category_ids, f'{plugin["id"]}/{ident}')
    for row in review['recipes']:
        if row['contributionType'] in category_types and row['scope'] == 'in-scope':
            declared = categories.get(row['contributionId'])
            if not declared:
                raise ValueError('Missing category metadata: ' + row['contributionId'])
            row['declaration']['children'] = [node for node in row['declaration']['children']
                                              if node['tag'] != 'category'] + declared
    original_ids = set(ORIGINAL_PLUGINS)
    plugins = [p for p in review['plugins'] if p['scope'] == 'in-scope']
    order = plugin_order(plugins)
    by_plugin = unique(plugins, 'id', 'plugin')
    localizations = {}
    for plugin in review['plugins']:
        manifest = ET.fromstring(files[plugin['path']])
        entry = plugin_localizations.read(manifest, plugin['path'])
        if entry:
            entry['packId'] = PACK
            entry['sourceRevision'] = index['source']['revision']
            localizations[plugin['id']] = entry
    recipes = unique(review['recipes'], 'coverageId', 'declaration coverage')
    artifacts, assets = {}, []
    def artifact(data, extension, source_path, treatment):
        relative = source_path.removeprefix('trunk/')
        name = str(PurePosixPath(relative).parent) + '/media/' + PurePosixPath(relative).name + '.' + treatment + '.' + digest(data) + '.' + extension
        artifacts[name] = data
        return dict(url=URL+name, sha256=digest(data), bytes=len(data))
    for row in review['assets']:
        path = row['baselinePath']
        raw = files[path]
        indexed = next((r for r in index['files'] if r['path'] == path), None)
        if (indexed['sourceSha256'] if indexed else digest(raw)) != row['sha256']:
            raise ValueError('Media differs from pinned review: ' + path)
        parts = PurePosixPath(path).parts
        plugin_id = parts[2] if parts[1] == 'plugins' else None
        asset = dict(path=path, pluginId=plugin_id, namespace=plugin_id or 'core', sourceSha256=row['sha256'], mediaType=row['mediaType'],
                     reachability=row['reachability'], notices=row['notices'],
                     author=row['declaredPluginAuthor'], credits=row['directContributionCredits'],
                     attribution=dict(declaredPluginAuthor=row['declaredPluginAuthor'],
                         directContributionCredits=row['directContributionCredits'],
                         individualImageAuthorStatus='not independently verified; preserve declared evidence'))
        original = path.startswith('original/')
        if row['mediaType'] == 'bmp' or original:
            width, height, pixels = prepared_bitmap(path, raw)
            if path in ('trunk/core/res/EmptyChip.bmp', 'trunk/core/res/EmptyChip_n.bmp'):
                asset['adaptation'] = 'Web flat land/snow tiles: uniform #dbc383/#ffffff (authored night #373121/#404040); original alpha footprints preserved.'
            if path == 'trunk/plugins/org.kohsuke.freetrain.structure.eshi/yosinoya2.bmp':
                asset['adaptation'] = 'Restore 11 stray near-magenta background pixels to the exact #ff00ff transparency key; pinned source bytes preserved.'
            asset.update(width=width, height=height, status='converted-surface',
                         day=artifact(png(width, height, surface(pixels)), 'png', path, 'day'),
                         night=artifact(png(width, height, surface(pixels, True)), 'png', path, 'night'))
        if original:
            asset.update(license=row['license'], origin='original-plugin')
        elif row['mediaType'] != 'bmp':
            asset.update(status='retained-midi' if row['mediaType'] == 'mid' else 'retained-native',
                         native=artifact(raw, row['mediaType'], path, 'native'))
        assets.append(asset)
    assets_by_path = unique(assets, 'path', 'asset')
    factories, definitions, excluded = [], [], []
    for identity in order:
        for row in review['recipes']:
            if row['pluginId'] != identity:
                continue
            entry = dict(id=row['contributionId'], pluginId=identity, type=row['contributionType'],
                         sourcePath=by_plugin[identity]['path'], coverageId=row['coverageId'],
                         implementation=row['effectiveImplementation'], declaration=row['declaration'],
                         ruleIds=row['ruleIds'])
            if row['contributionType'] == 'contribution':
                factories.append(entry)
            else:
                entry.update(status='prepared; gameplay-unavailable', diagnostic='recipe-runtime-pending')
                definitions.append(entry)
    for row in review['generatedChildren']:
        parent = recipes[row['generatedFrom']]
        definitions.append(dict(id=row['contributionId'], pluginId=row['pluginId'], type=row['contributionType'],
                                sourcePath=by_plugin[row['pluginId']]['path'], coverageId=row['coverageId'],
                                generatedFrom=parent['contributionId'], colorIndex=row['colorIndex'],
                                directionIndex=row['directionIndex'], spriteAttributes=row['spriteAttributes'],
                                status='prepared; gameplay-unavailable', diagnostic='recipe-runtime-pending'))
    unique(definitions, 'id', 'contribution ID')
    unique(factories, 'id', 'factory ID')
    definitions_by_id = {d['id']: d for d in definitions}
    for row in review['recipes']:
        if row['scope'] == 'excluded':
            excluded.append(dict(id=row['contributionId'], pluginId=row['pluginId'], type=row['contributionType'], reason='owner-exclusion'))
    for row in review['aliases']:
        if row['target'] not in definitions_by_id:
            raise ValueError('Unresolved selection/reversal: ' + row['target'])
    # Prepared presentation fields use the English manifest source.
    for plugin_id, block in localizations.items():
        plugin = by_plugin.get(plugin_id)
        if plugin is None:
            continue
        entries = block['locales'].get('ja', {})
        for field in ('title', 'author'):
            if field in entries:
                plugin[field] = entries[field]['source']
    for declaration in factories + definitions:
        if 'declaration' not in declaration:
            continue
        declaration['declaration'] = copy.deepcopy(declaration['declaration'])
        entries = localizations.get(declaration['pluginId'], {}).get('locales', {}).get('ja', {})
        for child in declaration['declaration']['children']:
            entry = entries.get(f"{declaration['id']}/{child['tag']}")
            if entry:
                child['text'] = entry['source']
    pictures = {}
    for row in review['pictures']:
        record = dict(id=row['pictureId'], owner=row['owner'], source=row['source'])
        if row['source'] == 'manifest-picture':
            owner = recipes[row['owner']]
            directory = str(PurePosixPath(by_plugin[owner['pluginId']]['path']).parent)
            variants = picture_variants(row['declaration'], directory, files)
            for variant in variants:
                for mode in ('day', 'night'):
                    value = variant[mode]
                    asset = assets_by_path[value['path']]
                    value['image'] = asset['night' if value['treatment'] == 'automatic-night-rgb888-v1' else 'day']
            record.update(status='prepared-picture', variants=variants)
        else:
            resource = row.get('resource', 'terrace.bmp')
            if row['source'] == 'cached-system-picture':
                directory = 'trunk/core/res'
            elif row['source'] == 'contribution-loadPicture':
                owner = recipes[row['owner']]
                directory = str(PurePosixPath(by_plugin[owner['pluginId']]['path']).parent)
            elif row['source'] == 'source-picture-literal' and row['pictureId'] == '{2A333E1B-7AA0-4A96-A054-DAEEEB84F953}':
                directory = 'trunk/plugins/org.kohsuke.freetrain.terrain.terrace'
            else:
                raise ValueError('Unsupported code picture binding: '+row['pictureId'])
            path = resolve_resource(files, directory, resource)
            authored_night = {'EmptyChip.bmp':'EmptyChip_n.bmp', 'cursorChip.bmp':'cursorChip.bmp',
                              'RailRoads.bmp':'RailRoads_n.bmp'}.get(resource)
            night_path = resolve_resource(files, directory, authored_night) if authored_night else path
            record.update(status='prepared-picture', resource=resource, bindingEvidence=row.get('evidence',row['owner']),
                          variants=[dict(season=season,
                              day=dict(path=path,treatment='authored',image=assets_by_path[path]['day']),
                              night=dict(path=night_path,treatment='authored' if authored_night else 'automatic-night-rgb888-v1',
                                  image=assets_by_path[night_path]['day' if authored_night else 'night']))
                              for season in ('spring','summer','autumn','winter')])
        if record['id'] in pictures:
            if {k:v for k,v in record.items() if k not in ('owner','bindingEvidence')} != {k:v for k,v in pictures[record['id']].items() if k not in ('owner','bindingEvidence')}:
                raise ValueError('Conflicting picture ID: ' + record['id'])
        else:
            pictures[record['id']] = record
    notices = []
    for row in review['notices']:
        raw = files[row['path']]
        # Distribution notices remain exact source bytes, not guessed translations.
        name = 'notices/' + PurePosixPath(row['path']).name
        if name in artifacts and artifacts[name] != raw:
            name = 'notices/' + row['sha256'] + '-' + PurePosixPath(row['path']).name
        artifacts[name] = raw
        notices.append(dict(path=row['path'], sha256=digest(raw), url=URL+name))
    diagnostics = [dict(code='recipe-runtime-pending', phase='P2/P3-P9', count=len(definitions),
                        detail='Prepared declarations do not register executable gameplay handlers.'),
                   dict(code='native-pixel-formats-pending', phase='P2', detail='RGB888 conversion is explicit; native 555/565 capture is unverified.'),
                   dict(code='embedded-ui-resource-pending', phase='P2/P9', count=len(review['embeddedResources']),
                        detail='Serialized resource metadata retained inert; no CLR objects activated.'),
                   dict(code='translation-review-pending', phase='P2/P9', count=len(review['translations']),
                        detail='Japanese source text and donor candidates preserved; no unreviewed English substituted.')]
    diagnostics.extend(dict(code='source-project-gap', phase='P2/P9', **r) for r in review['resourceDiagnostics'])
    catalog = dict(schemaVersion=2, packId=PACK, version='2', source=index['source'], sourceIndexSha256=index_hash,
                   status='prepared; not selected by a world profile', pluginOrder=order,
                   plugins=[by_plugin[p] for p in order], localizations=localizations,
                   factories=factories, contributions=definitions,
                   pictures=list(pictures.values()), selections=review['aliases'], assets=assets, notices=notices,
                   excluded=excluded, diagnostics=diagnostics,
                   counts=dict(manifests=pinned['plugins'], selectedPlugins=len(plugins) - len(original_ids),
                               declarations=pinned['recipes'], factories=len(factories),
                               contributions=sum(d['pluginId'] not in original_ids for d in definitions),
                               pictures=sum(not p['owner'].startswith('original:') for p in pictures.values()),
                               preparedPictures=sum(p['status']=='prepared-picture' and not p['owner'].startswith('original:') for p in pictures.values()),
                               assets=sum(not a['path'].startswith('original/') for a in assets),
                               convertedBitmaps=sum(a['mediaType']=='bmp' for a in assets),
                               excluded=len(excluded)))
    # Port-original plugins are counted and sourced apart from the pinned ExAV denominators.
    catalog['original'] = dict(policy='Port-original content authored for FreeTrain Online; not part of the pinned ExAV source.',
        plugins=[dict(id=i, **{k: v for k, v in m.items() if k != 'dependencies'}) for i, m in sorted(ORIGINAL_PLUGINS.items())],
        files=original_records,
        counts=dict(plugins=len(original_ids), contributions=sum(d['pluginId'] in original_ids for d in definitions),
                    pictures=sum(p['owner'].startswith('original:') for p in pictures.values()),
                    assets=sum(a['path'].startswith('original/') for a in assets)))
    # P8-13: inert stock market data in manifest load order, bound by this catalog's hash.
    catalog['stockMarket'] = content_stock_market.prepare(definitions, files, resolve_resource)
    catalog['renderRecipes'] = Compiler(catalog).run()
    catalog['renderRecipes'].extend(system_recipes(catalog, review))
    render_surfaces(catalog, files, artifact)
    catalog['pluginMetadata'] = []
    for plugin in catalog['plugins']:
        path = PurePosixPath(plugin['path']).parent.as_posix().removeprefix('trunk/') + '/metadata.json'
        data = dump(dict(plugin=plugin, source=index['source'],
            sourceFiles=[r for r in index['files'] + original_records if r['path'].startswith(str(PurePosixPath(plugin['path']).parent)+'/')],
            contributions=[d for d in definitions if d['pluginId']==plugin['id']],
            assets=[a['path'] for a in assets if a['pluginId']==plugin['id']],
            translations=[t for t in review['translations'] if t['path'].startswith(str(PurePosixPath(plugin['path']).parent)+'/')]))
        artifacts[path] = data
        catalog['pluginMetadata'].append(dict(pluginId=plugin['id'],url=URL+path,sha256=digest(data)))
    provenance = dict(schemaVersion=1, packId=PACK, version='2', source=index['source'],
        attributionPolicy='Plugin namespace and declared credits are source evidence; individual image authorship is unverified unless explicitly credited.',
        sourceIndexSha256=index_hash, assets=assets, plugins=catalog['plugins'], pluginMetadata=catalog['pluginMetadata'], contributions=[dict(id=d['id'],pluginId=d['pluginId'],
            sourcePath=d['sourcePath'],coverageId=d['coverageId']) for d in definitions], notices=notices,
        original=catalog['original'])
    artifacts['provenance.json'] = dump(provenance)
    catalog['provenance'] = dict(url=URL+'provenance.json',sha256=digest(artifacts['provenance.json']))
    catalog['recipeCounts'] = dict(recipes=len(catalog['renderRecipes']),
        frames=sum(len(r['frames']) for r in catalog['renderRecipes']),
        invalidCrops=sum(f['status']=='invalid-source-crop' for r in catalog['renderRecipes'] for f in r['frames']),
        surfaceSets=len(catalog['surfaceSets']))
    data = dump(catalog)
    artifacts['catalog.json'] = data
    artifacts['catalog.sha256'] = (digest(data) + '\n').encode()
    return catalog, artifacts


def verify_historical_artifacts(root=ROOT):
    # Frozen regression/demo artifacts have their own original-source identity.
    # Reproducing them is an explicit historical research operation, never a
    # canonical build dependency on the obsolete core/ or plugins/ trees.
    frozen = json.loads((root / 'prototype/content-artifacts.json').read_text())
    for row in frozen['files']:
        if digest(checked_read(root, row['path'])) != row['sha256']:
            raise ValueError('Frozen historical artifact drift: ' + row['path'])


def write_outputs(artifacts, check=False):
    expected = set(artifacts)
    actual = {p.relative_to(OUTPUT).as_posix() for p in OUTPUT.rglob('*') if p.is_file()}
    for name, data in artifacts.items():
        path = OUTPUT / name
        if check:
            if not path.is_file() or path.read_bytes() != data:
                raise ValueError('Generated bundled content drift: ' + name)
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    if check:
        if actual != expected:
            raise ValueError('Unexpected/missing bundled outputs: ' + str(sorted(actual ^ expected)))
        if CATALOG.read_bytes() != artifacts['catalog.json']:
            raise ValueError('Server/browser bundled catalog drift')
        if CATALOG.with_suffix('.sha256').read_bytes() != artifacts['catalog.sha256']:
            raise ValueError('Server/browser bundled catalog hash drift')
    else:
        for name in actual - expected:
            (OUTPUT / name).unlink()
        CATALOG.write_bytes(artifacts['catalog.json'])
        CATALOG.with_suffix('.sha256').write_bytes(artifacts['catalog.sha256'])


def gallery(catalog, output):
    if not output.resolve().is_relative_to((ROOT / 'tmp').resolve()):
        raise ValueError('Review gallery must be under this checkout\'s tmp/')
    output.mkdir(parents=True, exist_ok=True)
    cards = []
    for asset in catalog['assets']:
        if asset['mediaType'] != 'bmp':
            continue
        pictures = []
        for mode in ('day', 'night'):
            source = ROOT / 'web/public' / asset[mode]['url'].lstrip('/')
            name = source.name
            (output / name).write_bytes(source.read_bytes())
            pictures.append('<figure><img src="' + name + '"><figcaption>' + mode + '</figcaption></figure>')
        cards.append('<article><h2>' + html.escape(asset['path']) + '</h2><div>' + ''.join(pictures) + '</div></article>')
    (output / 'index.html').write_text('<!doctype html><meta charset="utf-8"><title>Bundled surface review</title>'
        '<style>body{font:14px system-ui;background:#ddd;margin:24px}article{background:white;padding:12px;margin:12px 0}'
        'h2{font-size:14px}article div{display:flex;gap:16px;overflow:auto}figure{margin:0}img{image-rendering:pixelated;max-width:none;background:#acb}</style>'
        '<h1>Stable ExAV bundled surface preparation</h1><p>213 native-size sheets, day and RGB888 automatic night. '
        'This reviews source surfaces, not complete recipes, gameplay or native display fidelity. Authored seasonal/night selection is in catalog.json.</p>'
        + ''.join(cards), encoding='utf-8')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-root', type=Path, help='Explicit archive refresh from pinned Git blobs')
    parser.add_argument('--check', action='store_true')
    parser.add_argument('--gallery', type=Path)
    args = parser.parse_args()
    if args.source_root:
        refresh(args.source_root, args.check)
    catalog, artifacts = prepare()
    verify_historical_artifacts()
    write_outputs(artifacts, args.check)
    if args.gallery:
        gallery(catalog, args.gallery)
    print('Stable bundled preparation: ' + json.dumps(catalog['counts']) + '; catalog ' + digest(artifacts['catalog.json']))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, OSError, KeyError, ET.ParseError) as error:
        print('Bundled content error: ' + str(error), file=sys.stderr)
        sys.exit(1)
