"""P10-01 legacy-import contract integrity and reproducible sample measurement."""
import copy
import importlib.util
from pathlib import Path
import sys
import unittest

SCRIPTS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SCRIPTS))
spec = importlib.util.spec_from_file_location('legacy_import_review', SCRIPTS / 'review-legacy-import.py')
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)
ARCHIVE = review.ROOT.parent / 'freetrain-exav-archive'
CORE = 'FreeTrain.Core, Version=2.1.1.12, Culture=neutral, PublicKeyToken=null'
BELL = '{9B087AEA-6E9C-48cd-A1F3-1B774500752E}'


def contract():
    return review.read(review.CONTRACT)


class Streams:
    """Builds the node dictionaries parity_nrbf produces, without NRBF bytes."""
    def __init__(self):
        self.nodes, self.next = {}, 1

    def add(self, node):
        object_id, self.next = self.next, self.next + 1
        self.nodes[object_id] = node
        return dict(ref=object_id)

    def obj(self, kind, **members):
        rows = []
        for name, value in members.items():
            for v in value if isinstance(value, list) else [value]:
                rows.append(dict(name=name, value=v))
        return self.add(dict(kind='class', type=kind, members=rows))

    def contribution(self, identifier):
        return self.obj(review.REFERENCE, id=self.add(dict(kind='string', value=identifier)))

    def array(self, values):
        return self.add(dict(kind='array', values=dict(enumerate(values))))

    def world(self, genre=None):
        keys = self.array([self.contribution(genre)] if genre else [self.add(dict(kind='string', value='key'))])
        table = self.obj('System.Collections.Hashtable', Keys=keys, Values=self.array([None]))
        size = self.obj('freetrain.world.Distance', x=4, y=5, z=6)
        return self.obj('freetrain.world.World', size=size, waterLevel=2, otherObjects=table)

    def streams(self, world):
        bgm = dict(rootId=1, nodes={1: dict(kind='array', additional=dict(name='freetrain.contributions.sound.BGMContribution'))})
        return [bgm, dict(rootId=world['ref'], nodes=self.nodes, libraries={2: CORE})]


CATALOG = dict(bundled={BELL, 'station', 'train', 'car'}, explicit={'pack-car': 'pack.trains'},
               generated={'gen-0:1': 'pack.structures'}, bindings={}, optionalRevision='test')


class ContractIntegrity(unittest.TestCase):
    def test_committed_contract_and_measurement_validate_offline(self):
        c = review.validate_contract(contract())
        review.validate_samples(review.read(review.SAMPLES), c)
        roles = {p['role'] for p in c['sourcePins']}
        self.assertTrue({'writer', 'callback', 'repair', 'load-path'} <= roles)
        self.assertEqual({f'OWNER-IMPORT-D{i}' for i in range(1, 8)}, {d['id'] for d in c['decisions']})

    def test_unreviewed_edits_and_rule_drift_are_rejected(self):
        c = contract()
        c['decisions'][0]['decision'] += ' Also substitute trains.'
        with self.assertRaisesRegex(ValueError, 'digest drift'):
            review.validate_contract(c)
        cases = [
            (lambda c: c['decisions'].pop(), 'decision set'),
            (lambda c: c['sourcePins'][0].update(sha256='0' * 64), 'ExAV ledger'),
            (lambda c: c['sourcePins'].pop(next(i for i, p in enumerate(c['sourcePins']) if p['role'] == 'callback')),
             'callback pins'),
            (lambda c: next(f for f in c['families'] if f['id'] == 'trains').update(outcome='substitute-default-bell'),
             'one stand-in'),
            (lambda c: next(f for f in c['families'] if f['id'] == 'roads').update(outcome='keep'), 'CLR-type families'),
            (lambda c: next(f for f in c['families'] if f['id'] == 'roads')['slots'].append(dict(type='freetrain.world.rail.Station', member='type')),
             'two families'),
            # P10-04: a source-derived family must name its pinned source files.
            (lambda c: next(f for f in c['families'] if f['id'] == 'stadiums').pop('sourcePaths'), 'pinned source paths'),
            (lambda c: next(f for f in c['families'] if f['id'] == 'fences').update(slots=[dict(type='x', member='y')]),
             'contribution array'),
        ]
        for mutate, message in cases:
            c = contract()
            mutate(c)
            with self.subTest(message=message), self.assertRaisesRegex(ValueError, message):
                review.validate_contract(review.sealed(c))

    def test_measurement_counts_must_add_up(self):
        c = review.validate_contract(contract())
        samples = review.read(review.SAMPLES)
        broken = copy.deepcopy(samples)
        stations = next(f for f in broken['samples'][0]['families'] if f['family'] == 'stations')
        stations['kept'] += 1
        with self.assertRaisesRegex(ValueError, 'Family arithmetic'):
            review.validate_samples(broken, c)
        stale = dict(samples, contractSha256='0' * 64)
        with self.assertRaisesRegex(ValueError, 'predates'):
            review.validate_samples(stale, c)


