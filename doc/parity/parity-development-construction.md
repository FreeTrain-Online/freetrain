# P7-27 development construction, completion and producer replacement

Stable ExAV 2.1.1.12 (`883cf7d`, `trunk/core/world/development/`) builds inside
`SearchPlan.Process`. When FitPlace accepts a plan, the same call removes every
entity in the plan cube, calls `plan.build()`, reduces strength and moves the
phase from FitPlace through Build to End. The [P7-26 search](parity-development-search.md)
stopped before that work. `CityDevelopmentSearch` now performs it through
`CityConstruction.Develop` (`src/FreeTrain.Online.Simulation/`). Completion
reuses the existing construction lifecycle and station catchment
([P7-07 fixed city](parity-fixed-city.md)). No player control is added.

## Same-call build

After an accepted fit, in this order:

1. **CITY-D022 adaptation.** If the cube's top is above the world's last
   level, the plan returns to Start and the rest is skipped (see below).
2. **Removal.** `foreach (Entity e in plan.cube.getEntities()) e.remove();`
3. **Build.** `plan.build()` (next section).
4. **Strength.** `strength -= Math.Min(Math.Pow(finalPrice, 1/F_MaxPricePower), strength)`.
   Every bundled final price is at least 500,000, so the power is far above any
   strength and the result is 0. Start then idles until the midnight update.
5. **Phase.** End. The next hourly step returns to Start.

### Removal

FitPlace admits only replaceable entities. In a port world those are unowned,
completed city owners and unowned city land. Owned owners, parcels, fence hosts,
stations, Traffic and railway, and every construction site (city or stationary
railway) are protected. Creeks are always player-owned, terraces sit below the
surface, and mountains and forests fail `isOnGround`, so none can be in an
accepted cube. Any other entity is an explicit
`CityDevelopmentInvalidStateException` (`replacementHandler`), rejected with the
whole minute.

| Entity | Source `remove()` | Port |
| --- | --- | --- |
| Unowned fixed (`Commercial`) or variable owner | Removes voxels and its station listener; spends `500,000 × sizeX × sizeY` on Subsidiaries | Same fee, booked as `cityDevelopment`; repricing timer unregistered; provider and both station memberships removed; hosted fences removed |
| Unowned land (`LandVoxel`) | `World.remove(this)`; no spend | Same; its producer and memberships removed |

With **Balance which buildings appear** on, the player pays no fee for these removals. See
[Development settings](parity-development-settings.md#extension-balance-which-buildings-appear).

The source collects the cube's entities in an unordered `Set` (CLR object-hash
order). The port removes them in the cube's X, Y, Z discovery order, the order
the reclaiming selector already uses for nested demolition (CITY-D007). Only
the order of fee transactions can observe it.

### Build

| Plan | Source `build()` | Port |
| --- | --- | --- |
| `CommercialStructurePlan` | `new ConstructionSite(loc, handler, contrib.size)` | Timed site, caller `Automated`, uncharged (CITY-D020) |
| `VarHeightBuildingPlan` | `new ConstructionSite(loc, handler, new Distance(size, h))` | Same, with the plan's height |
| `LandPlan` | `contrib.create(loc, loc + (sx-1, sy-1, 0), false)` | Unowned land created at once, no site, no spend |

A site allocates one identity. Its voxels are created floor by floor, then by
X, then by Y. Each voxel draws its door (`Next(4) == 0`, skipped on the
southwest column) and then its first delay (`40 + Next(80)`) from the saved
`construction` stream, and registers its callback on the minute's live clock.
Progress, the decorative ground branch (`Next(2)`, then `Next(4)`/`Next(3)`),
the vertical gates (`canProceed`) and completion are the existing
`ConstructionLifecycle`. Completion removes the site, creates the owner with a
fresh identity, unowned because the caller is `Automated`, attaches its provider
at the source constructor point and schedules subsidiary repricing on the
`time-length` stream.

Land is created in X-outer, Y-inner order, like `StaticLandBuilder.create` and
the rice and vinyl builders. `random-land` draws one selection per cell from the
`land-selection` stream. Rice and vinyl variants follow the plan rectangle. The
rice and vinyl per-cell spends and the area spend in
`LandBuilderContribution.create` apply only to owned land, so automated land
spends nothing. Populated land attaches one producer per cell. The source grid
snap is the identity for a 1×1 grid, and every computer-buildable bundled land
builder has one; another grid is an explicit invalid state (`landGrid`).

