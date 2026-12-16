# Drives the real app through its screens with UI Automation and saves screenshots (CI visual check).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
$AE = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]
New-Item -ItemType Directory -Force shots | Out-Null

function Shot($name) {
  Start-Sleep -Milliseconds 800
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save("$PWD\shots\$name.png")
}
function Cond($prop, $value) { New-Object System.Windows.Automation.PropertyCondition($prop, $value) }
function Win {
  for ($i = 0; $i -lt 30; $i++) {
    $w = $AE::RootElement.FindFirst($Scope::Children, (Cond $AE::NameProperty 'PC Diagnose'))
    if ($w) { return $w }; Start-Sleep 1
  }
  throw 'window not found'
}
function WaitFor($name, $seconds = 90) {
  for ($i = 0; $i -lt $seconds; $i++) {
    $e = (Win).FindFirst($Scope::Descendants, (Cond $AE::NameProperty $name))
    if ($e) { return $e }; Start-Sleep 1
  }
  throw "element '$name' not found"
}
function Click($name) { (WaitFor $name).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 1 }

$app = Start-Process "$PWD\out\PcDiagnose.exe" -PassThru
try {
  Win | Out-Null; (Win).SetFocus(); Shot '1-home'
  Click 'Scan my PC'; Start-Sleep 2; Shot '2-scanning'
  WaitFor 'Skip AI and review' 120 | Out-Null; Shot '3-results'
  # Copy the prompt: the app must NOT treat its own prompt as a reply (no clipboard banner), and the browser should open.
  Click 'Copy for Claude'; Start-Sleep 4; Shot '3b-after-copy'
  if ((Win).FindFirst($Scope::Descendants, (Cond $AE::NameProperty 'An AI reply is on your clipboard.'))) { throw 'prompt was mistaken for an AI reply' }
  $browsers = Get-Process msedge, chrome -ErrorAction SilentlyContinue
  "browser processes after copy: $($browsers.Count)"
  Click 'Back to results'
  Click 'Skip AI and review'; Shot '4-review-builtin'

  # Paste a sample AI reply for this scan.
  $scanFile = Get-ChildItem "$env:LOCALAPPDATA\PcDiag\scans\*.json" | Sort-Object LastWriteTime | Select-Object -Last 1
  $scanId = [IO.Path]::GetFileNameWithoutExtension($scanFile.Name)
  $reply = @"
Here is my analysis:
``````json
{ "schema": "pcdiag-analysis/1", "scanId": "$scanId",
  "summary": "Your PC is mostly healthy. Freeing disk space on C: will help most.",
  "findings": [
    { "checkId": "disk.space", "severity": "high", "title": "C: drive is filling up", "explanation": "Windows needs free space for updates and its page file.", "evidence": "16% free",
      "actions": [ { "fixId": "temp.cleanup", "why": "Quick win" }, { "fixId": "registry.clean", "why": "should be ignored" }, { "manual": "Move large videos to an external drive." } ] },
    { "checkId": "gpu.temperature", "severity": "low", "title": "Not checked by the app", "explanation": "Other observation test.", "evidence": "", "actions": [] }
  ] }
``````
"@
  Click 'Paste a new AI reply'; Shot '5-import'
  $edit = (Win).FindFirst($Scope::Descendants, (Cond $AE::ControlTypeProperty ([System.Windows.Automation.ControlType]::Edit)))
  $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($reply)
  Click 'Import reply'; Shot '6-review-ai'
  Click 'Home'; Shot '7-home-history'
}
finally { Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue }
