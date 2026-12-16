#!/usr/bin/env python3
"""Reconcile P7-33 city delivery without rewriting the historical P7-01/P7-02 reviews."""
import argparse
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / 'doc/parity/city-delivery.json'
VARIANTS = {f'{season}/{light}' for season in ('spring', 'summer', 'autumn', 'winter') for light in ('day', 'night')}


def read(path):
    return json.loads((ROOT / path).read_bytes())


def text(path):
    return (ROOT / path).read_text(encoding='utf-8')


def sha(path):
    return hashlib.sha256((ROOT / path).read_bytes()).hexdigest()


SIM = 'src/FreeTrain.Online.Simulation/'
SES = 'src/FreeTrain.Online.Session/'
CS = 'tests/FreeTrain.Online.Tests/'
UI = 'web/src/'
UT = 'web/tests/'
BR = 'web/tests/browser/'
DOC = 'doc/web-parity-'

# Production consumers, focused .NET/client tests and EN/JA browser witnesses for
# every P7-01 operation. Existence closes the binding; it is never a claim that a
# test ran. No live-file hashes are recorded, so ordinary later edits cannot break
# --check; point-in-time hashes live in city-delivery-results.json and git.
BINDINGS = {
    'property': [SIM + 'LandTrading.cs', SIM + 'LandTradeTraversal.cs', SES + 'LandSession.cs', UI + 'LandControls.svelte',
                 UI + 'lib/land-edit.ts', UI + 'lib/land-property-art.ts', CS + 'LandTradingTests.cs', UT + 'land-trading.test.ts',
                 BR + 'land-trading.spec.ts', DOC + 'land-trading.md'],
    'land-value': [SIM + 'CityHeat.cs', UI + 'LandValue.svelte', CS + 'CityHeatTests.cs', BR + 'city-heat.spec.ts',
                   DOC + 'city-heat.md'],
    'fixed-buildings': [SIM + 'FixedCityConstruction.cs', SES + 'FixedCitySession.cs', UI + 'FixedCityControls.svelte',
                        UI + 'lib/fixed-city-edit.ts', UI + 'lib/city-renderer.ts', CS + 'FixedCityConstructionTests.cs',
                        CS + 'FixedCitySessionTests.cs', UT + 'fixed-city-edit.test.ts', BR + 'fixed-city.spec.ts',
                        BR + 'city-building.spec.ts', BR + 'city-rendering.spec.ts', DOC + 'fixed-city.md', DOC + 'city-building.md',
                        DOC + 'city-rendering.md'],
    'variable-buildings': [SIM + 'CityConstruction.cs', UI + 'FixedCityControls.svelte', UI + 'lib/variable-city-art.ts', CS + 'VariableCityConstructionTests.cs',
                           BR + 'city-building.spec.ts', BR + 'city-rendering.spec.ts', DOC + 'variable-city.md'],
    'half-voxel': [SIM + 'HalfCityConstruction.cs', UI + 'FixedCityControls.svelte', CS + 'HalfCityConstructionTests.cs', UT + 'half-city.test.ts',
                   BR + 'city-building.spec.ts', BR + 'city-rendering.spec.ts', DOC + 'half-city.md'],
    'catalog': [SIM + 'CityDefinitions.cs', UI + 'BuildingCatalog.svelte', UI + 'lib/building-catalog.ts',
                UI + 'lib/content-localization.ts', UI + 'lib/plugin-localization.ts', UI + 'ObjectProvenance.svelte',
                BR + 'building-catalog.spec.ts', DOC + 'city-catalog.md'],
    'construction': [SIM + 'ConstructionLifecycle.cs', SIM + 'CityConstruction.cs', UI + 'lib/construction-renderer.ts',
                     CS + 'CityConstructionTests.cs', CS + 'CityConstructionGuardTests.cs', BR + 'city-rendering.spec.ts',
                     DOC + 'city-construction.md'],
    'ground': [SIM + 'StaticGroundConstruction.cs', SIM + 'ForestConstruction.cs', SIM + 'CreekConstruction.cs',
               UI + 'LandControls.svelte', UI + 'lib/land-edit.ts', UI + 'lib/static-ground-art.ts', CS + 'StaticGroundTests.cs',
               CS + 'ForestConstructionTests.cs', CS + 'RiceFieldTests.cs', CS + 'CreekConstructionTests.cs',
               UT + 'static-ground.test.ts', UT + 'forest.test.ts', UT + 'ricefield.test.ts', BR + 'static-ground.spec.ts',
               BR + 'forest.spec.ts', BR + 'ricefield.spec.ts', BR + 'creek.spec.ts', DOC + 'static-ground.md',
               DOC + 'forest-authoring.md', DOC + 'ricefields.md', DOC + 'creeks.md'],
    'fences': [SIM + 'FenceConstruction.cs', UI + 'LandControls.svelte', UI + 'lib/fence-edit.ts', CS + 'FenceConstructionTests.cs',
               UT + 'fence.test.ts', BR + 'fence.spec.ts', DOC + 'fences.md'],
    'roads': [SIM + 'RoadConstruction.cs', UI + 'TrackControls.svelte', UI + 'RoadStyleDetails.svelte', UI + 'lib/road-art.ts', UI + 'lib/crossing-art.ts',
              CS + 'RoadConstructionTests.cs', UT + 'road-renderer.test.ts', BR + 'road-topology.spec.ts',
              BR + 'road-crossing.spec.ts', DOC + 'road-topology.md', DOC + 'road-rendering.md', DOC + 'road-crossings.md'],
    'road-extensions': [SIM + 'CityDefinitions.cs', UI + 'RoadExtensions.svelte', UI + 'lib/road-extensions.ts',
                        CS + 'RoadConstructionTests.cs', BR + 'road-topology.spec.ts', DOC + 'road-extensions.md'],
    'providers-feedback': [SIM + 'CityPopulation.cs', SIM + 'Population.cs', SIM + 'StationPassengerFeedback.cs',
                           UI + 'CityPopulation.svelte', CS + 'CityPopulationTests.cs', CS + 'CityPassengerFeedbackTests.cs',
                           UT + 'city-population.test.ts', UT + 'passenger-feedback.test.ts', BR + 'passenger-feedback.spec.ts',
                           DOC + 'city-population.md', DOC + 'city-passenger-feedback.md'],
    'development': [SIM + 'CityDevelopment.cs', SIM + 'CityDevelopmentSearch.cs', CS + 'CityDevelopmentCandidateTests.cs',
                    CS + 'CityDevelopmentSearchTests.cs', CS + 'CityDevelopmentBuildTests.cs', CS + 'MixedCityScenarioTests.cs',
                    BR + 'city-transport.spec.ts', BR + 'mixed-city.spec.ts', DOC + 'development-candidates.md',
                    DOC + 'development-search.md', DOC + 'development-construction.md', DOC + 'mixed-city.md'],
    'settings': [SIM + 'CitySettings.cs', SES + 'CitySettingsSession.cs', UI + 'DevelopmentSettings.svelte',
                 UI + 'lib/city-settings.ts', CS + 'CitySettingsTests.cs', UT + 'city-settings.test.ts',
                 BR + 'development-settings.spec.ts', DOC + 'development-settings.md'],
    'valuation': [SIM + 'CityValuation.cs', UI + 'CityOwnerInformation.svelte', CS + 'CityStateTests.cs',
                  CS + 'CityPersistenceTests.cs', BR + 'city-building.spec.ts', DOC + 'city-state.md'],
    'stadium-boundary': [SIM + 'Population.cs', CS + 'CityDevelopmentCandidateTests.cs', CS + 'StationDemandTests.cs',
                         DOC + 'city-population.md', DOC + 'p7-p8-station-handoff.md',
                         # P8-17: stadium producer, construction, rendering and tool.
                         SIM + 'CityConstruction.cs', CS + 'StadiumConstructionTests.cs', UI + 'StadiumControls.svelte',
                         BR + 'stadium.spec.ts', DOC + 'economy-stadium-construction.md',
                         # P8-18 seasons; P8-19 property dialog (names, reinforce/PR, record, results, fixtures).
                         CS + 'StadiumSeasonTests.cs', DOC + 'economy-season.md',
                         UI + 'StadiumProperties.svelte', UI + 'lib/stadium-properties.ts', CS + 'StadiumPropertiesTests.cs',
                         BR + 'stadium-properties.spec.ts', DOC + 'economy-stadium-properties.md',
                         # P8-20 passenger service from a real station and train, with the independent prediction.
                         CS + 'StadiumServiceTests.cs', BR + 'stadium-service.spec.ts', DOC + 'economy-stadium-service.md',
                         'doc/parity/economy-stadium-service.json', 'scripts/economy-stadium-service.py'],
}
# Integrated witnesses shared by every operation (P7-29..32).
INTEGRATION = [CS + 'MixedCityScenarioTests.cs', CS + 'MixedCityRegressionTests.cs', CS + 'MixedCityContinuationTests.cs',
               CS + 'CityCapacityTests.cs', BR + 'mixed-city.spec.ts', BR + 'city-multiplayer.spec.ts',
               BR + 'city-continuation.spec.ts', BR + 'city-capacity.spec.ts', DOC + 'mixed-city.md',
               DOC + 'city-regression.md', DOC + 'city-continuation.md', DOC + 'city-capacity.md']

