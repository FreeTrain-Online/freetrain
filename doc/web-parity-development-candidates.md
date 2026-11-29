# P7-25 ULV, candidate eligibility and replacement rules

Stable ExAV 2.1.1.12 (`883cf7d`, `trunk/core/world/development/`) builds new
city structures with `DevelopmentAlgorithm` and its `SearchPlan`. This slice
ports the rules that decide **what** may be built and **what** may be
replaced. Scheduling them is left to later slices. `CityDevelopment`
(`src/FreeTrain.Online.Simulation/CityDevelopment.cs`) implements:

- `ULV.create`, the unused land value of a surface, and the `ULVFactory`
  cache;
- the two candidate pools and the source index searches;
- the V2 price window, `SelectStruct2` selection and `GetPlan`, including
  variable-height cost selection;
- `IsReplaceable`;
- `SearchPlan.Update` strength and budget, and the `pickPlace` search
  amplitude.

[P7-26](web-parity-development-search.md) schedules the search phases.
P7-27 removes replaced owners and builds the plan. No player control is added:
automatic development has no force-growth tool.

## Unused land value

`ULV(world, corner, sizeX, sizeY)` reads the live world in source order: X
outer, Y inner. Each cell is checked before its land value is read.

| Rule | Source | Port |
| --- | --- | --- |
| Underwater surface | `z < waterLevel` returns null before any cell. | Same, against `TerrainWorld.WaterLevel`. |
| Not on the ground | `getGroundLevel(x,y) != z` returns null. | The terrain cell's ground level. Mountains are not excluded here; `Cube.isOnGround` in FitPlace (P7-26) excludes them. |
| Owned entity | Any voxel whose entity `isOwned` returns null. | `SpatialEntity.Owned`: purchased parcels, Traffic (roads and rails), stations, platforms, owned structures and ground, fence hosts. |
| Entity value | Each entity is added once, whatever its footprint. | Deduplicated by entity ID. Unowned construction sites add their value, 0, and do **not** reject the surface. |
| Land value | Summed **per cell** from `world.landValue`. | `CityHeat.Value` of the live heat buffers. There is no constant or simulated land field. |
| Outside the world | Ground level reads as 0. Above level 0 this is the source null. At level 0 the source would sample an `OutOfWorldVoxel` and read heat outside the retained storage, which may be padding or an index fault. | **Adaptation CITY-D021:** any outside cell gives the uncached null. No selection reads ULV, and FitPlace's `isOutsideWorld` rejects such a plan before any removal, so the only effect is that no out-of-world sample becomes saved state. |

### Cache (CITY-D006)

The source caches every result by cube, but a cached null is recomputed on
the next request. A non-null sample is never invalidated. `CachedUlv`
therefore stores only non-null samples in the saved `CityState.LandCache`.
A matching extent (corner and X/Y size) returns the stored sample even after
the owners, their prices or the heat have changed. A different extent is a
different key. The cache survives save and reopen byte for byte. A cached
sample is not a reference to an entity. It survives the removal of the owners
it measured.

`Plan.ulv` is captured by every plan constructor, but nothing in the
algorithm reads it. The cache is observable only as saved state. The source
dictionary is unbounded; the port bounds it like the other saved city row
arrays (8192, the `CityWire` limit). Reaching the bound is the explicit
`ulvCacheCapacity` invalid state. It is never evicted silently. P7-32 measures
whether real cities approach it.

## Candidate pools

`DevelopmentAlgorithm`'s static constructor puts every eligible
`CommercialStructureContribution` and `LandBuilderContribution` in one pool.
Every eligible `VarHeightBuildingContribution` goes in a second pool.
Eligibility is the **presence** of `<computerCannotBuild/>`, read from the
prepared content binding. `CityBuilderPools.For(profile)` derives both pools
from the world's content profile; they are not saved.

