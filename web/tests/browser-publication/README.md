# Incident-scale browser publication benchmark

Run this opt-in suite from the repository root after installing Chromium
(`deno task --cwd web install:browser`). It needs Docker Compose with Linux
`netem` support and the frozen [P0 checkpoint](../../../tmp/session-network-p0-2026-11-28/fixture/checkpoint.json).
The runner verifies the checkpoint's SHA-256 before launching the stack.

```sh
deno task --cwd web test:browser:publication
deno task --cwd web test:browser:publication /absolute/path/to/checkpoint.json 300ms-5mbit-4
```

Allow about 15 minutes for the full suite. A case name selects RTT, bandwidth
and number of browser peers. `unshaped-4` is the four-peer control. The benchmark
is separate from the default, extended, performance and continuation suites.
Select `300ms-5mbit-loss-4` explicitly for the additional 0.2% loss control.

The runner builds the Release image, starts the deployment's pinned Caddy
image and checks HTTPS against Caddy's local CA. Chromium allows the local test
certificate. The stack binds to loopback on ports 18080, 18443 and 18444 and
uses the deployment subnet 172.30.70.0/28. Keep that subnet free while running
the benchmark. `FREETRAIN_PUBLICATION_HTTP_PORT`, `FREETRAIN_PUBLICATION_TLS_PORT`
and `FREETRAIN_PUBLICATION_WAN_PORT` override the host ports. Each invocation
uses a private Compose project, generated participant credentials and a
disposable save volume. It never uploads the fixture to an external host.

Exactly one WebSocket crosses the shaped path. Each direction has half the
configured RTT, 3/8/15 ms of normally distributed jitter at 50/150/300 ms RTT,
a separate recorded random loss seed at 0.02%, and the configured full rate.
Caddy and the TCP relay preserve TLS end to end. The other three peers bypass
netem. Each case measures 36 seconds at 1× with the standard 30-second checkpoint
interval. The shaped cases induce a 1.8-second downstream packet outage and one
withheld application credit. Four-peer shaped cases issue healthy commands
and attempt an early command on the joining socket. All cases check discrete
2× rendering and exact paused revision convergence. The 300 ms / 5 Mbit/s
four-peer case also restarts the server from a checkpoint and steps once.

The latency, recovery, backlog and rendering budgets are in
[profiles.ts](profiles.ts). The results include nearest-rank percentiles and
maxima, per-peer JSON bytes, separately captured TLS/TCP wire rates, process CPU
and GC counters, Chromium profiles, and exact final revisions. Browser apply
time is when the validated state sends its application credit. The proxy-side
packet capture counts Ethernet frame lengths without the FCS or physical layer
overhead. A motion fallback is a transition out of the renderer's playing
state after smooth motion has begun. Station dwell and off-screen motion can
also produce this signal.

Artifacts default to a new `tmp/browser-publication-…` directory. To compare
builds, point `FREETRAIN_BROWSER_ARTIFACT_ROOT` at a different directory for each
run and use the same fixture and case selection. Use
`FREETRAIN_PUBLICATION_PREBUILT=1` with `FREETRAIN_PUBLICATION_IMAGE` to repeat
against an already built Release image with session debug metrics. The Docker
shaper image is still built from the suite's Dockerfile.