# Owner → delivered scope. Ranges that include a later phase keep it explicitly.
DELIVERY = {
    'property': 'P7-15 bundled browser/portable', 'land-value': 'P7-06/P7-13 live heat; P7-15 inspection',
    'fixed-buildings': 'P7-07..09/P7-12 bundled browser/portable', 'variable-buildings': 'P7-10/P7-12 bundled browser/portable',
    'half-voxel': 'P7-11/P7-12 bundled browser/portable', 'catalog': 'P7-12 bundled browser/portable; P9 final action-map closure',
    'construction': 'P7-04/P7-07/P7-27 portable domain plus browser stages', 'ground': 'P7-16..19 bundled browser/portable',
    'fences': 'P7-20 bundled browser/portable', 'roads': 'P7-21..23 bundled browser/portable',
    'road-extensions': 'P7-24 empty bundled extension menus; moving dummy cars/P9 closure not parity requirements',
    'providers-feedback': 'P7-13/P7-14 bundled browser/portable', 'development': 'P7-25..27 portable; P7-29 one pinned browser city',
    'settings': 'P7-28 bundled browser/portable', 'valuation': 'P7-03/P7-07/P7-25 minimum valuation; P8 market/finance',
    'stadium-boundary': 'P8-17 stadium producer, construction, rendering and removal, P8-19 property dialog and P8-20 passenger service at bundled browser/portable scope; P8-18 seasons at domain/session scope',
}


