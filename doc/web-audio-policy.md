# Web audio scope and BGM project

**Current bundled recordings — 18 December 2026:** after listening comparisons, the owner
selected FluidR3 GM for 開拓 (`map.mid`) and MuseScore General for 都市 (`TOSHI.mid`).
新興住宅地 (`S_JUTAKU.mid`) keeps its OPNA recording. The two selected SoundFont
recordings are canonical beside their MIDI files in
`plugins/org.kohsuke.freetrain.music/`.
`plugin.xml` selects each recording and names its metadata file. The plugin's
`recordings.json` records the loop frames and provenance for all three
recordings, including the retained OPNA track. The
[SoundFont notices](notices/SoundFonts) and [libOPNMIDI notice](notices/libOPNMIDI/NOTICE.txt)
provide the credits and licenses shown in the web client's License dialog.
`scripts/render-bgm.py --check` checks the manifest, recordings and provenance.
All three original MIDI compositions and contribution identities are retained.

**Owner decision — 15 December 2026 (OWNER-BGM-2026-12-15), delivered the same day:** the 27 October deferral below is reversed.
BGM returns to scope as pre-rendered recordings of the three bundled ExAV MIDI
compositions, played through Web Audio. Runtime MIDI synthesis stays removed.
The recordings emulate the NEC PC-98's YM2608 (OPNA) FM sound chip, as on the
PC-9801-86 board. See [Rendered OPNA BGM](#rendered-opna-bgm--15-december-2026)
for the plan and prototype.

**Owner decision — 27 October 2026 (reversed 15 December 2026):** remove WebAudio TinySynth and defer
background music (BGM) to a future improvement project. The browser MIDI
experiment demonstrated feasibility, but listening exposed pops and crackles.
Its automated playback/timing checks did not establish acceptable sound quality.

BGM playback, track selection, Silence/Stop controls and MIDI synthesis are no
longer P2/P9 deliverables or P0–P11 parity exit requirements. The web app ships
without a BGM player or synthesizer. Existing station-event sound and all six
bundled departure-bell previews remain supported, with browser gesture gating,
local playback state and no simulation/save authority. Bell previews still do
not implement station configuration or departure simulation.

Keep the existing MIDI compositions, contribution identities, translations,
source hashes, credits and notices as research/source material. Their presence
in prepared catalogs does not imply playback support. The pinned source reviews
continue to describe historical behavior; this owner decision supersedes their
BGM implementation requirements. A4 integration and external user-file music
retain their existing exclusion.

**P9-09 — 8 December 2026:** the three bundled ExAV effects (`construction.wav`,
`train.wav`, `vehiclePurchase.wav`) now play at their source triggers through Web Audio.
One local Sound effects switch, on by default, gates them, the departure bells and the
station sound; output starts at the first click or key press, hidden tabs are silent, and
nothing is replayed ([sound effects](parity/parity-workflow-sound.md)). BGM was still deferred then.
Since 15 December 2026 the switch and an effects volume sit in the Music & sound panel.

## Rendered OPNA BGM — 15 December 2026

**Historical all-OPNA render:** this section records the original delivery.
Since 18 December, its OPNA output is retained only for 新興住宅地. 開拓 and 都市
use the SoundFont recordings described above.

**ExAV behavior.** `BGMManager` offers a silence entry and one menu entry per
`bgm` contribution. Choosing a track stops the current one and plays the new one.
`DirectAudio.cpp`'s `BGM` player loops by default: on `EC_COMPLETE` it rewinds to
the start of the whole file. The files have no internal loop points. The bundled
set is `org.kohsuke.freetrain.music`:

| Contribution | File | Composer | Loop period |
| --- | --- | --- | --- |
| 開拓 `{4DFF42D2-…}` | `map.mid` | 後援者Ａさん | 24.000 s (12 bars at 120 BPM) |
| 新興住宅地 `{32A3B9EB-…}` | `S_JUTAKU.mid` | 915さん | 116.667 s (end marker, tick 10080) |
| 都市 `{4435A2E7-…}` | `TOSHI.mid` | 915さん | 117.708 s (end marker, tick 13560) |

All three are General MIDI files (GM System On). They peak at 13 simultaneous
notes, including drums.

**Loop decisions.** Each recording is exactly one loop period.

- 開拓's End-of-Track marker falls 16 ticks (17 ms) before its 12th bar line, so its
  loop is squared to the bar (adaptation).
- 都市 keeps the roughly 3 s of silence after its final hit, because ExAV's sequencer
  played to the End-of-Track marker. libOPNMIDI's own loop would stop at the last note.
- Release tails past the period are added back onto the loop start. That matches what a
  whole-file rewind loop sounds like from its second pass on.

**Synthesis.** The renderer is
[libOPNMIDI](https://github.com/Wohlstand/libOPNMIDI), which emulates the YM2608
(OPNA). Rendering uses its bank `necopn_gm.wopn`, MIT, © 2026 Vitaliy Novichkov
and 馬頭猫. The bank recreates NEC's NECOPN.DRV General MIDI driver for Windows
95/98 on the PC-98.

- **Polyphony.** One OPNA has 6 FM voices, so rendering uses three emulated chips.
  The PC-98 timbre is kept, but the songs are not rearranged for a single chip.
- **Drums.** Drums use the bank's FM patches. libOPNMIDI never enables the YM2608
  rhythm unit, so the chip's internal rhythm ROM samples do not reach the recordings.
- **Emulator core.** The owner compared Neko Project II Kai, ymfm and Nuked OPNA-LLE
  by listening and chose **Nuked OPNA-LLE**, with **ymfm** as the fallback when a fast
  re-render is needed (owner decision, 15 December 2026). The rendered audio carries no
  code from the emulator or the library. The retained OPNA track's core, library
  version, bank hash, settings and output hash are recorded in
  [recordings.json](../plugins/org.kohsuke.freetrain.music/recordings.json).
  [The render script](../scripts/render-bgm.py) pins the library commit.

**Mastering and delivery.**

- Linear gain to −23 LUFS integrated, without compression or limiting. True peaks
  land between −8 and −5 dBTP.
- The repository master is FLAC, 24-bit, 48 kHz, holding exactly one period.
- Playback uses Ogg Opus at 96 kbit/s VBR, about 0.25 MB for 開拓 and 1.6–1.8 MB
  for each of the others.
- The Opus file adds wrap-around margins of 100 ms (4,800 frames): the loop's last
  frames before the start and its first frames after the end. Playback uses an
  `AudioBufferSourceNode` with `loopStart`/`loopEnd` around the period, so the
  codec's stream-edge effects are never heard. `<audio loop>` is not gapless and is
  not used.
- In Chromium, `decodeAudioData` returned exactly period + 2 × margin frames for
  every prototype file, with zero alignment lag against the FLAC master.

**What is committed.** The source MIDI files stay in the bundled content. The three
Ogg Opus recordings are committed once, beside their MIDI files in the music plugin.
The plugin compiler validates the manifest's Opus files against their declared
metadata and publishes the recordings and loop frames through the pack catalog.
The browser verifies each recording's hash before decoding it. Lossless masters
and synthesizer libraries are not committed.

**Check and re-render.** `python3 scripts/render-bgm.py --check` uses the standard
library only. It detects drift in the manifest, original MIDI files, selected
recordings and provenance. The former command that re-rendered all three
bundled tracks through OPNA is disabled so it cannot overwrite the selected
SoundFont recordings. The libOPNMIDI render path remains available for
AdditionalPluginSet below.

### AdditionalPluginSet recordings

The AdditionalPluginSet manifest currently selects the SoundFont recordings
and their `recordings.json` metadata. The OPNA renderer integrates the tempo map of each of haru's two MIDI files
through its last End-of-Track. Both use 480 ticks per quarter. The loop periods
are 9,518,745 frames for VALLEY TRAIN and 10,166,754 frames for 摩天楼 at 48 kHz.
The Opus files use the same 4,800-frame margins as the bundled tracks.

```sh
python3 scripts/render-bgm.py --render --libopnmidi /path/to/libOPNMIDI \
  --additional-plugin-set /path/to/AdditionalPluginSet \
  --output-dir /path/to/staging
```

The command writes two Opus files and `opna-recordings.json` in the external
output directory. To use these renders, place all three in
`plugins/jp.ne.seikyou.Go-Ro.BGM/` in AdditionalPluginSet and point the
`<href>` entries at the Opus paths recorded in `opna-recordings.json`, with
`metadata="opna-recordings.json"`. Rebuild any already prepared pack after
editing its source manifest or recordings. Music & sound plays tracks from
the enabled catalog through the same player as bundled music.

**Player (BGM-04).** Game → Settings → **Music & sound** (音楽・効果音) is the first
Settings item. It carries ExAV's 音楽 and 効果音 items together (owner direction
15 December 2026), and opens one panel with a Music section and a Sound effects section:

- **Choices.** Music offers None (なし), Ambient (アンビエント) and Choose track (曲を選ぶ).
  Choose track loops the track selected in a drop-down, and shows its composer below
  it. Choosing from the drop-down also selects Choose track. A choice applies at once
  and replaces the current track. None stops it.
- **Ambient.** A port addition in the manner of SimCity 2000. A random piece loops
  for a randomly chosen 2, 3 or 4 minutes, then finishes the current loop period;
  its last two seconds fade out. The next piece is never the same one twice in a row.
  It starts after at least 30 s of silence, or later if needed to reach a randomly
  chosen 150–210 s from the previous start. The silence counts only while the music
  could be heard (tab visible, game view live). ExAV had no such mode.
- **Volume.** A volume slider (default 70 %, squared to gain) balances the music
  against the effects. ExAV had no volume control.
- **Local storage.** The mode, the drop-down's track and the volume are kept in this
  browser only (`freetrain-online.music.v1`). A record from before Ambient (a track,
  or null for None) reads as Choose track or None. A refused write shows the usual
  preference alert.
- **Start and pause.** A remembered track starts at the first click or key press.
  Music pauses while the tab is hidden or the game is interrupted (disconnected,
  leaving), and resumes where it stopped. A pause fades out before it suspends.
- **No silent audio streams.** (27 December 2026.) A running audio context holds the
  output device even in silence, and background Safari sessions then made other
  applications' audio crackle on macOS. The music context therefore runs only while a
  piece loads or plays. The effects context is suspended when the tab is hidden, when
  effects are stopped or switched off, and after five seconds without an effect; the
  next effect wakes it.
- **Connection screen.** (Owner direction 24 December 2026.) Before a game is entered,
  the connection screen loops 開拓 (Pioneers) from the first click or key press, unless
  this browser's stored music choice is None. Entering the game changes to the player's
  own choice. The screen's Options group has separate Sound effects and Music switches,
  stored as the in-game choices. Music off stores None. Music on returns to the latest
  other choice, Ambient or the chosen track, which the record keeps as `resume` while
  music is off. Without one it is Ambient.
- **Independence.** Music is separate from the Sound effects switch, as BGM and 効果音
  are in ExAV. The Sound effects section holds that switch, an effects volume (default
  100 %, the same squared curve) for the effects and departure bells, and the
  departure bell preview. Since 25 December 2026 the preview belongs to the world's
  [default departure bell](parity/parity-departure-bells.md#the-worlds-default-bell), which
  only the Owner sets.
- **Failures.** A failed fetch, hash check or decode shows a status message with
  Try again.

**Adaptations.**

- **Local choice.** ExAV writes `currentBGM` into each world save. The port keeps the
  choice per player and browser, so one player's music never changes another's in a
  shared world.
- **Default.** A browser with no stored choice starts with Ambient music and sound
  effects on (owner direction 24 December 2026). A new ExAV world started silent, and
  so did the port until then. It stored that default None on the first visit, so such a
  browser still counts as music off.
- **User files.** ファイルから選択 (user files) stays excluded.

**Acceptance — 15 December 2026.** The owner listened in Chrome, Firefox and Safari.
Sound effects and BGM played together, and the BGM looped without interruption. This
completes BGM-05. Automated witnesses: `web/tests/bgm.test.ts` and
`web/tests/browser/music.spec.ts`.

**Delivery record.** [bgm-delivery.json](parity/bgm-delivery.json) records the delivery.
`scripts/reconcile-bgm-delivery.py --check` rebuilds it and also runs
`scripts/render-bgm.py --check`. It binds each `bgm` contribution to its source MIDI
file, its recording, its loop region, the adaptations BGM-A01–A05, the witnesses and
this acceptance. `doc/parity/registered-contributions.json` now closes the three
contributions as runtime, under owner OWNER-BGM-2026-12-15. The BGM record explicitly
supersedes the P6 station record's `deferred-P2-audio` class for exactly these three
contributions. The P6 record and the acceptance evidence that pins it are unchanged.

## Future improvement project (27 October 2026 guidance, still applicable)

There is no requirement to use MIDI files or runtime MIDI synthesis for music.
Consider digital audio through the same browser playback facilities as sound
effects. The existing MIDI music may be rendered, rearranged or reimagined into
waveform recordings. A direct MIDI rendition or exact synthesizer timbre is not
a fidelity requirement for that project.

The bundled WAV bells and effects stay as WAV (owner decision, 26 December 2026): there are nine
small files, so converting them to FLAC and Opus would save very little.

Choose the music assets and playback format in that project. Recheck browser and
OS support, licensing and delivery cost when choosing formats; preserve the
composition's attribution and document any new arrangement, performance,
rendering tools/sound-bank rights and derivative notices.

Before shipping, review listening quality for pops/crackles, clipping, gain,
transients, intentional silence and loop transitions. Validate gesture start,
stop/mute/volume, loading/cancellation/failure recovery, hidden-page/session
behavior, concurrent sound effects and supported browsers/devices. Keep music
local to each player and independent of simulation time and saves. Define any
new arrangements and loop behavior explicitly instead of treating old MIDI event
or timing details as mandatory runtime semantics.

The [P2 acceptance record](parity/parity-p2-acceptance.md) retains the historical
experiment and its evidence. This decision neither closes the overall P2 gate
nor changes the existing native/device, rendering, optional-suite or POST-ASSETS
handoffs.

## Removal verification — 27 October 2026

`deno task --cwd web test` passes all 99 client cases. The production build,
generated-contract/content checks, localization checks and Svelte diagnostics
pass with zero errors or warnings. Two focused canonical Chromium cases verify
all six bell decodes/playback, gesture gating, English/Japanese controls, no
MIDI/synth requests, hash rejection/retry, cancellation on panel close and
preserved canvas/world state. These checks do not claim native audio fidelity
or close any existing browser/device handoff.

Focused browser command (from `web/`, using isolated local test ports):

```sh
FREETRAIN_ONLINE_TEST_SERVER_PORT=5480 FREETRAIN_ONLINE_TEST_WEB_PORT=4573 \
  node node_modules/@playwright/test/cli.js test --project canonical \
  --grep 'bundled bells|bell hash'
```
