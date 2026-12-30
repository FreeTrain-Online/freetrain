# P8-19 stadium properties browser workflow — 6 December 2026

P8-19 adds the soccer stadium's property dialog. Picking a completed stadium with
**Inspect** opens its properties in the inspector, in the source dialog's order:

- the stadium and team names, with OK and Cancel;
- the recent results (date, opponent, score, attendance);
- the upcoming games (date, opponent);
- team management, with **Boost team PR** and **Reinforce the team** at 10,000,000 each;
- this season's record.

The panel also shows team strength and popularity, which the source keeps hidden.
Names are shared by every player. A name draft is fenced on the names it was edited
from, so game days never stale it; a peer's rename does. Reinforce and PR review the
server's stadium quote and charge only on Confirm. The 40 source strings and the 18
opponent names are localized in EN and JA. Delivered at bundled browser/portable scope.

The authority is stable ExAV `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`:
`plugins/org.kohsuke.freetrain.soccerStadium/src/{StadiumPropertyDialog,StadiumStructure,Game,OpponentTeam,ContributionImpl}.cs`,
under the [P8-01 contract](parity-economy-contract.md) (ECON-D029, D031, D034,
ECON-T005) and ECON-POLICY-001.

Protocol 17 gains one additive command, `renameStadium`. Save 14 is unchanged: `stadiumName` and
`teamName` were already saved (P8-03). No catalog, limit or content-identity change.

## Source and port

| Source | Browser / port |
| --- | --- |
| `StadiumStructure.onClick` → `StadiumPropertyDialog` (modal; the game waits) | **Inspect** a completed stadium: the inspector shows its name (or **Soccer stadium**/サッカースタジアム when unnamed, ECON-D029) and the properties panel (`StadiumProperties.svelte`). Shared time keeps running (ECON-D029). |
| スタジアム名(&N): / チーム名(&T): text boxes; `onOK` assigns both and closes; ｷｬﾝｾﾙ(&C) closes | Two fields with **OK** and **Cancel**. OK sends `renameStadium` with both names. Cancel discards the draft and shows the current names. The panel stays open. The inspector's unsaved-draft guard (as for station and platform names) asks to apply or discard when the selection changes or the panel closes. |
| `stadiumName`/`teamName` are any string, `null` until first set | `StadiumSeason.StadiumName`: trimmed as station and train names are. Empty is unnamed (`null`). More than 256 characters or a control character is refused (`invalidInput`), never cut ("existing name limits apply", ECON-D029). |
| 最近の対戦成績: `pastGames` (日付, 対戦相手, スコア, 観客動員数); `Game.createListItem` writes `date.month+"/"+date.day` | The record list, earliest first, from `past`: `M/D`, the opponent, `home-away` (the source string `s1-s2` for a win or draw, `s2-s1` for a loss), and the attendance with locale grouping. A game leaves the list 28 days after it is played. |
| 今後の対戦予定: `futureGames` (日付, 対戦相手) | The unplayed games in scheduling order (`StadiumState.Future`, ECON-D034), with the same date form. |
| チーム運営: チームPR強化 (10,000,000) → `doPR`; チーム戦力補強 (10,000,000) → `reinforce`; each spends at once, "charge anyway" at 100 | Each button reviews the server's `stadium` quote (P8-05) and shows the cost and the level change, for example “Boost team PR for ¥10,000,000? Popularity 28 → 38.”. At 100 it says the cost is still charged. Only **Confirm** sends `investStadium` with the quoted cost; Cancel and Escape book nothing. |
| `labelwinlose`: 今シーズン対戦成績　 {W}勝 {L}敗 {D}分 (`Loses = maches − wins − draws`), set once when the dialog opens | One message with the three counts, live; the record resets each new year. |
| `_strength`, `_popularity` (0–100), not shown | **Team strength** and **Team popularity** as `n / 100`, live. The plan asks for them; unattended stadiums fall to 0 (P8-18), and only reinforce/PR raise them. |

