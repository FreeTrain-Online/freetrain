#!/usr/bin/env python3
"""Read-only P9-02 workflow behavior oracle; no production imports or expectation generation.

Every expected result in doc/parity/workflow-fixtures.json is a checked-in literal. This oracle
re-derives each one by interpreting the pinned ExAV excerpts stored beside the cases: timer
intervals, tick counts, the fast-mode predicate, day/night bounds, the season formula, the status
format string, option defaults, message timing, repeat limits, construction hours, wheel and drag
rules, designer menus, command bindings and plugin menu merges are parsed, not hard-coded. Plan
adaptations apply the P9-01 decisions as worded. Ordinary checking reads repository evidence only;
--source-root also re-reads every excerpt and the whole-tree claims from the original Git objects
of the pinned revision, never a working-tree checkout or a desktop assembly.
"""
import argparse
from collections import defaultdict
from copy import deepcopy
from fractions import Fraction
import functools
import hashlib
from itertools import permutations
import json
import math
from pathlib import Path
import re
import subprocess

ROOT = Path(__file__).resolve().parents[1]
FIXTURE_PATH = 'doc/parity/workflow-fixtures.json'
FIXTURES = ROOT / FIXTURE_PATH
# Reviewed inputs, sources, excerpts, case inputs, ownership and acceptance mappings, excluding
# expected outputs. Updating this pin requires an explicit source fixture review.
MATRIX_SHA256 = '7e2dfbddb237fa7fb301502522e8bebfc1ed957a398de6a4e9097517e630776a'
CLASSIFICATIONS = {'source-result', 'source-and-correction', 'plan-adaptation'}
INPUTS = ('workflow-review.json', 'exav-ledger.json', 'exav-action-review.json', 'exav-baseline.json',
          'exav-geometry-dependency-review.json')
