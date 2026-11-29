# P7-21 road topology and construction

The road tool uses the three stable bundled definitions, all streets with a
shoulder. The DH Standard road has two lanes and 15 connectivity frames. The
PC-9801FA A3 road has two lanes and the Syosei Standard road has one lane.
Construction uses the exact selected definition for new cells and retains the
definition already installed on every existing road cell.

## Source rules

| Source | Road behavior |
| --- | --- |
| `RoadPattern` and `AbstractRoadContributionImpl.build` | The four bits are N=1, E=2, S=4 and W=8. A new endpoint has only its inward bit. An interior cell adds both directions. Attachment sets bits on each visited cell, producing reciprocal links between consecutive cells. |
| `canBeBuilt` and `calcRoadCost` | Every visited cell must be empty or a Traffic voxel without a car. Existing roads add zero to the quote. A new cell costs ¥300,000 times `height+1` at or above its ground level, or `-2*height` below ground. The source water branch costs zero, including the water-level cell when ground is lower. The cost helper includes silently reclaimable value on dry cells. The build predicate rejects non-Traffic occupants, including a silently reclaimable creek or fence host, before any spend or allocation. |
| `remove` and `calcCostOfRemoving` | Visit the inclusive line in selection order. Skip cells without roads and cells with train cars. Each other road cell clears both axis bits and is charged ¥100,000 times `abs(finalZ-waterLevel)+1`, including a cell that already lacks both bits. A remaining perpendicular bit retains its style. A neighboring cell outside the selected line retains its existing mask, even if the removed cell leaves it with a dangling edge. |
| `TrafficVoxel.onModified` | Roads share the existing Traffic owner. Perpendicular road bits and two opposite cardinal rail ports create a crossing only in the empty accessory slot. A pole keeps its slot. Road removal clears a crossing whose conditions cease to hold and retains rail and other surviving components. When the last structural component goes, Traffic and its attached fence slots are removed. |
| `Road` constructor | A new or reconstructed road refreshes its column's land-value conductivity. Clearing a road from retained Traffic preserves the existing conductivity until the next qualifying notification. |

Bundled street construction and all road removal make one RoadService spend,
including zero-cost routes. The source railballast build branch selects
RailService. The detached plan validates the full Traffic graph, allocator,
conductivity and ledger before the host publishes the accepted command. The
crossing state binding uses the system picture contribution that `RRCrossing`
resolves.

## Web interaction

Map picks and keyboard coordinates share the railway route card, quote lease,
and confirmation path. The server applies the source `align4To` rule to both
input methods. The longer horizontal displacement determines the selection
axis, and ties select X. The second map pick uses the anchor's level. Explicit
coordinates with different Z values are rejected. The browser extends
automatic anchor picking to existing roads so elevated road runs can be edited.
Manual level entry can also select a vacant elevated or underground start.

The quote includes ordered cells, source masks, exact before/after definitions,
per-cell costs, train skips and lost components. An unrelated change can retain
a reviewed quote. Changed masks, occupants, costs or crossing creation require
a fresh quote. The committed road continues through the existing Save11 Traffic
component representation. The preview and command reuse the protocol13 railway
envelope with road-specific fields.

[P7-22](web-parity-road-rendering.md) delivers the prepared road sprites,
alpha picks and three-style bundled catalog.
[P7-23](web-parity-road-crossings.md) covers crossing draw passes and moving trains.
[P7-24](web-parity-road-extensions.md) binds the empty road accessory and
dummy-car contributions.

## Verification

The portable tests consume 45 independent mask vectors and 10 route vectors,
including dry, underwater, elevated and underground costs, style-preserving
merges, blocked builds and ordered removal skips. Save11 round trips cover each
bundled style. Quote tests cover changed masks on a stable owner, unrelated peer
edits, invalid definitions, a reclaimable blocker and observer rejection.
Chromium checks English map picking and narrow Japanese keyboard entry, peer
updates, cancellation, road removal and exact save reopening.