## Authority (ECON-D029, D031)

`renameStadium` (`ownerId`, `expectedStadiumName`, `expectedTeamName`, `stadiumName`,
`teamName`) joins the command FIFO. Observers are refused before dispatch
(`notAuthorized`). Owners and Operators rename.

- **Fence.** The expected names are the confirmed names the draft was edited from
  (`null` when unnamed). Each game, its +1 h and +3 h audience phases, the decay and the
  investments advance the stadium owner's revision or change the stadium row, but never
  the names, so a draft held across them is accepted. A peer's rename since the draft
  is `staleRevision`, and so is a stadium that was removed.
- **Effect.** The rename is free and draws nothing. It adds no journal entry, spends
  no cash and takes no `stadium` draw. It replaces the names in one economy successor
  (operation `stadiumRename`) and advances the world revision. The stadium owner entity
  is untouched, so a removal review held across a rename stays valid. Names equal to
  the confirmed ones change nothing.
- **Investment.** Unchanged from P8-05. The quote's fingerprint is its cost, so a
  review survives game callbacks; it lapses with the 12-hour quote validity, a removed
  stadium, a lost connection or a read-only role.

Peers receive the stadium row through the existing keyed `economy.stadiums` patch.

## Text (ECON-T010)

[`stadium-en.json`](localization/stadium-en.json) binds
the 40 presentation strings of P8-01's economy localization review to their
presentation. [`scripts/check-stadium-localization.py`](https://github.com/FreeTrain-Online/freetrain/blob/3aebe6b77d3418af032b4f1118f623030264ab49/scripts/check-stadium-localization.py)
checks the binding and, with `--source-root`, each literal on its pinned source line.

- **Dialog and tool (22).** Each entry names its app key. Japanese is the source text with only
  the mnemonics, trailing colons and half-width katakana normalized (ｷｬﾝｾﾙ → キャンセル).
  English is reviewed. The historical donors for PR and reinforce (“Increase PR
  spending (100,000)”) are rejected because they state the wrong amount. The four
  `labelwinlose` literals compose one message. The tool name and description
  (`ContributionImpl`) were presented by P8-17; the dialog title is the same string.
- **Opponents (18).** Japanese shows the source names. English follows the owner
  decision **ECON-T010** (6 December): fictional parodies that consistently use the
  real city or region (Sendai Stargazers, Shonan Bellevue, Whistle Kobe, Metropolitan FC
  for Tokyo, ...).
  - Nine are consolidated from the historical English release (original FreeTrain
    `1f755ca` `OpponentTeam.cs`): Osaka Gophers, Yokohama Sailors, Sunflash Hiroshima,
    Iwata Jewels, Kawasaki Front, Kashima Juniors, Urawa Mets, Nagoya Dolphins and
    Shimizu Spurs. They are matched by the
    club they parody; the P8-01 donors paired lines by position.
  - The other nine are new owner-chosen parodies.
  - Each entry records its `englishOrigin`. The checker reads every consolidated name
    back from that release's active (not commented-out) line in this repository's
    history.
  - The Japanese names parody real J. League clubs and are listed for POST-BRANDS-01.

Port-authored strings (strength, popularity, statuses, review and stale messages, the
draft guard) are EN/JA app strings with no source counterpart.

## Verification

```sh
dotnet test tests/FreeTrain.Online.Tests --filter "FullyQualifiedName~StadiumPropertiesTests"
cd web && deno task check && deno task test
deno task build && deno task test:browser:run stadium-properties.spec.ts
python3 scripts/check-stadium-localization.py --check [--source-root <archive>]
python3 -m unittest scripts/tests/test_stadium_localization.py
```

`StadiumPropertiesTests` (5) run production code on the P8-17 world, with a real
stadium built through the tool's command path and completed naturally:

- **Names.** Trimmed (including U+3000). Empty or whitespace is unnamed. 256
  characters are admitted; 257 and control characters are refused. A rename changes
  nothing but the names.
- **Investment at the cap.** Reinforce and PR at 100 still spend 10,000,000 under
  SoccerTeam.
- **Session authority.** The world stands one minute before the first game.
  - An Observer is refused and nothing changes.
  - A draft edited from the unnamed stadium is held across the game and both audience
    phases (owner revision +3), then accepted. It is trimmed, adds no journal entry,
    cash or draw, and advances the world revision only; the owner entity is unchanged.
  - A second draft on the old names is `staleRevision`. The same names change nothing.
    Over-long names and control characters are `invalidInput`. Japanese names are
    accepted, and an emptied team name is unnamed again. An unknown owner is
    `staleRevision`.
  - The live delta carries the stadium row. The save reopens byte-identically and
    continues 60 minutes identically.
- **Removal.** A rename held across the stadium's removal is `staleRevision`.
- **Browser fixture.** The stadium run through two games, stopped one minute before
  the third and unnamed, plus the snapshot after that minute. Both equal fresh
  production output; `FREETRAIN_STADIUM_PROPERTIES_OUTPUT` writes them.

Web `tests/stadium-properties.test.ts` (4) covers:

- the 18 opponents (Japanese source order, the ECON-T010 English names, range errors);
- the fixture's rows: `3/12 サソルッチェ狭島 1-0 24677` and the following ones, the
  unplayed fixtures in id order, and the record 2/0/1 in both locales;
- the loss score order and the level cap;
- the name rules and the command's fence (game phases leave the basis unchanged);
- every overlay entry against both locale files.

`contracts.test.mjs` validates `renameStadium` against the schema.

Chromium `stadium-properties.spec.ts` (selected spec; owner direction: no full run)
covers EN desktop Owner, JA narrow touch Operator and EN Observer:

- **Inspect.** Inspect picks the stadium sprite. The panel shows the unnamed stadium as
  Soccer stadium/サッカースタジアム, the two results, the four fixtures, 26/28 and the
  record in both locales.
- **Observer.** The fields are read-only, the buttons disabled and a raw
  `renameStadium` is `notAuthorized`.
- **Across the game.** The Owner drafts both names and reviews PR. One Step plays the
  third game, which equals the production snapshot. The owner revision advances, a
  third result (`3/26 Iwata Jewels 4-4 24,098`) and the record `2 won, 0 lost,
  1 drawn` appear, and both peers' drafts and the PR review are kept.
- **Owner commits.** Confirm books ¥10,000,000 (popularity 28 → 38). OK applies
  `Riverside Park`/`Riverside FC` (trimmed); the inspector name changes on both peers.
- **Stale peer draft.** The Operator's draft from the unnamed stadium shows the stale
  message with OK disabled. Cancel shows the current names. The Operator renames the
  team to リバーサイドFC and the Owner's clean panel follows. A raw rename on the
  superseded names is `staleRevision`.
- **Operator reinforces.** The review reads `¥10,000,000でチーム戦力を補強しますか？
  戦力 26 → 36`; after Confirm, strength is 36 on both peers.
- **Reopen.** Save reopen is exact and keeps the names.

## Handoff

- **P8-20.** The stadium serves its stations through the special listener: `Base`
  divided by its stations, with the post-match `Base` window between +1 h and +3 h.
  Names do not affect service. The properties panel shows the attendance that drives
  `Entering` and `Base`.
  *Delivered 6 December:* [stadium passenger service](parity-economy-stadium-service.md).
- **POST-BRANDS-01.** The 18 opponent names parody J. League clubs in Japanese
  (湘北ベルマーレ, ヴィッセル榊戸 and 鹿鳥アントラーズ keep the clubs' exact katakana).
  The ECON-T010 English names avoid the club names. Classify the Japanese with the other
  parodies after parity.