# .NET Framework behavior the designer relies on by omission; recorded in the fixture and cross-checked.
FRAMEWORK = {
    'Timer.Interval.default': 100,
    'TrackBar.Maximum.default': 10,
    'TrackBar.Value.outOfRange': 'ArgumentOutOfRangeException',
    'ToolBarButton.Style.default': 'PushButton',
    'ToolBarButton.Pushed.default': False,
    'MenuItem.MergeOrder.default': 0,
    'StatusBar.ShowPanels.hidesText': True,
    'ScrollableControl.AutoScrollPosition.clamped': True,
    'Form.CanFocus.whileModal': False,
}
PORT_MS_PER_MINUTE = 50          # P9-D004: port 1x is 50 ms per game minute
PLAN_RATES = {'menuItem_ClockGo1': '1/2', 'menuItem_ClockGo2': '1', 'menuItem_ClockGo3': '2', 'menuItem_ClockGo4': '8'}
PLAN_DAYNIGHT = {'followClock': 'AlignClock', 'alwaysDay': 'AlwaysDay', 'alwaysNight': 'AlwaysNight'}
PLAN_OPTIONS = {  # P9-D003/D005/D006/D009/D010 dispositions; defaults come from source unless the decision says otherwise
    'showErrorMessageBox': lambda d, r: dict(scope='local', preference='messagePresentation', default='timed'),
    'messageDisplayTime': lambda d, r: dict(scope='local', preference='messageDisplayTime', default=d,
                                            minimum=r['minimum'], maximum=r['maximum']),
    'enableSoundEffect': lambda d, r: dict(scope='local', preference='soundEffects', default=d),
    'drawBoundingBox': lambda d, r: dict(scope='local', preference='boundingBoxes', default=d),
    'hideTrees': lambda d, r: dict(scope='local', preference='hideTrees', default=d),
    'surfaceAlloc': lambda d, r: dict(scope='native-only', preference=None, default=None),
    'nightSpriteMode': lambda d, r: dict(scope='local', preference='dayNight', default='followClock'),
}
# Whole-tree claims over in-scope core/ and plugins/ C# (comment-stripped), checked with --source-root.
TREE_CLAIMS = {
    'pictureReset': (r'PictureManager\.reset\(\)', ['core/views/GlobalViewOptions.cs', 'core/world/Clock.cs']),
    'messageBeep': (r'\bMessageBeep\(0x', ['core/framework/MainWindow.cs']),
    'wavePlayers': (r'\.Play(?:Synchronous|Asynchronous)Sound\(',
                    ['core/controllers/rail/TrainPlacementController.cs', 'core/controllers/rail/TrainTradingDialog.cs']),
    'repeatableEffects': (r'new\s+RepeatableSoundEffectImpl\(',
                          ['core/contributions/rail/DepartureBellContribution.cs', 'core/world/rail/Train.cs',
                           'core/world/structs/ConstructionSite.cs']),
    'shortcuts': (r'\.Shortcut\s*=', ['core/framework/MainWindow.cs']),
    'menuIconsLoaded': (r'bank_icon|SEC_icon', []),
    'statusBarText': (r'\bstatusBar\.Text\s*=', ['core/framework/MainWindow.cs']),
    'keyboardMapInput': (r'OnKey(?:Down|Up|Press)\b', None),  # None: checked only for the map view files below
}
MAP_VIEW_FILES = ('core/views/map/MapView.cs', 'core/views/QuarterViewDrawer.cs', 'core/views/map/HeightCutWindow.cs')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(v):
    return hashlib.sha256(json.dumps(v, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


def git(root, *args):
    return subprocess.check_output(['git', '-C', str(root), *args], stderr=subprocess.DEVNULL)


@functools.lru_cache(maxsize=None)
def pinned_revision():
    """Read inputs as of the last commit that changed this fixture, so later P9 records cannot move it.
    While the fixture itself has uncommitted edits (an amendment being re-signed), read the working tree."""
    try:
        subprocess.check_call(['git', '-C', str(ROOT), 'diff', '--quiet', 'HEAD', '--', FIXTURE_PATH],
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        revs = git(ROOT, 'log', '-1', '--format=%H', '--', FIXTURE_PATH).decode().split()
    except (OSError, subprocess.CalledProcessError):
        revs = []
    return revs[-1] if revs else None


@functools.lru_cache(maxsize=None)
def input_bytes(name):
    pinned = pinned_revision()
    if pinned is None:
        return (ROOT / 'doc/parity' / name).read_bytes()
    try:
        return git(ROOT, 'show', f'{pinned}:doc/parity/{name}')
    except (OSError, subprocess.CalledProcessError):
        raise ValueError(f'Input evidence unavailable at {pinned[:8]} (full git history required): {name}')


@functools.lru_cache(maxsize=None)
def read(name):
    return json.loads(input_bytes(name))


def frac(v):
    v = Fraction(v)
    return str(v.numerator) if v.denominator == 1 else f'{v.numerator}/{v.denominator}'


def strip_comments(text):
    return '\n'.join(l for l in (re.sub(r'/\*.*?\*/', '', x) for x in text.splitlines()) if not l.lstrip().startswith('//'))


class Src:
    """Read access to the pinned excerpts carried by the fixture."""
    def __init__(self, doc):
        self.ex = {e['id']: e for e in doc['sourceExcerpts']}
        self.contributors = doc['menuContributors']

    def text(self, eid, code=True):
        require(eid in self.ex, 'Missing excerpt: ' + eid)
        t = '\n'.join(self.ex[eid]['lines'])
        return strip_comments(t) if code else t

    def one(self, eid, pattern, flags=re.S, code=True):
        m = re.search(pattern, self.text(eid, code), flags)
        require(m, f'Excerpt {eid} lacks {pattern}')
        return m

    def has(self, eid, *fragments, code=True):
        """Whitespace-insensitive presence of each source fragment."""
        t = re.sub(r'\s+', '', self.text(eid, code))
        for f in fragments:
            require(re.sub(r'\s+', '', f) in t, f'Excerpt {eid} lacks {f!r}')

    def ids(self, prefix):
        return [k for k in self.ex if k.startswith(prefix)]


# --- Calendar (Time.cs) ---------------------------------------------------------------------------
class Cal:
    def __init__(self, s):
        days = [int(x) for x in s.one('time.constants', r'daysOfMonth = \{([\d,\s]+)\}').group(1).split(',')]
        require(len(days) == 12 and sum(days) == 365, 'daysOfMonth drift')
        self.cum = [0]
        for d in days:
            self.cum.append(self.cum[-1] + d)
        m = s.one('time.constants', r'HOUR\s*= MINUTE\*(\d+);.*?DAY\s*= HOUR\*(\d+);.*?YEAR\s*= DAY\*(\d+);')
        self.hour = int(m.group(1)); self.day = self.hour * int(m.group(2)); self.year = self.day * int(m.group(3))
        require(self.year == self.day * self.cum[12], 'Year length drift')
        start = s.one('time.constants', r'START_TIME\s*= \(([\d+]+)\)\*DAY\+(\d+)\*HOUR;')
        self.start = sum(int(x) for x in start.group(1).split('+')) * self.day + int(start.group(2)) * self.hour
        self.dow_chars = s.one('time.fields', r'return "(\w{7})"\[dow\];').group(1)
        self.weekend = {int(x) for x in s.one('time.fields', r'return dow==(\d) \|\| dow==(\d);').groups()}

    def minute(self, text):
        y, m, d, h, mi = map(int, re.fullmatch(r'Y(\d+)-(\d\d)-(\d\d) (\d\d):(\d\d)', text).groups())
        return (y - 1) * self.year + (self.cum[m - 1] + d - 1) * self.day + h * self.hour + mi

    def date(self, t):
        doy = t // self.day % (self.year // self.day)
        m = next(k for k in range(12) if doy < self.cum[k + 1])
        return t // self.year + 1, m + 1, doy - self.cum[m] + 1

    def text(self, t):
        y, m, d = self.date(t)
        return f'Y{y}-{m:02}-{d:02} {t // self.hour % 24:02}:{t % self.hour:02}'

    def hour_of(self, t):
        return t // self.hour % 24

    def dow(self, t):
        return t // self.day % 7


# --- Clock ----------------------------------------------------------------------------------------
def clock_rules(s):
    t = s.text('clock.handler')
    speeds = {m.group(1): (int(m.group(2)), m.group(3) == 'Start') for m in re.finditer(
        r'void (menuItem_Clock\w+)_Click\([^)]*\) \{\s*timer\.Interval=(\d+);[^\n]*\s*timer\.(Start|Stop)\(\);', t)}
    checks = {m.group(1): (None if m.group(2).startswith('!') else int(m.group(3))) for m in re.finditer(
        r'(menuItem_Clock\w+)\.Checked = (!timer\.Enabled|timer\.Enabled && timer\.Interval==(\d+));', t)}
    require(len(speeds) == 5 and speeds.keys() == checks.keys(), 'Clock menu drift')
    s.has('clock.handler', 'timer.Enabled = !timer.Enabled;', 'tbTimer.Pushed = !timer.Enabled;')
    fast, normal = t.split('} else {', 1)
    require('timer.Interval==1 && this.CanFocus && timer.Enabled' in fast and 'if(this.CanFocus)' in normal, 'Timer loop drift')
    predicate = s.one('clock.handler', r'if\((\([i%*()\d]+\)==0)\)\s*statusBar_Time').group(1)
    require(re.fullmatch(r'[()i%*\d=]+', predicate), 'Unsafe predicate')
    designer = s.text('designer')
    require('this.timer.Interval' not in designer, 'Designer sets the timer interval')
    s.has('onload', 'timer.Start();')
    s.has('clock.tick', 'if(MainWindow.mainWindow.currentController!=null)', 'return;', 'currentTime++;')
    return dict(speeds=speeds, checks=checks, fastTicks=fast.split('for(', 1)[1].count('clock.tick();'),
                ticks=normal.split('inTimerProcessing = false', 1)[0].count('clock.tick();'), predicate=predicate,
                default=FRAMEWORK['Timer.Interval.default'])


def clock_menu(i, s):
    r = clock_rules(s)
    enabled, interval, rate, running = False, r['default'], '1', False
    for a in i['actions']:
        if a == 'load':
            enabled = running = True
        elif a == 'tbTimer':
            enabled = not enabled; running = not running
        else:
            interval, start = r['speeds'][a]
            enabled = start; running = start
            if start:
                rate = PLAN_RATES[a]
    checked = [n for n, p in r['checks'].items() if (p is None and not enabled) or (p is not None and enabled and interval == p)]
    src = dict(enabled=enabled, intervalMs=interval, checked=checked, toolbarPushed=not enabled,
               gameMinutesPerTimerTick=None, msPerGameMinute=None, portRateEquivalent=None)
    if enabled and interval == 1:
        src.update(msPerGameMinute='cpu-bound', portRateEquivalent='unbounded')
    elif enabled:
        src.update(gameMinutesPerTimerTick=r['ticks'], msPerGameMinute=frac(Fraction(interval, r['ticks'])),
                   portRateEquivalent=frac(Fraction(PORT_MS_PER_MINUTE * r['ticks'], interval)))
    return dict(source=src, adapted=dict(running=running, rate=rate, gate='empirical' if rate == '8' else None,
                                         control='owner-only shared preset'))


def fast_mode(i, s):
    r = clock_rules(s)
    run = minutes = 0; refresh = []
    for k in range(i['iterations']):
        focus = i['canFocusUntil'] is None or k < i['canFocusUntil']
        if i['mode'] == 'fastest':
            if not focus:
                break
            run += 1
            minutes += 0 if i['controllerActive'] else r['fastTicks']
            if eval(r['predicate'], {'__builtins__': {}}, {'i': k}):
                refresh.append(k)
        else:
            run += 1
            if focus and not i['controllerActive']:
                minutes += r['ticks']
    per = r['fastTicks'] if i['mode'] == 'fastest' else r['ticks']
    return dict(source=dict(iterations=run, gameMinutes=minutes, statusRefreshIterations=refresh),
                adapted=dict(pausesSharedClock=False, gameMinutes=i['iterations'] * per))


def net_format(fmt, args):
    def sub(m):
        v = args[int(m.group(1))]
        width = int(m.group(2)) if m.group(2) else 0
        out = str(v)
        return out.rjust(width) if width >= 0 else out.ljust(-width)
    return re.sub(r'\{(\d+)(?:,(-?\d+))?(?::d)?\}', sub, fmt)


def status_clock(i, s):
    cal = Cal(s)
    m = s.one('time.constants', r'string\.Format\("([^"]+)",\s*(.+?)\s*\);')
    names = [a.strip() for a in re.split(r',(?![^()]*\))', m.group(2))]
    t = cal.minute(i['at']); y, mo, d = cal.date(t)
    values = {'year': y, 'month': mo, 'day': d, 'dayOfWeekChar(dayOfWeek)': cal.dow_chars[cal.dow(t)],
              'hour': cal.hour_of(t), 'minutes/10': t % cal.hour // 10}
    require(set(names) <= values.keys(), 'Status format argument drift')
    return dict(source=dict(text=net_format(m.group(1), [values[n] for n in names])))


# --- Appearance -----------------------------------------------------------------------------------
class Appearance:
    def __init__(self, s):
        self.cal = Cal(s)
        lo, hi = s.one('time.fields', r'if\( (\d+)<=h && h<(\d+)\)').groups()
        self.day = (int(lo), int(hi))
        add, mod, div = map(int, s.one('time.fields', r'\(\(mon\+(\d+)\s*\)%(\d+)\)/(\d+)').groups())
        self.season_of = lambda month: (month + add) % mod // div
        self.seasons = re.findall(r'(\w+)=\d', s.one('clock.enums', r'enum Season[^{]*\{([^}]*)\}').group(1))
        s.has('viewOptions', 'if(nightSpriteMode==NightSpriteMode.AlignClock)',
              'return World.world.clock.dayOrNight==DayNight.Night;', 'return nightSpriteMode==NightSpriteMode.AlwaysNight;',
              'PictureManager.reset();')
        hours = s.one('clock.tick', r'if\( m==(\d+)\*HOUR \|\| m==(\d+)\*HOUR \)').groups()
        self.resets = sorted(int(h) * self.cal.hour for h in hours)
        s.has('clock.tick', 'PictureManager.reset();')
        s.has('pictureManager', 'World.onNewWorld += new EventHandler(reset);')
        s.has('picture.surface', 'if(dirty) {', 'loaders[(int)c.season,(world.viewOptions.useNightView)?1:0]')
        s.has('picture.init', 'dirty = true;')

    def season(self, t):
        return self.seasons[self.season_of(self.cal.date(t)[1])]

    def daytime(self, t):
        return self.day[0] <= self.cal.hour_of(t) < self.day[1]

    def night(self, t, mode):
        return not self.daytime(t) if mode == 'AlignClock' else mode == 'AlwaysNight'


def appearance_state(i, s):
    a = Appearance(s)
    if 'months' in i:
        return dict(source=dict(seasons=[a.seasons[a.season_of(m)] for m in i['months']]))
    t = a.cal.minute(i['at'])
    if 'mode' in i:
        return dict(source=dict(hour=a.cal.hour_of(t), dayOrNight='DayTime' if a.daytime(t) else 'Night',
                                season=a.season(t), useNightView=a.night(t, i['mode'])))
    mode = PLAN_DAYNIGHT[i['dayNight']]
    forced = None if i['season'] == 'followCalendar' else i['season'].capitalize()
    return dict(source=dict(useNightView=a.night(t, mode), season=a.season(t)),
                adapted=dict(useNightView=a.night(t, mode), season=forced or a.season(t)))


def appearance_trace(a, i, overrides):
    cal = a.cal; t0, t1 = cal.minute(i['start']), cal.minute(i['until'])
    events = [(d * cal.day + r, 0, 'clock', None) for d in range(t0 // cal.day, t1 // cal.day + 1) for r in a.resets]
    events += [(cal.minute(c['at']), 1, 'mode', c['mode']) for c in i['changes']]
    events += [(cal.minute(o['at']), 2, 'override', o['season']) for o in overrides]
    events = sorted(e for e in events if t0 < e[0] <= t1)
    mode, forced = i['mode'], None
    repaints = [dict(at=i['start'], reason='world', season=a.season(t0), night=a.night(t0, mode))]
    for t, _, reason, value in events:
        if reason == 'mode':
            mode = value
        elif reason == 'override':
            forced = value
        repaints.append(dict(at=cal.text(t), reason=reason, season=forced or a.season(t), night=a.night(t, mode)))
    changes = []
    for y in range(t0 // cal.year, t1 // cal.year + 1):
        for k in range(12):
            ms = y * cal.year + cal.cum[k] * cal.day
            if t0 < ms <= t1 and a.season(ms) != a.season(ms - 1):
                changes.append(dict(at=cal.text(ms), season=a.season(ms)))
    out = dict(seasonChanges=changes, repaints=repaints)
    if i['freshPictures']:
        modes = sorted((cal.minute(c['at']), c['mode']) for c in i['changes'])
        def mode_at(t):
            m = i['mode']
            for when, value in modes:
                if when <= t:
                    m = value
            return m
        out['freshPictures'] = [dict(at=f, season=a.season(cal.minute(f)), night=a.night(cal.minute(f), mode_at(cal.minute(f))))
                                for f in i['freshPictures']]
    return out


def appearance_switch(i, s):
    a = Appearance(s)
    s.has('clock.setTime', 'PictureManager.reset();')
    return dict(source=appearance_trace(a, i, []), adapted=appearance_trace(a, i, i.get('seasonOverrides', [])))


# --- Options --------------------------------------------------------------------------------------
def literal(v, s):
    v = v.strip()
    if v in ('true', 'false'):
        return v == 'true'
    if re.fullmatch(r'-?\d+', v):
        return int(v)
    if re.fullmatch(r'0x[0-9a-fA-F]+', v):
        return int(v, 16)
    if v.startswith('"'):
        return json.loads(v)
    m = re.fullmatch(r'new double\[(\d+)\]', v)
    if m:
        return [0.0] * int(m.group(1))
    if v == 'DirectDraw.SurfeceAllocation':
        place = s.one('surfaceDefault', r'static DWORD memoryPlace = (\w+);').group(1)
        return s.one('surfaceDefault', r'\(memoryPlace&' + place + r'\)!=0\)\s*return DDSurfaceAllocation::(\w+);').group(1)
    m = re.fullmatch(r'NightSpriteMode\.(\w+)', v)
    if m:
        return m.group(1)
    raise ValueError('Unparsed default: ' + v)


def option_table(s):
    t = s.text('options')
    require(re.search(r'class GlobalOptions : PersistentOptions', t), 'GlobalOptions persistence drift')
    table = {}
    for typ, name, value in re.findall(r'public (bool|int|long|string|double\[\]|DDSurfaceAllocation) (\w+) = ([^;]+);', t):
        table[name] = dict(type=typ, default=literal(value, s), persistence='application')
    backing = {}
    for typ, name, value in re.findall(r'private (bool|int|long|string) (_\w+) = ([^;]+);', t):
        backing[name] = (typ, literal(value, s))
    for typ, prop, field in re.findall(r'public (\w+) (\w+)\s*\{\s*get\s*\{\s*return (_\w+);', t):
        if field in backing:
            table[prop] = dict(type=backing[field][0], default=backing[field][1], persistence='application')
    v = s.text('viewOptions')
    s.has('viewOptions', '[Serializable] public class GlobalViewOptions', '[NonSerialized] public OptionChangedHandler OnViewOptionChanged;')
    s.has('world.viewOptions', 'public readonly GlobalViewOptions viewOptions = new GlobalViewOptions();')
    m = re.search(r'protected (NightSpriteMode) _nightSpriteMode = ([^;]+);', v)
    table['nightSpriteMode'] = dict(type=m.group(1), default=literal(m.group(2), s), persistence='world')
    controls = defaultdict(list)
    cfg = s.text('config.load')
    for ctrl, field in re.findall(r'(\w+)\.(?:Checked|Value|SelectedIndex) = !?(?:\(int\))?opts\.(\w+);', cfg):
        controls[field[0].lower() + field[1:] if field == 'SurfaceAlloc' else field].append(ctrl)
    for field, _, ctrl in re.findall(r'if\( opts\.(\w+) == (\d+) \) (\w+)\.Checked = true;', cfg):
        controls[field].append(ctrl)
    rng = dict(minimum=int(s.one('config.trackbar', r'msgStatusLength\.Minimum = (\d+);').group(1)),
               maximum=FRAMEWORK['TrackBar.Maximum.default'], maximumBasis='framework-default',
               designerValue=int(s.one('config.trackbar', r'msgStatusLength\.Value = (\d+);').group(1)),
               enabledWhen=s.one('config.handlers', r'msgStatusLength\.Enabled = (\w+)\.Checked;').group(1))
    require('msgStatusLength.Maximum' not in s.text('config.trackbar'), 'Designer sets the TrackBar maximum')
    choices = [c.strip() for c in s.one('surfaceEnum', r'enum class DDSurfaceAllocation \{([^}]*)\}').group(1).split(',')]
    return table, controls, rng, choices


def options(i, s):
    table, controls, rng, choices = option_table(s)
    f = i['field']; row = table[f]
    if 'stored' in i:
        ok = rng['minimum'] <= i['stored'] <= rng['maximum']
        src = dict(dialog='opens', value=i['stored']) if ok else dict(dialog=FRAMEWORK['TrackBar.Value.outOfRange'], value=None)
        return dict(source=src, adapted=dict(dialog='opens', value=i['stored'] if ok else row['default']))
    src = dict(default=row['default'], type=row['type'], persistence=row['persistence'], controls=controls.get(f, []))
    if f == 'messageDisplayTime':
        src['range'] = rng
    if f == 'surfaceAlloc':
        src['choices'] = choices
    plan = PLAN_OPTIONS.get(f)
    return dict(source=src, adapted=plan(row['default'], rng) if plan else None)


# --- Messages -------------------------------------------------------------------------------------
def message_rules(s):
    s.has('messages', 'new System.TimeSpan(0,0,Core.options.messageDisplayTime)', 'if( statusBarTime < DateTime.Now ) {',
          'statusBar_Message.Icon = errorIcon;')
    s.has('designer', 'this.timerStatusBarUpdate.Enabled = true;', 'this.timerStatusBarUpdate.Tick += new System.EventHandler(this.updateStatusBar);')
    return dict(interval=int(s.one('designer', r'this\.timerStatusBarUpdate\.Interval = (\d+);').group(1)),
                icon=s.one('clock.timer', r'errorIcon = new Icon\(ResourceUtil\.findSystemResource\("([^"]+)"\)\);').group(1))


def messages(i, s):
    r = message_rules(s)
    if 'errorMode' in i:
        box = s.one('messages', r'if\(Core\.options\.showErrorMessageBox\) \{\s*MessageBox\.Show\(mainWindow,msg,Application\.(\w+),\s*'
                    r'MessageBoxButtons\.(\w+), MessageBoxIcon\.(\w+)\);\s*\} else \{\s*mainWindow\.statusText = msg;\s*MessageBeep\((0x[0-9a-f]+)\);')
        beep = int(box.group(4), 16)
        name = s.one('messages', r'#define (MB_\w+)\s+0x0*%x' % beep + r'L', code=False).group(1)
        s.has('clock.handler', 'if(this.CanFocus) {')
        if i['errorMode'] == 'status':
            src = dict(statusText=True, icon=r['icon'], messageBox=None, beep=name,
                       beepGatedByEffects='enableSoundEffect' in box.group(0), freezesClock=False)
        else:
            src = dict(statusText=False, icon=None, messageBox=dict(buttons=box.group(2), icon=box.group(3), caption=box.group(1)),
                       beep=None, beepGatedByEffects=None, freezesClock=not FRAMEWORK['Form.CanFocus.whileModal'])
        # P9-D005: status-bar errors become timed messages, boxes persistent ones; P9-D017: no audible cue in either.
        return dict(source=src, adapted=dict(presentation='timed' if i['errorMode'] == 'status' else 'persistent',
                                             audibleCue=None, announcement=True, pausesSharedClock=False))
    n = i['seconds'] * 1000
    if 'planMode' in i:
        window = [n, n + r['interval']] if i['planMode'] == 'timed' else None
        adapted = dict(clearedWithinMs=window)
        if i['planMode'] == 'persistent':
            adapted['dismissal'] = 'explicit'
        return dict(source=dict(clearedWithinMs=window), adapted=adapted)
    deadline = max([i['shownAtMs'], *i['replacedAtMs']]) + n
    k = (deadline - i['tickPhaseMs']) // r['interval'] + 1 if deadline >= i['tickPhaseMs'] else 0
    cleared = i['tickPhaseMs'] + k * r['interval']
    return dict(source=dict(deadlineMs=deadline, clearedAtMs=cleared, visibleMs=cleared - i['shownAtMs']))


# --- Sound effects --------------------------------------------------------------------------------
def effect_limits(s):
    s.has('repeatable', 'while( states.Count!=0 && !((SegmentState)states[0]).isPlaying )',
          'if( countOverlap()+queue < concurrentPlaybackMax )', 'if( queue++ == 0 )',
          'for( ; queue>0; queue--,ms+=intervalTime ) {', 'if(st!=null)\tstates.Add(st);', 'if( !MapView.isVisibleInAny(loc) )')
    s.has('soundManager', 'if( !Core.options.enableSoundEffect|| !available )\treturn null;')
    default = tuple(map(int, s.one('repeatable', r':\s*this\(seg,(\d+),(\d+)\)').groups()))
    out = {}
    for key, eid in (('construction', 'construction.sound'), ('train', 'train.sound')):
        m = s.one(eid, r'loadSystemSound\("([^"]+)"\),(\d+),(\d+)\)')
        out[key] = (m.group(1), int(m.group(2)), int(m.group(3)))
    require(re.search(r'new RepeatableSoundEffectImpl\(\s*ResourceUtil\.loadSound\( XmlUtil\.resolve\( e, href \)\)\);',
                      s.text('bell')), 'Bell constructor drift')
    out['departureBell'] = (None, *default)
    return out


def repeatable_effects(i, s):
    _, limit, interval = effect_limits(s)[i['effect']]
    states, turns = 0, []
    for tn in i['turns']:
        require(len(tn['playing']) == states, 'Playing flags must describe every retained state')
        lead = next((k for k, p in enumerate(tn['playing']) if p), len(tn['playing']))
        overlap = states - lead
        visible = sum(tn['requests']); accepted = max(0, min(visible, limit - overlap))
        played = list(range(0, accepted * interval, interval)) if i['effectsEnabled'] else []
        states = overlap + len(played)
        turns.append(dict(overlap=overlap, queued=accepted, dropped=visible - accepted, invisible=len(tn['requests']) - visible,
                          playedMs=played, states=states))
    return dict(source=dict(limit=limit, intervalMs=interval, turns=turns))


def construction_rules(s):
    t = s.text('construction.proceed')
    lo, hi = map(int, re.search(r'if\( h<(\d+) \|\| (\d+)<h \)', t).groups())
    require('if( ct.isWeekend )\treturn false;' in t, 'Weekend rule drift')
    require(re.search(r'if\( ground==Ground\.ground && state==State\.empty && random\.Next\((\d+)\)==0 \)', t), 'Decoration rule drift')
    outer = t.split('switch(random.Next(4))', 1)[1]
    cases = re.findall(r'case (\d+):\s*ground = Ground\.(\w+);', outer)
    split = next(k for k in range(1, len(cases)) if cases[k][0] == '0')
    s.has('construction.proceed', 'case 3: switch(random.Next(3))', 'if (state < State.walled) { state++; }',
          'if (state != State.abandoned) { theSound.play(location); }', 'if( state==State.walled ) {', 'onFinished();')
    states = re.findall(r'(\w+)=\d', s.one('construction.enum', r'enum State \{([^}]*)\}').group(1))
    return dict(hours=(lo, hi), outer=dict(cases[:split]), inner=dict(cases[split:]), states=states,
                sound=effect_limits(s)['construction'][0])


def effect_triggers(i, s):
    op = i['operation']
    if op == 'constructionStep':
        r = construction_rules(s); cal = Cal(s); t = cal.minute(i['at'])
        h = cal.hour_of(t); st = i['state']
        if cal.dow(t) in cal.weekend or h < r['hours'][0] or r['hours'][1] < h:
            return dict(source=dict(proceeds=False, decoration=None, stateAfter=st, sound=None, finished=False, drawsConsumed=0))
        used = 0
        if i['ground'] == 'ground' and st == 'empty':
            used = 1
            if i['draws'][0] == 0:
                kind = r['outer'].get(str(i['draws'][1])); used = 2
                if kind is None:
                    kind = r['inner'][str(i['draws'][2])]; used = 3
                return dict(source=dict(proceeds=True, decoration=kind, stateAfter=st, sound=None, finished=False, drawsConsumed=used))
        k = r['states'].index(st); walled = r['states'].index('walled')
        nxt = r['states'][k + 1 if k < walled else k]
        return dict(source=dict(proceeds=True, decoration=None, stateAfter=nxt,
                                sound=None if nxt == 'abandoned' else r['sound'], finished=nxt == 'walled', drawsConsumed=used))
    if op == 'trainMove':
        s.has('train.move', 'playSound(thudSound);', 'CarState.Inside ins = head.state.asInside();', 'if(ins!=null)')
        inside = i['head'] == 'inside'
        return dict(source=dict(sound=effect_limits(s)['train'][0] if inside else None, playback='repeatable' if inside else None))
    if op == 'placementClick':
        t = s.text('placement')
        errors = re.findall(r'MainWindow\.showError\("([^"]+)"\);', t)
        require(len(errors) == 5, 'Placement error drift')
        sound = s.one('placement', r'PlayAsynchronousSound\(\s*ResourceUtil\.findSystemResource\("([^"]+)"\)').group(1)
        ok = dict(error=None, sound=sound, playback='async')
        none = dict(action=None, error=None, sound=None, playback=None)
        if i['mode'] == 'place':
            if not i['selected']: return dict(source=none)
            if i['placed']:
                return dict(source=dict(none, action='reversed') if i['clickedSameTrain'] else dict(none, error=errors[0]))
            if not i['rail']: return dict(source=dict(none, error=errors[1]))
            if not i['placeOk']: return dict(source=dict(none, error=errors[2]))
            return dict(source=dict(ok, action='placed'))
        if not i['rail']: return dict(source=dict(none, error=errors[3]))
        if not i['car']: return dict(source=dict(none, error=errors[4]))
        return dict(source=dict(ok, action='removed'))
    if op == 'purchaseOk':
        t = s.text('trading')
        marks = dict(createTrains='new Train(', playSound='.PlaySynchronousSound(', spend='AccountManager.theInstance.spend(',
                     resetCount='count.Value=0;')
        order = sorted(marks, key=lambda k: t.index(marks[k]) if marks[k] in t else 10**9)
        require(all(marks[k] in t for k in marks), 'Purchase drift')
        sound = s.one('trading', r'PlaySynchronousSound\( ResourceUtil\.findSystemResource\("([^"]+)"\) \)').group(1)
        if 'actor' in i:
            return dict(source=dict(sound=sound), adapted=dict(own=sound, peer=None))
        return dict(source=dict(order=order, sound=sound, playback='sync'))
    if op == 'soundMenu':
        on = i['choice'] == 'on'
        s.has('sound.menu', 'Core.options.enableSoundEffect = %s;\n\t\t\tCore.options.save();' % ('true' if on else 'false'),
              'c.Enabled = Core.soundEffectManager.IsAvailable;', 'c.Checked = Core.options.enableSoundEffect;',
              'c.Checked = !Core.options.enableSoundEffect;')
        return dict(source=dict(enableSoundEffect=on, savedImmediately=True, menusEnabled=i['available'],
                                checked='menuItem_enableSoundEffect' if on else 'menuItem_disableSoundEffect'))
    if op == 'soundInitFailure':
        m = s.one('soundManager', r'catch\( Exception e \) \{(.*?)\}')
        require('available = false;' in m.group(1) and 'Core.options.enableSoundEffect = false;' in m.group(1), 'Init failure drift')
        return dict(source=dict(enableSoundEffect=False, savedImmediately='save()' in m.group(1), menusEnabled=False,
                                checked='menuItem_disableSoundEffect'))
    raise ValueError('Unknown trigger operation: ' + op)


# --- Height cut -------------------------------------------------------------------------------------
def height_rules(s):
    s.has('map.heightCutMenu', 'if( height==World.world.size.z-1 ) {', 'this.Text = "なし";', 'int h = height - World.world.waterLevel;',
          'if( h==0 )\t\tthis.Text = "地表";', 'else\t\t\tthis.Text = h.ToString();')
    s.has('map.size', 'for( int i=World.world.size.z-1; i>=0; i-- )')
    s.has('drawer.init', '_heightCutHeight = world.size.z-1;')
    s.has('drawer.draw', 'bool noHeightCut = (heightCutHeight==world.size.z-1);', 'int Zinit = noHeightCut ? (int)waterLevel : 0;',
          'for( int z=zi; z<=Z; z++ )', 'noHeightCut?-1:(Z-z+1)', 'if(z==Z && Z<groundLevel)')
    s.has('drawer.heightCut', 'if( _heightCutHeight!=value )', 'OnHeightCutChanged(this,null);')
    s.has('drawer.pick', 'for( int z=heightCutHeight; z>=0; z-- )', 'Location loc = new Location(x-z,y+z,z);')
    up = s.one('map.input', r'if\( arg\.Delta<0 && drawer\.heightCutHeight < World\.world\.size\.z-1 \)\s*drawer\.heightCutHeight \+\+;')
    down = s.one('map.input', r'if\( arg\.Delta>0 && drawer\.heightCutHeight > 0 \)\s*drawer\.heightCutHeight --;')
    require(up and down and 'Keyboard.isShiftKeyPressed' not in s.text('map.input').split('OnMouseWheel', 1)[1].split('#region', 1)[0],
            'Wheel rule drift')
    s.has('heightCutWindow', 'trackBar.Minimum = 0;', 'trackBar.Maximum = world.World.world.size.z-1;',
          'trackBar.Value = drawer.heightCutHeight;', 'this.trackBar.ValueChanged += new System.EventHandler(this.trackBar_Scroll);')
    return s.one('heightCutWindow', r'trackBar\.Orientation = System\.Windows\.Forms\.Orientation\.(\w+);').group(1)


KEY_PLAN = {'Alt+-': ('cut', -1), 'Alt+=': ('cut', 1), 'Alt++': ('cut', 1), '-': ('zoom', 0), '=': ('zoom', 0), '+': ('zoom', 0)}


def height_cut(i, s):
    orientation = height_rules(s); k = i['kind']
    if k == 'initial':
        return dict(source=dict(cut=i['z'] - 1, label='なし', noHeightCut=True))
    if k == 'labels':
        return dict(source=dict(labels=[dict(height=h, text='なし' if h == i['z'] - 1 else
                                             '地表' if h == i['water'] else str(h - i['water'])) for h in range(i['z'] - 1, -1, -1)]))
    if k == 'draw':
        no = i['cut'] == i['z'] - 1; lo = i['water'] if no else 0
        return dict(source=dict(noHeightCut=no, levels=[lo, i['cut']],
                                heightCutDiffs=None if no else [i['cut'] - z + 1 for z in range(lo, i['cut'] + 1)],
                                underGroundChipAt=i['cut'] if i['cut'] < i['ground'] else None))
    clamp = lambda v: min(i['z'] - 1, max(0, v))
    if k == 'wheel':
        sign = lambda d: (d < 0) - (d > 0)  # Win32 Delta<0 (DOM deltaY>0, toward the user) raises the cut
        src = []; cut = i['start']
        for e in i['events']:
            cut = clamp(cut + sign(e['wheelDelta'])); src.append(cut)
        ad = []; cut = i['start']; zoom = 0
        for e in i['events']:
            if e['wheelDelta'] and not e['shift']:
                zoom += 1
            elif e['wheelDelta']:
                cut = clamp(cut + sign(e['wheelDelta']))
            ad.append(cut)
        return dict(source=dict(cuts=src), adapted=dict(cuts=ad, mapZoomSteps=zoom))
    if k == 'keys':
        cut = i['start']; ad = []; zoom = page = 0
        for key in i['keys']:
            kind, step = KEY_PLAN.get(key, ('page', 0))
            if kind == 'cut': cut = clamp(cut + step)
            elif kind == 'zoom': zoom += 1
            else: page += 1
            ad.append(cut)
        return dict(source=dict(cuts=[i['start']] * len(i['keys'])), adapted=dict(cuts=ad, mapZoomSteps=zoom, browserZoomSteps=page))
    if k == 'slider':
        cut = i['start']; cuts = []; events = []
        for v in i['set']:
            events.append(v != cut); cut = v; cuts.append(cut)
        return dict(source=dict(minimum=0, maximum=i['z'] - 1, orientation=orientation, cuts=cuts, changeEvents=events))
    if k == 'pick':
        return dict(source=dict(probes=[[i['x'] - z, i['y'] + z, z] for z in range(i['cut'], -1, -1)]))
    raise ValueError('Unknown height-cut kind: ' + k)


# --- Pan --------------------------------------------------------------------------------------------
def pan(i, s):
    threshold = int(s.one('map.input', r'distance\(dragStartMousePos,curMousePos\)>(\d+)').group(1))
    s.has('map.input', 'return (int)Math.Sqrt(', 'dragStartScrollPos = this.AutoScrollPosition;', 'pt.X *= -1;',
          'this.scrollPos = pt;', 'if(r)\n\t\t\t\t\treturn;', '(arg.Button!=MouseButtons.Left && controller==null)')
    s.has('map.controller', 'internal MapView controller;'); s.has('map.view', 'form.controller = this;')
    cx, sx = map(int, s.one('map.input', r'\(Keyboard\.isControlKeyPressed\?(\d+):1\)\*\(Keyboard\.isShiftKeyPressed\?(\d+):1\)').groups())
    mx, my = map(int, s.one('map.size', r'Math\.Max\(value\.X-(\d+),0\),\s*Math\.Max\(value\.Y-\s*(\d+),0\)').groups())
    gx, gy = map(int, s.one('map.size', r'return new Point\(-pt\.X\+(\d+),-pt\.Y\+(\d+)\);').groups())
    require((gx, gy) == (mx, my), 'Scroll margin asymmetry')
    accel = (cx if i['ctrl'] else 1) * (sx if i['shift'] else 1)
    def run(margin):
        cur = list(i['scroll']); moves = []
        def step(d):
            if math.isqrt(d[0] * d[0] + d[1] * d[1]) <= threshold:
                return False
            raw = [i['scroll'][k] - d[k] * accel - (margin[k] if margin else 0) for k in (0, 1)]
            cur[:] = [min(max(raw[k], 0), i['max'][k]) for k in (0, 1)]
            return True
        for d in i['moves']:
            moves.append(dict(panned=step(d), scroll=list(cur)))
        p = step(i['release'])
        return dict(moves=moves, release=dict(panned=p, click=None if p else i['button'], scroll=list(cur)))
    return dict(source=run((mx, my)), adapted=run(None))


# --- Menus, toolbars and shortcuts (MAN-A01) -------------------------------------------------------
def value(v):
    v = v.strip()
    if v.startswith('"'):
        return json.loads(v)
    if re.fullmatch(r'-?\d+', v):
        return int(v)
    if v in ('true', 'false'):
        return v == 'true'
    return v.rsplit('.', 1)[-1]


def mnemonic(text):
    m = re.search(r'&([^&])', text or '')
    return m.group(1) if m else None


class Designer:
    def __init__(self, s, eid):
        t = s.text(eid)
        self.ranges = {}
        for m in re.finditer(r'this\.(\w+)\.(MenuItems|Buttons|Panels)\.AddRange\(new [\w.]+\[\] \{(.*?)\}\);', t, re.S):
            self.ranges[m.group(1)] = re.findall(r'this\.(\w+)', m.group(3))
        self.props = defaultdict(dict)
        for obj, prop, v in re.findall(r'^\s*this\.(\w+)\.(\w+) = (.+);$', t, re.M):
            self.props[obj][prop] = value(v)
        self.parent = {c: p for p, cs in self.ranges.items() for c in cs}

    def text(self, n):
        return self.props[n].get('Text')


def commands(s):
    out = []
    for stmt in re.findall(r'new Command\( commands \)(.*?);', s.text('commands'), re.S):
        h = re.search(r'addExecuteHandler\(\s*new CommandHandler(?:NoArg)?\(([\w.]+)\)', stmt)
        d = re.search(r'addDialogExecuteHandler\( typeof\(([\w.]+)\)', stmt)
        inst = re.search(r'commandInstances\.(?:AddAll|Add)\(\s*([^)]*)\)', stmt)
        out.append(dict(handler=h.group(1) if h else 'dialog:' + d.group(1) if d else None,
                        instances=[x.strip() for x in inst.group(1).split(',') if x.strip()]))
    return out


def plugin_of(s, path):
    return s.contributors.get(path) or path.split('/')[1]


def merge_items(s, d):
    """Contributed menu items in load order per plugin: docking (plugin load), menus, special rails/structures, road."""
    menus = [m.removeprefix('menuItem_') for m in d.ranges['MainMenu']]
    items = []
    for eid in s.ids('dock:'):
        x = s.text(eid, code=False)
        m = re.search(r'<menu name="([^"]+)" location="(\w+)"(?: position="(\d+)")? />', x)
        items.append(dict(plugin=eid.split(':')[1].split('/')[1], kind='docking',
                          id=re.search(r'id="(\{[^}]+\})"', x).group(1), menu=m.group(2),
                          at=int(m.group(3)) if m.group(3) else None, text=m.group(1).replace('&amp;', '&'),
                          action='show' if '<multiple/>' in x else 'toggle', phase='plugin-load'))
    s.has('docking', 'parent.MenuItems.Add(menuItem);', 'parent.MenuItems.Add( int.Parse(menuElement.Attributes["position"].Value), menuItem );',
          'addExecuteHandler( new CommandHandlerNoArg(toggle) )')
    s.has('docking.toggle', 'if(!singleton)\n\t\t\t\tshow();')
    for eid in s.ids('menu:'):
        path = eid.split(':', 1)[1]; t = s.text(eid); var = {}
        stmts = re.findall(r'(?:[^;{}]|\{[^{}]*\})+;', t)
        for st in stmts:
            st = st.strip()
            m = re.match(r'(?:MenuItem )?(\w+) = new MenuItem\(\s*(?:"([^"]*)")?\s*(?:,\s*new EventHandler\((\w+)\))?\s*\)', st)
            if m:
                var[m.group(1)] = dict(text=m.group(2), action=m.group(3), sub=None); continue
            m = re.match(r'(\w+)\.Text = "([^"]*)"', st)
            if m and m.group(1) in var:
                var[m.group(1)]['text'] = m.group(2); continue
            m = re.match(r'(\w+)\.Click \+= new System\.EventHandler\((\w+)\)', st)
            if m and m.group(1) in var:
                var[m.group(1)]['action'] = m.group(2); continue
            m = re.match(r'(\w+)\.MenuItems\.AddRange\(new MenuItem\[\] \{([^}]*)\}\)', st)
            if m:
                var[m.group(1)]['sub'] = [var[x.strip()]['text'] for x in m.group(2).split(',')]; continue
            m = re.match(r'containerMenu\.MenuItems\[(\d+)\]\.MenuItems\.Add\((?:(\d+),)?(\w+)\)', st)
            if m:
                v = var[m.group(3)]
                row = dict(plugin=plugin_of(s, path), kind='menu', id=path, menu=menus[int(m.group(1))],
                           at=int(m.group(2)) if m.group(2) else None, text=v['text'],
                           action='submenu' if v['sub'] else v['action'], phase='menus')
                if v['sub']:
                    row['items'] = v['sub']
                items.append(row); continue
            m = re.match(r'MainWindow\.mainWindow\.SetToolBarButtonHandler\("(\w+)",(\d+),', st)
            if m:
                items[-1]['toolbar'] = dict(bar=m.group(1), index=int(m.group(2)))
    # Two menu contributions of one plugin load in manifest order; the class codebase names the source directory.
    manifest = re.findall(r'type="menu".*?codebase="(\w+)\.DLL"', s.text('lib.order', code=False), re.S)
    for x in items:
        if x['kind'] == 'menu' and x['plugin'] == 'jp.co.tripod.chiname.lib':
            x['_xml'] = manifest.index(x['id'].split('/')[3])
    dyn = s.text('dynamic')
    rail_action = re.search(r'controller = new (SpecialPurposeRailController)\(type\);', dyn).group(1)
    struct_action = re.search(r'contrib\.(showDialog)\(\);', dyn).group(1)
    road_text = re.search(r'mi\.Text = "([^"]+)";', dyn.split('class RoadPlacementHandler', 1)[1]).group(1)
    road_action = re.search(r'controller = new (RoadController)\(\);', dyn).group(1)
    names = {eid.split(':', 1)[1]: re.search(r'string name \{ get \{ return "([^"]+)"; \} \}', s.text(eid)).group(1)
             for eid in s.ids('name:')}
    rail_xml = re.findall(r'class name="[\w.]+\.(\w+)"', s.text('garage.order', code=False) + s.text('rail.order', code=False))
    for path, text in names.items():
        stem = Path(path).stem
        rail = next((k for k, c in enumerate(rail_xml) if c.startswith(stem)), None)
        items.append(dict(plugin=plugin_of(s, path), kind='specialRail' if rail is not None else 'specialStructure', id=path,
                          menu='rail' if rail is not None else 'construction', at=None, text=text,
                          action=rail_action if rail is not None else struct_action,
                          phase='special-rails' if rail is not None else 'special-structures', _xml=rail or 0))
    items.append(dict(plugin='core', kind='road', id='core/framework/MainWindow.cs', menu='road',
                      at=int(re.search(r'menuItem_road\.MenuItems\.Add\((\d+),rphandler\.createMenuItem\(\)\);', s.text('onload')).group(1)),
                      text=road_text, action=road_action, phase='road'))
    on = s.text('onload')
    order = sorted(['menus', 'special-rails', 'special-structures', 'road'],
                   key=lambda p: on.index({'menus': 'Core.plugins.menus', 'special-rails': 'Core.plugins.specialRails',
                                           'special-structures': 'Core.plugins.specialStructures', 'road': 'Core.plugins.roads'}[p]))
    s.has('commands', 'Core.init(args,this,menuItem_music,')  # plugin load (docking menus) precedes OnLoad
    phases = ['plugin-load'] + order
    s.has('plugins.deps', 'if( !this.name.Equals("system") )', 'a.Add( PluginManager.theInstance.getPlugin("system") );')
    s.has('plugins.sort', 'p = (Plugin)pluginSet.getOne();'); s.has('plugins.set', 'private readonly Hashtable core = new Hashtable();')
    seq = {id(x): k for k, x in enumerate(items)}
    items.sort(key=lambda x: (phases.index(x['phase']), x['plugin'] != 'system', x['plugin'], x.get('_xml', 0), seq[id(x)]))
    return phases, items


def simulate(d, items, plugin_order, menu):
    base = {m.removeprefix('menuItem_'): [d.text(c) for c in d.ranges.get(m, [])] for m in d.ranges['MainMenu']}
    out = list(base[menu])
    rank = {p: k for k, p in enumerate(plugin_order)}
    for phase in ('plugin-load', 'menus', 'special-rails', 'special-structures', 'road'):
        for x in sorted((x for x in items if x['phase'] == phase),
                        key=lambda x: (rank.get(x['plugin'], -1), x.get('_xml', 0), items.index(x))):
            if x['menu'] != menu:
                continue
            if x['at'] is None:
                out.append(x['text'])
            else:
                out.insert(x['at'], x['text'])
    return out


def outcomes(d, items, menu):
    free = sorted({x['plugin'] for x in items if x['menu'] == menu and x['plugin'] not in ('system', 'core')})
    return [simulate(d, items, ['system', *p], menu) for p in permutations(free)]


def groups_of(outs):
    groups, i, n = [], 0, len(outs[0])
    while i < n:
        j = i
        while len({frozenset(o[i:j + 1]) for o in outs}) > 1:
            j += 1
        if j == i and len({o[i] for o in outs}) == 1:
            if groups and groups[-1]['order'] == 'fixed':
                groups[-1]['items'].append(outs[0][i])
            else:
                groups.append(dict(order='fixed', items=[outs[0][i]]))
        else:
            groups.append(dict(order='plugin', items=sorted(outs[0][i:j + 1])))
        i = j + 1
    return groups


def menus(i, s):
    d = Designer(s, 'designer'); v = i['view']
    def item(n):
        row = dict(name=n, text=d.text(n), mnemonic=mnemonic(d.text(n)), shortcut=d.props[n].get('Shortcut'))
        if n in d.ranges:
            row['items'] = [item(c) for c in d.ranges[n]]
        return row
    if v == 'static':
        return dict(source=dict(menus=[dict(name=m, text=d.text(m), mnemonic=mnemonic(d.text(m)),
                                            mergeOrder=d.props[m].get('MergeOrder', FRAMEWORK['MenuItem.MergeOrder.default']),
                                            items=[item(c) for c in d.ranges.get(m, [])]) for m in d.ranges['MainMenu']]))
    cmds = commands(s)
    phases, items = merge_items(s, d)
    for x in items:
        x.pop('_xml', None)
    bound = {n: (c['handler'], 'MainWindow') for c in cmds for n in c['instances']}
    for x in items:
        if 'toolbar' in x:
            g = s.one('menu:' + x['id'], r'SetToolBarButtonHandler\("\w+",\d+,new CommandHandlerNoArg\(this\.(\w+)\)\)').group(1)
            bound[d.ranges[x['toolbar']['bar']][x['toolbar']['index']]] = (g, x['id'])
    if v == 'toolbar':
        buttons = []
        for b in d.ranges['toolBar1']:
            p = d.props[b]; h = bound.get(b, (None, None))
            buttons.append(dict(name=b, style=p.get('Style', FRAMEWORK['ToolBarButton.Style.default']), text=p.get('Text'),
                                tooltip=p.get('ToolTipText'), imageIndex=p.get('ImageIndex'), dropDown=p.get('DropDownMenu'),
                                handler=h[0], boundBy=h[1]))
        return dict(source=dict(buttons=buttons))
    if v == 'viewToolbar':
        return dict(source=dict(buttons=[dict(name=b, style=d.props[b].get('Style'), tooltip=d.props[b].get('ToolTipText'),
                                              imageIndex=d.props[b].get('ImageIndex'), mode=d.props[b].get('Tag'),
                                              pushedInitially=d.props[b].get('Pushed', FRAMEWORK['ToolBarButton.Pushed.default']))
                                         for b in d.ranges['toolBar2']]))
    if v == 'clockMenu':
        r = clock_rules(s)
        return dict(source=dict(items=[dict(name=n, text=d.text(n), mnemonic=mnemonic(d.text(n)), intervalMs=r['speeds'][n][0],
                                            starts=r['speeds'][n][1]) for n in d.ranges['clockMenu']]))
    if v == 'shortcuts':
        return dict(source=dict(shortcuts=[dict(keys=p['Shortcut'], item=n, text=p.get('Text'))
                                           for n, p in d.props.items() if 'Shortcut' in p]))
    if v == 'equivalence':
        menu_items = {n for m in d.ranges['MainMenu'] for n in d.ranges.get(m, [])}
        top_text = {m.removeprefix('menuItem_'): d.text(m) for m in d.ranges['MainMenu']}
        diagram = s.one('sound.menu', r'void showTrainControllerDialog\(\) \{.*?getContribution\("(\{[^}]+\})"\);.*?dc\.(show)\(\);')
        pairs = []
        for b in [*d.ranges['toolBar1'], *d.ranges['toolBar2']]:
            if d.props[b].get('Style') == 'Separator':
                continue
            cmd = next((c for c in cmds if b in c['instances']), None)
            same = [n for n in (cmd['instances'] if cmd else []) if n in menu_items]
            row = dict(toolbar=b, menu=None, sameCommand=None, note=None)
            if same:
                row.update(menu=[d.text(d.parent[same[0]]), d.text(same[0])], sameCommand=True)
            elif d.props[b].get('DropDownMenu'):
                row['note'] = d.props[b]['DropDownMenu'] + ' drop-down only'
            elif cmd and cmd['handler'] == 'showTrainControllerDialog':
                dock = next(x for x in items if x['kind'] == 'docking' and x['id'] == diagram.group(1))
                row.update(menu=[top_text[dock['menu']], dock['text']], sameCommand=False,
                           note=f"toolbar {diagram.group(2)}(); menu {dock['action']}()")
            elif bound.get(b, (None, 'MainWindow'))[1] != 'MainWindow':
                handler, path = bound[b]
                menu = next(x for x in items if x['id'] == path and x['kind'] == 'menu')
                body = s.text('menu:' + path)
                require(re.search(r'void %s\(\s*object sender, EventArgs args \) \{\s*%s\(\);' % (menu['action'], handler), body), 'Generic menu drift')
                target = re.search(r'public void %s\(\)\s*\{\s*([\w.]+)\(\);' % handler, body).group(1)
                row.update(menu=[top_text[menu['menu']], menu['text']], sameCommand=False, note='both call ' + target)
            pairs.append(row)
        return dict(source=dict(pairs=pairs))
    if v == 'contributions':
        return dict(source=dict(phases=phases, items=items))
    full = merge_items(s, d)[1]
    if v == 'railOrders':
        return dict(source=dict(admissible=[list(o) for o in sorted({tuple(o) for o in outcomes(d, full, 'rail')})]))
    m = Designer(s, 'map.menu')
    require(m.ranges['mainMenu'] == ['menuItem1'] and m.props['menuItem1'].get('MergeType') == 'MergeItems', 'Map menu merge drift')
    map_items = [m.text(c) for c in m.ranges['menuItem1']]
    if v == 'mapMenu':
        p = m.props['menuItem1']
        require(p['MergeOrder'] == d.props['menuItem_view']['MergeOrder'] and p['Text'] == d.text('menuItem_view'), 'Map menu target drift')
        return dict(source=dict(merge=dict(text=p['Text'], mergeOrder=p['MergeOrder'], mergeType=p['MergeType']),
                                items=[dict(name=c, text=m.text(c), mnemonic=mnemonic(m.text(c)), shortcut=None) for c in m.ranges['menuItem1']]))
    if v in ('viewOrder', 'constructionOrder', 'roadOrder'):
        key = dict(viewOrder='view', constructionOrder='construction', roadOrder='road')[v]
        g = groups_of(outcomes(d, full, key))
        if key == 'view':
            g.append(dict(order='map-window', items=map_items))
        return dict(source=dict(groups=g))
    if v == 'mnemonics':
        lists = {'(main)': [d.text(x) for x in d.ranges['MainMenu']], 'clockMenu': [d.text(x) for x in d.ranges['clockMenu']]}
        for x in d.ranges['MainMenu']:
            key = x.removeprefix('menuItem_')
            lists[d.text(x)] = outcomes(d, full, key)[0] + (map_items if key == 'view' else [])
            for c in d.ranges.get(x, []):
                if c in d.ranges:
                    lists[d.text(c)] = [d.text(y) for y in d.ranges[c]]
        collisions, unusual = [], []
        for menu in sorted(lists):
            by = defaultdict(list)
            for t in lists[menu]:
                if mnemonic(t):
                    by[mnemonic(t)].append(t)
            collisions += [dict(menu=menu, key=k, items=v) for k, v in sorted(by.items()) if len(v) > 1]
        for n, p in d.props.items():
            mn = mnemonic(p.get('Text'))
            if mn and not mn.isalnum():
                unusual.append(dict(item=n, text=p['Text'], mnemonic=mn))
        return dict(source=dict(collisions=collisions, unusual=unusual))
    if v == 'statusBar':
        require(FRAMEWORK['StatusBar.ShowPanels.hidesText'], 'Status text visibility basis')
        writers = []
        for cls, body in re.findall(r'private class (\w+) \{(.*?)\n\t\t\}\n', s.text('dynamic') + '\n\t\t}\n', re.S):
            writers += [f'{cls}.{m}' for m in re.findall(r'void (\w+)\( object sender, EventArgs e \) \{\s*MainWindow\.mainWindow\.statusBar\.Text =', body)]
        return dict(source=dict(showPanels=d.props['statusBar']['ShowPanels'], panels=[
            dict(name=n, autoSize=d.props[n].get('AutoSize'), text=d.text(n), tooltip=d.props[n].get('ToolTipText'))
            for n in d.ranges['statusBar']], hiddenTextWriters=writers))
    raise ValueError('Unknown menu view: ' + v)


EVALUATORS = dict(clockMenu=clock_menu, fastMode=fast_mode, statusClock=status_clock, appearanceState=appearance_state,
                  appearanceSwitch=appearance_switch, options=options, messages=messages, repeatableEffects=repeatable_effects,
                  effectTriggers=effect_triggers, heightCut=height_cut, pan=pan, menus=menus)


# --- Validation -----------------------------------------------------------------------------------
def matrix(doc):
    return {k: v for k, v in doc.items() if k not in ('sha256', 'groups')} | {
        'groups': {k: {a: b for a, b in g.items() if a != 'cases'} | {
            'cases': [{a: b for a, b in c.items() if a != 'expected'} for c in g['cases']]} for k, g in doc['groups'].items()}}


def equal(a, b):
    if type(a) is not type(b): return False
    if isinstance(a, dict): return a.keys() == b.keys() and all(equal(a[k], b[k]) for k in a)
    if isinstance(a, list): return len(a) == len(b) and all(equal(x, y) for x, y in zip(a, b))
    return a == b


def decode(raw, encoding):
    return raw.decode(encoding)


def tree_claims(source_root, rev, ledger):
    hits = {k: set() for k in TREE_CLAIMS}
    for path in ledger:
        if not path.endswith('.cs') or not path.startswith(('core/', 'plugins/')):
            continue
        raw = git(source_root, 'show', f'{rev}:trunk/{path}')
        for enc in ('utf-8-sig', 'cp932', 'latin-1'):
            try:
                text = raw.decode(enc); break
            except UnicodeDecodeError:
                pass
        code = strip_comments(text)
        for key, (pattern, _) in TREE_CLAIMS.items():
            if re.search(pattern, code):
                hits[key].add(path)
    out = {}
    for key, (_, expected) in TREE_CLAIMS.items():
        found = sorted(hits[key])
        if key == 'pictureReset':
            found = sorted(p for p in found if p != 'core/framework/graphics/PictureManager.cs')
        if expected is None:
            found = sorted(set(found) & set(MAP_VIEW_FILES)); expected = []
        out[key] = found
        require(found == sorted(expected), f'Whole-tree claim drift: {key}: {found}')
    return out


def step_actions(review, files, steps):
    return [a for a in review['actions'] if a['disposition'] in ('p9-residue', 'p9-closure', 'adaptation')
            and a.get('step') in steps and a['id'].split(':', 3)[2] in files]


def validate(doc, source_root=None):
    original = deepcopy(doc); review = read('workflow-review.json'); baseline = read('exav-baseline.json')
    require(doc['slice'] == 'P9-02' and doc['status'] == 'independent-source-fixtures' and
            doc['runtimeStatus'] == 'workflow-runtime-unchanged', 'Overclaimed fixture scope')
    require(doc['authority'] == {k: baseline[k] for k in doc['authority']} and doc['authority'] == review['authority'], 'Authority drift')
    require(doc['sha256'] == digest({k: v for k, v in doc.items() if k != 'sha256'}), 'Fixture digest drift')
    require(digest(matrix(doc)) == MATRIX_SHA256, 'Reviewed input/mapping matrix drift')
    require(set(doc['inputs']) == set(INPUTS), 'Input set drift')
    for name, sha in doc['inputs'].items():
        require(hashlib.sha256(input_bytes(name)).hexdigest() == sha, 'Prerequisite hash drift: ' + name)
    require(doc['framework'] == [dict(key=k, value=v) for k, v in FRAMEWORK.items()], 'Framework basis drift')
    ledger = {r['baselinePath'].removeprefix('trunk/'): r for r in read('exav-ledger.json')['fileInventory']}
    sources = {r['path']: r for r in doc['sources']}
    for path, r in sources.items():
        require(path in ledger and (r['sha256'], r['gitBlob']) == (ledger[path]['sha256'], ledger[path]['gitBlob']) and
                r['encoding'] in ('utf-8-sig', 'cp932'), 'Source binding drift: ' + path)
    ids = [e['id'] for e in doc['sourceExcerpts']]
    require(len(ids) == len(set(ids)) and all(e['path'] in sources and e['lines'] for e in doc['sourceExcerpts']), 'Excerpt binding drift')
    require({e['path'] for e in doc['sourceExcerpts']} == set(sources), 'Unused pinned source')
    contributions = {r['path'].removeprefix('trunk/') for r in read('exav-action-review.json')['contributions']}
    for path, plugin in doc['menuContributors'].items():
        require(path in sources and f'plugins/{plugin}/plugin.xml' in contributions, 'Contributor drift: ' + path)
    if source_root:
        rev = doc['authority']['revision']
        for path, r in sources.items():
            raw = git(source_root, 'show', f'{rev}:trunk/{path}')
            require(hashlib.sha256(raw).hexdigest() == r['sha256'], 'Pinned source drift: ' + path)
            lines = decode(raw, r['encoding']).splitlines()
            for e in doc['sourceExcerpts']:
                if e['path'] == path:
                    require(lines[e['start'] - 1:e['start'] - 1 + len(e['lines'])] == e['lines'], 'Pinned excerpt drift: ' + e['id'])
        require(tree_claims(source_root, rev, ledger) == doc['wholeTreeClaims'], 'Whole-tree claim record drift')
    else:
        require(doc['wholeTreeClaims'] == {k: sorted(v[1]) if v[1] is not None else [] for k, v in TREE_CLAIMS.items()},
                'Whole-tree claim record drift')
    require(list(doc['groups']) == list(EVALUATORS), 'Fixture family drift')
    decisions = {d['id'] for d in review['decisions']}
    known = {f['id'] for f in review['findings']} | {f['id'] for f in doc['findings']}
    questions = {q['id']: q for q in doc['ownerQuestions']}
    s = Src(doc); seen = {}; count = 0; used_decisions = set()
    for family, g in doc['groups'].items():
        require(g['consumerSteps'] and set(g['consumerSteps']) <= review['steps'].keys() and g['derivation'] and g['acceptance'] and
                set(g['excerpts']) <= set(ids), 'Unbound fixture family: ' + family)
        for c in g['cases']:
            require(c['id'] not in seen and c['classification'] in CLASSIFICATIONS, 'Duplicate/unclassified fixture: ' + c['id'])
            require(set(c.get('decisions', [])) <= decisions and set(c.get('findings', [])) <= known and
                    set(c.get('ownerQuestions', [])) <= questions.keys(), 'Unbound case reference: ' + c['id'])
            want = {'source'} if c['classification'] == 'source-result' else {'source', 'adapted'}
            require(set(c['expected']) == want, 'Classification/output shape drift: ' + c['id'])
            require(c['classification'] != 'plan-adaptation' or c.get('decisions'), 'Plan adaptation without decision: ' + c['id'])
            require(c['classification'] != 'source-and-correction' or any(f in {x['id'] for x in doc['findings']} for f in c.get('findings', [])),
                    'Correction without finding: ' + c['id'])
            seen[c['id']] = (family, c); count += 1; used_decisions |= set(c.get('decisions', []))
            result = EVALUATORS[family](c['input'], s)
            result = {k: result[k] for k in want}
            require(equal(result, c['expected']), f'Expectation mismatch: {family}/{c["id"]}\nactual={json.dumps(result, ensure_ascii=False)}'
                                                  f'\nexpected={json.dumps(c["expected"], ensure_ascii=False)}')
    for f in doc['findings']:
        require(f['id'] not in {x['id'] for x in review['findings']} and f['finding'] and f['disposition'] and f['steps'], 'Bad finding: ' + f['id'])
        require(set(f['fixtures']) == {k for k, (_, c) in seen.items() if f['id'] in c.get('findings', [])}, 'Nonreciprocal finding: ' + f['id'])
    for q in questions.values():
        answered = q['status'] == 'answered'
        require((answered or q['status'].startswith('open-')) and q['comparison'] and q['recommendation'] and q['options'] and
                set(q['findings']) <= known and answered == bool(q.get('answer') and q.get('answeredOn') and q.get('decision') in decisions),
                'Unbound owner question: ' + q['id'])
        require(set(q['fixtures']) == {k for k, (_, c) in seen.items() if q['id'] in c.get('ownerQuestions', [])}, 'Nonreciprocal question')
    own = set(review['steps']['P9-02']['decisions'])
    require(own <= used_decisions, 'P9-02 decision without a fixture: %s' % sorted(own - used_decisions))
    rows = {r['id']: r for r in review['rows']}
    for r in doc['rowCoverage']:
        require(r['row'] in rows and rows[r['row']]['disposition'] == 'p9-residue' and r['covers'] and r['residualOwner'] and
                set(r['fixtures']) <= seen.keys(), 'Row coverage drift: ' + r['row'])
    require(set(review['steps']['P9-02'].get('rows', [])) <= {r['row'] for r in doc['rowCoverage']}, 'P9-02 row without coverage')
    for c in doc['stepCoverage']:
        acts = step_actions(review, set(c['files']), {c['step']})
        require(set(c['files']) <= set(sources) and acts and len(acts) == c['actions'] and set(c['families']) <= doc['groups'].keys(),
                'Step coverage drift: ' + c['step'])
    controls = option_table(s)[1]
    for f, c in seen.values():
        if f == 'options':
            # A ConfigDialog control that P9-01 assigned to a step makes that step the owner.
            steps = {a['step'] for ctrl in controls.get(c['input']['field'], []) for a in review['actions']
                     if a['id'].split(':', 3)[2] == 'core/framework/ConfigDialog.cs' and f'control:this.{ctrl} = new ' in a['id']
                     and a.get('step')}
            require(c.get('owner') and (steps == {c['owner']} if steps else not c['owner'].startswith('P9-0') or
                                        c['input']['field'] not in controls), f'Option owner drift: {c["id"]} {steps}')
    require(doc == original, 'Evaluator mutated input')
    return dict(cases=count, families=len(doc['groups']), sources=len(sources), excerpts=len(ids),
                excerptLines=sum(len(e['lines']) for e in doc['sourceExcerpts']), findings=len(doc['findings']),
                ownerQuestions=len(questions), openOwnerQuestions=sum(q['status'].startswith('open-') for q in questions.values()),
                classifications={k: sum(c['classification'] == k for _, c in seen.values()) for k in sorted(CLASSIFICATIONS)},
                runtimeAcceptance=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true', help='Validate the literal fixtures (also the default)')
    parser.add_argument('--source-root', type=Path, help='Explicit archive Git repository')
    args = parser.parse_args()
    print('P9-02 workflow fixtures:', json.dumps(validate(json.loads(FIXTURES.read_text()), args.source_root), sort_keys=True))


if __name__ == '__main__':
    main()