## Several builds in one hour

Plans run in station-ID order, and a later plan sees an earlier plan's build in
the same hour (for example, new land blocks its fit). Each callback must still
publish exactly one world successor. The hour therefore builds on private
intermediate worlds and publishes one successor from the original world:

- one world revision and one booking holding every removal fee in order;
- a station touched by several builds (catchment detach and attach) gets one
  revision increment;
- new owners have revision 0.

## CITY-D022 adaptation

FitPlace's corner test ignores Z, so a variable plan taller than the levels left
above its site passes. The source then removes the replaced entities and faults
while registering site voxels above the world. That fault has no portable
result, and an invalid state would halt the world every time such a plan is
drafted. After an accepted fit, and before anything is removed, a plan whose top
is above the world returns to Start: strength unchanged, no removal, site, draw
or fee, and the stale plan kept, as for a misplaced cube. The corner test, the
replaceability check and its penalty are unchanged.

## Saved P7-26 plans in Build

P7-26 saved accepted fits in Build. The source never processes Build, because
FitPlace builds in the same call. A plan saved in Build now repeats FitPlace at
its next step with budget, against the current world, and builds if it still
fits. Without budget it waits for the next midnight update. The save format is
unchanged.

## Clock bindings

A site created during a minute has callback handlers that did not exist when
the minute's clock bindings were made. The clock now accepts an optional pure
resolver for such handler families. Explicit bindings take precedence, restore
validates resolver-bound actions the same way, and both the live session minute
and the detached city minute resolve `city/construction/…` to the existing city
dispatcher.

## Atomicity

Everything runs inside the detached minute: removals, fees, site and land
creation, clock registrations and cancellations, and draws on the
`development`, `construction` and `land-selection` streams. A later failing
callback, an invalid state or a capacity failure discards all of it with the
minute.

## Changed tests and fixtures

- `city-transport.spec.ts` uploads `web/tests/fixtures/city-v11.json`, whose plan
  is saved in Build for a free 1×1 cell. That plan now repeats FitPlace and
  builds an automated site at the stepped minute: strength 0, phase End, budget
  down by one, and one `city/construction/<id>/0/0/0` callback.
- The P7-26 production trace oracle now models builds (blocked land cells,
  `land-selection` draws, strength 0 and End) and runs with parcels on every
  eighth column as well, where seeds 7, 11, 5 and 13 build.

## Verification

`tests/FreeTrain.Online.Tests/CityDevelopmentBuildTests.cs`:

- **EXAV-SCN-024**: an accepted 1×1×1 fixed plan at weekday 09:00 with the
  literal `construction` draws `(80,0) (2,1) (80,0) (80,0) (80,0)` builds an
  uncharged automated site with no door (southwest), first due 09:40. Bone 1,
  bone 2, bone 3 and walled follow at 09:40, 10:20, 11:00 and 11:40. Completion
  happens once and leaves no site voxel. The unowned owner's provider attaches
  to the station. The development stream is unchanged. Each phase is saved,
  reopened and continued exactly.
- **Replacement chain**: a 3×3 greenhouse plan creates nine unowned land cells
  and producers. A 2×2 fixed plan replaces four of them with no fee; its site
  draws match an independent probe in source order. After completion a
  variable plan replaces the fixed owner: one `cityDevelopment` fee of
  2,000,000, its repricing timer and provider gone. The two-floor site keeps
  the vertical gates at every minute, and its completed owner attaches a
  height-2 provider. Saves reopen exactly at every new floor state.
- Sites under construction and owned owners reject with the penalty. A
  cancelled automated site costs nothing and never completes.
- Two stations' plans build in one hour as one successor with one revision per
  station. An overlapping later plan sees the new land and rejects.
- `random-land` selections follow X then Y on `land-selection`.
- CITY-D022: a four-floor tower on ground 13 of 16 levels restarts with the
  replaceable land in its cube untouched and no draws.
- A later failing heat callback discards the build. The detached city minute
  dispatches the new site's callback like the live one.
- A plan saved in Build builds at its next step; without budget it waits.
- The clock resolver binds new handlers without overriding explicit bindings.

`CityDevelopmentSearchTests` runs the live 72-hour oracle traces with builds
for four seeds.

[Validation](../tmp/p7-27-validation.json) is kept locally under ignored `tmp/`.
