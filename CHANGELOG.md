# Changelog

All times are the user's system time: Kuala Lumpur, MYT (UTC+08:00). Newest first.
Entries cover repo changes (with commit hash) and changes made to the machine itself.

## 2026-12-20

### 08:26: `f670918` v2.0.7: Cloudflare `162.159.192.1` edge probe
- `tools/netbug.cs` (`Version` `2.0.7`): pings `162.159.192.1` (Cloudflare's anycast edge prefix) every second alongside `1.1.1.1` (disabled in minimal mode), appends `cf_edge_ms` to the CSV and chart history, exposes `cfRouteWho` in `/api/state`, and tracks independent 30 s windows and 30 min rolling baselines for both targets in `CfRoute()` so `CLOUDFLARE ROUTE DEGRADED` catches split routing (e.g. `1.1.1.1` staying fast on a local PoP while `162.159.x.x` app/WARP prefixes degrade). Header and inline comments updated.
- `tools/dashboard.html`: shows which Cloudflare target(s) degraded in the **Cloudflare slow** subtitle, adds `Edge` RTT to the chart hover tooltip, and fixes the stale firewall comment in the header.
- `tools/snapshot.ps1`: adds `162.159.192.1` to snapshot ping probes and `tracert`.
- `README.md`, `AGENTS.md`: synced Cloudflare route check, minimal mode, and log-analysis notes.
- Checked: `tools/build.ps1` builds clean (`netbug 2.0.7.0`, routers list embedded); `tools/snapshot.ps1` parses with 0 errors; `tools/dashboard.html` script passes `node --check`.

## 2026-12-05

### 02:00: `8df16db` v2.0.6: LAN dashboard without a manual firewall rule
- `tools/netbug.cs` (`Version` `2.0.6`): at start netbug adds the inbound Windows Firewall rule for TCP 8787 (delete-then-add, all profiles, idempotent), so other devices reach the dashboard as the README says. Header comment updated.
- `README.md`: the LAN viewer note now says netbug adds the rule.
- **Machine:** this laptop updated to v2.0.6 at 02:00:05 through the lone-exe install path; the task runs `C:\ProgramData\netbug\netbug.exe`, the rule is enabled and the dashboard answers.
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.6, `netbug.exe` sha256 `49c74c34d015070f83ffcbaa506699624de2fec17f52c5ee4d9dfc6635a1866c`.

## 2026-11-30

### 14:09: `62601a0` README trust and diagnostic scope
- Clarified the IPv4 ARP observation/pinning trust boundary, incident-export privacy and the environment-dependent footprint estimates.
- Corrected the updater description to match `tools/netbug.cs`: SHA-256 is checked when GitHub supplies a digest; the assembly name/version check is not publisher authentication.
- Documentation only; no program behavior, release, machine state or measured result changed. Exact README content re-fetched after PR #1 merged. This tracking entry was added afterward without rewriting the published commit.

## 2026-11-23

### 07:23: `70062da` v2.0.5: update check every 15 min in minimal mode too
- `tools/netbug.cs` `UpdateLoop`: the GitHub release check runs every 15 min in minimal mode too (was every 6 h). Header, minimal mode and update comments, and the `minimal mode on` event line updated. `Version` `2.0.5`.
- `tools/dashboard.html`: the System tab says "checks every 15 min" in any mode.
- `README.md`: Minimal mode (kept list) and Updates.
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.5, `netbug.exe` sha256 `dfe4619c6b20e5d58c17ac022895f47cf2be412a20bda126781240f45b7fe2ff`.

### 06:21: `d06eb48` v2.0.4: Cloudflare usual time learns again after 2 h degraded
- `tools/netbug.cs` `CfRoute`: the usual time stays frozen during a degradation (v2.0.3) only for the first 2 h (`CfRelearnAfter` 7200 s); then it learns again, so a route that is slower for good becomes the usual within ~30 min more and **Cloudflare slow** ends instead of staying on until a network change or restart. `Version` `2.0.4`.
- `README.md`: what the states mean, Cloudflare route degraded.
- Release notes: v2.0.4 and the v2.0.3 page (renamed **netbug v2.0.3**) get back the install/update/uninstall header and the full "New in…" history (v2.0.2's notes had dropped everything before v2.0.2), with a plain-language v2.0.3 section.
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.4, `netbug.exe` sha256 `f94a6dbc09b3ea0b2221ea371fbeb4704433e8b3677d0640e5ab0d66a6078b8e`.

### 06:14: `90672c0` v2.0.3: second audit pass and live UI fixes
From the second full line-by-line audit plus live browser inspection (`tools/netbug.cs` `Version` `2.0.3`, `tools/dashboard.html`, `tools/snapshot.ps1`, `tools/arpwatch.ps1`, `README.md`):
- **Logger & protection (`tools/netbug.cs`):**
  - **Serialized API mutations:** `Pin()` and `Unpin()` coordinate with `Detect()`, `WaitForCheck()`, `UpdateLoop()`, and `Health()` via `pinBusy` under `fixLock`; `POST /api/fix/uninstall` guards against concurrent uninstalls (`uninstalling`) and active updates (`updBusy`), and `InstallUpdate()` refuses to start while uninstalling; `auto`, `announce`, and `/api/minimal` update flags and call `SaveSettings()` together under `settingsLock`.
  - **ARP watch accuracy & serialization:** `Snapshot()` and `ArpWatchStart()` capture `OwnMac` alongside `gw`/`me` instead of reading `cur.Ni` live after waiting on `pktmonLock` (preventing false laptop-IP spoofing alerts on adapter switches); overlapping `ReportClaims()` calls serialize under `reportLock`.
  - **Updater & router check fixes:** fixed `UpdateLoop()` falling into the repo-build log branch when a portable install enters the 1-hour failed-update backoff; `Detect()` writes `chosen` from the current test instead of stale `verifiedMac` so a failed single-MAC test never highlights green.
  - **Cloudflare & UDP stability:** `CfRoute()` freezes `cfHistory` and `cfBase` while `cfBad` is active so prolonged degradations do not drift the baseline up; `StunLoop` bumps `stunGen` on socket resets so `Run()` clears `lastMapBy` instead of logging false NAT mapping changes, skips writing `udpMap` if minimal mode turned on mid-probe, gates CSV/JSON `map` on `!minimal`, and closes broken sockets in `StunProbe()`'s generic `catch`.
  - **Monotonic durations & synchronization:** migrated remaining duration/sleep checks (`TrackOutage`, `LoopGap`, `CfRoute`, `PersistentTcpLoop`, `Detect`, `Health`) to `Mono()`; synchronized `pubIp`/`pubIpAt` (`pubLock`), `updCheckedAt`/`updFailedAt` (`updLock`), and `lastDetect` (`fixLock`); `RingLoop()` kills hung `pktmon.exe` after `WaitForExit(5000)`; `LocalHost()` accepts case-insensitive `localhost` and IPv6 `[::1]`; `/api/export` rejects non-localhost/non-POST or busy requests before queueing a task; `PickInterface()` matches `GigabitEthernet`/`FastEthernet*` via `IsEthernet()` consistently with `IfType()`.
- **Dashboard (`tools/dashboard.html`):**
  - **Action errors & Uninstall state:** routed `/api/fix/update/*` and `/api/fix/uninstall` errors to `#up-err` on the **System** tab, persisted Protection and System action errors across 2 s polls until the next action, disabled **Uninstall** during active updates (`u.busy`), and restored its `"Uninstall"` label if refused or errored.
  - **Chart, polling & events:** floating tooltip now hides when moving into the right-hand Y-axis gutter; backward clock steps reset `since` and `hist` instead of freezing the chart/probes; hidden-tab `fastFix` interval no longer re-arms from in-flight responses; `events.log` rotation resets unread alerts instead of inflating the badge.
  - **Live UI & a11y fixes:** removed `#log` top padding (`padding: 0 0 10px`) so sticky `.day` headers sit flush with no peeking lines; added `"No matching events."` empty state; eliminated the native horizontal scrollbar inside the mobile (`390px`) tab pill bar (`scrollbar-width: none` + narrower `<= 520px` padding); added `aria-pressed` to chart series pills and keyboard access (`role="button"`, `tabindex="0"`, `Enter`/`Space`) to clickable overview tiles.
- **Scripts & docs:**
  - `tools/snapshot.ps1`: added `-OwnMac` parameter (passed by `netbug.exe`, with `(own MAC unknown)` fallback), switched the 15 s capture floor to `Stopwatch`, and skipped adapters missing a baseline counter read.
  - `tools/arpwatch.ps1`: guarded short fractional timestamps against `.Substring` out-of-range errors and moved `.etl.txt` / `.etl` cleanup into `finally`.
  - `README.md` & `tools/netbug.cs`: synced remote-viewer Minimal popover note, **Install \<version\> now** button name, and comments (`"Off"`, `"Keep router updated"`).
- Checked: `tools/build.ps1` builds clean (`netbug 2.0.3.0`, all 5 resources embedded); all 4 `.ps1` scripts parse with 0 errors; dashboard JS passes `node --check`; all UI fixes verified live in browser across `1280×800` and `390×844` with `0` console errors.
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.3, `netbug.exe` sha256 `4456a2b2792a912bda157a19293be96dd47804ad2b79734c7a74371cba26c610` (matches GitHub's listed digest).

## 2026-11-22

### 23:14: `84dcb10` v2.0.2: full repo-wide audit fixes
From a full line-by-line audit of the repo (`tools/netbug.cs` `Version` `2.0.2`, `tools/dashboard.html`, `tools/snapshot.ps1`, `tools/arpwatch.ps1`, `tools/build.ps1`):
- **Logic bugs (`tools/netbug.cs`):**
  - **Monotonic clock everywhere:** round pacing (`sleep`), minimal-mode 8.8.8.8 `budget`, background probe `left` wait, lag durations (`lagStartMono`/`lagLastBadMono`), 30-minute ARP alert expiry (`gwAlertAtMono`), dashboard memory refresh (`dashMemAt`), and persistent-pin cache (`pinCacheAt`) now use `Mono()` instead of `DateTime.Now`, so stepping the system clock backwards can no longer freeze the main loop or stick alerts/caches.
  - **Per-network trust on sleep/wake & hidden-SSID Wi-Fi:** `LoopGap()` now marks a network event (`MarkNetEvent()`) so waking onto another network with the same gateway IP bumps `netGen`; SSID changes bump `netGen` without requiring a 60 s network-event window; `arpTask` waits while a post-event WMI `NetProfile` lookup is in flight so the new router's MAC isn't judged under the old generation.
  - **Minimal-mode 8.8.8.8 fallback:** when a 1.1.1.1 timeout leaves under 100 ms in the round, `gMs` stays `-2` (unmeasured) instead of faking `-1`, and `internet` fails only when `cfMs == -1 && gMs == -1` (no false 1 s outage or fake `g_ms=-1` CSV entry).
  - **Router check isolation:** `CfRoute` is skipped while `fixBusy` is true so intentional ARP swaps don't pollute the Cloudflare degradation window; `failStreak` resets when a check starts outside an outage so a lone pre-check blip can't stitch into a backdated outage.
  - **Adapter removal mid-round:** `ni.GetIPv4Statistics()` is caught so an unplugged adapter triggers a rescan (`ifDirty = true`) instead of aborting the round with a `netbug error:`.
  - **GitHub SHA-256 digest extraction:** `AssetDigest()` parses the enclosing asset JSON object (handling any key order and nested objects like `"uploader"`), instead of a fragile positional regex.
  - **Formatting:** `GATEWAY MAC CHANGED` prints `?` when `lastGwMac` is empty.
- **Race conditions & reliability (`tools/netbug.cs`):**
  - `WaitForCheck()` now sets `exiting = true` under `fixLock`; `InstallUpdate()` runs `WaitForCheck()` before swapping `netbug.exe` on disk and resets `exiting` under `fixLock` on failure; `Health()` resets `exiting` and resumes the ring if `Restart()` throws.
  - `NetNow` carries `Gen` and is published after `CheckNetwork()`, so `Detect()` and `FixStatus()` never read a new network with an old generation.
  - Cross-thread state synchronized: `VerifiedMacFor` under `fixLock`, `UpdateAvailable`/update fields under `updLock`, `announceSeenAt`/`announceSeenFrom`/`gwAlertAtMono` under `watchLock`, `SaveSettings`/`LoadSettings` under `settingsLock`, `dashMemMb`/`dashMemAt` under `memLock`, `gwMac`/`gwArp` `volatile`, `lastNetEventMs` via `Interlocked`.
  - `DashboardLoop()` serves requests concurrently (capped at 16 via `SemaphoreSlim`) so slow remote clients or synchronous `netsh` calls never stall other polls.
  - `RingLoop()` backs off exponentially (5 s → 60 s) and logs when `pktmon` exits within 5 s, preventing a silent 4-process/s spawn storm.
  - `Export()` skips `RingPause()` in minimal mode and caps the POST body read at 512 bytes; `PersistentTcpLoop()` caps response headers at 16 KB; `TcpConnect()`/`PersistentTcpLoop()` observe faulted `ConnectAsync` tasks on timeout; `PingFrom()` guards against `INVALID_HANDLE_VALUE`; `RegisterTask()` uses a unique temp XML filename; `Unpack()` checks for null resources; `EventsJson()` short-circuits when `from == len`; remaining manual JSON builders migrated to `Jw`; stale comments updated.
- **Dashboard (`tools/dashboard.html`):**
  - `Traffic & UDP` tile: port-count badge highlights on `udp_high` (`>= 3000` ports) instead of TX/RX blackhole; the `↓` RX packet count highlights red when `tx > 15 && rx <= 2`.
  - `Recent activity` tile: `Open log →` stays neutral (turns red only on unread alerts); ARP watch warn/bad tint moved to the **Router & ARP** tile.
  - **Protection** & **System** tabs use `f.minimal` from `/api/fix` (eliminating desync with `/api/state`), **Protection** tab badge shows `!` during active `gwAlert`, and toggling Minimal mode immediately refreshes `/api/state` and `/api/fix`.
  - Chart hover tooltip now includes `TCP`; `pointermove` is throttled with `requestAnimationFrame` and fill gradients are built once per series.
  - **Events** tab hides empty `.day` headers under `Alerts`/health/search filters, re-pins scroll on `All`/`Alerts` when following, parses UTC offsets for exact `ago` times, and guards non-dated lines.
  - Uninstall double-click clears its arming timer and disables the button while uninstalling; Minimal popover closes on `Escape`; added `aria-selected` and `role="tabpanel"`.
- **Scripts:**
  - `tools/snapshot.ps1`: guards null `$gw` in `pktmon filter add`, `ping`, and `Resolve-DnsName`; reads adapter counters for all `Up` adapters instead of hardcoding `'Ethernet|Wi-Fi'`.
  - `tools/arpwatch.ps1`: handles missing `etl2txt` output cleanly and fixes 5 ms dedup across midnight rollover.
  - `tools/build.ps1`: checks output filename before compiling so custom `-Out` paths compile once instead of twice.
- Checked: `tools/build.ps1` builds clean (`netbug 2.0.2.0`, all 5 resources embedded); all 4 `.ps1` scripts parse with 0 errors; dashboard JS passes `node --check`.
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.2, `netbug.exe` sha256 `39305fd099eca79bdeee227900928420841993f14e4bf11629638fbaf3871277` (matches GitHub's listed digest).

### 22:13: `e6dfeaf` v2.0.1: steady Live tiles, sage green
- `tools/dashboard.html`: the four Live tiles are built once and only their values update (before, the whole block was rebuilt almost every second, so a click on a copy chip or a tile could land on a replaced node and do nothing). A copied value shows "Copied …" for 0.9 s.
- `tools/dashboard.html`: OK green `--ok` is now muted sage `#8fbf8a` (was emerald `#34d399`, against the design rules); `AGENTS.md` design rules name the status colours.
- `tools/netbug.cs`: `Version` `2.0.1`.
- Checked: page script passes `node --check`; the page rendered in headless Edge against the live netbug fills every tile.
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.1, `netbug.exe` sha256 `bbd284774fc11ebb08f78c4bf9f73f2f2503219447c30948d6a84cb61480e347`.

### 22:01: `052f3e7` stale control names after the redesign
- Old control names left by the v2.0.0 redesign: `README.md` How it works (**Keep router updated**), `tools/netbug.cs` comments in `Serve` (Protection and System tabs) and the update section (the System tab's "Install <version> now"). Comments only, no behavior change, no rebuild.

### 21:56: `0dae9a9` v2.0.0: full dashboard UI redesign
- `tools/netbug.cs`: `Version` `2.0.0` (embeds the redesigned `tools/dashboard.html`).
- Release https://github.com/tariqaq/netbug/releases/tag/v2.0.0, `netbug.exe` sha256 `0d09ecf581cdfa85d8e685c2b5b6e08bad83a47f9e361bf754bcbb3118848673` (matches GitHub's listed digest; all five resources embedded).

### 21:51: `f68c648` dashboard UI redesign and theme rules
- `tools/dashboard.html`: redesigned as a matte dark-graphite tabbed desktop-app shell (`#0c0c0c` / `#151515`) with centered pill navigation (**Live**, **Protection**, **Events**, **System**) and a top-right **Minimal** popover available to every viewer.
  - **Live**: unboxed status headline with live Gateway/Cloudflare ms, full-bleed 5-minute latency chart with series toggles and cursor-tracking hover tooltip, unboxed 6-probe strip, and 2×2 overview tiles (click IPs/MACs to copy; click Router/Activity to jump to those tabs). Removed pulsing status dots and prose walls under switches.
  - **Protection** & **System**: grouped settings rows with tactile switches, collapsed "How router protection works" disclosure, update progress bar, log zip export and double-click uninstall.
  - **Events**: full-height log viewer with All/Alerts filter, health toggle, live search, and unread alert badge for new alerts.
- `AGENTS.md`: added **DASHBOARD DESIGN & THEME** rules enforcing the matte dark-graphite palette, sentence-case typography, zero decorative dots / prose clutter, app-shell navigation, and offline API integrity.
- `README.md`, `tools/netbug.cs` (header comments): synced dashboard tab names, headlines and control labels with the redesign.
- Checked: `tools/build.ps1` builds clean with all embedded resources; dashboard script passes `node --check`.

### 19:32: `3923ba0` v1.0.19: router protection off on a phone tether
- On a phone's USB tether or a mobile broadband adapter, all of router protection is off: Check now, Test and pin, Pin, the **Auto-detect the real router** and **Keep the router updated** switches (refused by `/api/fix`, `TetherOff`), and the MAC announce sends nothing. The switches keep their settings for other networks; Unpin still works. `tools/netbug.cs`.
- Page: on a tether those rows and the Router MAC picker are greyed out, each note says "Off on a phone tether". `tools/dashboard.html`.
- README: Minimal mode and Router protection sections.
- Release https://github.com/tariqaq/netbug/releases/tag/v1.0.19, `netbug.exe` sha256 `2bd4b88c2f3cc8a4eca53e9223609a68715bdd231cc16db387b1ab9942d5ab4d`. Not tested live on a tether yet.

### 19:16: netbug re-enabled on the user's request
- **Machine:** from an elevated prompt the user approved, `schtasks /Change /TN netbug /ENABLE` and `schtasks /Run /TN netbug`: task `Running`, netbug v1.0.18 up and the dashboard answering on port 8787. The hostel gateway pin still reads `static`.

### 05:21: netbug stopped on the user's request
- **Machine:** `schtasks /End /TN netbug` and the netbug process (v1.0.18) killed; no netbug or pktmon running since. The task was then disabled from an elevated prompt the user approved (`schtasks /Change /TN netbug /DISABLE`, plus `pktmon stop`): status `Disabled`, so it doesn't start at logon or restart. Undo: `schtasks /Change /TN netbug /ENABLE` (admin), then `schtasks /Run /TN netbug`.
- **Machine:** no ARP pin on the hotspot interfaces (Ethernet 4 tether and Wi-Fi gateways are learned, dynamic); the only pin is the hostel gateway on `Ethernet 7` (set by hand 10-28), left as is. No `netbug.arptest` leftover.

### 02:40: `27f512e` v1.0.18: second audit fixes
From a second full read of the repo. `tools/netbug.cs` (`Version` 1.0.18):
- **Logic:**
  - Moving between two networks with the same gateway IP (e.g. two `192.168.1.1` routers) raised `GATEWAY MAC CHANGED` (red for 30 min, snapshot) and later `ARP SPOOFING DETECTED` against the new router: the trusted MAC was kept per gateway IP only. Now each network has a generation (`CheckNetwork`: another adapter, gateway IP, or Wi-Fi name / network profile within 60 s of a Windows network event; an ARP attack changes none of these). The trusted MAC, the last check's verified MAC, the ARP history and the Cloudflare usual time belong to one generation; a gateway MAC read started on the previous network is dropped.
  - Install update now, Uninstall and the health restart could exit during a router check, leaving a test MAC as a static ARP entry (no internet until a reboot, and the next netbug trusted it). They now wait for the check (`WaitForCheck`; no new check starts meanwhile); the page greys both buttons during a check. While MACs are tested, the original entry is noted in `logs\netbug.arptest`; the next start or `--uninstall` puts it back (`RestoreArpTest`).
  - The ARP history was trimmed only when new frames arrived, so after minimal mode or a quiet spell, hours-old frames were judged by the ARP watch and counted by the Router MAC list. Every reader now takes only the last 15 min (`RingRecent`, `RingTake`); a new network clears it.
  - Check now during a snapshot heard nothing (the snapshot pauses the capture) and the snapshot's probes measured the swapped entries. No check starts while a snapshot runs (`snapRunning`, under `fixLock`); the page says so and greys the buttons.
- **Design:**
  - DNS check: the gateway first, then the adapter's own DNS servers (last good one first), so a router that doesn't answer DNS isn't a permanent outage.
  - Check now is refused in minimal mode (the ARP capture it listens to is off); Test and pin still works. The page says why.
  - A router check's seconds are tagged `router_check` in `fail`, never start or end an outage, and aren't lag; the page shows "A router check is running".
  - Minimal-mode snapshots at most every 10 min.
- **Efficiency:** the network profile (WMI) is read on a new interface or a Windows network event, else every 5 min (was every 10 s). CSV rows go to 1 s only for outage-type failures, lag and router checks (not gateway-only loss, high UDP use or a slow Cloudflare route). The persistent pin (`netsh`) is cached 5 min, emptied on pin, unpin and any entry-type change. `Run()` is split (`TrackOutage`, `CheckNetwork`, `JudgeGateway`, `UpdateMinimal`); the page JSON is built by name (`Jw`) instead of 29 positional slots; the delete-at-reboot code is shared; the Router protection notes are written only by the script.
- **Small bugs:** DNS/TCP/UDP showed and logged `0` before their first reading (start-up, leaving minimal mode): now `NotYet` (empty in the CSV, "–" on the page). Overlapping update checks no longer end "Checking…" early (`updChecks` counter); the release tag, URL and SHA-256 are stored together. The active interface, IP and gateway are published as one object (`cur`), so other threads never mix old and new. In minimal mode 8.8.8.8 gets only what's left of the second after a failed 1.1.1.1 ping (both are asked together while it keeps failing), so rounds stay 1 s.
- **Text:** `events.log` moves to `events-<time>.log` at 20 MB (it was never trimmed, though README said 30 days / 500 MB); README and AGENTS say which CSV readings repeat or are empty in minimal mode, and explain `router_check` and the per-network trust.
- `tools/dashboard.html`: `router_check` fail name (orange), "–" for no reading yet, Check now / Test and pin / Install / Uninstall disabled when netbug would refuse them, chart legend.
- Checked: builds clean; the page script passes `node --check`. Not run live before release (this shell isn't elevated); a build that can't start is rolled back by the updater. Released as v1.0.18; the asset's listed SHA-256 (`99e1de1f…`) matches the build.

### 02:21: `2374fc9` stale comments and docs
A full pass over every comment, the page text, README and AGENTS against the code. No behavior change; the two changed strings ship with the next release.
- `tools/netbug.cs`: header: minimal mode's 60 s tether hold, 8.8.8.8 still pinged when 1.1.1.1 fails, the update check every 6 h in minimal mode, router tests refused on a tether, the Cloudflare usual time learned on each network. `DashboardLoop` comment lists `POST /api/minimal`. The ARP watch comment no longer says only a phone tether turns the capture off (the manual switch does too); the router check comment's order is fixed. The `minimal mode on` event says "the regular 8.8.8.8 ping (now only when 1.1.1.1 fails)"; the tether refusal reads "Off on a phone tether: ...".
- `tools/dashboard.html`: chart legend "Orange: lag or slow Cloudflare route" (it said only "local lag"); Minimal mode text says Google is still asked when 1.1.1.1 fails.
- `README.md`: DNS retried every second while failing (minimal mode too); updates checked 2 min after start; `events.log` lists minimal mode lines; "How it works" adds the MAC announce, the public IP, the retry of failed DNS/TCP and when the ARP capture is judged; the repo layout lists `AGENTS.md`.
- `AGENTS.md` LOG ANALYSIS step 3: minimal-mode snapshots have no capture, `.ring.txt` or probes.
- Left as is: the `REDACTED_*` reports are dated records (the handoff's "Running v1.0.6" is as of its writing).
- Checked: builds clean; the page script passes `node --check`.

### 02:16: `463c6f6` v1.0.17: audit fixes
From a full read of the repo. `tools/netbug.cs` (`Version` 1.0.17):
- **Logic:**
  - Minimal mode retried a failed DNS query only every 10 s while the failure counted every second, so one lost reply on 4G became an outage of up to ~10 s (likely the `[dns]` outage at 01:52:34). It's retried the next second again, as in normal mode.
  - The Cloudflare route check's usual time carried over between networks (and over a restart during a degradation): a slower network then looked degraded for up to ~30 min, a faster one hid real trouble. It's learned again on every new interface or gateway (`CfReset`); a running degradation ends with `Cloudflare route check restarted: the network changed`.
  - The UDP probe's first seconds counted as an outage at start-up (e.g. 11-20 16:27:18). UDP failures count only 10 s after start-up, a new interface or leaving minimal mode.
- **Design:**
  - A tether that drops out with no other network taking over keeps minimal mode on for 60 s (`phone tether, <adapter> (gone, waiting 60 s)`), so a blip doesn't restart pktmon and reopen every probe on a shaky link.
  - Check now and Test and pin are refused on a phone tether (each test cuts the connection; the phone is the router). `/api/fix` gains `tether`; the page disables both buttons and says why.
  - Update checks run one at a time (`updCheckLock`): the 15-minute loop and the page's button could write the cached reply and ETag at once.
- **Efficiency:**
  - `KnownHere` keeps its answer 30 s (it scanned the whole ARP ring with the regexes on every 2 s Router protection poll); Check now still asks fresh.
  - The ARP ring is trimmed in batches (oldest 30 s past the cut, or 1000 over the cap), not on every frame.
  - `UDP NAT mapping changed` is no longer logged when the interface changes (another network has another public ip:port).
- **Text:** "Discord, Claude and other Cloudflare-hosted services" → "Discord and other ..." in the event line, the page and the README (claude.ai is on Anthropic's own network, `160.79.104.10`, not Cloudflare).
- `tools/dashboard.html`: Minimal mode text lists the public IP and update checks and the 60 s hold; tether note and disabled buttons in Router protection.
- `README.md`: minimal mode (60 s hold, no router tests on a tether), "How it works" notes what minimal mode stops. `AGENTS.md` LOG ANALYSIS step 4: the `minimal` column.
- Checked: builds clean; the page script passes `node --check`. Released as v1.0.17; the asset's listed SHA-256 (`e0e0e44b…`) matches the build.
- **Machine:** v1.0.16 installed from the page at 02:06:22; no pktmon running in minimal mode since.

### 02:05: `890f7fa` v1.0.16: minimal mode really stops pktmon at start-up
- `tools/netbug.cs` (`Version` 1.0.16): at start-up the ARP capture thread could start `pktmon` just before the first round turned minimal mode on, and the one `pktmon stop` sent then (while pktmon was still starting) did nothing: the capture kept its ~515 MB. `StopRingForMinimal` now stops it in the background, kills a pktmon still running 10 s after the stop, and is retried every 10 s while minimal mode is on and a capture runs. Builds clean; released as v1.0.16, the asset's listed SHA-256 (`383a85fe…`) matches the build.
- **Machine:** v1.0.15 installed itself at 02:00:25 (automatic, its first check 2 min after start); `auto=0` stayed off. A pktmon (PID 2736, 515 MB private, started 02:00:29) was running in minimal mode: the bug above.

### 01:59: `47c3148` v1.0.15: auto-detect no longer switches itself on
- `tools/netbug.cs` (`Version` 1.0.15):
  - Bug from v1.0.12: `LoadSettings` matched `auto=1` anywhere in `netbug.settings`, so the new `minimal_auto=1` line turned **Auto-detect the real router** on at every start although the file said `auto=0`. Settings are now read as whole `key=value` lines. (Minimal mode kept it from running on the tether meanwhile.)
  - Auto-detect never runs on a phone tether, even with minimal mode off, and turning the switch on starts no check in minimal mode or on a tether.
  - Comment: the router check section describes auto-detect.
- `tools/dashboard.html`, `README.md`: auto-detect is off by default and never runs on a phone tether or in minimal mode.
- Checked: builds clean; the page script passes `node --check`. Released as v1.0.15; the asset's listed SHA-256 (`3955d8d7…`) matches the build.
- **Machine:** the user installed v1.0.13 (01:50) and v1.0.14 (01:58); ran a manual router check on the tether (01:51, real router = the phone) and pinned it (01:53).

### 01:56: `b858f0f` v1.0.14: clearer minimal mode reason
- `tools/netbug.cs` (`Version` 1.0.14): the reason shown on the page and in the `minimal mode on (...)` line is now `manual switch`, `phone tether, <adapter>`, or both joined by `+` (was "switched on on the page" / "phone tether '<adapter>'", and only one of them when both applied). Builds clean; released as v1.0.14, the asset's listed SHA-256 (`40498c42…`) matches the build.

### 01:48: `2feb692` v1.0.13: page in sync with minimal mode
- `tools/dashboard.html`: while minimal mode is on, **Auto-detect the real router** and **Keep the router updated** say they're paused (the announce note drops its "N sent" count), and **Logs and updates** says the release check runs every 6 hours, not every 15 minutes. The switches keep their settings.
- `tools/netbug.cs`: `Version` 1.0.13 (the page is embedded in the exe).
- **Machine:** the user installed v1.0.12 at 01:46:22 (SHA-256 checked); minimal mode came on by itself for the phone tether (`Ethernet 4`, Samsung RNDIS), then by the page switch at 01:46:45; `pktmon` stopped; 1.1.1.1 every 2 s, Google/TCP/UDP off.
- Checked: builds clean; the page script passes `node --check`. Released as v1.0.13; the asset's listed SHA-256 (`0b7d3eb7…`) matches the build.

### 01:43: `691015c` v1.0.12: minimal mode for mobile data
- `tools/netbug.cs` (`Version` 1.0.12), new "minimal mode" section:
  - On by the page's switch, or by itself (switch on by default) when the active interface is a phone's USB tether (RNDIS / NCM / Apple description) or a mobile broadband adapter. Both switches saved in `netbug.settings` (`minimal=`, `minimal_auto=`).
  - On the internet only: 1.1.1.1 every 2 s (every second while it fails, plus 8.8.8.8 to confirm a failure), DNS every 60 s (10 s while failing), public IP every 30 min, update check every 6 h. The gateway ping stays every second.
  - Off: TCP connect, persistent TLS connection (closed), UDP/STUN (socket closed; on leaving, the new socket's port isn't logged as a NAT change), the regular 8.8.8.8 ping and the Cloudflare route check (a running degradation is ended with a "paused" line), MAC announce, the ARP capture (`pktmon` stopped, its ~515 MB freed), the automatic router check, snapshot capture and probes.
  - `events.log`: `minimal mode on (<why>)` / `minimal mode off`, and every switch change with the requesting device's IP.
  - `POST /api/minimal?on=&auto=` from any device that can open the page; needs the `X-Netbug-Minimal` header, so other websites can't flip it (CORS preflight never allowed).
  - CSV: new last column `minimal` (header changed: the running day's CSV is moved to `-old-<time>.csv`); unmeasured `cf_ms`/`g_ms`/`tcp_ms`/`udp_ms` are empty. `/api/state` gains `minimal`, `minimalWhy`, `minimalOn`, `minimalAuto`; unmeasured chart values are -2.
  - The lag check counts only real ping losses (-1), not unmeasured values.
- `tools/snapshot.ps1`: `-Minimal` skips the capture, pings, DNS, TCP tests and tracert.
- `tools/dashboard.html`: Minimal mode panel for everyone (state with the reason, both switches); readouts show "off" for what isn't measured.
- `README.md`: Minimal mode section, dashboard table, updates, CSV, footprint, control API.
- Checked: builds clean; `snapshot.ps1` parses; the phone tether here (`SAMSUNG Mobile USB Remote NDIS Network Device`) matches the tether check. Not yet run live. Released as v1.0.12; the asset's listed SHA-256 (`0a3f981f…`) matches the build.

## 2026-11-20

### 07:34: `ffdd42a` video sources off GitHub
- `.gitignore`: everything under `video/` except top-level `.mp4` files (replaces the separate `node_modules/`, `out/`, `.venv/`, `data.local.json`, `scripts/__pycache__/` lines). The 79 source files (Remotion/kinetograph code, narration, voice clips, scripts, plans, `video/README.md`) are untracked; they stay on disk and in git history. Only `video/incident-v4-redacted.mp4` stays published.
- `README.md`: repo layout row for `video/` no longer links the untracked `video/README.md`.

### 07:30: `677a05d` v1.0.11: network profile name as Wi-Fi name fallback
- `tools/netbug.cs` (`Version` 1.0.11): the active interface's Windows network profile name (WMI `MSFT_NetConnectionProfile`, what `Get-NetConnectionProfile` shows; no location access needed) is read in the background on a new interface and every 10 s (~120 ms per query, never on the main loop). New CSV column `net_profile` at the end (the header changed, so a running day's CSV is moved to `netbug-<date>-old-<time>.csv`), `netProfile` in `/api/state`, and an `events.log` line `network profile (...): 'a' -> 'b'` on change. `ssid` stays WLAN-API only.
- `tools/dashboard.html`: on Wi-Fi with no SSID (Windows 11 24H2+ hides it without location access) the Interface reading shows the profile name, marked "Windows network name, SSID hidden".
- `tools/build.ps1`: references `System.Management.dll`.
- `README.md`: the dashboard note and the `ssid`/`net_profile` columns.
- Checked: builds clean; the WMI query returns this laptop's profile name for the Ethernet adapter. A wired network can carry a Wi-Fi profile's name when both sit behind the same router (seen here), so the name is labelled as Windows', not as the SSID. The Wi-Fi fallback itself can only be checked on Wi-Fi. Released as v1.0.11; the asset's listed SHA-256 (`9b974795…`) matches the build.

### 07:20: Machine: netbug 1.0.9 -> 1.0.10
- **Machine:** the user installed v1.0.10 from the page at 07:18:49 (SHA-256 checked); running under the logon task (`Running`). MAC announce at ~1/s (51 in the first minute).

### 07:15: `278425b` v1.0.10: update progress bar, safer updater, README rewrite
- `tools/netbug.cs` (`Version` 1.0.10), updater:
  - Download read in 64 KB blocks with progress (`updPct` 0-100, `pct` in `/api/fix` `update`); steps shown as one line: connecting, `Downloading netbug <tag>: x of y MB`, SHA-256 check, build check, replacing netbug.exe, restarting.
  - A download over 64 MB, or shorter than its announced length, fails.
  - If the new build can't be started after the swap, netbug.old.exe takes netbug.exe back and netbug keeps running (before: netbug.exe was left as the new build and every later update failed deleting the running netbug.old.exe). A failed install also resumes the ARP capture and releases its lock.
  - A release whose install failed is retried automatically after 1 h, not every 15 min (the page's button still tries at once).
  - Comments: header mentions the progress bar; Main's mutex comment points at `Restart`.
- `tools/dashboard.html`: progress bar (an animated bar when the size isn't known) and a step line under Logs and updates; "Waiting for netbug <tag> to start" while it restarts; `/api/fix` polled every 0.5 s during an update and each status poll waits for the previous one.
- `README.md`: rewritten short, for someone using the page: install, what the dashboard says, router protection, updates, logs, uninstall, footprint; developer notes at the end.
- `INCIDENT_2026-10-28_ARP_SPOOFING.md` §9 and `NETWORK_SCAN.md` (2026-11-04 entry): dated notes now say the ARP capture is read live and updates are checked every 15 min since v1.0.8; `REDACTED_*` regenerated.
- Checked: builds clean, all five resources embedded. Released as v1.0.10; the asset's listed SHA-256 (`a94ceb2e…`) matches the build.

### 07:10: Machine: netbug 1.0.8 -> 1.0.9; Cloudflare route degraded again
- **Machine:** the user installed v1.0.9 from the page at 07:05:30 (download 22 s, SHA-256 checked); running at 07:05:53, **under the logon task** (task `Running`): v1.0.8's restart through the task works.
- `CLOUDFLARE ROUTE DEGRADED` at 07:09:41 (1.1.1.1 median 16 ms vs usual 8, 20% loss; then ~23 ms with frequent loss while 8.8.8.8 answered in 1-2 ms and the gateway in 0 ms, pin `static`, no spoofing). Claude's API stalled for the user meanwhile (it is behind Cloudflare).

### 07:02: `3b7d9eb` v1.0.9: known routers only on their own network
- `tools/netbug.cs` (`Version` 1.0.9): a known router (built-in list) is offered in the Router MAC dropdown and tested by Check now only when it is present on the current network: the gateway's ARP entry is that MAC, or the ARP ring saw it answer for the gateway IP in the last 15 min (`KnownHere`). Before, a matching gateway IP was enough, so another network using the same private gateway address would have shown the hostel router's MAC. Check now adds the known routers after its 10 s listen. The list stays embedded in the exe.
- `tools/dashboard.html`, `README.md`: dropdown and Check now text match; footprint states pktmon's real-time buffer (~515 MB private, flat).
- Checked: builds clean, all five resources embedded. Released as v1.0.9; the asset's listed SHA-256 (`f8ebdcae…`) matches the build.

### 06:58: Machine: netbug 1.0.7 -> 1.0.8, WARP off
- **Machine:** the user turned WARP off at about 06:55 (the internet died again on it); the 06:55:57–06:56:23 outage in `events.log` is that switch. Internet readings measure the ISP route again from 06:56.
- **Machine:** the user installed v1.0.8 from the page at 06:57:15; running at 06:57:18, SHA-256 matches the release (`2364d307…`). Pin `static`, no `arpring-*` files. Task still `Ready`: this install ran v1.0.7's update code, which restarts outside the task; v1.0.8's relaunch through the task is first used by the next update. pktmon real-time process: 515 MB private memory, flat over 40 s (its capture buffer, not a leak). Nonpaged pool 2.0 GB (recheck later).

### 06:51: `fbab740` AGENTS.md: log-analysis step order
- `AGENTS.md`: the "if it matches while pinned / doesn't match" bullets moved back under step 3 (the outage signature); `26c7652` had put the new Cloudflare step 4 between them.

### 06:49: `26c7652` v1.0.8: audit fixes, Cloudflare route check, real-time ARP capture
- `tools/netbug.cs` (`Version` 1.0.8):
  - Restarts (an update, the health limit) go through the logon task: the old process starts `netbug.exe --relaunch <pid>`, which waits for it to exit and runs the task, so the new copy is covered by the task's restart-after-a-crash. Before, the restarted copy ran outside the task (seen after the 05:56 update: task `Ready` while netbug ran).
  - Rounds no longer stretch during outages: the DNS query, TCP connect and gateway MAC/ARP read run in the background; a round uses results that arrive within 900 ms. CSV rows and chart points are stamped with the round's start (when the pings went out), not the time the row was written.
  - `Event` and CSV writes never throw (a full disk or locked file lost the line but crashed the process from threads with no handler).
  - Active interface: the non-VPN adapter Windows routes 1.1.1.1 through, else wired, else any with a gateway. The "a VPN carries it" event (and the dashboard's red VPN reading, new `viaVpn` in `/api/state`) only fire when that route goes through a VPN adapter, not any other adapter. The route lookup is folded into the interface scan (one adapter enumeration, not two).
  - Schedules, the sleep-gap check, the 60 s snapshot limit, the fast-row window and auto-detect timing follow a monotonic clock (`GetTickCount64`), so a system time change can't freeze or bunch them.
  - TCP probe: the host lookup no longer blocks the main loop (a failed lookup retries after 10 s), and `1.1.1.1:443` is tried when `github.com:443` fails: `tcp` fails only when both do.
  - SSID from the WLAN API (`WlanQueryInterface`, by adapter GUID) instead of `netsh` on the main loop: no process, any Windows language, UTF-8 names.
  - Snapshot: killed (and its capture stopped) if still running after 5 min; the 60 s limit is checked under a lock (two threads call it); `snapshot.ps1` gets `-Gw`/`-Me` from netbug.
  - Shared `Random` only under a lock (DNS and STUN IDs from two threads).
  - Outages count from the first bad second; `OUTAGE START [..] since HH:mm:ss`, `OUTAGE END after N s (from-to)`. Before, an outage was dated from its second bad second and could show "after 0 s".
  - New Cloudflare route check: 1.1.1.1 losing 20%+ of its pings or its median at 2x its usual (10th percentile over 30 min) and +5 ms, over 30 s while 8.8.8.8 answers, logs `CLOUDFLARE ROUTE DEGRADED` and `Cloudflare route back to normal` (after 60 s good). Fail code `cf_route` (not an outage) gives 1 s rows meanwhile; `/api/state` has `cfRoute`.
  - ARP ring: `pktmon` in real-time mode, read line by line (no `arpring-*.etl` files, no per-minute stop/start/etl2txt, no 1 s blind gap each minute). Leftover `arpring-*` files are deleted at start.
  - Low items: three reused `Ping` objects; IP Helper tables re-read when they grow between the size query and the read; process names cached (10 min); ARP regexes built once per gateway/IP pair; NAT mapping changes judged per STUN server; public IP request with a 15 s timeout and no proxy, shown in the CSV/page only while under 15 min old; size cap logs only when it deleted something (or once when stuck); one size-cap run at a time.
  - Updates: every 15 min (was 6 h) with the last ETag (an unchanged release is an empty 304); the download must match the SHA-256 GitHub lists for the asset.
  - Router MAC dropdown (`/api/fix` `known`): also lists the pinned MAC ("pinned now") and the last check's MAC. The announce status has `seenFrom` (the period the last capture check covered).
- `tools/dashboard.html`: Cloudflare-route status (orange) and chart shading; VPN reading uses `viaVpn`; announce text names the period; netbug's own error lines red, `CLOUDFLARE ROUTE DEGRADED` orange; update text says 15 min; polls wait for their previous request; comments on firewall access and the chart corrected.
- `tools/snapshot.ps1`: `-Gw`/`-Me` parameters; the capture is kept as `.etl` only (no `.pkt.txt`, ~10x smaller); this laptop's MAC from the adapter holding `-Me`.
- New `tools/build.ps1`: builds with the page, font, scripts and `routers.local.txt` (when present) embedded, always as assembly `netbug`. The v1.0.7 release was built without `routers.local.txt`, so its Router MAC dropdown was empty.
- `README.md`, `AGENTS.md` (log analysis: `.etl` captures, `CLOUDFLARE ROUTE DEGRADED`, VPN hours; new hard rule 5: files are edited only with the Edit/Write tools): updated to match.
- Checked: builds clean; both scripts parse; the exe has all five resources (`netbug.routers.txt` included). Released as v1.0.8 on GitHub; the asset's listed SHA-256 (`2364d307…`) matches the build. The release is checked live after the update.

### 06:35: Machine: pktmon real-time test
- **Machine:** two 40 s captures from an elevated PowerShell (UAC accepted by the user) at 06:30–06:32, right after netbug's ring rotations: pktmon `-m real-time` printed 140 ARP frames (this laptop's announce requests 1.06/s) against 110 for a file capture (1.01/s). Real-time loses nothing, so v1.0.8 uses it. netbug's own ARP capture was stopped during the two windows and restarted by its next rotation. Test files in the session scratchpad only.
- The user connected Cloudflare WARP (GUI) at about 06:41 after a Cloudflare-route slowdown (06:10–06:11, 06:16–06:21: 1.1.1.1 ~23 ms with 30–60% ping loss while the gateway and 8.8.8.8 were fine). netbug's internet readings measure the WARP tunnel from then on.

### 05:56: Machine: netbug 1.0.6 -> 1.0.7
- **Machine:** the user installed v1.0.7 with **Install update now** at 05:56:49; it was running at 05:56:51. The installed exe is byte-identical to the release (SHA-256 `2311c249…`). Checked after: gateway ARP entry `static`, the new CSV columns (`iface_type,ssid,vpn,via`) filled, `active interface … (ethernet)` and `VPN adapters up` lines in `events.log`, no errors. The day's earlier CSV was kept as `netbug-2026-11-20-old-055651.csv` (header change). The restarted copy runs outside the logon task (fixed in v1.0.8).

### 05:53: `d00d803` v1.0.7
- `tools/netbug.cs`: `Version` 1.0.7, the VPN / adapter type / Wi-Fi network logging of 05:44.
- GitHub release `v1.0.7` with `netbug.exe` built from this commit. Copies from v1.0.4 on install it by themselves within 6 h.

### 05:44: `1ef1975` VPN, adapter type and Wi-Fi network in the logs; nightly Cloudflare table
- `tools/netbug.cs` (released as v1.0.7 at 05:53):
  - With every interface scan it now notes the active interface's type (ethernet / wifi / mobile / ...), its Wi-Fi network (SSID, from `netsh wlan show interfaces`, re-read at most every 10 s), the VPN adapters that are up, and the adapter Windows routes 1.1.1.1 through (`GetBestInterface`).
  - VPN adapters (PPP, tunnel, type 53 "proprietary virtual", or a known VPN name; not Windows' Teredo/6to4/ISATAP/IP-HTTPS tunnels) are never picked as the active interface any more. Before, a connected VPN adapter with a gateway could win on Wi-Fi.
  - CSV: four new columns at the end, `iface_type,ssid,vpn,via`. The header changed, so a running day's CSV is moved to `netbug-<date>-old-<time>.csv` on the first start of the new build, as with any header change.
  - `events.log`: `active interface` now names the type, plus new `Wi-Fi network: … -> …`, `VPN adapters up: … -> …`, and `internet traffic goes through '<adapter>', not the active interface …` / `… the active interface '<name>' again` when a VPN starts or stops carrying the internet traffic.
  - Header comment updated.
- `tools/dashboard.html`: the Interface reading shows the type and Wi-Fi network; a new VPN reading lists the VPN adapters and turns red while one carries the internet traffic. The last reading spans both columns on a phone only when the count is odd.
- `README.md`: the checks table, the CSV and `events.log` rows, the dashboard list, and new **VPNs** and **Wi-Fi network** paragraphs (VPN hours measure the tunnel; SSIDs need location access since Windows 11 24H2).
- `NETWORK_SCAN.md` §10d (gitignored original, `REDACTED_` copy regenerated): the Discord voice drops, the nightly table of how often `1.1.1.1` was slow (10-28 → 11-19), the 10-30 → 11-02 all-day reroute (~80–90 ms), and the open items waiting on the user (§12).
- Checked: csc builds; the new helpers run on this laptop (Tailscale seen as a VPN not carrying traffic, `via` = `Ethernet 7`). The SSID path can only be checked on Wi-Fi.

## 2026-11-15

### 02:16: `db55aa2` attacker investigation handoff
- Deep-dived the ARP-spoofing attacker across this laptop's logs and the friend's three exports (66,666 ARP frames), then did live non-destructive recon of the device.
- Findings: `7A-EC-33-BB-8A-12` / `10.255.18.145` is a hardened stock **Android** phone on Wi-Fi (mDNS `Android.local`, IPv6 LL `fe80::78ec:33ff:febb:8a12`, TTL 64, randomized MAC, **zero open TCP/UDP ports** on IPv4 and IPv6, no advertised services). Reactive gateway poisoner that blackholes victims; 0–1 ms reply race with the real router; 8-probe join fingerprint; active 12 of 18 days, heaviest 20:00–23:00.
- **Machine:** active recon from this laptop — `ping`, `nbtstat -A`, LLMNR/reverse DNS, direct mDNS queries, and nmap (`-sS -sV -O` top-1000, full `-p-`, `-sU` common ports, IPv6 link-local). No exploitation, MITM, or hack-back. Scan outputs in `%TEMP%\nb_scan*.txt`, `%TEMP%\nb_udp.txt`.
- New doc `HANDOFF_ATTACKER_INVESTIGATION.md` (gitignored original; `REDACTED_` copy committed) for the next agent: full profile, timeline, modus operandi, and the three remaining attribution paths (MikroTik AP/port lookup, Wi-Fi direction-finding, presence log). No code or behavior change.
- `redact.local.txt`: added the attacker's IPv6 link-local (embeds the MAC) so the REDACTED copy strips it.

## 2026-11-04

### 21:00: `480f056` v1.0.6
- `tools/netbug.cs`: `Version` 1.0.6, the audit fixes of 20:26.
- GitHub release `v1.0.6` with `netbug.exe` built from this commit. Copies from v1.0.4 on install it by themselves within 6 h.
- The first upload was built as `netbug-release.exe`, so its assembly name was wrong. The updater refused it ("the new file is netbug-release 1.0.6.0, not netbug 1.0.6") and nothing was installed. It was replaced at 21:04 with a correct `netbug.exe` build; the download now checks out as assembly `netbug` 1.0.6.
- **Machine:** this laptop's netbug updated itself 1.0.5 -> 1.0.6 through **Install update now** at 21:05. The installed exe is byte-identical to the release. Checked after: the gateway is still pinned, the wired link shows `up`, no errors, and the CSV rows are normal.

### 20:26: `ab459d3` audit fixes (code bugs, stale docs, video)
- `tools/netbug.cs`:
  - Retention no longer deletes `netbug.settings` (it's rewritten only when a switch changes, so it aged out after 30 days and reset the switches) or the live ARP capture files.
  - The 500 MB cap no longer counts `arpring-*.etl` (a few hundred MB that pktmon reuses), which made it delete snapshots early.
  - Packet counters that go backwards (sleep, adapter reset) start fresh instead of logging a negative delta.
  - More than 30 s between loop rounds (the laptop slept) ends a running outage at the last sample and logs `no samples for N s (… to …)` instead of counting the sleep as an outage.
  - The 10 s, 2 s, 5 min, 10 min and hourly schedules run by the clock (`Due`), not by loop rounds, so slow probes don't stretch them.
  - The TCP probe looks up `github.com` at most every 10 min and keeps the last address when the lookup fails, so a DNS outage no longer also shows as a TCP failure.
  - A CSV row reads the clock once and goes to that day's file (a row just after midnight could land in the previous day's).
  - The link state is the wired adapter last used (by adapter ID), not a hardcoded "Realtek USB" match. The event is `wired link: … -> …`; the dashboard label is **Wired link**.
  - Comments: `Event()` callers, the `/` token comment, the header (schedules, sleep gaps, retention).
- `tools/snapshot.ps1`: system-event and capture-end times carry the date and UTC offset; the capture section prints its ARP frame count.
- `tools/arpwatch.ps1`: the unused `-Keep` option removed.
- `README.md`: a different (also older) build replaces the installed copy, matching the code; the wired link, clock schedules and sleep gaps; retention and cap exclusions; update and export in the flow diagram; the v5 video; Tailscale in the footprint.
- Incident report, scan report, RCC report (and their `REDACTED_*` copies): the pin re-applied at 15:37 where the docs stopped at the 15:12 removal; §10 before §11; one 05:34 victim among the 15:28 four, not two; the "drops while pinned?" question answered (11-01 02:34–02:38); the attacker seen again on 11-03 (04:01:58, 07:20); the log location since today; scan report §10b order, the 2 unique spoofed replies at 05:34, and an 11-04 entry.
- `AGENTS.md`: the log location for log analysis. `.gitignore`: `video/.venv-qwen/` dropped (removed 11-01). This file: release hashes, blank lines between entries.
- `video/`: the v5 friend timeline's marks, flashes and thuds share one step (`JOIN_STEP`); unused code removed (v5 `between`, `cardAt`, `UPLINK`, `glowUp`, the `World` data prop; v4 `endOf`, `Link`'s `dash`); `src/v5/sound.ts` header path; `tts.py` finds ffmpeg like `tts5.py` (`FFMPEG` env var, then PATH, then the default install); `tasks.md` V4.1–V4.4 ticked; `PLAN-v5.md` voice history and log order.
- Checked: netbug builds (csc), both PowerShell scripts parse, `kinetograph check` passes for v4 and v5. Not run on this laptop (it would interrupt the running netbug).

### 08:09: `852388a` stale-doc sweep after v1.0.5
- `tools/netbug.cs` header: the dashboard is on all interfaces for every copy (two lines still said localhost only for a lone exe).
- `README.md`: the page reloads after any netbug restart (not only a version change); the CSV row has the date and UTC offset; repo layout lists the Logs and updates panel and `exports/`.

### 08:06: `acd0263` release v1.0.5; this laptop updated itself to it
- GitHub release `v1.0.5` (tag on `acd0263`).
- **Machine:** this laptop's netbug (release exe) updated itself 1.0.4 -> 1.0.5 through **Install update now** in 3 s: download, swap to `netbug.old.exe`, restart. The installed exe is byte-identical to the release. Checked after: the gateway is still pinned; the page from the LAN address has no token and `/api/export` and `/api/fix` return 403 there; the CSV has the new columns (the earlier part of today is in `netbug-2026-11-04-old-080614.csv`).

### 08:05: `acd0263` v1.0.5: dashboard on every interface, uninstall keeps logs, UTC offset on every timestamp
- `tools/netbug.cs`:
  - The dashboard listens on all interfaces (`http://+:8787/`, Tailscale included) for the release exe too. Other devices get the page read-only: no control token, so no Router protection, update or export controls, and those APIs refuse them.
  - Uninstall (button or `--uninstall`) on a lone exe removes the task, the router pin and the program files in `%ProgramData%\netbug` (`RemoveProgram`), and keeps `logs\`. It's logged in `events.log` for both kinds of copy.
  - Timestamps: `events.log` lines are `yyyy-MM-dd HH:mm:ss zzz` (`Stamp`); CSV rows gain `date,utc_offset` at the end (today's CSV with the old header is kept as `-old-<HHmmss>`); `.ring.txt`, `arp-ring-memory.txt` and the export manifest use `yyyy-MM-dd HH:mm:ss.fff zzz` (`StampMs`).
  - `Version` 1.0.5.
- `tools/snapshot.ps1`: the snapshot header and capture line carry the date and UTC offset.
- `tools/dashboard.html`: reads event lines with or without the offset.
- `README.md`: the release exe's differences, uninstall, timestamps, the LAN and firewall note.

### 07:56: `772df36` release v1.0.4; this laptop now runs the release exe
- GitHub release `v1.0.4` (tag on `772df36`) with `netbug.exe` built from it: log export, self-update, the in-place exe swap.
- **Machine:** this laptop switched from the repo copy (`tools\netbug.exe`) to the v1.0.4 release exe, the same install as the friend's. The download is byte-identical to the build. Its logs (`logs\`) were copied to `C:\ProgramData\netbug\logs` first, so the history continues there. The logon task `netbug` now runs `C:\ProgramData\netbug\netbug.exe`; its dashboard is localhost-only. The gateway pin and settings are unchanged. `logs\` in the repo is left as it was at 07:55.

### 07:54: `772df36` self-update swaps the exe in place; the page reloads after any restart
- `tools/netbug.cs` `InstallUpdate`: the downloaded `netbug.new.exe` must be assembly `netbug` of at least the release's version. The running exe is renamed to `netbug.old.exe`, the new file takes its name and starts like a health restart, and the old process exits. Before, the new file was started to install itself, and its `schtasks /End` could end it along with the old task process.
- `tools/dashboard.html`: the page reloads when `/api/state` shows a new start time, or when its token is refused (403). Before, a tab opened before a netbug restart kept the old token: **Export all logs** got a silent 403 and stayed on "Preparing the zip…".
- `README.md`: how an update installs.

### 07:46: `e7b1a75` log export and self-update (v1.0.4)
- `tools/netbug.cs`:
  - `Version` constant (1.0.4), also set as the assembly version.
  - **Export:** `POST /api/export` (the page token in the form body, localhost only, one at a time) streams a zip of every file in `logs/`, the in-memory ARP ring (read up to that moment), `state.json` and `EXPORT_MANIFEST.txt`, nothing redacted. A `CountingStream` wrapper lets .NET Framework's `ZipArchive` write to the response stream. Logged as `logs exported to the browser: …` or `log export failed: …`.
  - **Updates:** `UpdateLoop` checks `api.github.com/repos/tariqaq/netbug/releases/latest` 2 min after start and then every 6 h, and on `POST /api/fix/update/check`. A lone exe installs a newer release by itself (after any running router check), or at once on `POST /api/fix/update/install`: it downloads `netbug.exe` to `%ProgramData%\netbug\netbug.new.exe`, accepts it only as assembly `netbug` of at least the release's version, starts it (it installs itself as a newer build) and exits. The new copy deletes the leftover files after 30 s. A repo copy only logs that a release is out.
  - `/api/state` and `/api/fix` report the version, `/api/fix` the update and export state.
  - Build needs `/r:System.IO.Compression.dll`.
- `tools/dashboard.html`: **Logs and updates** panel (laptop only): version, update status, **Check for updates**, **Install update now**, **Export all logs** (a form post into a hidden frame, so the browser streams the download). The page reloads when the version changes.
- `README.md`: build command, Updating, self-update for a lone exe, the checks table, the dashboard panel.
- Tested on this laptop (repo copy): export gave a valid zip of 197 files (64.7 MB before compression) with ARP up to the cutoff; a wrong token gets 403; the update check found 1.0.3, not newer. The self-install path wasn't run: it needs a lone exe and a release newer than 1.0.4.
- **Machine:** this laptop's netbug rebuilt and restarted on this build.

### 07:35: `c7fc2ee` release v1.0.3
- GitHub release `v1.0.3` (tag on `c7fc2ee`) with `netbug.exe` built from `99e7c5b`: the UDP probe reset.
- **Machine:** this laptop's netbug rebuilt and restarted on the new build at 07:34:43 (pinned, UDP probe answering).

### 07:32: `99e7c5b` UDP probe opens a new socket after 3 failures in a row
- `tools/netbug.cs` `StunLoop`/`StunProbe`: after 3 failed STUN probes in a row, the socket is closed and reopened (new local port, so a new NAT mapping), and the STUN servers are resolved again (the cached address is kept if that lookup fails). This happens once per failure streak, so a real UDP outage still shows. Events: `UDP probe failed 3 times in a row: opening a new socket…` and `UDP probe works again on the new socket`. Before, a dead mapping for the one long-lived socket failed the probe until netbug restarted: the friend's laptop showed UDP down for 2 h+ on 11-04 while its other UDP apps worked.
- `README.md`: the STUN row in the checks table.

### 07:22: `de49855` log exports moved to `exports/`
- `.gitignore`: `exports/` replaces the per-file zip entries.
- **Machine:** the friend's three exports moved from the repo root to `exports/friend/` and renamed by export time (`2026-11-01_18-40_friend-netbug-logs.zip`, `2026-11-03_02-00_friend-netbug-logs.zip`, `2026-11-04_07-11_friend-netbug-full-logs.zip`). A full export of this laptop's `logs/` saved as `exports/mine/2026-11-04_07-20_my-netbug-full-logs.zip`.
- Analyzed the friend's 11-04 export against this laptop's logs (same hostel LAN, same public IP). The friend's "UDP down" from 11-04 05:08:57 to the export (2 h+) affects only netbug's own STUN probe. This laptop's STUN probe had zero failures in the same window, and the friend's ping, DNS and TCP stayed fine, as did other UDP apps. Both laptops stayed pinned with no ARP spoofing alerts.

## 2026-11-03

### 07:21: `1d888b0` friend's laptop, second export: clean after the fix
- Analyzed the friend's second netbug export (11-01 18:40 to 11-03 02:00, v1.0.2). Gateway pinned to the real router in all 15,540 Ethernet samples. No ARP spoofing alerts after 11-01 18:31:16 and no sign of the attacker. No outage matches the ARP-spoofing signature: the 10 h gap on 11-02 is the laptop asleep, and the rest are short blips (NAT port change, own heavy traffic, evening upstream latency).
- Incident report §12 (and its REDACTED copy): new "After the fix" section, date range to 11-03.
- `.gitignore`: `samefrnd_netbug-logs-*.zip` (the raw export holds PII).

## 2026-11-01

### 23:04: `3729bfb` video: v5 revision 2 (camera sightlines, the trap shot, victim labels)
- `video/src/v5/world.tsx`: `sightBlocked()` reports when a close camera can't see its target through a room's open front (walls, pillars, slab lips). `ROOMS.morning` reordered to match `victims1`, so the 05:34 labels name the right rooms ([3,1] is 10.255.23.47).
- `video/src/v5/index.tsx`:
  - `NETBUG_CAMCHECK=1` prints every frame range where the camera's view is blocked.
  - Every close shot of the impostor (05:34 reveal, the three 15:28 slams, the verdict) now looks in through the room's open front.
  - Glides that crossed the building (into the symptoms, into the friend's chapter) are now cuts.
  - New trap shot for "71 out" and "42 out": the impostor's room front-on, with a dense packet flow down the drop into the gem and an `in N · out 0` tag.
  - 15:28: the four other rooms are labelled with their IPs, plus "this laptop"; the capture panel hands over to them.
- Rendered locally, not published: both cuts, 12,350 frames (3:25.9). -14.0 LUFS, true peak -1.4 dBTP. About 14.5 min per render; ~405 MB each. Redaction checked on a decoded frame.
- `video/README.md`, `video/PLAN-v5.md`: the camera check, render numbers, log.
- **Machine:** removed `video/.venv-qwen` and the Hugging Face models `Qwen3-TTS-12Hz-1.7B-Base` and `whisper-large-v3-turbo` (unused since the switch to Edge Andrew); 11.1 GB freed, C: at 115 GB free. Other Hugging Face cache entries were left alone.

### 22:25: `e1dea99` video: v5 revision 1 (Andrew voice, rebuilt world, 2D type, slower pacing)
- Narration: `video/scripts/tts5.py` now uses Microsoft Edge `en-US-AndrewMultilingualNeural` through edge-tts (the `.venv` from v4), with per-line `rate`/`pitch` in `video/narration-v5.json`, the v4 studio chain and word timings from the voice's word boundaries. Script trimmed (how1, a2_1, f1, fix1, sym1, a1_end). 30 lines, every word matched, 150.6 s of speech. `public/vo5/reference.wav` removed (Qwen clone source, no longer used).
- `video/src/v5/world.tsx` rebuilt:
  - the block stands on a slab of city cut like a cake, with the basement in cross-section
  - one cable system from every desk through the ceiling runs, riser, switch and router, out through the ONT and a conduit to the utility pole and ISP mast, with no section through a wall
  - furnished rooms with a ceiling fan, a roof with a tank, AC fans and an aerial, plus a street with lamps, trees, and parked and passing cars
  - the cable end drops off the desk when it is pulled
- `video/src/v5/look.tsx`: sky with a setting moon and drifting clouds; label chips with straight leaders, kept inside the frame and above the captions.
- `video/src/v5/index.tsx`:
  - The title, chapter cards, the impostor's speech bubble, capture counters, the 15:28 jump clock, "ON PURPOSE." and the netbug badge are all 2D now; no 3D text.
  - The friend timeline is realigned, cameras reframed, and pauses are longer so every panel can be read.
  - 12,350 frames (3:25.9).
- Rendered locally, not committed or published: `video/out/incident-v5-redacted.mp4` and `incident-v5-full.mp4`.
  - HEVC (`hevc_nvenc`, hvc1), 1080p60.
  - -14.0 LUFS, true peak -1.4 dBTP.
  - About 11 min per render; ~399 MB each.
  - Redaction checked on a decoded frame.
- `video/README.md`, `video/PLAN-v5.md`: voice, world, render numbers, log.

### 21:30: `5293326` video: `scripts/render5.ps1`; disk cleanup
- `video/scripts/render5.ps1`: the final v5 renders in one command (redacted, plus the full cut when `data.local.json` exists): NVENC HEVC, 2-pass loudnorm, AAC 320k, hvc1 mux. `video/README.md` and `PLAN-v5.md` name it and list what narration regeneration needs.
- **Machine:** freed 13.9 GB on C: (95.1 GB free after):
  - removed the Hugging Face models `Qwen3-TTS-12Hz-1.7B-CustomVoice` and `-VoiceDesign` (bake-off only)
  - purged the pip and uv caches
  - removed the stalled `pip-unpack` torch download in `%TEMP%`
  - removed draft stills, raw takes, bake-off samples and solo stems from `video/out/`
- Kept: `.venv-qwen`, Qwen3-TTS Base, Whisper large-v3-turbo, `node_modules`, and every `incident-v*.mp4` render.

### 21:21: `82b0a35` video: v5, a 3D film of every incident (1080p60, 3:23)
- New film in `video/src/v5/` (`world.tsx`, `look.tsx`, `index.tsx`, `sound.ts`, `score.ts`, `qr.json`): a night-to-dawn 3D diorama of the hostel covering 05:34, 15:28, the friend's laptop, the fix (watch, Test and pin, announce) and prevention, with an end card and a QR code to the latest release. Plan, storyboard, fact checks and log in `video/PLAN-v5.md`.
- Narration: `video/scripts/tts5.py` + `video/narration-v5.json`. Qwen3-TTS 1.7B clones the picked bake-off voice (`public/vo5/reference.wav`) on CUDA; for each line, the best of up to 3 takes by Whisper large-v3-turbo transcript match; studio chain; Whisper word timings into `public/vo5/timing.json`. 154 s of speech, all word cues resolve.
- Rendered locally, not committed or published: `video/out/incident-v5-redacted.mp4` and `incident-v5-full.mp4`.
  - HEVC (`hevc_nvenc`, CRF 18, hvc1), 12,173 frames at 60 fps.
  - Audio normalized by a 2-pass `loudnorm` to -14.0 LUFS, true peak -1.3 dBTP; AAC 320k, 48 kHz.
  - About 4.3 min per render on the RTX 4060; ~308 MB each.
  - Redaction checked on a decoded frame.
- `video/README.md`: v5 section (files, build, render). `.gitignore`: `video/.venv-qwen/`, `video/scripts/__pycache__/`.
- **Machine:** `video/.venv-qwen` (Python 3.11, torch 2.11 cu128, qwen-tts 0.1.1) plus the Qwen3-TTS and Whisper models in the Hugging Face cache.
### 19:03: `6519af9` video: kinetograph 0.2.0 -> 0.2.5
- `video/package.json` and the lockfile: kinetograph 0.2.5, the latest release (`main` is ahead but unreleased).
- Checked:
  - `check` reports no type errors.
  - `lint` gives 0 errors and the same 13 off-canvas warnings as before.
  - The GPU render (h264_nvenc, 3 Mbit/s) took 92 s.
- Compared with the committed 0.2.0 render:
  - same length (4251 frames, 141.7 s)
  - **bit-identical audio** (same MD5, -14.8 LUFS, peak -0.9 dBFS)
  - frames at SSIM 0.99997 / PSNR 70 dB (worst frame 55.7 dB), so no visible change
- The committed `incident-v4-redacted.mp4` stays as it is (no need for another 55 MB in git history).
- `video/README.md` names 0.2.5 and the comparison.
- **Machine:** `npm install kinetograph@0.2.5` in `video/` (local only). The test render is in `video/out/` (gitignored).

### 18:48: `4ee190b` friend's laptop analysis; trusted-MAC, mid-check and adapter-switch fixes (release v1.0.2)
- Analyzed a friend's netbug export (10-28 22:55 to 11-01 18:40, same hostel LAN). It shows the **same attacker** (`10.255.18.145`, randomized MAC) blackholing that laptop on every wired session, for 4 days:
  - outages of 94 s, 232 s, 525 s and 37 min
  - a victim lookup by the attacker's own IP at 18:28:52
  - 8 fake gateway replies in the capture
- After the v1.0.1 install, the MAC announce and **Test and pin** of the known router ended it: 9 min with zero failures.
- Written up in the incident report §12 and the RCC report ("Another resident"). `REDACTED_*` regenerated.
- The export also showed the pre-v1.0.0 netsh bug in action: each router check left the last tested MAC (usually the attacker's) as a static entry, which locked the laptop onto it.
- `netbug.cs` fixes:
  - **Trusted gateway MAC:** a pin or a router check that proves the real router now replaces it. Before, the first MAC seen stayed trusted, which was the attacker on a laptop already under attack, so the real router got flagged. The ARP entry type is now judged before a MAC change, so a new pin is trusted first.
  - **Router check:** throws its result away (nothing picked or pinned) when the gateway or adapter changes during it.
  - **Adapter switch:** the gateway MAC and ARP type are read at once (they showed the previous adapter's for up to 10 s), and the packet counters restart (they went negative).
- Harness: 6 new fake-network tests (trust after a proven check; network change mid-test). All 34 pass.
- `.gitignore`: `anotherdeviceexample.zip` (the export, kept locally).
- **Machine:** rebuilt `tools\netbug.exe` and restarted the task. No ARP changes.

### 18:19: `ddef4b3` stale-doc sweep
- README status table: **Not pinned** now also points to testing a router MAC, matching `dashboard.html`.
- `netbug.cs` header: the router check summary mentions testing one known or typed MAC. Comment-only, so the v1.0.1 exe is unchanged.

### 18:18: `01dc2d6` known router dropdown with Test and pin, stop any netbug* on install (release v1.0.1)
- Router protection panel: a **Router MAC** dropdown with the known routers for the current gateway IP, plus **Other MAC…** to type one. **Test and pin** (`POST /api/fix/trypin?mac=`):
  - runs the Check now test on that one MAC, without the 10 s listen
  - pins it only when it passes
  - a failed test changes nothing (the pin and the last check's result stay)
  - The button reads **Already pinned** when that MAC is the pin.
- Known routers come from the gitignored `tools/routers.local.txt` (`<gateway ip> <MAC> [label]`). It is embedded as `netbug.routers.txt`, so router MACs stay out of git. Check now also tests them.
- MACs typed on the page are normalised (`:`/`-`/none). Multicast, broadcast and all-zero MACs are refused.
- Install and uninstall stop every process named `netbug*`, not only `netbug`: a second download is saved as `netbug (1).exe`.
- Tested with a fake netsh/ping harness (scratch copy of `netbug.cs`; nothing touched the real ARP table):
  - MAC parsing
  - known-router loading
  - pin/no-pin for the real router, a blackhole, a device in the middle, a no-hop router and a random-style MAC
  - restore of the previous pin or entry
  - Unpin and re-pin
  - The page was rendered with the fake state for a screenshot.
- README: protect-the-laptop steps, the Router protection table, the build step for `routers.local.txt`, repo layout.
- **Machine:** rebuilt `tools\netbug.exe` (with the known-router list) and restarted the task. No ARP changes.

### 05:35: `bca06da` self-install, uninstall, netsh delete fix, first GitHub release
- `netbug.cs` install section: the first elevated start sets up the `netbug` logon task. The settings match the task on this laptop: logon trigger, highest privileges, no time limit, restart 999 x 1 min, on battery, IgnoreNew.
  - **Lone exe:** copies itself to `%ProgramData%\netbug\netbug.exe` and locks that folder (Administrators/SYSTEM full, Users read). It then registers the task, starts it and exits.
  - **Same lone exe run again:** only opens the page.
  - **A different build:** replaces the installed copy and restarts it (update).
  - **Repo copy:** registers a task only when none exists, so this laptop's task is untouched.
- `--uninstall` and the page's **Uninstall netbug** button (lone exe only; replaces **Stop netbug**) remove the task, the router pin and, for a lone exe, `%ProgramData%\netbug`.
- Fix: every `netsh interface ipv4 delete neighbors` call used `interface=`, which that command rejects (it takes `name=`). So the page's Unpin and the router check's "put the entry back" step never deleted anything.
- README: Quick install from Releases, the self-registering task, `--uninstall`, and the friend section rewritten for the installer.
- Tested here, with the lone exe:
  - install, then the same exe again with no reinstall
  - update with a different build
  - uninstall from the page and with `--uninstall`: task, pin and files removed
  - The empty folder is removed at the next restart.
  - This laptop's task and pin were backed up and restored after each run.
- **Machine:** rebuilt `tools\netbug.exe` and restarted the task. During the tests the `netbug` task and the gateway pin were briefly replaced/removed, then restored (task XML from backup; pin back to the same MAC). An empty `C:\ProgramData\netbug` is queued for deletion at the next restart.

### 05:19: `1d1dd4c` README: Router protection status labels
- README explains the panel's status labels (Protected, Not pinned, Pin differs, Checking…, No network), matching `renderFix` in `dashboard.html`.

### 04:44: `7f17eb2` dashboard hides Cloudflare-only ping loss
- Log analysis: since 03:40, 63 of 1154 one-second 1.1.1.1 pings were lost, in 1-3 s bursts every 30 s to 3 min. In those seconds DNS, UDP (STUN to `stun.cloudflare.com`) and Google stayed fine. This is ICMP rate limiting on the path, not an outage.
- `dashboard.html`: a lost Cloudflare ping while Google answers no longer shows as **lost**. The readout keeps the last answered value and the chart line doesn't break. The CSV still logs `-1`, and outage detection is unchanged (it already needed Cloudflare and Google both lost).
- README dashboard section notes this.
- **Machine:** rebuilt `netbug.exe` and restarted the `netbug` task.

### 03:46: `5f5e997` README rewrite, doc sync, stale comments
- README rewritten: problem and finding up top, then **Setup** (requirements, build, register the logon task with the exact settings in use, open the dashboard, protect the laptop, update, uninstall), friend mode, Router protection table, checks, logs, dashboard, footprint, repo layout.
- Incident report: dated 2026-11-01 update note under §9 (continuous ARP capture, MAC announce, what it narrows in §8); `REDACTED_*` regenerated.
- Stale code comments fixed in `netbug.cs`: header (interface scan cadence, dashboard localhost-only in portable mode), unpack timing, router-check candidates (now from the ARP ring), ARP watch notes; long comment lines wrapped.

### 03:37: `547a129` full-code review fixes
- Interface scan (~7 ms CPU) now runs on Windows network-change events, every second while anything fails, else every 10 s (was every second). netbug CPU 1.74% -> 0.83% of one core.
- Console tools run by netbug (pktmon, netsh) are killed after 30 s instead of possibly hanging the ARP capture or router check.
- ARP watch shows "no ARP captured" instead of "clean" when the capture got no frames.
- Portable mode unpacks its files only once it is the running instance.
- `snapshot.ps1` no longer pings a hardcoded ISP hop (it was this network's, useless elsewhere, and PII in git since `4ebf18e`; the traceroute shows that hop anyway). Git history still contains it.
- **Machine:** netbug restarted with the new build.

### 03:28: `a0c88ac` router-side ARP defence: MAC announce and a continuous ARP capture
- Why: three short drops (02:34, 02:35, 02:38; 3-8 s) while pinned. The gateway didn't answer, rx fell to 0, the link stayed up and the pin held. That fits someone poisoning the router about this laptop, which the pin can't stop. The snapshot captures started after each drop had ended, so they couldn't show it.
- **MAC announce** (new thread, switch "Keep the router updated", on by default, kept in `logs/netbug.settings`): about once a second `ResolveIpNetEntry2` re-resolves a neighbor next to the gateway. Each ARP request broadcasts this laptop's real IP and MAC, so the router replaces a fake entry within about a second. API: POST `/api/fix/announce?on=0|1`; `/api/fix` reports sent count, target and how many of the laptop's ARP requests the last capture saw.
- **Continuous ARP capture:** an ARP-only pktmon capture runs all the time into `logs/arpring-a.etl`/`-b.etl`. Every 60 s netbug stops it, starts the other file at once and reads the stopped one; the last 15 min of ARP frames stay in memory. Every 5 min the new frames are checked (before: a 10 s sample every 5 min). A snapshot pauses it first, judges what came in and saves the ARP about the gateway or this laptop as `<snapshot>.ring.txt`. The router check reads its 10 s from it too.
  - Tested and dropped: circular pktmon files with `--file-size` 8 or 64 MB silently kept about a third of the frames (11 of 30 announces in 30 s); the default size kept 30 of 30. Real-time mode was lossless too but cost ~1 GB RAM (512 MB kernel + ~500 MB `pktmon.exe`); file mode costs the 512 MB kernel reservation only (user's choice).
  - `arpwatch.ps1` is now only the parser for snapshot captures. Its dedup no longer merges identical frames more than 5 ms apart (it counted back-to-back repeats as one).
- netbug and its child processes are locked to the 4 highest-numbered logical processors.
- ARP SPOOFING DETECTED now also fires when another MAC claims **this laptop's IP**.
- `snapshot.ps1`: the capture starts before the probes and runs until they finish (at least 15 s). It also lists who claimed this laptop's IP.
- One lock (`pktmonLock`) orders the ring and snapshots; if anything else stops pktmon, the next rotation restarts it. Stop netbug (portable) stops pktmon too.
- `snapshot.ps1` capture uses pktmon's default file size again (a small one loses frames).
- README, AGENTS.md log-analysis rule and code comments updated.
- Verified live: announces reach the wire about once a second (121 of the laptop's ARP requests in ~120 s of capture); ring rotation, snapshot.ps1 capture and the panel (headless screenshot) checked. Not live-tested: a real outage snapshot through netbug, a router check.
- **Machine:** netbug restarted with the new build (scheduled task, old exe kept as `tools/netbug.old.exe`, gitignored).

## 2026-10-28

### 22:48: `4e0503d` router protection panel and a self-contained exe for friends
- **Router protection** panel on the dashboard, only on the laptop itself:
  - **Check now:** finds the real router MAC. Candidates are the ARP entry, the pin, and every MAC answering for the gateway in a 10 s pktmon capture, during which the router is asked again. Each candidate is tested as a temporary static entry (active store only): internet pings must pass **and** a TTL-1 ping must come back from the gateway IP itself. The entry is then restored.
  - **Auto-detect** switch: now, every 30 min, on a gateway change and after spoofing alerts. Kept in `logs/netbug.settings`.
  - **Pin it permanently** switch: netsh persistent store, verified MAC only.
- Control API `/api/fix` (GET status, POST `check`/`pin`/`unpin`/`auto`/`stop`): loopback only, Host `localhost`/`127.0.0.1` only, and a per-run token the page gets only on localhost. Tested: no token, LAN address, spoofed Host and GET on actions all get 403/405.
- While a check runs, its test MACs aren't reported as GATEWAY MAC CHANGED, and snapshots and ARP watch are paused.
- `arpwatch.ps1` parsing moved into `ArpCapture`, shared by ARP watch and the check.
- Double-clicking netbug.exe without admin asks for UAC, starts an elevated copy and opens the page in the normal (non-admin) browser. If netbug already runs, it only opens the page.
- Portable mode for a lone exe:
  - page, font and scripts are embedded as resources and unpacked to `%ProgramData%\netbug`
  - dashboard on localhost only
  - **Stop netbug** button
- Build command now embeds the resources (README, netbug.cs header).
- Live tests (a real check, the portable run) were **not** done, at the user's choice. Done: build, deploy, API gating, panel render, TTL-1 test (the hostel router answers "TTL expired" from 10.255.31.254).
- **Machine:** netbug restarted with the new build (scheduled task, same as before).

### 18:17: `b43d5ec` incident video v4
- Film grain removed (barely visible).
- Slower pacing: 2:04 to 2:22. Longer cold open, chapter cards (40 to 60 frames), gaps between lines and scenes, and held pauses after key lines and titles.
- Narrator back to `en-US-AndrewNeural`, with per-line rate and pitch for tone (slower and lower on the dramatic lines; new `rate`/`pitch` fields in `narration.json`).
- `scripts/tts.py` now runs every clip through a studio-mic chain in ffmpeg: rumble cut, warmth, mud cut, presence, de-essing, compression, exciter, air shelf, peak limiter, 48 kHz. Checked: speech onsets move by only a few ms.
- Script:
  - "we removed the protection" is gone (the pin isn't introduced yet at that point). It now says "Then we kept watching, and waited for it to come back."
  - The PART II card reads "the second attack". The clock in that scene runs 05:36 to 15:28.
  - New line and visual after attack 1: pulling the cable switched the laptop to a Wi-Fi hotspot, a different network, and the internet came straight back (Ethernet ×, then Wi-Fi hotspot ✓, "internet back at once"), with a calm music cue.
- Music +3 dB (`MUSIC_LEVEL` 0.14 to 0.2).
- Mix -14.8 LUFS, peak -0.9 dBFS. 3 Mbit/s, ~55 MB.
- The committed copy is now `video/incident-v4-redacted.mp4`, replacing v3. v3 is tagged `video-v3` (`68d877a`). Local renders: `out/incident-v4-full.mp4` (real MACs) and `out/incident-v4-redacted.mp4`.

### 17:44: `68d877a` incident video v3: cinematic cut
- Restrained true-crime documentary style, still ~2 minutes (2:04).
- New voice: `en-US-ChristopherNeural` (news/documentary) at +10%, replacing Andrew. The script is tightened, with present tense for the attack and "Same device. Same address. Same lie." as three separate lines.
- `scripts/tts.py` now records `speech`, where each line's last word ends. The film times lines from that, not from the clip length (~0.8 s of trailing silence).
- Look:
  - a cold open (05:34:03 types in, a heartbeat trace goes flat)
  - chapter cards (PART I/II/III)
  - a fixed film-grain texture, vignette, letterbox bars on the open, cards and end card
  - a 3% push-in per scene, camera shake and colour fringe on hits
  - a soft red spotlight on the impostor, slams for the second attack, checkmarks stamping in the comparison
- Sound, all synthesized (nothing downloaded): a score per scene mood (D minor, resolving to F major at the fix) and new effects (impacts, horn hits, risers, whooshes, glitches, clock, heartbeat, flatline, lock, stamps). Shared reverb and compressor bus; music ducks ~7.5 dB under the voice.
- Mix -17.3 LUFS, peak -1.1 dBFS. `NETBUG_SOLO=music|sfx|voice` mutes the other stems for measuring.
- Ducking uses anchored linear ramps: `setTargetAtTime` on the duck gain misbehaves in node-web-audio-api (the first test render hit 0.2 LUFS).
- New: `video/src/cinema.tsx`, `video/src/sound.ts`, `video/src/score.ts`, and `video/tasks.md` (build tracker).
- The committed copy is now `video/incident-v3-redacted.mp4`, replacing v2. v2 is tagged `video-v2` (`eac8d45`). Local renders: `out/incident-v3-full.mp4` (real MACs) and `out/incident-v3-redacted.mp4`, ~54 s each on the RTX 4060.
- Rendered at 3 Mbit/s (~49 MB). The first push was rejected: a 12 Mbit/s cap with animated grain gave a 181 MB file, over GitHub's 100 MB limit. The grain is now a fixed texture, and the bitrate cap is lower.

### 16:14: `eac8d45` incident video v2: softer glow
- Every glow is reduced to roughly a third or half of its strength, with smaller radii:
  - headlines: 14 px, x0.45
  - device borders: 16 px, x0.6
  - bubbles: 12 px, x0.3
  - packets: 6 px, x0.4
  - "0 came back": 10 px, x0.45
- New renders: `out/incident-v2-full.mp4` (local, real MACs) and `out/incident-v2-redacted.mp4`. The committed copy is now `incident-v2-redacted.mp4` (replaces v1; v1 stays in git history and locally in `out/`).

### 16:11: `60ba315` incident video v1
- Fixed the title misalignment: the 110 px headline was wider than its 1400 px box, and kinetograph falls back to left alignment for text that overflows. Centred text now gets a near-full-width box.
- Chip labels (times, notes) are vertically centred in their pills.
- More of kinetograph in use:
  - `glow` on the impostor, red bubbles, the "0 came back" counter and the red headlines
  - real `motionBlur` (6 samples) plus a soft glow on moving packets
- Renders renamed to v1: `out/incident-v1-full.mp4` (local, real MACs) and `incident-v1-redacted.mp4` (committed; replaces `incident-redacted.mp4`). Old renders deleted.
- Lint: no issues. Audio unchanged (-17.3 LUFS, peak -2.2 dB). ~29 s per render on the RTX 4060.

### 15:55: GitHub contributor cache refresh
- **GitHub (user-approved):** the sidebar still listed "claude" as a contributor, from the first push before its co-author trailer was rewritten away. The contributors API already showed only `tariqaq` (41 commits).
- To force a refresh, the default branch was switched to a temporary `tmp-refresh` (a copy of `main`) and back to `main`, then `tmp-refresh` was deleted. Only `main` remains.
- The old rewritten commit still exists on GitHub (reachable by its hash, on no branch) until GitHub Support garbage-collects the repo.

### 15:49: `71f297f` incident explainer video
- `video/`: a 2-minute (1:59.4) narrated explainer of both attacks (05:34 and 15:28), the symptoms, the confirmation test and the pin fix, for residents and the RCC. Built with kinetograph 0.2.0.
  - Narrator: Edge neural voice `en-US-AndrewNeural` via `edge-tts`, generated by `scripts/tts.py` with word timings.
  - Captions highlight each spoken word. Scenes and animations are keyed to the narration's words.
  - Sound effects are synthesized (Web Audio). Audio: -17.3 LUFS, peak -2.2 dB.
- Rendered on the RTX 4060 (Vulkan frames + NVENC H.264, ~27 s per render).
- Committed: the source and `incident-redacted.mp4` (MACs as `xx`).
- Kept local (gitignored): `data.local.json` with the real MACs, and `out/incident-full.mp4` for the RCC.
- **Machine:** in `video/` only, installed kinetograph 0.2.0 and `@types/react` (npm, local) plus a Python venv with `edge-tts`. Nothing global.
- README: link and layout row.

### 15:38: `ae19b4d` gateway pin re-applied
- **Machine (user-approved: "yes, re-pin the gateway MAC"), 15:37:57:** `netsh interface ipv4 add neighbors "Ethernet 7" 10.255.31.254 <MikroTik MAC> store=persistent`.
  - Before, the cache still held the impostor's MAC (Unreachable). After: Permanent in the active and persistent stores.
  - The user replugged Ethernet after the pin.
- Docs: incident report §8/§11, scan report §11/§12, README, RCC report and `AGENTS.md` (expect `static`; a drop while pinned means the router side is poisoned too).

### 15:35: `82c38dd` second ARP-spoofing attack (15:28) confirmed; netbug trusted gateway MAC
- **Incident #2:**
  - At 15:28:54 netbug logged `GATEWAY MAC CHANGED` (`2C-C8-…` to `7A-EC-…`) plus a snapshot. The 155 s outage ended when the user unplugged at 15:31:31.
  - Same device and IP as 05:34: 42 packets out, 0 back, 3 spoofed replies, 4 other victims, and the attacker caught looking up a victim.
  - Matches the 05:34 signature on every check. Write-up: incident report §11. Also added to the RCC report, scan report finding #9 and §10b, and the README.
- netbug fix:
  - ARP watch compared against the *current* (poisoned) cache MAC, so it would accept the impostor. A **trusted** gateway MAC is now kept: the first MAC seen for a gateway IP, or the pinned one, never replaced by a changed MAC.
  - `GATEWAY MAC CHANGED` and ARP watch both compare against it.
- **Machine:** rebuilt `netbug.exe` and restarted the `netbug` task.
- Re-pin: the user agreed, but Claude Code's permission safeguard blocked the persistent `netsh` change. **Not applied** yet. `AGENTS.md` rule 1 updated.
- `.gitignore`: `video/node_modules/`, `video/out/`, `video/.venv/`, `video/data.local.json` (incident video in progress).

### 15:14: `f47a67b` gateway pin removed; 3 netbug log fixes
- **Machine (user's request), 15:12:** removed the gateway ARP pin (`netsh interface ipv4 delete neighbors "Ethernet 7" 10.255.31.254`).
  - Verified: the entry is dynamic/Reachable with the real MikroTik MAC, the PersistentStore is empty, and netbug logs `gw_arp=dynamic`.
  - Reason: confirm the next drop is the same ARP-spoofing issue before applying any fix. All spoofing detection stays on.
- netbug fixes (found in the overnight log review):
  - A server closing the long-lived TLS connection after 200+ s is no longer logged, matching the comment. The check looked for a reason *starting* with "server", but the reason reads `EndOfStreamException: server asked to close`, so Google's hourly close was logged every hour.
  - `UDP NAT mapping changed` is logged only when the public ip:port changes, not when only the STUN server tag flips (`cf=` to `g=` with the same address).
  - A failed DNS probe is re-checked the next second (like TCP), so one lost DNS reply no longer counts as a 2 s outage.
- **Machine:** rebuilt `netbug.exe` and restarted the `netbug` task.
- `AGENTS.md` LOG ANALYSIS: no fix is applied on purpose; expect `gw_arp=dynamic`. Each outage is compared with the 05:34 signature, and a fix is proposed and applied only with the user's OK.
- Docs: incident report §1/§8, RCC report, scan report (finding #9, §11 removal entry, §12), and README (pin not applied, DNS retry).

### 06:09: `cc48fa7` docs: missing symptoms and the 02:56 curl failure
- README "The problem":
  - frequency is about once every 4 days
  - the whole internet hangs silently (Spotify, grey loading pages, no error page)
  - the hotspot workaround, marked as uncertain
- Scan report:
  - finding #3 linked to the ARP-spoofing pattern
  - §10b: the ~02:56 incident row, the raw curl failure output with a reading, and the reported frequency
- Incident report §6: silent hang explained (a blackhole sends no error back), frequency, hotspot (uncertain), and the 02:56 curl failure as a likely earlier occurrence (not proven).

### 06:03: `d159f7b` AGENTS log-analysis checklist; Tailscale notes
- `AGENTS.md`: new **LOG ANALYSIS** section. Every analysis checks that the hostel gateway ARP pin is still `static` and tells the user first if it's gone, with the re-pin command. It also lists every `ARP SPOOFING DETECTED` / `GATEWAY MAC CHANGED` event.
- README: dashboard over Tailscale (MagicDNS), and when it survives an outage. Scan report: Tailscale section.
- **Machine (by user), 05:48:** installed Tailscale (default settings, no exit node, local network access allowed). Verified the dashboard answers on the Tailscale IP and that netbug ignores the adapter (no default route).

### 05:59: `fb2f9ab` ARP spoofing: incident report, RCC report, gateway pin, netbug detection
- **Root cause found:** at 05:34:03 a LAN device (`10.255.18.145`, randomized MAC) ARP-spoofed the gateway `10.255.31.254` and blackholed all traffic for 150 s.
  - Full write-up: `INCIDENT_2026-10-28_ARP_SPOOFING.md` (local) / `REDACTED_INCIDENT_2026-10-28_ARP_SPOOFING.md`
  - Hostel report: `RCC_REPORT.md` (local) / `REDACTED_RCC_REPORT.md`
  - Both originals are gitignored (they contain MACs).
- **Machine (user-approved), 05:50:** pinned the gateway MAC with `netsh interface ipv4 add neighbors "Ethernet 7" 10.255.31.254 <MikroTik MAC> store=persistent`. Verified Permanent in the active and persistent stores.
- netbug:
  - `GATEWAY MAC CHANGED, possible ARP spoofing` event plus an immediate snapshot when the same gateway IP gets a new real MAC
  - new `gw_arp` CSV column (static/dynamic from `GetIpNetTable`), with change events
  - outage events include `gw_arp`, plus a stale-pin hint with the unpin command when the pinned gateway is unreachable
  - every 5 min, `tools/arpwatch.ps1` (new) runs a 10 s ARP-only pktmon capture. Any other MAC claiming the gateway IP gives `ARP SPOOFING DETECTED` plus a snapshot. It works even while the pin hides attacks from Windows.
- `snapshot.ps1`: lists every MAC that claimed the gateway in its capture; the neighbor table includes the pinned gateway entry.
- Dashboard:
  - "Possible ARP spoofing" red state for 30 min
  - pin status and ARP watch result under Gateway MAC
  - headline colored by state (red / orange)
  - stronger outage and lag bands with a solid strip on top
  - spoofing lines red in the log
- Verified:
  - arpwatch parser on the real incident capture: 2 spoofed replies from the attacker
  - live arpwatch: clean, 11 s, ~0.3 s CPU
  - mocked alert rendering
- Scan report: finding #9, §10c, §11 and §12 updated. README: problem note, flow, checks, logs, dashboard, pinning how-to, footprint, layout.

### 05:39: `87367ed` dashboard readability + render efficiency; 05:34 incident analysed
- Labels are bold with a colon (readouts, details, header meta); values are regular weight.
- Health lines are shown by default, in cyan. Only `health:` lines count as health lines now (startup lines show normally).
- Bold timestamps in the log.
- DOM is written only when content changes; chart colors are read once; resize redraws are throttled to one per frame.
- Outage shading spans back to the previous sample, so it no longer leaves stripes when samples are 2-3 s apart. Edges are whole pixels to avoid seams.
- The log re-pins to the bottom after the web font loads.
- Server stress test: 7000 requests (1000 concurrent). Private memory 28.5 to 28.6 MB; handles and threads flat.
- Scan report: finding #9 and §10c, the 05:34 gateway ARP-spoofing incident, with the timeline, the capture evidence and open actions.

### 05:30: `a998f6a` dashboard redesign + server CPU fix
- Pure black (AMOLED) and white text. Apple system colors for status and traces. SF Pro on Apple devices, Inter elsewhere.
- Inter is bundled in `tools/fonts/` (SIL OFL) and served at `/fonts/inter.woff2` with a 1-year cache, so the page still makes no external requests.
- Details are a 3-column grid of label-over-value cells, so no value is cut off:
  - 2 columns under 600 px, with UDP ports full width
  - the NAT mapping and per-process UDP list are shown in full
- Phone layout: the event log puts the time above each line.
- The status line re-renders as soon as events load, so "last problem" no longer lags a second behind.
- `/api/state` caches the memory figure for 10 s (reading it enumerated every process). Measured CPU per request: ~1.7 ms before, ~0.15 ms after. Idle CPU is unchanged at ~1.4% of one core.
- **Machine:** rebuilt `netbug.exe` and restarted the `netbug` task.

### 05:19: `5220988` live LAN dashboard
- netbug serves a read-only dashboard on port 8787 on all interfaces from its own thread (`HttpListener`, GET only):
  - `/`: `tools/dashboard.html`
  - `/api/state`: latest sample + 300 s history
  - `/api/events`: incremental `events.log` tail
- `tools/dashboard.html`:
  - status line, 5 min latency trace with failure bands, live readings, scrolling event log
  - no external requests; polls only while the tab is visible
- README: dashboard section, flow diagram, footprint, admin note, layout. Scan report: dashboard note.
- **Machine:** rebuilt `netbug.exe` and restarted the `netbug` task (05:17). Port 8787 is open to the LAN through the Private profile, which has the firewall off. No firewall rule was added.

### 05:04: `0af7180` AGENTS.md compressed
- Went from 29 lines / 530 words to 20 lines / 213 words (~800 → ~350 tokens) with no rule dropped.
- Old rules 3 (code = truth), 4 (docs current) and 6 (comments current) are merged into new rule 3. The old changelog rule 5 is now rule 4. Rule numbers in older entries below refer to the old numbering.

### 05:02: `f6d2c22` AGENTS rule 6: keep code comments current
- New rule: update comments with every code change, describe current behavior only, search old names case-insensitively after renames, and fix (and report) stale comments found anywhere.

### 05:00: `1e79c6c` README rewrite + full stale pass
- README rewritten: problem summary, mermaid flow diagram of how netbug works, check/interval/catches table, log file guide, footprint, build/install, repo layout.
- `netbug.cs` comments fixed:
  - the header now lists every snapshot trigger (outage, 5 s lag, high UDP usage)
  - the outage-rule comment now covers lag and UDP-high
  - the persistent-TCP logging comment is merged and reworded
  - the DNS probe label prefix changed from `nm` to `nb` (leftover from the netmon name)
- `snapshot.ps1`: the header lists all triggers + the 60 s limit, and the capture section title matches its filters (ARP + gateway + 1.1.1.1).
- Scan report: the upload-cap note is corrected, and the driver/power tables are marked "at scan time" with current values.
- **Machine:** rebuilt `netbug.exe` and restarted the `netbug` task.

### 04:57: `231b6ca` changelog timestamp fix
- The changelog's own entry was set to the exact system time (04:57) and its commit hash.

### 04:57: `75774e5` changelog + docs rules
- Added `CHANGELOG.md`, reconstructed from git history and session actions.
- `AGENTS.md` rule 4: keep all docs/`.md` files up to date. Rule 5: log every change here with a system-clock timestamp.

### 04:56: `0f26fad` README: document redact.ps1
- Added the `tools/redact.ps1` row to the README tools table.

### 04:55: `d16ce86` docs synced with code; AGENTS rule 3
- `netbug.cs` header comment now matches the code: TLS + UDP threads, snapshot limit, 500 MB cap, health/auto-restart.
- README: added the snapshot limit and health/auto-restart.
- Network scan report: marked ruled-out suspects and finished actions, and added status notes to the findings.
- `AGENTS.md` rule 3: code is the source of truth; report any doc/code mismatch to the user immediately.

### 04:52: `13faf83` netbug: health watchdog
- Hourly `health:` line in `events.log` (private memory, handles, threads, uptime).
- If netbug exceeds 200 MB private memory, 5000 handles or 100 threads, it starts a fresh copy and exits. The mutex now waits 15 s so the handover works.

### 04:47: `c4fd306` netbug: UDP path check + log size cap
- Background thread: one long-lived UDP socket sends STUN to Cloudflare (Google fallback) every 2 s. It logs the UDP RTT and NAT mapping, and writes `UDP NAT mapping changed` events.
- New CSV columns `udp_ms` and `udp_map`. A CSV with an old header is kept as `netbug-<date>-old-<time>.csv`.
- `logs/` capped at 500 MB: oldest snapshots go first, then the oldest CSVs.

### 04:42: `379368a` rename class `NetMon` → `NetBug`

### 04:40: `c59b19d` rename netmon → netbug
- `tools/netmon.cs` → `tools/netbug.cs`, mutex `Global\netbug`, log prefix `netbug-`.
- **Machine:** removed scheduled task `netbug-netmon` and registered task `netbug` (at logon, highest privileges). Deleted `netmon.exe` and renamed the existing CSV.

### 04:38: `3dc63ad` netbug fixes after the unplug test
- No LAG events while there's no network interface.
- Repeated persistent-TCP reconnect failures are collapsed into one line.
- Scan report: notes on the driver update and the unplug test.

### 04:33–04:35: driver update verified, unplug test
- **Machine (by user):** installed Realtek RTL8153 NetAdapterCx driver 1153.23.20.605 (WHQL-signed), then rebooted.
- netbug auto-started after logon. Unplug test (49 s) was logged as OUTAGE START/END with a snapshot.
- Checked that "Allow computer to turn off this device" is still Disabled after the driver update.

### 04:29: `0226d3b` redaction workflow
- Added `REDACTED_NETWORK_SCAN.md`, `tools/redact.ps1` and the gitignored `redact.local.txt`.
- `AGENTS.md` rule 2: never commit PII; publish only `REDACTED_*` copies.

### 04:27: `2c4c7f2` README: problem description and tools

### 04:17: `1b55977` netbug: LAG detection, persistent TCP, probe fixes
- LAG events (gateway ≥ 15 ms, or gateway + internet loss).
- Long-lived TLS connection to www.google.com (HEAD every 15 s); logs FIN, RST or timeout deaths.
- A failed TCP probe is re-checked every second.
- Snapshot uses `ping.exe` (`Test-Connection -TimeoutSeconds` is PS7-only).

### 03:41: `4ebf18e` logger + snapshot script added to repo

### 03:35: compiled C# logger
- Replaced the first PowerShell logger (241 MB RAM, 2.5% CPU) with a compiled C# exe (~35 MB, ~1% of one core, BelowNormal priority).
- **Machine:** registered the logon scheduled task (highest privileges, restart on failure).

### 03:20–03:23: power settings + first logger
- **Machine (user-approved):** Ethernet "Allow computer to turn off this device" → Disabled. Power plan USB selective suspend → Disabled (AC + DC).
- First PowerShell logger started (since replaced).

### 02:35–03:10: full network scan
- Adapters, drivers, IP/DNS/routes, ISP/geo, traceroute, MTU, DNS blocking, speed tests, elevated checks (firewall, listeners, event logs, Wi-Fi profiles). Report: `NETWORK_SCAN.md` (local) / `REDACTED_NETWORK_SCAN.md`.

### 02:43: `ce1d5dd` AGENTS.md rule 1: no co-author trailers
- Rewrote the initial commit to drop its co-author trailer, then force-pushed.

### 02:43: `28fb603` initial commit: public repo created
