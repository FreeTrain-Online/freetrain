# Development guide

How to build, run, check and change FreeTrain Online. To only run the game, see
[Getting started](../getting-started.md).

- [Toolchain](#toolchain)
- [Run it while you work](#run-it-while-you-work)
- [Checks](#checks)
- [Bundled content](#bundled-content)
- [Change the protocol or a save field](#change-the-protocol-or-a-save-field)
- [Change frontend dependencies](#change-frontend-dependencies)
- [Developer scenarios](#developer-scenarios)

Related guides: [browser tests](../../web/tests/browser/README.md),
[map rendering](web-map-rendering.md), [deployment](deployment.md),
[multiplayer operation](multiplayer-operation.md), [plugins](../plugin-authoring.md),
[localization](../localization.md) and [the wire protocol](../../protocol/README.md).

## Toolchain

| Tool | Version | Set in |
| --- | --- | --- |
| [.NET SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) | 10.0, at least 10.0.116 | `global.json` |
| [Deno](https://docs.deno.com/runtime/getting_started/installation/) | 2.9, at least 2.9.8 | `.deno-version` |
| Python | 3, standard library only | Needed by `check-all.sh` and the tools, not by the game |

The solution is `FreeTrain.Online.slnx`. `global.json` accepts any installed 10.0 SDK at or
above its minimum, but no prerelease and no other major version. NuGet and Deno packages are
locked, and the checks fail if a lock file is out of date.

### C# 12 on .NET 10

The source uses **C# 12**, set once in `eng/Build.props` as `<LangVersion>12.0</LangVersion>`.
Don't override it in a project, and don't use `latest` or `preview`. The build rejects newer
syntax.

- **Why not newer:** a low language version keeps a future Mono port possible.
- **Why not older:** C# 11 lacks collection expressions and primary constructors, which the
  code uses throughout.
- **What it does not promise:** the server still needs ASP.NET Core and .NET 10 library calls,
  such as `Convert.ToHexStringLower`. The language version alone does not make it run on
  Mono or build with an older SDK.

The runtime is `net10.0`, which is supported until 14 November 2028. Keep simulation rules
independent of HTTP hosting, and keep unavoidable platform helpers in one place.

## Run it while you work

In separate terminals:

```sh
FreeTrainOnline__DevScenarios__Enabled=true dotnet run --project src/FreeTrain.Online.Server
```

```sh
deno task --cwd web dev
```

Open the address Vite prints. The server listens on `http://127.0.0.1:5080`, and Vite forwards
`/api` requests and WebSockets to it. Set `FREETRAIN_ONLINE_API_TARGET` to use another server.
`GET /health` reports whether the server is healthy.

Debug builds are noticeably slower on large maps with many trains. Add `-c Release` to judge
speed.

**Coordinate fields.** Under the Vite dev server, the construction dialogs also show typed X/Y
fields, Pick start/end buttons and a Preview or Check button. Players do not see these. To show
them in a production build, as the browser tests do, run this in the browser console and reload:

```js
localStorage.setItem('freetrain-online.dev.v1', '{"coordinateFields":true}')
```

If .NET cannot write to your home directory, for example in a sandbox, set `DOTNET_CLI_HOME`
to a writable directory. The tests and servers also need permission to open local sockets.

## Checks

```sh
./scripts/check-all.sh
```

This checks the bundled content, builds the solution in Release, runs the script, .NET and web
tests, and builds the web client and manual. It does not run a browser. For that, see
[Running the browser tests](../../web/tests/browser/README.md#running-the-tests).

The web unit tests run in parallel. To limit them to four at a time:

```sh
DENO_JOBS=4 deno task --cwd web test
```

A few checks compare the game with a stored hash or list. Each can be updated by hand:

| Check | What it prevents | When you change it on purpose |
| --- | --- | --- |
| [Pack check](deployment.md#pack-check) | A production server starting with damaged or unexpected plugin packs | `deploy.sh` sets it for each release |
| [`published-ids.txt`](../../tests/fixtures/published-ids.txt) | Removing or renaming a plugin ID that saved games use | Edit the list as its header explains |
| [`state-digests.txt`](../../tests/fixtures/state-digests.txt) | The simulation giving a different result by accident | Rerun the tests in update mode as its header explains |

The records in `doc/parity` are [frozen](../parity/README.md#frozen-records). Nothing checks
them. [How the port was made](../parity/port-history.md) is the diary of that work.

## Bundled content

```sh
deno task --cwd web import:content
deno task --cwd web check:content
```

These run the plugin tool (`FreeTrain.Online.Plugins.Cli`) on `plugins/` and the
[core content](../../content/README.md). They check the manifests and compile the catalog, the
day and night images and the notices into `.cache/prepared-content/`. `deno task build` runs
both.

Open `/content-gallery.html` on the dev server to look at every recipe and variant. See
[Writing plugins](../plugin-authoring.md) for the format and the other tools.

## Change the protocol or a save field

1. Edit `protocol/schema.json`.
2. Run `deno task --cwd web generate:contracts`.
3. Update the C# records and the shared fixtures to match.
4. Commit the generated TypeScript with the schema.

Protocol, content and save versions are independent: raise only the one that changed. The
[protocol notes](../../protocol/README.md) hold the current versions, the rules for optional
fields and the reasons for past changes.

## Change frontend dependencies

Edit the versions in `web/deno.json`, then run:

```sh
deno install --config web/deno.json --frozen=false
```

Commit `web/deno.lock` with the change. Every other install and task uses the frozen lock file.

## Developer scenarios

For hands-on testing, the server can build a small, medium or large developer city
([`DevCityScene`](../../src/FreeTrain.Online.Scenarios/DevCityScene.cs)), completed
through the real construction lifecycle. It is built by
[`DevScenarios`](../../src/FreeTrain.Online.Scenarios/DevScenarios.cs), so it always
matches the current save format.

- **Railway** ([`DevRailNetwork`](../../src/FreeTrain.Online.Scenarios/DevRailNetwork.cs)),
  laid out after the ExAV sample world データ０１: a double-track main line
  that zigzags across the map with a station at every jog, and branch loops that
  leave and rejoin it at junctions, each with a terminal station. Small has 4
  main-line stations and 2 branches, medium 6 and 3. Large (256 × 256) has 10
  and 5 taller branches, each also with a stop on both legs: 25 stations and 32
  trains. Every track is one-way, so
  trains never meet head-on. Main-line trains use the Simple controller. Each
  branch line has a timetable controller whose one junction setting sends its
  trains into the branch. Platforms are as long as the trains (4 cars small, 8
  medium and large), so every train stops at every platform on its line.
  Station buildings come from the whole station catalog in a seeded order, one
  kind per station. A large building is used only where it keeps a cell clear of
  the track and other stations and is within reach of its own platforms alone;
  otherwise the next kind is tried.
- **City:** the budgets of the [capacity cities](../parity/parity-city-capacity.md)
  (200 or 2,000 structures, roads and land), placed Monday to Wednesday. Large
  has 4,000 structures, half medium's density: the capacity scenes' 10,000 do
  not fit the city save format. The
  buildings are a weighted mix of the buildings the computer may build: mostly
  homes, then offices and shops, then every other kind. Each building family
  (one name, any size or colour) appears in turn. A kind with only a few families
  takes proportionally fewer turns, and landmarks of 12 or more cells appear once
  per 1,000 structures. Only buildings of up to four floors are used, so every
  site completes by Friday 23:00. Sites nearest a station are taken first, so
  the city grows along the line.
- **Countryside:** before the buildings, the lower half of the map gets farming
  hot spots (one per 1,024 cells): clusters of small fields of farmland, rice,
  greenhouses, mixed land or forest, with a path between fields. Every covered
  cell counts towards the scene's 8,192 owners, so large has smaller hot
  spots. With optional content such as
  AdditionalPluginSet, its player-only parts (sloped roads, piers, breakwaters)
  are never placed.

| Build | small | medium | large |
| --- | --- | --- | --- |
| Complete (construction finished, Friday 23:00) | about 15 s | about 3 min | about 7½ min |
| Unfinished (`complete=false`: buildings still under construction, Monday 09:00) | about 4 s | about 1 min | about 3 min |
| From the cache | under 1 s | under 1 s | under 1 s |

With AdditionalPluginSet enabled, medium takes about 4 minutes complete and
1½ minutes unfinished, large about 12 minutes complete and 4½ unfinished.

Built saves are cached in `FreeTrainOnline__DevScenarios__CacheDirectory`
(default `freetrain-dev-scenarios` in the system temporary directory; `none`
turns the cache off). A cache entry is used only while the save format, the
bundled catalog and the compiled simulation, content, persistence and scenario
code are unchanged, so a change to the rules always triggers a fresh build.
The newest 8 entries are kept.

- **At startup:** set `FreeTrainOnline__StartupWorld__Scenario=small` (or
  `medium` or `large`). As with the other startup settings, it only applies when there is no
  usable checkpoint, so start with an empty saves directory. `Seed` then seeds
  the city, and `ScenarioComplete=false` starts it unfinished.
- **While running:** start the server with
  `FreeTrainOnline__DevScenarios__Enabled=true`. An Owner can then replace the
  current world. `expectedWorldEpoch` is the `worldEpoch` that `/api/bootstrap`
  reports:

  ```sh
  curl -c cookies -H 'Content-Type: application/json' -d '{"secret":""}' http://127.0.0.1:5080/api/access
  curl -b cookies -X POST 'http://127.0.0.1:5080/api/dev/scenarios/build?size=medium&complete=false&expectedWorldEpoch=1'
  curl -b cookies 'http://127.0.0.1:5080/api/dev/scenarios'       # sizes and job: state, progress 0–1, cached
  curl -b cookies -X POST 'http://127.0.0.1:5080/api/dev/scenarios/cancel'
  ```

  In the browser, **Game ▸ New world** then shows a **Developer test city**
  section with the size, seed and "Finish construction before loading", a
  progress bar and Cancel. Without the setting, the section isn't shown.

  For mixed-world frame pacing, clear **Finish construction before loading**,
  choose **Build test city**, confirm the replacement, then press **Run**.
  At seed 3, small starts with 8 trains and 164 active sites among 200 structures.
  Medium starts with 12 trains and 1,315 active sites among 2,000 structures.
  Large starts with 32 trains and 2,125 active sites among 4,000 structures.
  These are fixed presets. Turn on **View → Show frame rate (debug)** to compare
  mean draw time and the longest animation-frame gap in each half-second window.
  The [Chrome profiler](web-map-rendering.md#measure-frame-pacing) runs the small and medium cities in isolation.

  The build runs in the background. When it finishes, the city loads like an
  uploaded save, and every connected player receives it. The endpoints don't
  exist unless the setting is on, and it is off by default.