def bound_files():
    files = sorted({p for paths in BINDINGS.values() for p in paths} | set(INTEGRATION))
    missing = [p for p in files if not (ROOT / p).is_file()]
    assert not missing, f'Missing witness binding: {missing}'
    return files


# Content/plugin text resolvers use `.text` fields, not UI message keys.
STRING_METHODS = {'trim', 'length', 'split', 'replace', 'slice', 'startsWith', 'endsWith', 'includes', 'match'}
NOT_MESSAGES = {UI + 'lib/content-localization.ts', UI + 'lib/plugin-localization.ts'}


def ui_keys(english, japanese):
    result = {}
    for operation, paths in BINDINGS.items():
        keys = set()
        for path in paths:
            if path.endswith('.svelte') or (path.startswith(UI + 'lib/') and path.endswith('.ts') and path not in NOT_MESSAGES):
                body = text(path)
                keys |= set(re.findall(r'\btext\.([A-Za-z][A-Za-z0-9_]*)', body))
                for index in re.findall(r'\btext\[([^\[\]]*)\]', body):
                    # Only branch results are keys; comparison operands (`action==='sell'`) are not.
                    keys |= set(re.findall(r"(?:^|[?:])\s*['\"]([A-Za-z][A-Za-z0-9_]*)['\"]", index.strip()))
        keys -= STRING_METHODS  # local `text` strings in helpers, e.g. `text.trim()`
        missing = sorted(k for k in keys if not (english.get(k) and japanese.get(k)))
        assert not missing, f'Missing bilingual UI wording for {operation}: {missing}'
        result[operation] = sorted(keys)
    return result


def ts_map(path, pattern):
    match = re.search(pattern, text(path), re.S)
    assert match, f'Feature label map changed: {path}'
    return match.group(1)


def feature_labels():
    """Read the exact label tables the browser uses, so any drift fails closure."""
    fences = dict(re.findall(r"'([0-9a-z]+)':'([A-Za-z]+)'", ts_map(UI + 'lib/fence-edit.ts', r'const names=\{(.*?)\}')))
    roads = {k: dict(label=a, description=b, group=c) for k, a, b, c in re.findall(
        r"'(\{[0-9A-F-]+\})': \{ label: '(\w+)', description: '(\w+)', group: '(\w+)' \}",
        ts_map(UI + 'lib/road-art.ts', r'const roadLabels = \{(.*?)\} as const'))}
    species = re.findall(r"'(\w+)'", ts_map(UI + 'lib/land-edit.ts', r'const forestSpecies=\[(.*?)\]'))
    grounds = re.findall(r"'(\w+)'", ts_map(UI + 'lib/land-edit.ts', r"ground:\(\[(.*?)\] as const\)"))
    assert len(fences) == 16 and len(roads) == 3 and len(species) == 6 and len(grounds) == 3, 'Feature label map changed'
    return fences, roads, species, grounds


