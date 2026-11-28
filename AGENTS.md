# WebMan Plaza (isoap.dk) — project rules

## Ground rules (agreed with the user)

1. **Discuss before building.** New features are proposed and agreed in chat
   BEFORE any code is written. No unrequested features.
2. **Never commit or push without asking first.** The user reviews the diff
   (e.g. `git diff` / `git status`) and says go. Exception: nothing.
3. **Local testing first, always.** Every change must be verified on the local
   stack (below) before it is pushed. Production deploys happen only via the
   pipeline after local verification.
4. Verify claims with real command output (run tests/builds, read output).

## What this is

WebMan Plaza: an old-web-style open lobby at https://isoap.dk. Visitors get a
random `WebMan#NNNN` identity + a generated 5x5 mirrored pixel avatar
(identicon, CSS box-shadow) and chat with a **server-side whitelist of text
emotes only** — free text does not exist in the protocol, so slurs/hate symbols
are structurally impossible in chat. Win95-style UI (marquee, beveled panels,
Courier New). No reporting UI right now (accidental-click risk); ban machinery
stays server-side in `LobbyState` for phase 2.

Phase 2: shared ephemeral 32x32 pixel canvas, 8-color palette, rendered in the
right sidebar under WEBMEN ONLINE (sidebar scrolls, canvas pinned to bottom).
Painting is server-authoritative: the client throttles `Paint(x,y,c)` sends to
1 per 1 s (matching the hub) and the canvas updates solely on the hub's `Pixel`
broadcast — no optimistic local draw, otherwise the rate limit desyncs viewers.
While cooling down the canvas dims (`.board.cooldown`). Palette: 8 colors,
black first (index 1), index 0 = empty. No clear button (draw over each
other), no shoutbox, no report button. Do not call it a guestbook. No "88"
anywhere on the page (dogwhistle). Footer: "no discrimination, only emotes".

## Layout

- `hub/` — ASP.NET Core 11 SignalR hub. `LobbyHub` (connect → WebMan number,
  `SendEmote` whitelist + 300 ms rate limit), `LobbyState` (users, recent 50,
  bans + visit counter persisted to `hub/data/state.json`), `Emotes`.
  HTTP: `/health`, `/api/stats`.
- `web/` — Blazor WASM client (net11.0, trimmed, InvariantGlobalization,
  `JsonSerializerIsReflectionEnabledByDefault=true` — SignalR JSON protocol
  needs it). Win95 CSS in `wwwroot/app.css`. `_headers` = immutable 1y cache
  for hashed `_framework/*`, no-cache for the rest.
- `tests/WebMan.Hub.Tests` — xunit, 20 tests (emote whitelist incl. hate-text
  rejection, bans, rate limit, HTTP + SignalR over TestServer).
- `deploy/` — Dockerfile, compose.yaml (hub + Caddy), Caddyfile, README.md.
- `build.sh` — Cloudflare Pages build script (installs dotnet 11, publishes to
  `output/`).

## Local development (do all iteration here)

```bash
dotnet run --project hub    # http://127.0.0.1:5080 (set ASPNETCORE_URLS)
dotnet run --project web    # http://localhost:5000 — appsettings.Development.json points HubUrl at the local hub
dotnet test tests/WebMan.Hub.Tests   # must be 20/20 green before pushing
```

Open http://localhost:5000 in two windows to test as two WebMen.

## Production architecture (all verified working 2026-11-28)

- DNS: `isoap.dk` at Cloudflare (NS moved from simply.com to Cloudflare's pair).
  `hub` A → `<vps-public-ip>` proxied (orange cloud, WebSockets pass through);
  apex/www → Pages project (custom domains). SSL Full (strict).
- Frontend: Cloudflare Pages git-connected app (legacy Pages, project `webman`),
  build command `./build.sh`, output `output/wwwroot`. Redeploys on push to main.
- Hub: Infomaniak Public Cloud VM `webman-hub` (Ubuntu 24.04 LTS, flavor
  `a1-ram2-disk20-perf1` = 1 vCPU / 2 GB / 20 GB disk, boots from image directly,
  no extra volume), public IP `<vps-public-ip>`.
  Real IP/IDs live in the private ops notes (`~/Documents/techinfo/CHANGELOG.md`),
  never in this public repo.
  `/opt/webman` is a git clone; `docker compose -f deploy/compose.yaml up -d --build`
  runs hub + Caddy (LE cert for hub.isoap.dk, auto-retries).
  Security group `default`: ingress TCP 22/80/443 from 0.0.0.0/0.
  Cost ≈ 5.73 €/mo; 300 € trial credit until 2027-02-28. Delete (not stop) the
  VM to stop billing the IPv4.
- Pipeline: push to `main` → GitHub Actions `deploy.yml`: `test` (dotnet test +
  publish) then `hub` (SSH via appleboy/ssh-action: `git pull` + compose rebuild).
  Repo secrets: `VPS_HOST`, `VPS_USER`, `VPS_KEY` (deploy key `~/.ssh/webman_deploy`,
  pub in VPS authorized_keys). Pages deploys the frontend from the same push.
- Remote: `git@github.com:SebastianFalborg/webman.git`, branch `main`.
- Nothing in this project points at the user's home IP or internal network.

## Gotchas learned the hard way (don't rediscover)

- .NET 10+ file-based apps: `dotnet run file.cs`, shebang+chmod works; NuGet via
  `#:package`. Pin 11.0.x packages (10.0.0 has NU1903 advisory).
- Blazor WASM net11: `Program.cs` MUST have `builder.RootComponents.Add<App>("#app")`;
  index.html needs `<script type="importmap">` + fingerprinted boot script +
  `OverrideHtmlAssetPlaceholders`. Dev server rebuilds change fingerprints —
  hard-reload only when the server is idle, else integrity/MIME errors.
- SignalR `Welcome` binding: use `Hub.On<JsonElement>` + manual reads, not a DTO
  (trimming-safe). Server payload: `{me, emotes, users, recent}` camelCase.
- `disk0` flavors reject boot-from-image (403 "Only volume-backed servers...");
  use a `diskNN` flavor and boot from image directly.
- **Bans abort in `OnConnectedAsync` AFTER the 101 upgrade** — client shows
  "connected" then never gets Welcome. `LobbyState` loads `state.json` only at
  startup: to clear bans, edit the file AND restart the hub container.
- TestServer: content root must exist; SignalR test clients must use LongPolling.
- Pages "Create app" makes a Worker by default — use the legacy Pages flow.
- wrangler deploy in Pages build env fails (bad auto API token) — use build.sh +
  output dir, no custom deploy command.
- .dk NS changes propagate in minutes-hours; a stale local resolver can cache
  NXDOMAIN for the new subdomains — flush systemd-resolved + browser DNS cache.
- Installed Vibe skills in ~/.vibe/skills: ponytail, unslop,
  test-driven-development, verification-before-completion, systematic-debugging.
