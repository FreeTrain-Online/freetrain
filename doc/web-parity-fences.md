# P7-20 player-authored fences and borders

The EN/JA **Land and ground cover** tool (`O`) includes **Fences**, with 16
styles and a remover. A straight line uses two map points or coordinates at a
fixed level. For coordinates, select a side parallel to the line. A rectangle
uses opposite corners and edits its perimeter. Review shows the selected edges,
skipped cells and exact charge. Enter confirms and Escape cancels.

## ExAV source and portable controls

The source is stable ExAV 2.1.1.12, Git
`883cf7d81cf49db25ff38cd3a25d0f140afe31a0`, under `trunk/`. All 17 declarations
retain their manifest IDs and registered `FenceBuilder` or `FenceRemover` class.
The white and dark variants share the source label 柵 and have distinct
manifest hue transforms. The browser labels expose those two colors.
[Pinned registrations, paths and SHA-256 values](parity/city-review.json).

| Source behavior | Portable consumer |
| --- | --- |
| `BorderLineSelectorController`, `Location.align4To` and `RailRoadDisambiguator` | The first map point selects rail or ground. The second keeps its level. The dominant horizontal axis wins, with X winning ties. The aligned endpoint's projected pixel chooses the side at the source X=15 and Y=8 thresholds. Coordinate entry exposes the same four side values. |
| `FenceBuilder.create(Location,Location,Direction)` | Both endpoints count. Each visited voxel receives the selected side. The line does not book a charge. A one-cell line supports all four directions. |
| `FenceBuilder.LogicR`, `FenceBuilder.create(x1,y1,x2,y2,z,owned)` and `LandBuilderContribution.create` | The browser exposes the source rectangle overload as a layout choice. The first point starts on ground. The normalized boundary applies North/South along X, then West/East along Y. Corners get multiple sides. Only perimeter slots participate. The owned wrapper books one Subsidiaries charge of ¥1 per selected cell, including interior and skipped cells. The inherited remover wrapper charges the same rectangle amount. |
| `BorderSelectorController.onClick` | Stable ExAV registers no subclass or consumer of this alternate single-click selector. The portable single-cell edit uses the registered line path and its thresholds. |
| `AbstractVoxelImpl.setFence`, `FenceBuilder.setFence` and `FenceRemover.setFence` | Four independent slots belong to an actual voxel. Replacing one slot preserves the other three. Adjacent voxels can store opposite sides along the same physical boundary. Removing one side leaves its neighbor's slot. A line removal with no matching sides produces a disabled review. |
| `FenceBuilder.DummyVoxel` and `World.isReusable` | A vacant cell gets one transparent, owned and silently reclaimable zero-value host. Removing its final fence leaves the source dummy. Reclaiming the host drops its slots. Normal rail, station and stationary construction can silently reclaim it. |
| `Voxel.drawVoxel`, `AbstractVoxelImpl.drawBehindFence` / `drawFrontFence` and `FenceBuilder.createPreview` | North/East draw before the host, South/West after it. Corners compose the existing edges. The 4×4 catalog preview uses all 16 perimeter sprites, and the map uses the prepared 32×32 crops, 16-pixel vertical anchor and variant alpha masks. The remover has its own preview art. |

The timed construction site keeps its own stage-dependent visuals and
callbacks. The authored construction-site fence style is ordinary persistent
fence art. An authored slot on a timed site belongs to that exact voxel owner
and disappears when a replacement owner completes the build.

## Authority, rendering and continuation

The Land quote carries the chosen definition, level and optional line side.
It reports prior definitions for each reviewed edge so the server can reject
an overlapping change at confirmation. A clock tick or an edit on an unreviewed
side can leave the quote valid. Confirmation uses the existing FIFO and receipt
handling. Review and cancellation spend nothing and consume no saved RNG.

Save11 and protocol13 reuse the existing city fence and host rows. Occupied
terrain, railway Traffic, roads, stations and city structures keep their IDs
and revise once per edit. Removing or moving the actual voxel drops inherited
decorations. Render updates invalidate the affected columns and neighboring
pixels. Height cuts, water, seasonal variants and sprite alpha apply to the
paint and pick stream. Inspecting an opaque fence pixel reports its current
style, side and provenance.

Road hosts are verified through the canonical Traffic component available in
P7-20. Playable creation and drawing of roads are P7-21 and P7-22.

## Evidence

The C# tests use independent rectangle and line vectors, all 17 registrations,
rail reclamation, terrain/road/station/half-voxel hosts, owner deletion, quote
rebasing and exact canonical save round trips. The TypeScript checks cover
68 prepared frames in eight seasonal/light appearances, the source paint
passes, height cuts, alpha picks, and incremental removal. The Chromium
workflows cover EN keyboard and JA narrow touch, peer shared-edge placement,
preview cancellation, locale switching, Inspector picking, Observer restrictions and process
checkpoint restart. [Run counts, source hashes and captures](../tmp/p7-20-validation.json).

See [action bindings](web-parity-actions.md#p7-01-city-workflow-bindings),
[manual bindings](web-parity-manual.md#p7-01-city-source-reconciliation), the
[player guide](web-parity-online-manual.md#p7-20-portable-fence-editing) and
[all bundled land registrations](web-parity-creeks.md#registered-land-inventory).
Native desktop, optional content and phase-wide capacity remain separate gates.