def ground_keys(profile, labels):
    fences, roads, species, grounds = labels
    by_handler = {}
    for d in profile['ground']:
        by_handler.setdefault(d['handler'], []).append(d)
    result = {}
    for d in profile['ground']:
        identity, handler = d['reference']['contributionId'], d['handler']
        index = by_handler[handler].index(d)
        if handler == 'fence':
            prefix = '{3C004934-9F91-46C1-C477-CA3AD090FC3A}-'
            name = fences[identity[len(prefix):]] if identity.startswith(prefix) else 'fenceRemoval'
            keys = dict(name=[name], group=['fence'])
        elif handler == 'forest':
            keys = dict(name=[species[index % 6]], group=[grounds[index // 6]])
        elif handler == 'vinyl':
            keys = dict(name=['groundVinylX' if index == 0 else 'groundVinylY'], group=['groundVinylX', 'groundVinylY'])
        elif handler == 'rice':
            keys = dict(name=['groundRicefield'], group=['groundRicefield'])
        elif handler == 'random-land':
            keys = dict(name=['groundMixed'], group=['groundMixed'])
        elif handler == 'land-0d':
            keys = dict(name=['groundFarmland'], group=['groundFarmland'])
        elif handler == 'creek':
            keys = dict(name=['groundCreek'], group=['groundCreek'])
        elif handler == 'terrain-tool':
            keys = dict(name=['groundBulldoze'], group=['groundBulldoze'])
        else:
            raise AssertionError(f'Unbound ground handler {handler}')
        result[identity] = keys
    for identity, row in roads.items():
        result[identity] = dict(name=[row['label']], description=[row['description']], group=[row['group']])
    return result


def recipe_closure(catalog, profile, overlays):
    recipes = {x['id']: x for x in catalog['renderRecipes']}
    overlay = {}
    for name, art in overlays.items():
        for frame in art['frames']:
            overlay[(frame['recipe'], frame['key'])] = (name, frame, art['masks'])
    used = set()
    rows = []
    references = [(s['reference'], s['kind']) for s in profile['structures']]
    references += [(g['reference'], g['handler']) for g in profile['ground']]
    references += [(r, 'road') for r in profile['roads']]
    references += [(e['menu'], 'road-extension-menu') for e in profile['roadExtensions']]
    for reference, kind in references:
        identity = reference['recipeId']
        recipe = recipes.get(identity)
        assert recipe, f'Missing city recipe {identity}'
        frames = recipe.get('frames') or []
        counts = dict(ready=0, invisible=0, corrected=0)
        for frame in frames:
            status = frame['status']
            if status == 'ready':
                assert set(frame['masks']) == VARIANTS, f'Missing season/light alpha {identity}'
                assert frame['surfaceSet'] in catalog['surfaceSets'], f'Missing surface {identity}'
                assert all(v in catalog['masks'] for v in frame['masks'].values()), f'Missing alpha mask {identity}'
                counts['ready'] += 1
            elif status == 'invisible':
                counts['invisible'] += 1
            elif status == 'invalid-source-crop':
                source, change, masks = overlay.get((identity, frame['key'])) or (None, None, None)
                assert change, f'Fallback/missing art: uncorrected invalid crop {identity} {frame["key"]}'
                assert change['originalRectangle'] == frame['rectangle'] and change['originalAnchor'] == frame['anchor'], \
                    f'Correction provenance drift {identity}'
                sheet = catalog['surfaceSets'][frame['surfaceSet']]
                assert all(sheet[k]['image']['sha256'] == v for k, v in change['surfaces'].items()), \
                    f'Correction provenance drift {identity}'
                if change.get('status') != 'invisible':
                    assert set(change['masks']) == VARIANTS and all(v in masks for v in change['masks'].values()), \
                        f'Correction alpha missing {identity}'
                used.add((identity, frame['key']))
                counts['corrected'] += 1
            else:
                raise AssertionError(f'Unrecognized frame status {identity}: {status}')
        if kind in {'random-land'}:
            assert not frames and all(s['recipeId'] in recipes for s in next(
                g for g in profile['ground'] if g['reference'] == reference)['selections']), f'Random land selection {identity}'
        elif kind in {'terrain-tool', 'road-extension-menu'}:
            assert not frames, f'Tool/menu unexpectedly drawn {identity}'
        else:
            assert counts['ready'] + counts['corrected'] > 0, f'Fallback/missing art: {identity} has no drawable frame'
        rows.append(dict(id=identity, handler=recipe['handler'], kind=kind, recipeStatus=recipe['status'], frames=len(frames), **counts))
    stale = sorted(set(overlay) - used)
    assert not stale, f'Unused art correction {stale}'
    return rows


def system_art(profile, land_art, catalog):
    assert profile['propertyDefinition']['recipeId'] == 'system:land-property'
    assert set(land_art['sets']) == VARIANTS and set(land_art['frameMasks']) == VARIANTS, 'Land property art closure'
    assert all(v in land_art['masks'] for v in land_art['frameMasks'].values()), 'Land property alpha closure'
    assert profile['fenceHostDefinition']['recipeId'] == 'geometry:fence-dummy-1'
    assert 'geometry:fence-dummy-1' in text(SIM + 'CityDefinitions.cs'), 'Fence host binding'
    return [dict(id='system:land-property', binding='property', art='web/src/generated/land-property-art.json'),
            dict(id='geometry:fence-dummy-1', binding='fences', art='invisible host; fence edges draw their own recipes')]


SPECIAL = {
    '{2E1EE15E-101A-43E5-C477-95363F8E8AF0}': ('catalog', 'browser-adaptation', 'Generic structure menu → Buildings panel (BuildingCatalog.svelte).'),
    '{C7E08038-DADA-46FD-C477-AEB5A4112B1C}': ('catalog', 'browser-adaptation', 'Category tree window → Buildings panel category browsing.'),
    '{01AA051B-6112-4C00-C477-DE82E240F19F}': ('half-voxel', 'browser-adaptation', 'Half-voxel menu → Buildings panel half-structure entries.'),
    '{173B77D5-08FD-4897-BD37-FFA64CED1493}': ('land-value', 'browser-adaptation', 'Land value inspector menu → LandValue.svelte.'),
    '{develop-config}': ('settings', 'browser-adaptation', 'Development tuning menu → DevelopmentSettings.svelte.'),
    'null-contrib': ('catalog', 'reviewed-empty', 'Zero-volume null sentinel; not registered or playable.'),
    'null-contrib-0:0': ('catalog', 'reviewed-empty', 'Generated null sentinel child; not registered or playable.'),
    # P8-17: the {0EB17496} structure is runtime-bound (city profile kind stadium).
    '{458C17B4-9426-4060-97B5-9A7090664175}': ('stadium-boundary', 'browser-adaptation', 'Stadium special structure picker → StadiumControls.svelte (P8-17); seasons P8-18; properties → StadiumProperties.svelte (P8-19); passenger service through station information and the sales report (P8-20).'),
}


def contributions(source, profile, content_keys):
    structures = {s['reference']['contributionId']: s for s in profile['structures']}
    ground = {g['reference']['contributionId']: g for g in profile['ground']}
    roads = {r['contributionId'] for r in profile['roads']}
    extensions = {e['menu']['contributionId']: e for e in profile['roadExtensions']}
    rows = []
    for row in source['contributions']:
        sc = row['sourceContribution']
        identity = sc['contributionId']
        result = dict(id=identity, coverageId=sc['coverageId'], type=sc['contributionType'], operation=row['operation'],
                      owner=row['owner'], sourceSha256=sc['sourceSha256'], historicalDisposition=row['disposition'])
        if identity in structures:
            s = structures[identity]
            plugin = sc['coverageId'].split(':')[2]
            names = [f'{plugin}/{identity}/{f}' for f in ('name', 'group') if f'{plugin}/{identity}/{f}' in content_keys]
            assert names, f'Missing EN catalog text for {identity}'
            result.update(delivery='runtime-bound', registration=s['kind'], recipeId=s['reference']['recipeId'],
                          computerCannotBuild=s['computerCannotBuild'], text=names, halfVariants=len(s['halfVariants']))
        elif identity in ground:
            result.update(delivery='runtime-bound', registration=ground[identity]['handler'], recipeId=ground[identity]['reference']['recipeId'])
        elif identity in roads:
            result.update(delivery='runtime-bound', registration='road', recipeId=identity)
        elif identity in extensions:
            extension = extensions[identity]
            if extension['sourceType'] == 'DummyCar':
                # STRETCH-ROAD-CARS: the port-original car set binds the Traffic accessory slot.
                assert extension['definitions'], 'Road car definitions missing; review STRETCH-ROAD-CARS'
                result.update(delivery='runtime-bound', registration='DummyCar', definitions=len(extension['definitions']),
                              note='Port-original parked cars (STRETCH-ROAD-CARS); stationary accessories, no moving cars or bus routing.')
            else:
                assert extension['definitions'] == [], 'Road extension definitions appeared; review P7-24 boundary'
                result.update(delivery='reviewed-empty', registration=extension['sourceType'],
                              note='Empty bundled extension menu; no instances, moving cars or bus routing claimed.')
        else:
            assert identity in SPECIAL, f'Unbound city contribution {identity}'
            operation, delivery, note = SPECIAL[identity]
            assert operation == row['operation'], f'Special binding drift {identity}'
            result.update(delivery=delivery, note=note)
        rows.append(result)
    assert len({r['id'] for r in rows}) == len(rows) == len(source['contributions'])
    return rows


def catalog_texts(locale, content, english_content, plugin_notes, keys_by_id, english, japanese):
    by_source = {(v['sourcePath'], v['sourceKey']): k for k, v in content['entries'].items()}
    rows = []
    for row in locale['catalogStrings']:
        t = row['sourceText']
        result = dict(path=t['path'], key=t['key'], originalTextSha256=t['originalTextSha256'], operation=row['operation'],
                      owner=row['owner'], classification=row['classification'], donorSha256=t['englishDonor']['sourceSha256'] if t.get('englishDonor') else None)
        plugin = t['path'].split('/')[2]
        field = re.search(r'/(\w+)\[\d+\](?:/text\(\)|/@\w+)$', t['key'])
        identity = re.search(r'contribution:([^/]+)/', t['key'])
        content_key = by_source.get((t['path'], t['key']))
        if content_key:
            entry = content['entries'][content_key]
            assert entry['originalTextSha256'] == t['originalTextSha256'], f'Catalog source drift {content_key}'
            translated = english_content['entries'].get(content_key)
            assert translated and translated['status'] == 'reviewed-with-feature' and translated['text'].strip(), \
                f'Missing reviewed EN catalog text {content_key}'
            result.update(mechanism='content-localization', binding=content_key)
        elif re.match(r'plug-?in/(title|author)\[0\]/text\(\)$', t['key']):
            note = plugin_notes.get(plugin, {}).get(field.group(1))
            assert note and note['original'] == t['originalText'] and note['text'].strip(), f'Missing plugin attribution {plugin}'
            result.update(mechanism='plugin-attribution', binding=f'{plugin}/{field.group(1)}')
        elif identity and identity.group(1) in keys_by_id and field and field.group(1) in keys_by_id[identity.group(1)]:
            ui = keys_by_id[identity.group(1)][field.group(1)]
            assert all(english.get(k) and japanese.get(k) for k in ui), f'Missing bilingual feature label {ui}'
            result.update(mechanism='feature-ui-label', binding=ui)
        elif identity and identity.group(1) in SPECIAL:
            result.update(mechanism=SPECIAL[identity.group(1)][1], binding=SPECIAL[identity.group(1)][2])
        elif re.match(r'plug-?in/homepage\[0\]/text\(\)$', t['key']):
            # Not shown as a link; preserved with authorship in the distributed plugin metadata.
            metadata = json.loads((ROOT / f'web/public/content/bundled-v2/plugins/{plugin}/metadata.json').read_bytes())
            assert any(f['path'] == t['path'] and f['sourceSha256'] == t['sourceSha256'] for f in metadata['sourceFiles']), \
                f'Homepage provenance missing {plugin}'
            result.update(mechanism='attribution-retained', binding=f'web/public/content/bundled-v2/plugins/{plugin}/metadata.json')
        elif plugin == 'jp.co.tripod.chiname.lib' and t['key'] == 'plug-in/title[1]/text()':
            result.update(mechanism='reviewed-empty', binding='Second title of the empty road-extension library; only title[0] is shown.')
        else:
            raise AssertionError(f'Unbound catalog text {t["path"]} {t["key"]}')
        rows.append(result)
    return rows


SOURCE_TEXT = {
    'technical-or-format-literal': 'invariant-technical-reference',
    'inactive-source-reference': 'inactive-source-no-ui',
    'diagnostic': 'typed-rejection-or-diagnostic-wording',
    'presentation-or-dynamic-wording': 'semantic-browser-adaptation',
}


def source_texts(locale, ui):
    rows = []
    for row in locale['sourceStrings']:
        t = row['sourceText']
        operation = row['operation']
        assert operation in BINDINGS, f'Unbound source text operation {operation}'
        disposition = SOURCE_TEXT[row['classification']]
        if disposition == 'semantic-browser-adaptation':
            assert ui[operation] or operation in {'valuation', 'stadium-boundary', 'construction', 'development'}, operation
            if operation == 'stadium-boundary':
                disposition = 'P8-stadium-wording; P8-17 tool labels, P8-19 property wording (stadium-en.json)'
        rows.append(dict(key=t['key'], path=t['path'], line=t.get('line'), sourceSha256=t['sourceSha256'],
                         originalTextSha256=t['originalTextSha256'], classification=row['classification'],
                         operation=operation, owner=row['owner'], disposition=disposition))
    return rows


def resources(source, catalog):
    assets = {a['path']: a for a in catalog['assets']}
    notices = {n['path']: n['sha256'] for n in catalog['notices']}
    rows = []
    for row in source['resources']:
        path = 'trunk/' + row['path']
        asset = assets.get(path)
        if row['path'].endswith('.resx'):
            assert asset is None, f'Desktop resource promoted to content {path}'
            delivery = 'inert-hashed-not-deserialized'
        elif path in notices:
            assert notices[path] == row['sha256'], f'Notice hash drift {path}'
            delivery = 'distributed-notice'
        elif asset is not None:
            assert asset['sourceSha256'] == row['sha256'], f'Resource hash drift {path}'
            delivery = 'converted-content-asset' if asset['status'] == 'converted-surface' else asset['status']
        else:
            delivery = 'inert-hashed-not-distributed'
        rows.append(dict(path=row['path'], sha256=row['sha256'], owner=row['owner'], delivery=delivery))
    return rows


def reconcile(catalog, profile, english, japanese):
    source = read('doc/parity/city-review.json')
    locale = read('doc/parity/city-localization-review.json')
    fixtures = read('doc/parity/city-fixtures.json')
    content = read('content/localization/exav-stable-bundled/source.json')
    english_content = read('content/localization/exav-stable-bundled/en.json')
    plugin_notes = read('content/localization/exav-stable-bundled/plugin-en.json')['entries']
    assert set(BINDINGS) == {x['id'] for x in source['operations']}, 'Operation closure'
    assert profile['requiredPacks'][0]['catalogHash'] == sha('src/FreeTrain.Online.Content/bundled-v2.json'), \
        'City profile was generated from a different catalog'
    files = bound_files()
    # UI keys are scanned from live panels and checked for EN/JA wording on every
    # run, but not frozen into the report: a later panel adding a key (ECON-D033's
    # moneyLimit) is not evidence drift.
    ui = ui_keys(english, japanese)
    labels = feature_labels()
    keys_by_id = ground_keys(profile, labels)
    for identity, keys in keys_by_id.items():
        missing = [k for v in keys.values() for k in v if not (english.get(k) and japanese.get(k))]
        assert not missing, f'Missing bilingual feature label {identity}: {missing}'
    overlays = {name: read(f'web/src/generated/{name}.json') for name in ('variable-city-art', 'static-ground-art')}
    geometry = recipe_closure(catalog, profile, overlays)
    content_keys = {k for k, v in english_content['entries'].items() if v['status'] == 'reviewed-with-feature' and v['text'].strip()}
    rows = contributions(source, profile, content_keys)
    reviewed = read('doc/parity/city-building-localization-review.json')['keys'] + read('doc/parity/city-half-localization-review.json')['keys']
    assert all(k in content['entries'] and k in content_keys for k in reviewed), 'Reviewed city wording missing'
    categories = sorted({c['id'] for c in source['categories']})
    catalog_body = text(UI + 'lib/building-catalog.ts') + text(UI + 'BuildingCatalog.svelte')
    assert 'categor' in catalog_body.lower(), 'Category navigation binding'
    actions = []
    for x in source['actions']:
        assert x['operation'] in BINDINGS, x['operation']
        actions.append(dict(id=x['sourceAction']['id'], operation=x['operation'], owner=x['owner'],
                            controlContract=x['controlContract'], delivered=DELIVERY[x['operation']],
                            surfaces=[p for p in BINDINGS[x['operation']] if p.endswith('.svelte')] or ['no direct control; consumed by bound runtime']))
    scenario_operations = {
        '017': ['providers-feedback'], '018': ['providers-feedback', 'variable-buildings'], '019': ['providers-feedback'],
        '020': ['construction'], '021': ['construction'], '022': ['property', 'valuation'], '023': ['development'],
        '024': ['development', 'construction'], '030': ['development'], '031': ['fixed-buildings', 'variable-buildings', 'half-voxel']}
    scenarios = [dict(id=x['id'], expectedSha256=x['expectedSha256'], fixtures=x['fixtures'], operations=scenario_operations[x['id'][-3:]],
                      credit='implementing-slice runtime witnesses; inherited fixtures grant no execution credit by themselves')
                 for x in fixtures['scenarioBindings']]
    assert {s['id'] for s in scenarios} == {s['id'] for s in source['scenarioBindings']}, 'Scenario closure'
    companions = [dict(id=x['id'], owner=x['owner'], fixtures=x.get('fixtures', []), operations=x.get('operations'),
                       witnesses={'EXAV-SCN-D01': [CS + 'CityPopulationTests.cs', CS + 'MixedCityContinuationTests.cs'],
                                  'EXAV-CITY-GROW': [CS + 'MixedCityScenarioTests.cs', BR + 'mixed-city.spec.ts'],
                                  'search-phases': [CS + 'CityDevelopmentSearchTests.cs'],
                                  'vertical-fifo': [CS + 'CityConstructionTests.cs', CS + 'MixedCityContinuationTests.cs'],
                                  'settings-hazards': [CS + 'CitySettingsTests.cs', BR + 'development-settings.spec.ts'],
                                  'booking-callers': [CS + 'FixedCityConstructionTests.cs', CS + 'VariableCityConstructionTests.cs'],
                                  'gallery': [BR + 'city-rendering.spec.ts', BR + 'road-crossing.spec.ts', BR + 'fence.spec.ts',
                                              BR + 'forest.spec.ts']}[x['id']])
                  for x in fixtures['acceptanceCompanions']]
    for row in companions:
        row.pop('operations') if row['operations'] is None else None
        assert all(p in files for p in row['witnesses']), row['id']
    # Maintained reciprocal MAN/DEV rows: implementing slices may only add obligations.
    section = text('doc/web-parity-actions.md').split('## P7-01 city workflow bindings', 1)[1]
    reciprocal = {}
    for x in source['operations']:
        line = next((l for l in section.splitlines() if l.startswith('| `' + x['id'] + '` |')), '')
        listed = [q.strip() for q in line.split('|')[2].split(',')] if line else []
        assert set(x['requirements']) <= set(listed), f'Reciprocal MAN/DEV row lost an obligation: {x["id"]}'
        reciprocal[x['id']] = listed
    return dict(
        schemaVersion=1, slice='P7-33', authority=source['authority'],
        inputs=[p for p in ('doc/parity/city-review.json', 'doc/parity/city-localization-review.json',
                                    'doc/parity/city-fixtures.json', 'doc/parity/city-building-localization-review.json',
                                    'doc/parity/city-half-localization-review.json', 'web/src/generated/city-profile.json',
                                    'web/src/generated/variable-city-art.json', 'web/src/generated/static-ground-art.json',
                                    'web/src/generated/land-property-art.json', 'web/src/generated/crossing-art.json',
                                    'web/src/locales/en/app.json', 'web/src/locales/ja/app.json',
                                    'content/localization/exav-stable-bundled/source.json',
                                    'content/localization/exav-stable-bundled/en.json',
                                    'content/localization/exav-stable-bundled/plugin-en.json')],
        bindings={k: list(v) for k, v in BINDINGS.items()}, integration=list(INTEGRATION),
        featureLabels=keys_by_id,
        operations=[dict(id=x['id'], historicalOwner=x['owner'], requirements=x['requirements'],
                         reciprocalRequirements=reciprocal[x['id']], workflows=x['workflows'],
                         controls=x['controls'], delivered=DELIVERY[x['id']]) for x in source['operations']],
        contributions=rows, geometryRecipes=geometry, systemArt=system_art(profile, read('web/src/generated/land-property-art.json'), catalog),
        actions=actions,
        decisions=[dict(id=x['id'], status=x['status'], operations=x['operations'], owner=x['owner'],
                        delivered=[DELIVERY[o] for o in x['operations']]) for x in source['decisions']],
        dependencies=[dict(id=x['id'], owner=x['owner'], operations=x['operations'], contract=x['contract']) for x in source['dependencies']],
        followUps=[dict(x, delivered={'CITY-F001': 'P7-06 heat traces', 'CITY-F002': 'P7-25 candidate indexes/cached ULV',
                                     'CITY-F003': 'P7-28 settings domains', 'CITY-F004': 'P7-03/P7-07/P7-25 minimum valuation; P8 market'}[x['id']])
                   for x in source['followUps']],
        referenceBindings=[dict(owner=x['sourceEdge']['owner'], line=x['sourceEdge']['line'], target=x['sourceEdge']['target'],
                                resolution=x['sourceEdge']['resolution']) for x in source['referenceBindings']],
        categories=dict(count=len(source['categories']), ids=categories, binding='catalog',
                        delivery='BuildingCatalog category browsing (P7-12); proposed DEV-D06 taxonomy is not simulation'),
        scenarios=scenarios, acceptanceCompanions=companions,
        resources=resources(source, catalog),
        sourceTexts=source_texts(locale, ui),
        catalogTexts=catalog_texts(locale, content, english_content, plugin_notes, keys_by_id, english, japanese),
        reviewedCityText=dict(fixedAndVariable=len(read('doc/parity/city-building-localization-review.json')['keys']),
                              halfVoxel=len(read('doc/parity/city-half-localization-review.json')['keys'])),
        meaningDecisions=locale['meaningDecisions'],
        qualifications=[
            'Bindings identify executable witnesses; fresh runs and historical counts are recorded separately in the delivery report.',
            'P8 stadium/market/finance/reports, P9 final action-map/manual closure, P10 historical imports and P11 capacity/performance misses remain open.',
            'Owner-authorized ASSET-CROP portable corrections are delivered; original-runtime/native/human fidelity is not accepted.',
            'Synthetic source/prepared mounts do not accept real optional suites.'])


def generate():
    return reconcile(read('src/FreeTrain.Online.Content/bundled-v2.json'), read('web/src/generated/city-profile.json'),
                     read('web/src/locales/en/app.json'), read('web/src/locales/ja/app.json'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    result = generate()
    data = json.dumps(result, ensure_ascii=False, indent=2) + '\n'
    if args.check:
        assert OUTPUT.read_text(encoding='utf-8') == data, 'P7 delivery evidence drift; regenerate and review'
    else:
        OUTPUT.write_text(data, encoding='utf-8')
    print('P7-33: %d declarations, %d recipes, %d actions, %d decisions, %d source texts, %d catalog texts, %d resources reconciled' %
          tuple(len(result[k]) for k in ('contributions', 'geometryRecipes', 'actions', 'decisions', 'sourceTexts', 'catalogTexts', 'resources')))
