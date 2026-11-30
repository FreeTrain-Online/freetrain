import { defineConfig } from '@playwright/test';
import base from './playwright.config.ts';

// CI smoke selection: one representative case per critical workflow (startup,
// session, map, multiplayer, saves, clock, construction, trains). Cases opt in
// with the `@smoke` tag and avoid C#-generated fixtures so setup only builds the
// server. Run the default/extended configurations for full coverage locally.
export default defineConfig({
  ...base,
  grep: /@smoke/,
  // Hosted CI runners are 2-3x slower than local machines (page loads take
  // 5-7s), so multi-page cases on Playwright's 30s default time out after
  // their assertions pass. Cases with their own test.setTimeout keep it;
  // assertion timeouts are unchanged.
  timeout: 90_000,
  metadata: { smoke: true },
});
