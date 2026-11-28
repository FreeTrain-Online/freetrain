// Each direction receives half the RTT, the full rate, and its own loss seed.
export const profiles = [50, 150, 300].flatMap((rtt) =>
  [5, 20].map((mbit) => ({
    id: `${rtt}ms-${mbit}mbit`,
    rtt,
    mbit,
    jitter: rtt === 50 ? 3 : rtt === 150 ? 8 : 15,
    loss: 0.02,
    upstreamSeed: 7183,
    downstreamSeed: 4679,
    budget: {
      appliedP95Ms: 250 + rtt,
      appliedMaxMs: 1800 + rtt,
      commandP95Ms: 450 + 3 * rtt,
      commandMaxMs: 2000 + 3 * rtt,
      joinMaxMs: mbit === 5 ? 24_000 : 16_000,
      recoveryMaxMs: mbit === 5 ? 31_000 : 23_000,
      oldestP95Ms: 500 + 2 * rtt,
      retainedMaxBytes: 384 * 1024,
      frameGapP95Ms: 50,
      maxMotionFallbackFraction: 0.10,
    },
  }))
);

export type LinkProfile = typeof profiles[number];
export const bypass = { ...profiles[0], rtt: 0, mbit: 0, jitter: 0, loss: 0 };
export const lossControl = {
  ...profiles.find((profile) => profile.id === '300ms-5mbit')!,
  id: '300ms-5mbit-loss',
  loss: 0.2,
};
export const playbackMs = 36_000;
export const outageMs = 1800;
