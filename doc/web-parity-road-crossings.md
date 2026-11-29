# P7-23 road/rail crossings and land-value conductivity

The browser renders the Stable ExAV 2.1.1.12 level crossing on the existing
Traffic owner. The crossing appears when the rail has two opposite cardinal
ports, the road carries both perpendicular directions, and the shared accessory
slot is empty. The road may carry additional directions. Curves and rail
junctions can share the voxel with a road. A straight platform yard can also
share it, while a full wide-platform center blocks road construction. Poles
occupy the same accessory slot. Removing a pole restores an eligible crossing,
and removing a road or rail axis clears the crossing while preserving the other
component. The [P4 dependency review](web-parity-cross-tool.md) records the
shared ownership and protection rules.
In the Track panel, choose **Remove** to review and confirm rail-only demolition.

## Gates and train rendering

The browser uses the exact 128×104 source picture registered by the system pack
and the 16 crops and anchors from `RRCrossing`. The art derives from the
already prepared, hash-checked day and night surfaces and reuses them across
all four seasons. The rear gate draws after the road and before the track and
train. The front gate draws after the train and rail foreground. In smooth
motion, the two gate passes retain that relationship as a car moves between
voxels. Alpha picks follow the painted order.

The gate is open when the crossing and its two same-level rail neighbors have
no train car. A car in either neighbor half closes it. A car on the crossing
closes it and alternates the two lamp frames every three game minutes. A
neighbor changing occupancy redraws the crossing column even when the crossing
owner is unchanged. A clock-only publication redraws a closed gate when its
lamp phase changes. Gate presentation derives from the canonical clock and
Traffic occupancy. Save11, protocol13, and the bundled catalog identity carry
forward.

## Land-value integration

Playable roads use the [P7-06 conductivity rules](web-parity-city-heat.md).
A road constructor and voxel assignment or removal notify the column. The
highest Traffic voxel supplies the road for the scan, including a null road
above a paved one. The selected road takes precedence over water and mountain
terrain. Clearing a road from retained rail Traffic leaves the stored
coefficient in place until the next source notification. A water-level
change alone also leaves the stored coefficient in place.

The bundled streets have shoulders. The domain tests use the existing road
construction path with pavement and footpath definitions in a test profile to
witness the other source coefficients. They exercise road construction,
mountain assignment, changing the water level, elevated rail and road edits,
and removal against P7-06's independent rho vectors. A bundled crossing also
feeds the scheduled heat diffusion, with identical continuation after save
reopening.

## Browser verification

English and narrow Japanese workflows construct both crossing orientations in
opposite build orders with an Owner and an Operator. The tests purchase and
deploy stock, then advance the shared clock through open, half-closed,
alternating closed and reopened gate frames. They check localized inspection,
occupied construction rejection, protected removal quotes, exact saves,
movement after reopening, an occupied checkpoint restart and demolition that
preserves the other component. The fractional rendering check compares visible
pixels and alpha picks on both gate passes with explicit source-order
composition.

[P7-24](web-parity-road-extensions.md) binds the empty road accessory and
dummy-car extensions. Optional packs and desktop acceptance retain their
recorded scopes.