class Measurement(unittest.TestCase):
    def family(self, result, name):
        return next(f for f in result['families'] if f['family'] == name)

    def test_d1_rules_on_a_synthetic_world(self):
        s = Streams()
        s.obj('freetrain.world.terrain.MountainVoxel')
        s.obj('freetrain.world.rail.SingleRailRoad')
        s.obj('freetrain.world.rail.ThinPlatform', bellSound=s.contribution('unknown-bell'))
        s.obj('freetrain.world.rail.Station', type=[s.contribution('station'), s.contribution('station')])
        s.obj('freetrain.world.rail.Station', type=[s.contribution('gen-0:1'), s.contribution('gen-0:1')])
        kept = s.obj('freetrain.world.rail.Train', type=s.contribution('train'))
        lost = s.obj('freetrain.world.rail.Train', type=s.contribution('train'))
        s.obj('freetrain.world.rail.Train+TrainCar', parent=kept, type=s.contribution('car'))
        s.obj('freetrain.world.rail.Train+TrainCar', parent=lost, type=s.contribution('car'))
        s.obj('freetrain.world.rail.Train+TrainCar', parent=lost, type=s.contribution('pack-car'))
        result = review.measure_streams(s.streams(s.world(genre='mystery-genre')), contract(), CATALOG)

        self.assertEqual({'freetrain.world.terrain.MountainVoxel': 1}, self.family(result, 'terrain')['instances'])
        self.assertEqual({'freetrain.world.rail.SingleRailRoad': 1}, self.family(result, 'track')['instances'])
        bells = self.family(result, 'departure-bells')
        self.assertEqual((1, 0, 0), (bells['substituted'], bells['omitted'], bells['kept']))
        stations = self.family(result, 'stations')
        self.assertEqual((2, 1, 1, {'pack.structures': 1}),
                         (stations['instances'], stations['kept'], stations['omitted'], stations['omittedBy']))
        trains = self.family(result, 'trains')
        # One unknown car removes its whole train, including the car that resolves.
        self.assertEqual((1, 1, {'pack.trains': 1}), (trains['kept'], trains['omitted'], trains['omittedBy']))
        self.assertEqual(dict(type='freetrain.world.rail.Train+TrainCar', instances=3, kept=1, omitted=2), trains['children'])
        genre = self.family(result, 'account-genre-history')
        self.assertEqual({'unknown:mystery-genre': 1}, genre['omittedBy'])
        ids = result['contributionIds']
        self.assertEqual((7, 3, 1, 1, 2), (ids['total'], ids['bundled'], ids['optionalExact'],
                                           ids['optionalGenerated'], ids['unknown']))
        self.assertEqual(dict(size=dict(x=4, y=5, z=6), waterLevel=2, objects=len(s.nodes)), result['world'])

    def test_fence_arrays_are_a_family_of_their_own(self):
        # P10-04: every reference in a Fence[] is one fences instance; null slots are not.
        s = Streams()
        fences = s.add(dict(kind='array', additional=dict(name='freetrain.world.Fence'),
                            values={0: s.contribution('pack-fence'), 2: s.contribution('station')}))
        s.obj('freetrain.world.terrain.MountainVoxel', fence=fences)
        result = review.measure_streams(s.streams(s.world()), contract(), CATALOG)
        fence = self.family(result, 'fences')
        self.assertEqual((2, 1, 1), (fence['instances'], fence['kept'], fence['omitted']))

    def test_unclaimed_reference_and_binding_disagreement_fail(self):
        s = Streams()
        s.obj('freetrain.world.structs.Residential', type=s.contribution('station'))
        with self.assertRaisesRegex(ValueError, 'held by no family'):
            review.measure_streams(s.streams(s.world()), contract(), CATALOG)
        s = Streams()
        s.obj('freetrain.world.rail.Station', type=s.contribution('station'))
        disagreeing = dict(CATALOG, bindings={'sample': {'station': dict(id='station', bundled=[], optional=[{}])}})
        with self.assertRaisesRegex(ValueError, 'Binding disagreement'):
            review.measure_streams(s.streams(s.world()), contract(), disagreeing, 'sample')

    def test_owner_samples_reproduce_the_committed_measurement(self):
        present = [(h, review.ROOT / local) for h, (_, local) in review.KNOWN_SAMPLES.items() if (review.ROOT / local).is_file()]
        if not present:
            self.skipTest('Owner-supplied ExAV samples are not distributed')
        committed = {s['sampleSha256']: s for s in review.read(review.SAMPLES)['samples']}
        cat = review.catalogs()
        for sample_sha, path in present:
            with self.subTest(sample=path.name):
                self.assertEqual(committed[sample_sha], review.measure(path, contract(), cat))


class SourcePins(unittest.TestCase):
    def test_pins_and_hook_sets_match_the_original_git_archive(self):
        if not (ARCHIVE / '.git').exists():
            self.skipTest('ExAV archive not present beside this checkout')
        c = contract()
        review.check_sources(c, ARCHIVE, refresh=False)
        c['sourcePins'] = [p for p in c['sourcePins'] if p['id'] != 'picture-writer']
        with self.assertRaisesRegex(ValueError, 'writer set drift'):
            review.check_sources(c, ARCHIVE, refresh=False)


if __name__ == '__main__':
    unittest.main()
