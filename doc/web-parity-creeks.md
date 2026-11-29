# P7-19 decorative creeks and remaining land tools

The EN/JA Land and ground cover tool (`O`) includes the bundled decorative creek
and both greenhouse orientations. Players can review and confirm an owned creek
using two map points or coordinates at one level. Map authoring offers the
unowned version. Both use the same endpoint-seeded route and terrain occupancy.

## Creek source contract

The authority is ExAV 2.1.1.12, Git `883cf7d81cf49db25ff38cd3a25d0f140afe31a0`,
`trunk/`. See the [P3 terrain source contract](web-parity-terrain-contract.md#forests-creeks-booking-and-ownership),
[P3 authoring evidence](web-parity-authoring.md), and [P7 source contract](web-parity-city-contract.md).

- The Land builder takes the clicked points through `LandBuilderContribution.create(Location,Location,true)`,
  which normalizes both axes before invoking `CreekBuilder.create`. The native
  hover uses the clicked order. The portable review previews the committed route
  and its joined masks. The Subsidiaries charge is ¥400,000 per cell of the full
  normalized rectangle, including cells outside the route and skipped cells.
  The P3 initialization path passes the clicked endpoints in order, owns no
  tiles, and books zero. Both paths retain the 64-route-cell limit.
- The seed is unchecked Int32 `((x1*128+y1)^(x2*128+y2))`. Straight steps
  consume no draws. Diagonal intent chooses one of the two cardinal steps using
  the operation-local generator. Saved random streams and game time are
  untouched. The starting level applies to the full route. Ground mismatches
  and protected occupants are skipped without rerouting. Submerged ground is
  eligible. The canonical global water level and terrain heights are preserved.
- Creek tiles are transparent, silently reusable, and have zero entity value.
  Authorized placement can reuse owned property or cover and detach its
  provider. An overlapping creek receives a fresh identity and the OR of its
  existing and incoming bits. Both manual removal tools delete the selected tile.
  `CreekVoxel.dir` is readonly and inherited `LandVoxel.remove` leaves adjacent
  masks intact. A gap or nearby unconnected creek therefore keeps the original
  neighboring art. Updated columns are refreshed through the terrain delta.
- The existing prepared sprites cover all 16 masks with 12 crops. N/S end bits
  use N–S art and E/W end bits use E–W art. The unconnected tile uses crop zero.
  Owned preview, map rendering and alpha picking use the same selectors.
  Winter selects the authored alternate sheet. The creek has no station
  provider, automatic development plan, or ongoing booking.

## Registered land inventory

| P7-01 registrations | Disposition |
| --- | --- |
| 20 static farmland and 5 random selectors | [P7-16](web-parity-static-ground.md). The mixed selectors resolve to their authored static children using the saved land-selection stream on eligible placement. |
| 18 forest treatments | [P7-17](web-parity-forest-authoring.md) and P3 initialization. The alternative ForestVoxel class and commented seaside pine are source-only. |
| 2 ricefields | [P7-18](web-parity-ricefields.md). |
| 1 CreekBuilder | P7-19 owned Land flow plus P3 unowned authoring. |
| 2 greenhouse builders | P7-19. X caps run 2,1,0 and Y caps run 0,1,2. A singleton uses 2 in either direction. Both have three prepared 32×24 crops and a base-5 agricultural listener. The source books ¥200,000 per successful owned cell, then ¥200,000 per selected cell. Replacement and removal detach both sides of catchment membership. |
| 1 Bulldozer | P7-19 Land action for one-level rectangle clearing of ground cover, property, creek and flat Mountains. It charges ¥5,000,000 per removed owner. Clearing a non-flat Mountain's trees preserves the corners and is free. The broad native dispatch for buildings, rail, and other infrastructure is source-only here. Those objects use their own existing browser tools with their own dependency and booking checks. The commented BulldozerEx is unregistered. |
| 16 fence builders and 1 fence remover | [P7-20](web-parity-fences.md). |

All 66 registrations are accounted for. Variable-level streams remain the
optional STRETCH-WATER enhancement. The bundled creek is a decorative ground
owner on the existing global-water model. P7-19 adds no separate generator,
persistence format, asset pack, or automatic hydrology. Save11 and protocol13
remain in use. The Land preview adds an optional per-cell creek mask and admits
the bulldozer action.

## Verification

The focused C# selection covers source rectangle charging, reversed and crossed
anchors, overlap and exact save continuation, untouched neighbor bits, water
and ground-level eligibility, protected occupancy, both greenhouse cap and
provider paths, paid clearing, and unowned generation over a live provider.
The rendering tests exercise all mask selectors and alpha picks, joined preview
crops, invalid quote rejection, and the six greenhouse crops.

Chromium evidence and run counts are recorded in
`tmp/p7-19-validation.json`. Native desktop, optional content and P7 phase
acceptance retain their own gates.
