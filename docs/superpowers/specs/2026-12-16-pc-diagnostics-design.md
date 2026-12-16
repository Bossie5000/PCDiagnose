# PC Diagnostics Tool — Design

Date: 2026-12-16
Status: draft for approval

## 1. Intent

A free Windows desktop app that tells an ordinary user **what is slowing their PC down and how to fix it**. It scans the machine, flags problems it can judge on its own, and hands the scan to the user's own AI (Claude or ChatGPT, free tiers included) for a deeper, prioritised analysis. The AI's answer is pasted back into the app, which shows it as a clean review screen.

It started as a tool for the owner's own PC but must work on anyone's Windows PC.

## 2. Goals, non-goals, anti-goals

**Goals**
- Find the common causes of slowness: full drives, bloated temp/cache folders, too many startup programs, memory/CPU hogs, failing or worn disks, power-saver mode, pending updates/reboots, crashes and hardware errors in the event logs, problem drivers.
- Be useful with no AI at all (built-in rules), and better with AI.
- Cost the user nothing: no API keys, no accounts, no subscriptions required.
- Clear for non-technical users: plain-language problem, severity, what to do.

**Non-goals (v1)**
- Applying fixes. v1 reports only. The fix catalogue is designed now (section 7) so v2 can switch it on.
- Continuous monitoring / background service / tray icon.
- macOS, Linux, Windows on ARM (later maybe).
- Malware scanning.

**Anti-goals (a failure even if it "works")**
- Anything that could break a PC: registry "cleaning", driver updating, deleting outside known temp/cache locations, running commands written by an AI.
- Scareware behaviour: inflated severities, alarm colours for trivia, upsells.
- Sending data anywhere without the user doing it. The app itself makes **no network calls**; the only data leaving the PC is what the user pastes into their AI.
- Leaking personal info in the prompt (usernames, computer name, document paths).

## 3. Constraints

