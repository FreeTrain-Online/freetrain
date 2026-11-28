export function percentiles(values: readonly number[]) {
  const sorted = [...values].sort((a, b) => a - b);
  const at = (fraction: number) => sorted[Math.ceil(sorted.length * fraction) - 1] ?? null;
  return {
    count: sorted.length,
    p50: at(.5),
    p95: at(.95),
    p99: at(.99),
    max: at(1),
  };
}
