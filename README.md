# PC Diagnose

A free Windows app that finds out what is slowing your PC down — and, if you like, asks **your own** Claude or ChatGPT to explain the results and what to fix first.

## What it checks

Free disk space · drive type (SSD/HDD) · drive health · temporary files · Windows Update cache · Recycle Bin · browser caches · startup programs · processor load · memory · drive activity · power settings · pending updates and restarts · crashes and hardware errors (last 14 days) · driver problems · antivirus · background services.

The scan takes about a minute and **changes nothing** on your PC. This version only reports; it never deletes or switches anything off. Each finding comes with do-it-yourself steps.

## Download and run

1. Go to [Releases](../../releases) and download `PcDiagnose.exe`. Nothing to install.
2. Double-click it. Windows may say **"Windows protected your PC"** because the app isn't code-signed yet: click **More info → Run anyway**.
3. Click **Yes** when Windows asks to allow changes. The app needs administrator rights to read things like drive health and system logs. It still changes nothing.

Works on Windows 10 (22H2) and Windows 11, 64-bit.

## The AI step (optional, free)

1. After the scan, click **Copy for Claude** or **Copy for ChatGPT**. The scan is copied and the chat opens in your browser.
2. Paste it (Ctrl+V) and send. Any account works, free ones included.
3. Copy the AI's whole reply, go back to the app and click **Import reply**.

The app shows the AI's explanation next to its own findings. The AI can only recommend fixes from the app's fixed list; anything else is shown as advice for you to check. The app never runs anything the AI writes.

## Privacy

- The app itself never connects to the internet.
- The only data that leaves your PC is the text **you** paste into your AI. Click **Preview what will be shared** to see exactly what it is.
- Before copying, your Windows username, computer name, IP and MAC addresses and serial numbers are removed.
- Scans are saved on your PC in `%LOCALAPPDATA%\PcDiag`.

## For developers

- `src/PcDiagnose.Core` — rules, prompt building, reply parsing, storage (cross-platform, unit-tested).
- `src/PcDiagnose.Windows` — one collector per check (WMI, registry, event log).
- `src/PcDiagnose.App` — WPF interface; `PcDiagnose.exe --scan scan.json` runs a scan without the window.
- `dotnet test` runs the tests. Pushing a tag like `v0.1.0` builds and publishes a release.
