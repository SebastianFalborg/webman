# WebMan Plaza (isoap.dk)

Old-style internet lobby: you connect, get a random `WebMan#NNNN` identity and a
generated pixel avatar, and chat in an open lobby **using emotes only** — free
text does not exist in the protocol, so the chat is limited to a fixed set of
old-school smileys by construction. No hate symbols possible in text; report a
user by clicking their name (24 h IP-hash ban).

- `hub/` — ASP.NET Core 11 SignalR hub: lobby, WebMan numbers, emote whitelist,
  rate limiting, bans + visitor stats persisted to `hub/data/state.json`.
- `web/` — Blazor WebAssembly client (trimmed, small, cached via `_headers`),
  Win95-style UI, identicon avatars rendered as CSS pixels.
- `deploy/` — Dockerfile + compose + Caddyfile for the Infomaniak VPS, and the
  Cloudflare Pages/DNS steps. See `deploy/README.md`.

## Dev

```bash
dotnet test tests/WebMan.Hub.Tests   # 20 tests: emote whitelist, bans, rate limit, HTTP + SignalR end-to-end
dotnet run --project hub          # http://127.0.0.1:5080 (set ASPNETCORE_URLS)
dotnet run --project web          # Blazor dev server; point web/wwwroot/appsettings.json HubUrl at localhost
```

## Protocol (SignalR, `/lobby`)

Server → client: `Welcome { me, emotes, users, recent }`, `Joined <n>`,
`Left <n>`, `Message { from, emote, ts }`, `Reported <n>`.
Client → server: `SendEmote <string>` (whitelist-checked, rate-limited),
`Report <targetNumber>`.
HTTP: `GET /health`, `GET /api/stats` → `{ visits, online }`.

## Phase 2 (planned)

Shared ephemeral 32×32 pixel drawing canvas + an emote-only **shoutbox**
(persisted, moderated by report → IP-hash ban). Not called a guestbook.
