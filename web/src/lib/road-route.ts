// The road tool's nodes, snapped as the server snaps them (RoadConstruction.Preview).
// tests/fixtures/road-legs.json holds both to the same rule.
export interface RoadNode { x: number; y: number }

/** The last voxel step of a snapped route, which decides how the next leg may leave it. */
function lastStep(nodes: RoadNode[]): RoadNode | undefined {
  let last: RoadNode | undefined;
  for (let i = 1; i < nodes.length; i++) {
    const dx = nodes[i].x - nodes[i - 1].x, dy = nodes[i].y - nodes[i - 1].y;
    // A diagonal leg is a staircase begun along X, unless that reverses the step before it.
    const alongX = Math.abs(dx) === Math.abs(dy) ? last?.x === -Math.sign(dx) : dx !== 0;
    last = alongX ? { x: Math.sign(dx), y: 0 } : { x: 0, y: Math.sign(dy) };
  }
  return last;
}

/**
 * `p` moved onto a line through the last of the snapped `nodes`, in the nearest of eight directions.
 */
export function snapRoad<T extends RoadNode>(nodes: RoadNode[], p: T): T {
  const from = nodes[nodes.length - 1], dx = p.x - from.x, dy = p.y - from.y, ax = Math.abs(dx), ay = Math.abs(dy);
  if (ax + ay && 12 * Math.min(ax, ay) >= 5 * Math.max(ax, ay)) {
    const n = Math.floor((ax + ay + 1) / 2);
    return { ...p, x: from.x + Math.sign(dx) * n, y: from.y + Math.sign(dy) * n };
  }
  // Where the X tie-break would reverse onto the previous leg, use the other
  // axis: a pointer moved straight down or across the screen is an exact tie.
  const last = lastStep(nodes);
  let alongX = ax >= ay;
  if (last && (alongX ? last.x * dx : last.y * dy) < 0 && (alongX ? dy : dx) !== 0) alongX = !alongX;
  return alongX ? { ...p, y: from.y } : { ...p, x: from.x };
}
