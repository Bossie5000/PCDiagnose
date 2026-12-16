# PC Diagnostics v1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A free, elevated Windows desktop app that scans a PC for causes of slowness, rates them with built-in rules, round-trips the scan through the user's own AI by copy-paste, and shows a merged review. Report-only.

**Architecture:** Three projects. `PcDiagnose.Core` (plain `net10.0`, no Windows APIs) holds models, rules, redaction, prompt building, reply parsing, merging, storage and the check runner — all unit-tested on Linux. `PcDiagnose.Windows` (`net10.0-windows`) holds one collector class per check, each returning raw data that Core rules judge. `PcDiagnose.App` (WPF) is the UI plus a headless `--scan <file>` mode used by CI and for debugging on user PCs.

**Tech Stack:** .NET 10, C#, WPF, `System.Management` (WMI/CIM), `Microsoft.Win32.Registry`, `System.Diagnostics.Eventing.Reader`, `System.Text.Json`, xUnit. GitHub Actions `windows-latest` builds, tests, runs a smoke scan and publishes the `.exe`.

**Spec:** `docs/superpowers/specs/2026-12-16-pc-diagnostics-design.md`

## Global Constraints

- Windows 10 22H2 and Windows 11, x64 only.
- .NET 10 (LTS); every project sets `<EnableWindowsTargeting>true</EnableWindowsTargeting>` where it targets windows so it compiles on Linux.
- App manifest `requireAdministrator`.
- Publish self-contained single-file x64: `PcDiagnose.exe`.
- The app makes **no network calls**. Opening `https://claude.ai/new` or `https://chatgpt.com/` in the default browser is the only outbound action.
- Never execute anything derived from AI text. v1 executes **no** fixes at all.
- Storage root: the *interactive* user's `%LOCALAPPDATA%\PcDiag\` — `scans\<scanId>.json`, `analyses\<scanId>.json`, `settings.json`.
- Collectors target the interactive user (owner of the session's `explorer.exe`), never the elevated account's profile/HKCU. Other users' profiles are not scanned.
- Collectors never match on translated display text; use GUIDs, event IDs + providers, codes.
- Severity values: `high`, `medium`, `low`, `ok`, `unavailable`. AI may use `high|medium|low|info`; anything else → `low`.
- Per-check timeout default 20 s; one check failing never aborts a scan.
- Prompt target ≤ 25 KB (UTF-8 bytes).
- Reply schema id `pcdiag-analysis/1`; scan schema id `pcdiag-scan/1`.
- UI English. Prompt asks the AI to write prose fields in the Windows display language (`CultureInfo.CurrentUICulture.EnglishName`).

## Review Focus

1. **Standard-user PC elevated by another admin** → profile-scoped checks and storage must point at the signed-in user. Pinned by `InteractiveUserTests` (Task 3, resolver selection logic with fake process list) and a manual check in Task 11.
2. **Pasted reply wrapped in chatter, markdown fences, smart quotes, or truncated** → parser extracts the JSON or gives the friendly error with repair prompt, never crashes. Pinned in Task 8.
3. **Redaction misses** (username inside paths with different casing, username that is also a common word like "Admin", computer name inside event text) → nothing identifying in the prompt. Pinned in Task 7.
4. **Very large scan** (hundreds of startup items/services/crashes) → prompt trimmed under 25 KB with priorities kept. Pinned in Task 7.
5. **Collector access denied or WMI class missing** (e.g. `MSFT_StorageReliabilityCounter` absent on some drives/VMs) → `unavailable` with reason, scan completes. Pinned by `CheckRunnerTests` (Task 3) and the CI smoke scan (VM lacks several sensors).

---

## File Structure

```
PcDiagnose.sln
Directory.Build.props                 # net10.0, nullable, LangVersion latest, TreatWarningsAsErrors
.github/workflows/build.yml           # build, test, smoke scan, publish artifact
.github/workflows/release.yml         # on tag v*: attach PcDiagnose.exe to GitHub Release
README.md                             # what it is, download, SmartScreen note, privacy
src/PcDiagnose.Core/
  Model/Severity.cs  CheckResult.cs  ScanResult.cs  CheckIds.cs
  Rules/IRule.cs  Rules.cs  Thresholds.cs
  Running/ICheck.cs  CheckRunner.cs
  Users/InteractiveUser.cs  InteractiveUserSelector.cs
  Ai/FixCatalog.cs  Redactor.cs  PromptBuilder.cs  AnalysisReply.cs  ReplyParser.cs
  Review/ReviewItem.cs  ReviewMerger.cs
  Storage/ScanStore.cs
  Json/JsonDefaults.cs
src/PcDiagnose.Windows/
  WindowsUserResolver.cs
  Checks/<one file per check>.cs     # e.g. DiskSpaceCheck.cs
  Checks/AllChecks.cs                # factory list
src/PcDiagnose.App/
  App.xaml(.cs)  app.manifest  HeadlessScan.cs
  Views/HomeView  ScanningView  ResultsView  ImportView  ReviewView (.xaml/.cs)
  ViewModels/MainViewModel.cs  ...
tests/PcDiagnose.Core.Tests/
  Fixtures/scan-typical.json  scan-huge.json  reply-*.txt
  <one test file per Core class>
```

`CheckResult.Data` is a `JsonObject` of raw facts (bytes, counts, lists). Rules read it; prompt builder serialises it. Collectors never assign severity themselves except `unavailable`.

---

### Task 1: Skeleton, models, CI that produces a runnable .exe

**Files:** Create `PcDiagnose.sln`, `Directory.Build.props`, all three `.csproj`, `tests/PcDiagnose.Core.Tests.csproj`, `Core/Model/*`, `Core/Json/JsonDefaults.cs`, `App/App.xaml(.cs)`, `App/app.manifest`, `.github/workflows/build.yml`, `.gitignore`. Test: `tests/.../ModelJsonTests.cs`.

**Interfaces — Produces:**
- `enum Severity { Ok, Low, Medium, High, Unavailable }` serialised lower-case.
- `record CheckResult(string CheckId, Severity Severity, string Title, string Detail, JsonObject Data, string? UnavailableReason)`
- `record ScanResult(string Schema /* "pcdiag-scan/1" */, string ScanId, DateTimeOffset StartedAt, TimeSpan Duration, string AppVersion, IReadOnlyList<CheckResult> Checks)`
- `static class CheckIds` — const strings for every ID in spec §7.
- `static ScanId.New(DateTimeOffset now) => "2026-12-16T08-30-12Z-7f3a"` format (UTC timestamp + 4 hex).
- `JsonDefaults.Options` — camelCase, enums as lower-case strings, indented false.

- [ ] Step 1: Test `ScanResult_RoundTrips` (serialise → deserialise equal, `"severity":"medium"` present) and `ScanId_HasExpectedShape` (regex `^\d{4}-\d\d-\d\dT\d\d-\d\d-\d\dZ-[0-9a-f]{4}$`).
- [ ] Step 2: Run `dotnet test tests/PcDiagnose.Core.Tests` → FAIL (types missing).
- [ ] Step 3: Implement models, JsonDefaults, ScanId.
- [ ] Step 4: Run tests → PASS.
- [ ] Step 5: App: empty WPF window titled "PC Diagnose" showing "Hello — running as admin: {bool}"; manifest `requireAdministrator`. csproj publish props: `PublishSingleFile`, `SelfContained`, `RuntimeIdentifier=win-x64`, `IncludeNativeLibrariesForSelfExtract`.
- [ ] Step 6: `build.yml` on push/PR, `windows-latest`: setup-dotnet 10.x → `dotnet test` → `dotnet publish src/PcDiagnose.App -c Release -o out` → upload artifact `PcDiagnose-exe` (`out/PcDiagnose.exe`).
- [ ] Step 7: Commit, push, verify run green with `gh run watch`; artifact exists.
- [ ] **User checkpoint:** user downloads artifact, runs it, confirms UAC prompt and "running as admin: True".

### Task 2: Built-in rules

**Files:** `Core/Rules/IRule.cs`, `Rules.cs`, `Thresholds.cs`. Test: `RulesTests.cs`.

**Interfaces — Produces:**
- `interface IRule { string CheckId { get; } (Severity, string Title, string Detail) Evaluate(JsonObject data); }`
- `static Rules.Apply(CheckResult raw) -> CheckResult` (leaves `Unavailable` untouched; unknown check → `Ok`).
- `Thresholds` holds every number from spec §7 as named constants.

Data keys each rule reads (collectors in Tasks 4–6 must produce exactly these):
| check | keys |
|---|---|
| system.info | `uptimeHours` |
| disk.space | `drives[]{letter,isSystem,totalBytes,freeBytes}` |
| disk.type | `disks[]{mediaType:"SSD"|"HDD"|"Unknown",hostsSystem}` |
| disk.health | `disks[]{healthStatus:"Healthy"|"Warning"|"Unhealthy"|"Unknown",wearPercent?,readErrorsTotal?}` |
| cleanup.temp / wucache / recyclebin / browsercache | `totalBytes`, `locations[]{name,bytes}` |
| startup.items | `items[]{id,name,publisher,isMicrosoft,enabled,source}` |
| perf.cpu | `avgPercent`, `top[]{name,percent}` |
| perf.memory | `totalBytes`, `availableBytes`, `top[]{name,bytes}` |
| perf.disk | `avgActivePercent` |
| power.plan | `activeSchemeGuid`, `onAc` |
| updates.pending | `rebootPending`, `lastInstallUtc?` |
| events.stability | `unexpectedShutdowns`, `bugchecks`, `diskErrors`, `whea`, `resourceExhaustion`, `appCrashes`, `topCrashers[]` |
| drivers.problems | `devices[]{name,errorCode}` |
| security.av | `products[]{name,realtimeOn}` |
| services.thirdparty | `services[]` (always `Ok`) |

- [ ] Step 1: Tests, one per threshold edge from spec §7, e.g. `DiskSpace_SystemDrive9PercentFree_IsHigh`, `DiskSpace_14GBFree_IsHigh`, `DiskSpace_19PercentFree_IsMedium`, `Temp_6GB_IsMedium`, `Temp_2GB_IsLow`, `Temp_500MB_IsOk`, `Startup_11NonMicrosoftEnabled_IsMedium` (disabled and Microsoft items not counted), `Memory_4GBTotal_IsMedium`, `Memory_10PercentAvailable_IsHigh`, `Power_PowerSaverGuid_a1841308-3541-4fab-bc81-f71556f20b4a_OnAc_IsMedium` / `OnBattery_IsOk`, `Updates_RebootPending_IsMedium`, `Updates_61DaysOld_IsMedium`, `Events_OneBugcheck_IsHigh`, `Events_3UnexpectedShutdowns_IsMedium`, `Av_TwoRealtime_IsMedium`, `Av_None_IsHigh`, `Uptime_8Days_IsLow`, `DiskType_SystemOnHdd_IsMedium`, `DiskHealth_Wear91_IsHigh`, `Unavailable_Passthrough`. Title strings plain English, e.g. "Drive C: is almost full (9% free)".
- [ ] Step 2: Run → FAIL. Step 3: implement. Step 4: Run → PASS. Step 5: Commit.

### Task 3: Check runner, interactive-user resolution, headless scan

**Files:** `Core/Running/ICheck.cs`, `CheckRunner.cs`, `Core/Users/InteractiveUser.cs`, `InteractiveUserSelector.cs`, `Windows/WindowsUserResolver.cs`, `Windows/Checks/AllChecks.cs`, `App/HeadlessScan.cs`. Tests: `CheckRunnerTests.cs`, `InteractiveUserTests.cs`.

**Interfaces — Produces:**
- `interface ICheck { string Id { get; } Task<JsonObject> CollectAsync(ScanContext ctx, CancellationToken ct); }`
- `record ScanContext(InteractiveUser User)`
- `record InteractiveUser(string UserName, string Sid, string ProfilePath, string LocalAppData, string ComputerName)`
- `CheckRunner(IEnumerable<ICheck>, TimeSpan perCheckTimeout)`, `Task<ScanResult> RunAsync(ScanContext, IProgress<(string checkId, int done, int total)>?, CancellationToken)` — runs checks in parallel (max 4), exception → `Unavailable` with `ex.Message`; timeout → `Unavailable` "Timed out after 20 s"; `UnauthorizedAccessException` → "Access denied"; then `Rules.Apply`.
- `InteractiveUserSelector.Select(IEnumerable<(int sessionId,string sid,string userName)> explorerOwners, int activeConsoleSession) -> (string sid,string userName)?` — prefers explorer in active console session, else first; null if none.
- `WindowsUserResolver.Resolve() -> InteractiveUser` — enumerate `explorer.exe` owners via WMI `Win32_Process.GetOwnerSid`, `WTSGetActiveConsoleSessionId`; profile path from `HKLM\...\ProfileList\<sid>\ProfileImagePath`; LocalAppData = `<profile>\AppData\Local`. Fallback to current process user when no explorer (CI).
- Registry access for the user: helper `UserRegistry.OpenCurrentUser(InteractiveUser) -> RegistryKey` = `HKEY_USERS\<sid>`.
- `HeadlessScan.RunAsync(string outPath)` — invoked by `PcDiagnose.exe --scan <path>`; writes ScanResult JSON, exit 0.

- [ ] Step 1: Tests: `Runner_ThrowingCheck_IsUnavailableAndOthersComplete`, `Runner_SlowCheck_TimesOut` (timeout 100 ms), `Runner_AccessDenied_ReasonIsAccessDenied`, `Runner_AppliesRules`, `Selector_PrefersActiveConsoleSession`, `Selector_NoExplorer_ReturnsNull`.
- [ ] Step 2: FAIL → Step 3: implement → Step 4: PASS.
- [ ] Step 5: CI: add step `out\PcDiagnose.exe --scan scan.json` (wait for exit) and upload `scan.json` as artifact `smoke-scan`. With zero checks registered it must still produce a valid file.
- [ ] Step 6: Commit; CI green.

### Task 4: Checks A — system, disks, cleanup

**Files:** `Windows/Checks/SystemInfoCheck.cs`, `DiskSpaceCheck.cs`, `DiskTypeCheck.cs`, `DiskHealthCheck.cs`, `TempCheck.cs`, `WuCacheCheck.cs`, `RecycleBinCheck.cs`, `BrowserCacheCheck.cs`; register in `AllChecks`.

Sources (decided): `Win32_OperatingSystem`, `Win32_Processor`, `Win32_ComputerSystem`, `Win32_VideoController`; `DriveInfo` (fixed drives); `root\Microsoft\Windows\Storage` `MSFT_PhysicalDisk` (MediaType 3=HDD, 4=SSD; HealthStatus 0/1/2) + `MSFT_StorageReliabilityCounter` via `MSFT_PhysicalDiskToStorageReliabilityCounter` association; system disk via `MSFT_Partition` where `DriveLetter='C'`(system drive letter from `Environment.SystemDirectory`). Folder sizes: iterative enumeration with `EnumerationOptions{IgnoreInaccessible=true, RecurseSubdirectories=true, AttributesToSkip=ReparsePoint}`. Temp = `<profile>\AppData\Local\Temp` + `%SystemRoot%\Temp`. Recycle Bin = `<drive>\$Recycle.Bin\<sid>` per fixed drive. Browser caches under user LocalAppData/AppData: Chrome & Edge `User Data\*\Cache`, `Code Cache`; Firefox `Mozilla\Firefox\Profiles\*\cache2`.

- [ ] Step 1: Each collector emits exactly the Task 2 keys. Pure helper `FolderSize.Sum(IEnumerable<string> roots, CancellationToken)` lives in Core with test `FolderSize_SkipsMissingAndSymlinks` (Linux temp dir).
- [ ] Step 2: FAIL → implement → PASS.
- [ ] Step 3: Push; CI smoke scan shows these 8 checks, each either with data or `unavailable` with a reason (VM may lack reliability counters).
- [ ] **User checkpoint:** user runs `PcDiagnose.exe --scan C:\temp\scan.json` (or the UI hello screen) and sends scan.json; compare sizes with Explorer.
- [ ] Step 4: Commit.

### Task 5: Checks B — startup, performance, power

**Files:** `StartupItemsCheck.cs`, `CpuCheck.cs`, `MemoryCheck.cs`, `DiskActivityCheck.cs`, `PowerPlanCheck.cs`.

Sources: Run keys `Software\Microsoft\Windows\CurrentVersion\Run` in user hive, HKLM, HKLM WOW6432Node; Startup folders (user `AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup`, ProgramData equivalent); enabled state from `...\Explorer\StartupApproved\Run|Run32|StartupFolder` (first byte even → enabled, odd → disabled); logon scheduled tasks via `schtasks /query /xml ONE` parsed for `LogonTrigger` (or Task Scheduler COM) — excluding `\Microsoft\` path. Publisher from `FileVersionInfo.CompanyName`; `isMicrosoft` = company starts with "Microsoft". Item `id` = stable slug `<source>-<sanitised name>` (lower-case, `[a-z0-9-]`), unique. CPU: `Win32_PerfFormattedData_PerfOS_Processor` `_Total` sampled 10× @1 s; per-process via `Process.TotalProcessorTime` deltas over the same window. Memory: `Win32_OperatingSystem` Total/FreePhysicalMemory; top by `WorkingSet64`. Disk: `Win32_PerfFormattedData_PerfDisk_PhysicalDisk` `_Total` `PercentIdleTime` → active = 100 − idle. Power: `powercfg /getactivescheme` parse GUID by regex `[0-9a-f-]{36}`; `SystemInformation.PowerStatus.PowerLineStatus`.

Sampling checks run concurrently so the scan stays under ~60 s.

- [ ] Step 1: Core tests for pure helpers: `StartupApproved_EvenFirstByte_IsEnabled`, `StartupId_IsStableAndUnique` (two "Discord" items from different sources get distinct ids), `PowerCfgParser_ExtractsGuid` (sample output in English and German), `CpuDelta_ComputesPercentAcrossCores`.
- [ ] Step 2: FAIL → implement → PASS; push; CI smoke shows checks.
- [ ] **User checkpoint:** compare startup list with Task Manager › Startup apps.
- [ ] Step 3: Commit.

### Task 6: Checks C — updates, events, drivers, security, services

**Files:** `UpdatesCheck.cs`, `EventsCheck.cs`, `DriversCheck.cs`, `SecurityCheck.cs`, `ServicesCheck.cs`.

Sources: reboot pending if any exists — `HKLM\...\Component Based Servicing\RebootPending`, `HKLM\...\WindowsUpdate\Auto Update\RebootRequired`, `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager` value `PendingFileRenameOperations`. Last install: `Microsoft.Update.Session` COM → `CreateUpdateSearcher().QueryHistory(0, 50)`, max `Date` where `ResultCode==2`. Events (last 14 days, `EventLogReader` XPath): System `Microsoft-Windows-Kernel-Power` 41; System `Microsoft-Windows-WER-SystemErrorReporting` 1001 (bugcheck); System providers `disk` 7/51/153 and `Ntfs` 55; System `Microsoft-Windows-WHEA-Logger` any; System `Microsoft-Windows-Resource-Exhaustion-Detector` 2004; Application `Application Error` 1000 — top 5 crashing apps by `Properties[0]`. Drivers: `Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0`. AV: `root\SecurityCenter2 AntiVirusProduct`, realtime = bits `(productState >> 12) & 0xF == 1`. Services: `Win32_Service WHERE StartMode='Auto'` with `PathName` not under `%SystemRoot%` or company not Microsoft.

`hw.temps`: not implemented in v1; no check registered (spec §11 allows leaving it out).

- [ ] Step 1: Core tests: `AvProductState_397568_IsRealtimeOn` (Defender on), `AvProductState_393472_IsRealtimeOff`, `EventCounts_FromRecords` (aggregator over fake `(provider,id,props)` tuples, top crashers sorted desc).
- [ ] Step 2: FAIL → implement → PASS; push; CI smoke green.
- [ ] Step 3: Commit.

### Task 7: Fix catalogue, redaction, prompt builder

**Files:** `Core/Ai/FixCatalog.cs`, `Redactor.cs`, `PromptBuilder.cs`. Tests: `FixCatalogTests.cs`, `RedactorTests.cs`, `PromptBuilderTests.cs`; fixtures `scan-typical.json`, `scan-huge.json`.

**Interfaces — Produces:**
- `FixCatalog.All : IReadOnlyList<FixDef>`; `record FixDef(string Id, string Meaning, string ManualSteps, bool TakesTarget)`; IDs exactly spec §8 (`startup.disable` and `power.set` take a target). `FixCatalog.TryResolve(string fixId, ScanResult scan, out FixDef def, out string? target) -> bool` — `startup.disable:<itemId>` valid only if itemId exists in scan; `power.set:` only `balanced|high`.
- `Redactor(InteractiveUser user, string? elevatedUserName)`, `string Redact(string text)`, `JsonNode Redact(JsonNode)` — case-insensitive replace of usernames as whole path segments or whole words → `<user>`; computer name → `<pc>`; regexes for IPv4, IPv6, MAC, and `SerialNumber`-keyed values removed; `C:\Users\<name>` → `C:\Users\<user>`. Usernames shorter than 3 chars only replaced inside paths.
- `PromptBuilder.Build(ScanResult scan, Redactor r, string replyLanguage) -> string` — sections in spec §9.1 order; ends with fenced `json` scan block. If UTF-8 size > 25_000: trim in order `perf.*.top` → 5, `services.thirdparty.services` → 20, `events.topCrashers` → 3, `startup.items` keep enabled only, then drop `Detail` strings; final fallback drops `Data` for `Ok` checks. `PromptBuilder.BuildRepair(string badReply) -> string`.

- [ ] Step 1: Tests: `Redact_UserPathAnyCase`, `Redact_ElevatedAdminNameToo`, `Redact_ShortNameOnlyInPaths` (user "Al" does not mangle "Always"), `Redact_IpMacSerial`, `Redact_ComputerNameInEventText`, `Prompt_ContainsAllFixIds`, `Prompt_ContainsLanguageInstruction("Afrikaans")`, `Prompt_HugeScan_Under25KB_AndKeepsAllCheckIds`, `Prompt_NoUsernameAnywhere` (fixture user "Bossie"), `Catalog_StartupDisableUnknownItem_Rejected`, `Catalog_PowerSetPowersaver_Rejected`.
- [ ] Step 2: FAIL → implement → PASS → commit.

### Task 8: Reply parser, validation, merge

**Files:** `Core/Ai/AnalysisReply.cs`, `ReplyParser.cs`, `Core/Review/ReviewItem.cs`, `ReviewMerger.cs`. Tests: `ReplyParserTests.cs`, `ReviewMergerTests.cs`; fixtures `reply-clean.txt`, `reply-chatty.txt`, `reply-smartquotes.txt`, `reply-truncated.txt`, `reply-wrongscan.txt`, `reply-unknownids.txt`.

**Interfaces — Produces:**
- `record AnalysisReply(string ScanId, string Summary, IReadOnlyList<AiFinding> Findings, int IgnoredSuggestions)`; `record AiFinding(string CheckId, string Severity, string Title, string Explanation, string Evidence, IReadOnlyList<AiAction> Actions)`; `record AiAction(string? FixId, string? Target, string? Why, string? Manual)`.
- `ReplyParser.Parse(string pasted, ScanResult scan) -> ParseOutcome` where `ParseOutcome` is `Ok(AnalysisReply)`, `WrongScan(AnalysisReply, string replyScanId)`, or `Invalid(string friendlyMessage)`. Extraction: normalise smart quotes; scan for balanced `{…}` candidates (string-aware brace matching) and take the first that parses with `"schema":"pcdiag-analysis/1"`. Caps: summary 2,000 chars, title 120, explanation/evidence/manual 1,500, findings 40, actions per finding 8. Severity outside `high|medium|low|info` → `low`. Unresolvable fixIds removed, counted in `IgnoredSuggestions`.
- `ReviewMerger.Merge(ScanResult scan, AnalysisReply? reply) -> IReadOnlyList<ReviewItem>`; `record ReviewItem(string CheckId, Severity AppSeverity, string? AiSeverity, string Title, string Explanation, string Evidence, IReadOnlyList<AiAction> Actions, bool IsOtherObservation)`. AI text wins for title/explanation when present; app severity always kept; sort high→medium→low→ok/info→unavailable, using `max(app, ai)` for ordering; unknown checkIds → `IsOtherObservation=true` at end.

- [ ] Step 1: Tests: `Parse_Clean`, `Parse_WithChatterAndFences`, `Parse_SmartQuotes`, `Parse_Truncated_IsInvalidFriendly`, `Parse_EmptyString_IsInvalid`, `Parse_WrongScanId_ReturnsWrongScan`, `Parse_UnknownFixIds_DroppedAndCounted`, `Parse_OverlongFields_Capped`, `Parse_BadSeverity_BecomesLow`, `Merge_AiOverridesTextKeepsAppSeverity`, `Merge_UnknownCheck_IsOtherObservation`, `Merge_NoReply_UsesBuiltIn`, `Merge_SortOrder`.
- [ ] Step 2: FAIL → implement → PASS → commit.

### Task 9: Scan storage

**Files:** `Core/Storage/ScanStore.cs`. Test: `ScanStoreTests.cs`.

**Interfaces — Produces:** `ScanStore(string root)`; `SaveScan(ScanResult)`, `ScanResult? LoadScan(string scanId)`, `SaveAnalysis(string scanId, string rawReply)`, `string? LoadAnalysisRaw(string scanId)`, `IReadOnlyList<ScanSummary> List()` newest first; `record ScanSummary(string ScanId, DateTimeOffset StartedAt, int High, int Medium, bool HasAnalysis)`. Writes atomically (temp file + `File.Move(overwrite:true)`); corrupt files skipped in `List()`. The raw reply is stored (re-parsed on load) so parser fixes apply retroactively.

- [ ] Step 1: Tests `Save_Load_RoundTrip`, `List_NewestFirst_SkipsCorrupt`, `Analysis_RoundTrip`. FAIL → implement → PASS → commit.

### Task 10: WPF UI

**Files:** `App/Views/*`, `App/ViewModels/*`, `App/App.xaml.cs` (replace hello screen).

Screens per spec §6, single window, plain MVVM (`INotifyPropertyChanged`, `RelayCommand`; no framework):
- **Home:** [Scan my PC]; list of past scans (date, "2 high · 3 medium", "AI reviewed" tag) → opens Review.
- **Scanning:** progress bar + current check name; Cancel.
- **Results:** findings list (severity chip, title, detail); buttons [Copy for Claude] (`Clipboard.SetText(prompt)`, then `Process.Start(new ProcessStartInfo("https://claude.ai/new"){UseShellExecute=true})`), [Copy for ChatGPT] (`https://chatgpt.com/`), [Preview what will be shared] (read-only text window), [Skip AI → Review]. Short 3-step instruction text: "1. Paste into the chat (Ctrl+V) 2. Copy the AI's whole reply 3. Come back and click Paste AI reply".
- **Import:** large text box + [Paste AI reply]; on window activation, if clipboard text contains `pcdiag-analysis/1`, show banner "AI reply found on clipboard — import it?". `WrongScan` → confirm dialog; `Invalid` → message + [Copy repair prompt].
- **Review:** AI summary at top; `ReviewItem` cards: severity (both when they differ: "App: medium · AI: high"), explanation, evidence, actions. FixId actions render as disabled button with `FixDef.Meaning` and tooltip "Automatic fixes coming soon", plus our `ManualSteps` text. `Manual` AI actions show label "Advice from your AI — check before following". All text plain `TextBlock` (no hyperlinks). Footer: "N suggestions were ignored" when >0. [Export as text] saves a .txt summary.
- Severity colours: high red, medium amber, low blue-grey, ok green; no flashing, no exclamation icons beyond the chip.

- [ ] Step 1: ViewModel tests are skipped (UI project is Windows-only); logic lives in Core. Build must succeed in CI.
- [ ] Step 2: Implement screens; push; CI green.
- [ ] **User checkpoint:** full loop on user's PC with Claude and ChatGPT free accounts; screenshots of Results and Review.
- [ ] Step 3: Fix issues from checkpoint; commit.

### Task 11: Packaging, release, README

**Files:** `.github/workflows/release.yml`, `README.md`, `App/PcDiagnose.App.csproj` (version, icon optional).

- [ ] Step 1: `release.yml`: on tag `v*`, same build/test/publish, then `gh release create $TAG out/PcDiagnose.exe --generate-notes`.
- [ ] Step 2: README: what it does, download link to Releases, "Windows protected your PC → More info → Run anyway" note, what is shared with the AI (and that the user can preview it), no fixes in v1, privacy (no network calls).
- [ ] Step 3: Tag `v0.1.0`; verify release has the exe.
- [ ] **User checkpoint:** run on a second PC, ideally a standard-user account elevated with an admin password; confirm Temp/Startup/Recycle Bin reflect the signed-in user and scans are saved in that user's AppData.
- [ ] Step 4: Commit.

---

## Notes for the executor

- The dev sandbox is Linux; if the .NET 10 SDK can't be installed locally, run Core tests in CI (`gh run watch`, `gh run view --log-failed`). Windows collectors are only exercised by the CI smoke scan and user checkpoints.
- Collector failures on the CI VM are expected for hardware checks; they must appear as `unavailable` with a reason, not crashes.