| Pool | Bundled members | Price per area |
| --- | --- | --- |
| Structures | 58 commercial and 29 land builders: 20 static land (`land-0d`), 5 random land, 2 ricefield and 2 greenhouse. | Commercial: integer `price / (sizeX*sizeY)`. Land: `price`. |
| Variable | 55 variable-height buildings. | Integer `price / area` per floor. |

Eight commercial definitions (six harbor and two castle) are excluded. So are
every forest, fence, fence remover, creek and bulldozer builder. Half-voxel
structures, the stadium (`FixedSizeStructureContribution`) and the generic
structure are not source pool types. The lowest bundled prices are two
greenhouses at 200,000, then 25 static and random lands at 300,000, then four
2×2 commercial buildings at 500,000. Variable buildings start at 6,000,000.

The source sorts with an unstable `ArrayList.Sort` on price per area alone.
Under CITY-D007, equal prices are ordered by pack and contribution ID
(ordinal). Neither bundled pool is empty, so no empty-pack policy is needed.
An empty pool remains the explicit `emptyCandidatePool` invalid state of
CITY-D009; it is never replaced by a fallback candidate.

### Price window, searches and selection

`PriceWindow(land)` computes `min = (long)(land * landPriceScale)` and
`max = Math.Max(min + 15, (int)(min * 1.2))`, then multiplies both by 10000
for V2 prices. The commented strength cap stays inactive. Land value 20 gives
200,000–350,000 (EXAV-SCN-023).

`FindFirstIndexOf` and `FindLastIndexOf` are the exact halving searches, not
a binary search. FindFirst can return one past the end. It can also skip a
leftmost duplicate: on `[100,100,100,100,200]` it returns 1 for price 100.
FindLast can stop past the last price in the window, and its trailing equality
step moves it onto an equal next price. The counts `last - first` exclude the
last index. `work` is `[first, last]` for structures, then for variable
buildings. On the bundled pools:

| Land value | Window | `work` | Selectable |
| ---: | --- | --- | --- |
| 0 | 0–150,000 | 0,0,0,0 | none (End without a draw) |
| 20 | 200,000–350,000 | 0,26,0,0 | structures 0–25 |
| 50 | 500,000–650,000 | 27,30,0,0 | structures 27–29 |
| 1000 | 10,000,000–12,000,000 | 46,56,1,1 | structures 46–55 |
| 4000 | 40,000,000–48,000,000 | 68,78,18,17 | structures 68–76 (the negative variable count also removes index 77) |
| 8000 | 80,000,000–96,000,000 | 86,86,35,37 | variable 35–36 |

`Select` reproduces `SelectStruct2`. If `n = n1 + n2 <= 0`, it ends without
drawing. Otherwise it draws `Next(n)` once from the saved `development`
stream (CITY-D008). The source's `r - n1 < work[3]` guard and its retry
branch are kept as written. An index outside a pool, for example from a
corrupt saved `work`, is the explicit `candidateIndex` invalid state.

### Plans

| Plan | Size and height | `value` | `finalPrice` (strength reduction) |
| --- | --- | --- | --- |
| Land | `Rand(4,2)` × `Rand(4,2)`, four draws: X first, each `4 + Next(2) - Next(2)`. | `price*4` | `price*sizeX*sizeY` |
| Commercial | Definition size and height. | `price` | `price` |
| Variable | Starts at the minimum height. It grows one floor while `price*height` is below the unique entity value in the minimum-height cube, up to the maximum height. | `price*height` | `price*height` |

Only land plans draw. Each plan constructor calls the ULV factory with its
surface and populates the cache. A drafted plan is a valid saved
`CitySelectedPlan`. A builder whose kind does not match its definition is the
`candidateKind` invalid state.

## Replacement

`IsReplaceable(entity, landPrice)` computes the threshold
`(long)(landPrice * 2.5)` first, then applies:

| Entity | Rule |
| --- | --- |
| Owned, or a `ConstructionSite` | Never replaceable. City sites and pending P4 stationary railway sites are construction sites; an unowned site is still protected. |
| `SubsidiaryEntity`: completed commercial, variable or half-voxel | Replaceable if `structurePrice < threshold` (strict) **or** `structurePrice < totalLandPrice`. `totalLandPrice` is the **live** land value at the centre (the base for half-voxels) times the area, not the stored repricing snapshot. Half-voxel owners are always owned. |
| `LandVoxel`: city ground and creeks | Rejected only if `entityValue > threshold`; equality is replaceable. |
| Anything else unowned (mountain, terrace) | Replaceable. |

## Station scores

`Growth(station)` uses the station's transport logs:
`strength = (lastWeekImported + lastWeekExported * 0.1) * 0.2` and
`budget = (int) lastWeekTrains`. These are the nonlinear weekly means from
P6, not unique trains or arithmetic passenger averages. Imported 100,
exported 200 and 7.9 trains give strength 24 and budget 7 (EXAV-SCN-023).
With default settings, `SearchAmplitude(land)` is `10 + (int)(land^1 * 0.1)`.

## Invalid states

Every rule above uses checked arithmetic. An out-of-range or nonfinite double
to integer cast has no portable source result; the CLR's undefined conversion
is not promoted to a guarantee. Each such case throws
`CityDevelopmentInvalidStateException` with a reason (`priceWindow`,
`budget`, `amplitude`, `replacementThreshold`, `strength`). The caller rejects
the whole detached candidate. Nothing is clamped.

## Handoff

[P7-26](web-parity-development-search.md) consumes the FitPlace rules: the
z-blind corner test (CITY-D022), `isOnGround`'s mountain rejection,
`IsReplaceable` at the scanning cell's land value, and the rejection penalty
`(int)Math.Pow(plan.value, 1/0.2)` (CITY-D023). P7-27 still owns:

- CITY-D022's build outcome. FitPlace's `isOutsideWorld(cube)` ignores Z, so a
  tall plan passes while its upper cells are outside the world. Those cells
  have no entity in the port. The source removes the replaced owners and then
  faults while registering site voxels above the world. In the port that build
  is an explicit invalid state, rejected atomically, unless P7-27 records an
  adaptation.
- `Build` subtracts `Math.Pow(finalPrice, 5)` from the strength.
- Removal order, bookings, and the `LandPlan` grid snap in
  `LandBuilderContribution.create`.

## Verification

`tests/FreeTrain.Online.Tests/CityDevelopmentCandidateTests.cs`:

- Literal P7-02 fixtures run through the production kernels: 5 ULV, 2 cache,
  8 candidate index, 8 replacement, 3 growth and 6 plan cases, and the
  land-size draw vector.
- EXAV-SCN-022 on a real world: a 2×2 commercial owner worth 50 on four cells
  of land 10 gives (40, 50). An owned owner, an underwater surface and an
  uneven surface give null.
- Multi-entity surfaces with a commercial owner, two ground owners and an
  unowned site. Purchased parcels and Traffic protect the surface. Live heat
  changes the land sum. Out-of-world surfaces give an uncached null at level 2
  and at level 0.
- Stale cache samples through repricing, heat change and save/reopen. Nulls
  retry. The capacity bound is enforced.
- Replacement on real owners, including live centre land, the strict and
  inclusive boundaries, and pending stationary railway sites.
- EXAV-SCN-023 on a real station world: scores, land value 20, the bundled
  window and `work`, one draw on the saved development stream that leaves
  every other stream unchanged, and owned-station protection.
- Plan drafting on real worlds, and the bundled pool inventory and ordering.
- Hand-traced halving quirks. Mutating the inclusive, strict, deduplication,
  null-retry, live-land, trailing-equality, no-draw, railway-site or
  out-of-world rule makes a test fail.

[Validation](../tmp/p7-25-validation.json) is kept locally under ignored `tmp/`.
