# P7-22 road rendering and catalog

**Scope.** Stable ExAV 2.1.1.12 bundled roads in the browser and portable
renderer. [P7-21 road topology and construction](web-parity-road-topology.md)
provides the authoritative route, cost, losses and Traffic ownership.

## Catalog and MAN-O04

| Bundled contribution | Exact ID | Source layout | Style |
| --- | --- | --- | --- |
| DH two-lane road (15 sprites) | `{7254CD19-38B1-42DB-84E3-88F9A5C88E42}` | Standard. Fifteen 32×16 chips, zero vertical offset. | Street, two lanes, shoulder |
| PC-9801FA two-lane road | `{8DB8AF0F-B615-4BC1-8160-9706FDF6FB6B}` | A3. Three 32×32 chips, vertical offset 16, authored night sheet. | Street, two lanes, shoulder |
| Syosei one-lane road | `{FAF0E7F9-3BCA-49B4-9F80-D0216B2D136A}` | Standard. Fifteen 32×16 chips, zero vertical offset. | Street, one lane, shoulder |

These two loader families cover all three bundled road declarations. The
[optional V2 inventory](parity/exav-optional-review.json) lists 218 additional
road declarations, 187 Standard and 31 A3. The three MAN-O04 sidewalk entries
belong to `jp.big.ayase.freetrain.road`.

| Optional contribution ID | Source style attributes |
| --- | --- |
| `{FreeTrain-AYASE-Hiro-RoadImg-Left}` | Street, one lane, pavement |
| `{FreeTrain-AYASE-Hiro-RoadImg-Right}` | Street, one lane, pavement |
| `{FreeTrain-AYASE-Hiro-RoadImg-Center}` | Street, two lanes, no sidewalk |

The six MAN-O04 labels therefore cover the three bundled styles and three
specific optional styles. The optional entries retain their pack ownership and
review status. Standard and A3 are the only loaders in both inventories.
[MAN-O04 source note](web-parity-online-manual.md#detailed-comparison-and-port-dispositions)

## Rendering and authoring

The renderer uses the verified catalog and the exact definition stored on each
Traffic road. It converts the eight-heading storage bits into the four-bit
source mask, selects the Standard chip for that mask or the A3 straight/cross
chip, and uses the same crop and keyed alpha for drawing and inspection. All
seasons reuse the pinned road sheets. DH and Syosei use the source automatic
night transform and A3 selects its explicit night override.

Roads join the existing column and height traversal. Within a Traffic voxel,
the road draws before the accessory, rail and car. The same order applies
while the smooth train compositor redraws damaged areas. Height cuts and the
water level use the prepared terrain scene's visibility. The inspector reads
the selected owner's current style and connected directions after each
publication, including edits that retain the owner ID.

The EN/JA road card groups its three styles by lane count. Its keyboard- and
pointer-operable thumbnail cycles the three layouts from
`RoadContribution.previewPattern`. The browser fits the source layout in the
existing catalog thumbnail. Changing the layout is presentation-only.
Changing the construction style keeps the coordinates and clears the reviewed
quote. A new quote uses the selected style for new cells and the existing style
for retained cells. The route overlay uses the server's masks, with translucent
sprites for changed surviving cells, route strokes for the selection and loss
markers for removed attachments. Confirmation, cost and losses use the same
authority path as P7-21. Save11/protocol13 and the prepared bundle hash carry
forward as delivered.

## Verification

The portable tests consume the 45 independent road geometry vectors in all
eight seasonal light variants and compare eight prepared RGBA source-sheet or
crop hashes. Chromium checks all three styles through real construction,
day and winter-night pixel probes, height cuts, saved-state inspection, exact
save reopening and removal. Workflows cover English map selection, narrow
Japanese keyboard input, draft cancellation and peer publications. A mixed
style branch verifies retained style and connectivity through peer edits,
removal of one axis and the quoted loss of an attached fence.

[P7-23](web-parity-road-crossings.md) covers crossing art and moving-train
acceptance. P7-24 owns road accessories and dummy cars. The optional inventory is source evidence.
