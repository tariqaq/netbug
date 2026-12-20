# netbug

An always-on Windows tool that logs network drops the second they happen, shows where the problem is, and protects the laptop against **ARP spoofing** on a shared LAN.

It was built for a hostel connection that kept dying every few days. The cause turned out to be another device on the LAN pretending to be the router (2026-10-28, 05:34 and 15:28). Details: [incident report](REDACTED_INCIDENT_2026-10-28_ARP_SPOOFING.md), [report for the hostel](REDACTED_RCC_REPORT.md), [explainer video](video/incident-v4-redacted.mp4).

## Scope and limitations

netbug is a personal Windows networking project focused on connectivity faults and changes to IPv4 ARP mappings on a shared LAN. Gateway-MAC changes and conflicting ARP claims are diagnostic evidence; interpreting a cause or identifying a device owner requires additional evidence. The dated incident reports describe one observed environment.

Router pinning protects this laptop's gateway mapping. The first observed MAC is a starting point for trust, so verify the router before pinning on a network that may already be affected. Administrator compromise, upstream routing faults and attacks outside ARP need separate controls. See [Router protection](#router-protection) for operational limits.

## Install

1. Download `netbug.exe` from [Releases](https://github.com/tariqaq/netbug/releases/latest).
2. Double-click it and accept the admin prompt. It isn't code-signed: if SmartScreen says "Windows protected your PC", click **More info**, then **Run anyway**.
3. The dashboard opens at **http://localhost:8787/**. Pin the router (see [Router protection](#router-protection)).

netbug installs itself to `C:\ProgramData\netbug`, starts at every logon, and restarts by itself if it crashes. It needs Windows 10 2004+ or Windows 11.

## The dashboard

| Part | What it tells you |
|---|---|
| Headline (**Live** tab) | **Healthy**, **Local lag** (orange), **Cloudflare slow** (orange), **Connection down** (red), **ARP spoofing** (red, for 30 min after an alert), or **Not answering**, alongside live Gateway and Cloudflare times |
| Chart (**Live** tab) | Last 5 minutes of gateway, Cloudflare and UDP times with series toggles and a hover tooltip. Red bands are outages, orange bands are lag, a slow Cloudflare route or a router check. |
| Probes & tiles (**Live** tab) | Six live probe readouts plus four tiles: router & ARP, connection & IPs, traffic & UDP ports, and recent activity (click IPs/MACs to copy) |
| **Events** tab | Full-height timeline with All/Alerts filter, health toggle and search. Red = outages, attacks and netbug errors; orange = lag. |
| **Minimal** pill | Top-right popover cutting netbug's own traffic for mobile data (any device that can open the page) |
| **Protection** tab | Pin and verify the real router (laptop only) |
| **System** tab | Version, updates, export of all logs, uptime/memory and uninstall (laptop only) |

What the states mean:

- **Outage**: no internet for 2 seconds or more (both test pings, DNS, TCP or UDP failing). netbug saves a snapshot of the network state. The seconds of a router check (which cuts the connection on purpose) are tagged `router_check` and never count.
- **Lag**: the router itself answers slowly (15 ms+) or drops pings along with the internet.
- **Cloudflare route degraded**: 1.1.1.1 or 162.159.192.1 (Cloudflare's anycast edge prefix) is losing pings or running twice as slow as usual while Google is fine. Discord and other sites behind Cloudflare suffer, everything else works (even when 1.1.1.1 itself stays fast on a local PoP). It's your ISP's route to Cloudflare, not your network. "Usual" isn't updated while it's degraded, so a long slowdown stays flagged; after 2 hours netbug starts learning again, so a route that has become slower for good counts as usual about 30 minutes later.
- **VPN shown in red**: a VPN carries your traffic, so the internet readings measure the VPN, not your ISP.
- **"Windows network name, SSID hidden"** next to Wi-Fi: Windows 11 24H2+ hides the Wi-Fi name from apps without location access, so netbug shows the name Windows gave the network instead. Usually the same, but it can be renamed or end in " 2".

Other devices on the network can open the page at `http://<laptop-ip>:8787/` (view-only except for the **Minimal** mode popover): netbug adds the inbound Windows Firewall rule for TCP 8787 itself. They'd see your public IP, router MAC and process names.

## Minimal mode

For mobile data (a phone's USB tethering, a 4G/5G modem), where extra connections hurt more than on a wired LAN. It cuts netbug's internet traffic by about 90%:

- Kept: a ping to 1.1.1.1 every 2 s (Google only to confirm a failure), the phone/router ping every second (it never leaves the cable), DNS every minute (every second while it fails), the public IP every 30 min, the update check every 15 min (as in normal mode). Outages are still logged.
- Stopped: the TCP, TLS and UDP checks, the regular Google and 162.159.192.1 pings and the Cloudflare route check, the ARP watch, the automatic router check, the MAC announce, and the network tests in outage snapshots (which are taken at most every 10 min). Their readings show "Off". **Check now** is off too (it listens to the ARP watch); **Test and pin** still works.

It turns on by itself when the internet comes through a phone's USB tether or a mobile broadband adapter (switch **Auto on phone tether**, on by default), stays on for 60 s if the tether drops out, and turns off on any other network. On a tether, router protection is off and greyed out whatever the mode: **Check now**, **Test and pin**, **Pin router permanently**, **Auto-detect real router** and **Keep router updated** (nothing is sent). The phone is the router, nobody else is on that link, and each test cuts the connection. The switches keep their settings for other networks, and a pin made elsewhere can still be turned off. A phone's Wi-Fi hotspot looks like any Wi-Fi: use the **Minimal mode** switch in the top-right **Minimal** popover. Both switches work from any device that can open the page, and each change is logged with the device's IP.

## Router protection

The attack: another device tells your laptop "I'm the router" and swallows your traffic. The fix is to pin the real router's address so Windows ignores fake claims (under the **Protection** tab).

1. If **Test & pin a router MAC** lists a router, click **Test and pin**. It pins only if the test proves it's the real router.
2. Otherwise click **Check now**. The connection drops for a few seconds while it tests each candidate. When it finds the real router, turn on **Pin router permanently**.
3. Leave **Keep router updated** on. The pin protects only your laptop; this also corrects the router about once a second if someone lies to it about you.

The dropdown only lists a built-in router when it's actually on your current network, plus whatever you've pinned and the last check's result.

netbug trusts the first router MAC it sees on each network (or the pinned or proven one) and raises **GATEWAY MAC CHANGED** if another MAC takes over. Moving to another network that happens to use the same router address (common at home: `192.168.1.1`) isn't an alarm: another adapter, router address, Wi-Fi name or Windows network name starts a fresh trust. Coming back to a network you left is "new" again, so pin the routers you rely on.

A check is never cut short: **Install \<version\> now** and **Uninstall** wait for it, and if netbug is stopped mid-check anyway, the next start puts the router's address entry back.

**Auto-detect real router** is off by default: it runs checks by itself, and each one cuts the connection for a few seconds. It never runs on a phone tether or in minimal mode.

On a phone's USB tether or a mobile broadband adapter, all of this is off and greyed out (see [Minimal mode](#minimal-mode)). A phone's Wi-Fi hotspot can't be told apart from other Wi-Fi.

Moving the adapter to a different network that uses the same router IP? Turn the pin off first.

If the router is replaced, the pin goes stale and the internet stops working. The outage line in the log prints the command to remove it, or turn the pin off on the page.

## Updates

netbug checks GitHub 2 minutes after it starts, then every 15 minutes (in minimal mode too), and installs new releases by itself. **Install \<version\> now** under the **System** tab does it at once and shows a progress bar and the current step. netbug restarts for a few seconds and the page reloads.

The updater checks the download against the asset's SHA-256 **when GitHub supplies that digest**; a mismatch stops the update. It also checks that the file is a .NET assembly named `netbug` with at least the release's version. These checks trust this GitHub repository and its release metadata. The assembly check is a format/version check, and the hash from the same release does not protect against a compromised publisher account. Releases are not code-signed.

The previous version is kept as `netbug.old.exe`. If an update fails, the page says why and netbug keeps running. Automatic retries wait an hour.

## Logs

Logs are in `C:\ProgramData\netbug\logs`, kept 30 days and capped at 500 MB. `events.log` itself stays (it's written all the time): at 20 MB it moves to `events-<time>.log`, and those parts follow the 30-day and 500 MB rules.

| File | Contents |
|---|---|
| `events.log` | The timeline: outages, lag, Cloudflare route, router MAC changes, ARP spoofing, interface, Wi-Fi, network profile and VPN changes, public IP and NAT changes, minimal mode on/off and switch changes, hourly health |
| `netbug-<date>.csv` | One row every 5 s (every 1 s around outage-type failures, lag and router checks) with every reading. `dns_ms` and `tcp_ms` hold their background check's latest result. `ssid` is the Wi-Fi name from Windows' Wi-Fi API (empty without location access); `net_profile` is Windows' name for the network, on any adapter; `minimal` is 1 in minimal mode, where readings that weren't measured are empty (as are readings with no result yet) |
| `snapshots\` | Per incident: full network state, a packet capture (`.etl`) and the ARP traffic from the 15 minutes before |

**Export zip** under the **System** tab downloads everything without redaction, including network identifiers and incident captures. Share it only with the intended recipient after reviewing its contents.

For published text reports, `tools/redact.ps1` replaces MAC-address patterns and terms configured in a local list. Review the remaining text, screenshots, video and audio separately before sharing; a redacted filename is not a privacy guarantee. Check Git history too: adding a file to `.gitignore` or removing it from the current tree leaves earlier committed copies in history.

## Uninstall

Click **Uninstall** on the **System** tab (twice), or run `netbug.exe --uninstall`. It removes the program, the startup task and the router pin. Logs stay.

## Footprint

About 1% of one CPU core at low priority, ~30–45 MB of RAM, plus ~515 MB for the `pktmon` packet capture (a fixed buffer, mostly paged out). Network use is under 1 KB/s (about 0.1 KB/s in minimal mode, which also stops `pktmon`). Disk: a few MB a day.

Treat these figures as approximate, environment-dependent estimates. The [changelog](CHANGELOG.md) records validation and fixes for individual changes.

---

## For developers

### Build

```powershell
pwsh -File tools\build.ps1            # -> tools\netbug.exe; -Out <path> to write elsewhere
```

It uses the C# compiler that ships with Windows (.NET Framework 4.x) and embeds the page, font and scripts. Known routers go in `tools\routers.local.txt` (gitignored), one per line: `<gateway ip> <MAC> [label]`. The script embeds the file when it exists; the release exe is built with it.

A repo build (with `dashboard.html` next to it) runs from `tools\` and registers the logon task on first run if none exists. It doesn't update itself: it reports new releases. To update it:

```powershell
git pull
Stop-ScheduledTask netbug; Get-Process netbug -ErrorAction SilentlyContinue | Stop-Process -Force
pwsh -File tools\build.ps1
Start-ScheduledTask netbug
```

`tools\dashboard.html` is read from disk on every request, so page edits need no rebuild.

### How it works

- **Every second:** pings to the gateway, 1.1.1.1, 162.159.192.1 and 8.8.8.8, plus packet counters. DNS (every 2 s; asks the gateway, else the adapter's own DNS servers), a TCP connect (every 10 s) and the router MAC (every 10 s) run in the background so a slow probe never delays a round. A failed DNS or TCP check is retried the next second. The public IP is read every 5 min.
- **Always** (except in minimal mode, which stops all four and pings 1.1.1.1 every 2 s instead):
  - one TLS connection (checked every 15 s)
  - a UDP socket doing STUN every 2 s (UDP time and NAT mapping)
  - an ARP-only `pktmon` capture that flags any other device claiming the router's or the laptop's IP (`ARP SPOOFING DETECTED`), judged every 5 min and before each snapshot; only its last 15 min count, and a new network clears it
  - the MAC announce: an ARP request about once a second, so the router keeps this laptop's real MAC (**Keep router updated**)
- **Interface:** the network adapter carrying the traffic. VPN adapters are never picked, but logged when they carry the traffic.
- **Restarts:** updates and health restarts (past 200 MB, 5000 handles or 100 threads) go through the logon task.
- **Control API:** `/api/fix…` accepts requests only from the laptop itself, with the page's per-run token. `/api/minimal` (the minimal mode switches) accepts any device, but only with an `X-Netbug-Minimal` header, which other websites can't send.

Every timestamp carries the date and UTC offset (`2026-11-04 08:01:02 +08:00`). A snapshot capture opens as text with `pktmon etl2txt <file>.etl --out <file>.txt` (admin).

### Repo layout

| Path | What |
|---|---|
| `tools/netbug.cs` | The program |
| `tools/dashboard.html` | The page |
| `tools/build.ps1` | Build script |
| `tools/snapshot.ps1` | Incident snapshot, run by netbug |
| `tools/arpwatch.ps1` | Reads a snapshot capture: who claimed the router's or the laptop's IP |
| `tools/redact.ps1` | Builds the `REDACTED_*.md` reports from gitignored originals |
| `tools/fonts/` | Inter font (SIL Open Font License) |
| `REDACTED_*.md` | Incident report, hostel report, network scan, attacker handoff |
| `video/` | The explainer video (its source is kept locally, not on GitHub) |
| `CHANGELOG.md` | Every change, newest first |
| `AGENTS.md` | Rules for coding agents working on the repo, and the log-analysis checklist |