- Windows 10 (22H2) and Windows 11, x64.
- Runs elevated (administrator) — needed for SMART/reliability counters, system event logs, `C:\Windows\Temp`, services, scheduled tasks, and later for fixes. One UAC prompt per launch.
- Developed on Linux; cannot be run here. Windows-only code must sit behind interfaces so logic (rules, prompt building, reply parsing) can be unit-tested on Linux with recorded scan data. The owner tests on real Windows.
- **Scan the signed-in user, not the elevated account** (builder's call). On a standard-user PC the UAC prompt elevates as a different admin account. The app detects the interactive user (owner of the session's `explorer.exe`) and reads *their* profile folders and registry hive (`HKEY_USERS\<SID>`) for temp, browser caches, Recycle Bin, Startup folder, HKCU Run/`StartupApproved`. Scans and settings are stored under that user's `%LOCALAPPDATA%`. Redaction covers both account names. Other people's profiles on the same PC are **not** scanned; the system-wide `C:\Windows\Temp` is. v2 fixes target the same signed-in user.
- **Language** (builder's call): app UI is English in v1. Checks never match on display text that Windows translates (power plan names, event messages); they use GUIDs, event IDs/providers, and codes. The prompt asks the AI to write `summary`, `explanation` and `manual` in the Windows display language; JSON keys and IDs stay English.
- Unsigned at first → SmartScreen "Windows protected your PC" on first run. Documented in the readme; code-signing is a later purchase.
- AI integration must work with free Claude and ChatGPT accounts. Researched 2026-12: Claude subscriptions cannot be used by third-party apps (API keys are billed separately); "Sign in with ChatGPT" plan usage requires OpenAI approval and covers ChatGPT only. Hence copy-paste.

## 4. Approaches considered

| Approach | Trade-off | Decision |
|---|---|---|
| **C# / .NET native app, elevated** | Full access to WMI/CIM, event logs, registry, services, Task Scheduler, storage APIs, COM (Windows Update). Single .exe. SmartScreen warning until signed. | **Chosen** — owner wants the option with the most access to diagnose and later fix. |
| PowerShell script + basic window | Tiny, no install; but blocked by default execution policy, awkward UI. | Rejected |
| Electron | Easy polish; ~150 MB; reaches the OS through shell-outs. | Rejected |

AI integration:

| Approach | Trade-off | Decision |
|---|---|---|
| **Copy prompt → user's AI → paste reply back** | Free, any account, no approval. Two manual copy/paste steps. | **Chosen** (owner: "as free as possible") |
| Bring-your-own API key | Seamless, but pay-per-use and hard for normal users. | Rejected for v1 |
| Sign in with ChatGPT | Smooth for Plus/Pro; needs OpenAI approval; no Claude. | Rejected for v1 |

## 5. Tech decisions (builder's calls, stated)

- **.NET 10 (LTS), WPF, C#.** (.NET 8 left support Nov 2026.) Build with `EnableWindowsTargeting=true` so it compiles on Linux.
- **Self-contained, single-file x64 .exe** so users install nothing.
- App manifest: `requireAdministrator`.
- Storage: `%LOCALAPPDATA%\PcDiag\` — `scans\<scanId>.json`, `analyses\<scanId>.json`, `settings.json`.
- Tests: xUnit for rules, prompt builder, reply parser, redaction — all run on Linux against fixture scans.

## 6. User flow

```
Home ──[Scan my PC]──► Scanning (progress per check, ~30–60 s)
   ▼
Results (built-in findings, sorted by severity)
   ├─ [Copy for Claude]  → copies prompt, opens claude.ai/new
   ├─ [Copy for ChatGPT] → copies prompt, opens chatgpt.com
   ├─ [Preview what will be shared]
   ▼
Import: "Paste the AI's reply" box (+ auto-detect if clipboard holds a valid reply)
   ▼
Review: AI summary at top; findings merged with built-in ones;
        each finding → explanation, evidence, recommended actions
        (fix buttons visible but disabled: "Automatic fixes coming soon")
```

Home also lists past scans (date, top issues) and lets the user reopen one.

## 7. Checks (v1 catalogue)

Each check has a stable ID, collects data, and has a built-in rule producing a severity: `high`, `medium`, `low`, `ok`, or `unavailable`.

| ID | What it collects | Built-in rule (initial thresholds, tunable) |
|---|---|---|
| `system.info` | OS edition/build, CPU, RAM total, GPU, model, install date, uptime | uptime > 7 days → low ("restart") |
| `disk.space` | Per fixed drive: size, free | system drive free < 10% or < 15 GB → high; < 20% → medium |
| `disk.type` | Media type per physical disk (SSD/HDD) | Windows on HDD → medium ("biggest single upgrade") |
| `disk.health` | `MSFT_PhysicalDisk` health, `MSFT_StorageReliabilityCounter` (wear, errors, temp) | unhealthy / wear > 90% / read errors > 0 → high |
| `cleanup.temp` | Size of the signed-in user's Temp folder and `C:\Windows\Temp` | > 5 GB → medium; > 1 GB → low |
| `cleanup.wucache` | `C:\Windows\SoftwareDistribution\Download` size | > 3 GB → low |
| `cleanup.recyclebin` | Recycle Bin size per drive | > 5 GB → low |
| `cleanup.browsercache` | Chrome / Edge / Firefox cache sizes | > 2 GB total → low |
| `startup.items` | Run keys (HKCU/HKLM/WOW64), Startup folders, logon scheduled tasks; enabled state from `StartupApproved`; publisher | > 10 enabled non-Microsoft items → medium |
| `perf.cpu` | 10 s sample: total CPU %, top 10 processes by CPU | sustained > 80% at idle → high |
| `perf.memory` | Total/available RAM, commit charge, top 10 by working set | available < 15% → high; RAM ≤ 4 GB → medium |
| `perf.disk` | 10 s sample of disk active time | > 90% sustained → high |
| `power.plan` | Active plan, on battery?, battery saver | Power saver on AC → medium |
| `updates.pending` | Pending-reboot registry flags; last successful update install date (Windows Update COM) | reboot pending → medium; no update > 60 days → medium |
| `events.stability` | Last 14 days: Kernel-Power 41, BugCheck 1001, disk errors (disk 7/51/153, Ntfs 55), WHEA, Resource-Exhaustion 2004, app crashes (1000) counts + top crashing apps | any BSOD/WHEA/disk error → high; ≥ 3 unexpected shutdowns → medium |
| `drivers.problems` | `Win32_PnPEntity` with error code ≠ 0 | any → medium |
| `security.av` | `SecurityCenter2` products, Defender status | > 1 active real-time AV → medium; none → high |
| `services.thirdparty` | Auto-start non-Microsoft services | info only (fed to AI) |
| `hw.temps` (optional) | CPU/GPU temps via a hardware-monitor library | off by default; see §11 |

A check that fails or lacks access returns `unavailable` with a reason; the scan never aborts because one check failed. Every check has a timeout (default 20 s).

## 8. Fix catalogue (defined now, executed in v2 only)

IDs the AI may recommend. In v1 they render as disabled buttons with a plain-language "how to do it yourself" text written by us (not the AI).

`temp.cleanup`, `wucache.cleanup`, `recyclebin.empty`, `browsercache.cleanup`, `startup.disable:<itemId>`, `power.set:balanced`, `power.set:high`, `storagesense.enable`, `system.restart`, `updates.open` (opens Settings › Windows Update), `diskcleanup.open` (opens Disk Cleanup).

v2 rules (recorded now so v1 doesn't paint us into a corner): only these IDs; Windows' own reversible mechanisms (e.g. `StartupApproved` flag, not deleting Run keys); confirmation per fix; a system restore point before any batch; never act on anything not in the catalogue.

## 9. The AI round trip

### 9.1 Prompt (what gets copied)

Plain text, in this order:
1. Role and task: "You are analysing a Windows PC scan to find what slows it down…"
2. Rules: use only the check IDs and fix IDs listed; don't invent fixes; for anything else, give manual advice as text; be honest about severity; reply with **one** JSON code block and nothing else.
3. The reply schema (9.2) with a tiny example.
4. The fix catalogue (IDs + one-line meaning).
5. The scan as compact JSON (redacted, §9.4).

Target size ≤ 25 KB (fits free tiers). If larger, trim lowest-value lists first (process lists to top 5, services list, crash detail).

### 9.2 Reply schema (`pcdiag-analysis/1`)

```json
{
  "schema": "pcdiag-analysis/1",
  "scanId": "2026-12-16T08-30-12Z-7f3a",
  "summary": "Two things are slowing this PC most: ...",
  "findings": [
    {
      "checkId": "startup.items",
      "severity": "medium",
      "title": "14 programs start with Windows",
      "explanation": "Plain-language why this matters.",
      "evidence": "Spotify, Steam, Teams ...",
      "actions": [
        { "fixId": "startup.disable:run-hkcu-spotify", "why": "Not needed at boot" },
        { "manual": "Open Steam settings and untick 'Run at startup'." }
      ]
    }
  ]
}
```

### 9.3 Import and validation

- Accept pasted text with surrounding chatter or markdown fences: extract the first JSON object containing `"schema": "pcdiag-analysis/1"`.
- `scanId` must match a stored scan; otherwise ask "This reply is for a different scan — import anyway?"
- Unknown `checkId` → shown under "Other observations". Unknown `fixId` → dropped, counted in a small "ignored suggestions" note.
- Severity must be one of the allowed values, else `low`.
- Text fields are length-capped and shown as plain text only (no links rendered clickable, nothing executed). `manual` text carries a small "advice from your AI — check before following" label.
- Malformed reply → friendly error and a [Copy repair prompt] button that asks the AI to resend valid JSON.

### 9.4 Redaction

Before building the prompt: replace the Windows username with `<user>`, remove computer name, domain, serial numbers, MAC/IP addresses, and collapse user-profile paths (`C:\Users\<user>\…`). [Preview what will be shared] shows the exact text.

## 10. Merging built-in and AI findings

Review screen shows one list per check. If the AI covered a check, its title/explanation/actions are shown with the built-in severity beside it when they disagree ("App rule: medium · AI: high"). Checks the AI skipped keep the built-in finding. Sort: high → medium → low → ok.

## 11. Open/later items

- `hw.temps`: needs a kernel-level hardware driver to read sensors. Off by default; builder to choose the library and confirm its driver isn't flagged by Defender before enabling. If no clean option, leave out of v1.
- Code-signing certificate (removes SmartScreen warning).
- v2: enable fixes; BYOK or Sign in with ChatGPT as an optional "analyse inside the app" path.

## 12. Left to the builder

Project/folder structure, WPF styling, exact WMI/CIM queries, how sampling runs in parallel, threshold tuning, error message wording, packaging/release script, CI (a Windows runner for build + smoke test is recommended).
