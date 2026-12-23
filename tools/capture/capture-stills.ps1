param([ValidateSet('default', 'hojicha', 'kuro-night', 'penguin', 'matcha')][string]$Theme = 'default',
      [ValidateSet('', 'auto', 'mochi', 'matcha-mochi', 'hojicha-mochi', 'kuro', 'shiro', 'pengu', 'usagi', 'shiba', 'kuma')][string]$Mascot = 'mochi',
      [switch]$Apply,
      [string[]]$Cards = @(),
      [string]$OutDir = (Join-Path $PSScriptRoot '..\..\docs\images\live'))
# Captures the running dock card by card into $OutDir as <card>-<theme>.png (<card>-<theme>-<mascot>.png when -Mascot names one).
# Without -Apply the dock must already wear $Theme; with -Apply (or -Mascot) the script switches the theme and mascot in quick settings
# itself and puts the previous ones back at the end. The backdrop must already be open.
# Needs an ELEVATED shell. Skips Settings (shows account names) and Clipboard (shows the user's own clipboard history).
. (Join-Path $PSScriptRoot 'capture-lib.ps1')
$null = New-Item -ItemType Directory -Force $OutDir
$OutDir = (Resolve-Path $OutDir).Path
$suffix = if ($Mascot -and $Mascot -ne 'auto') { "$Theme-$Mascot" } else { $Theme }
function Shot([string]$name, [string[]]$redact = @()) { Save-Dock (Join-Path $OutDir "$name-$suffix.png") -Redact $redact; Write-Host "saved $name-$suffix" }

$before = $null
if ($Apply -or $Mascot) {
  Raise-Dock
  $before = Get-Look
  Write-Host "switching to $Theme$(if ($Mascot) { ", mascot $Mascot" }) (was $($before.Theme), mascot $($before.Mascot))"
  Set-Theme $Theme
  if ($Mascot) { Set-Mascot $Mascot }
}
try {
  # Collapsed capsule first: leave the dock, let it settle, capture, then hover to expand again.
  $dock = Get-MainDock
  Move-Mouse ($dock.L + 340) 700 20; Start-Sleep -Milliseconds 2500
  Shot 'capsule-media'
  Move-Mouse ($dock.L + 340) 12 20; Start-Sleep -Milliseconds 1800

  # Tabs are found by AutomationProperties.Name (opening the More menu if overflowed), so other optional tabs may be on or off.
  $tabs = [ordered]@{ media = 'Media'; stats = 'Stats'; weather = 'Weather'; pomodoro = 'Focus'
                      prayer = 'Prayer'; today = 'Today'; countdowns = 'Countdowns'; week = 'Week'; room = 'Room'
                      'ai-usage' = 'AI usage'; fx = 'FX rates' }
  $redactions = @{ today = @('システム'); 'ai-usage' = @('@') }
  foreach ($key in $tabs.Keys) {
    if ($Cards.Count -and $key -notin $Cards) { continue }
    Click-TabNamed $tabs[$key]; Rest-Mouse
    if ($key -eq 'stats') { Select-StatsChip 'CPU' }   # the CPU chip, so Stats shows the live hardware page
    if ($key -in 'fx', 'weather', 'ai-usage') { Start-Sleep -Milliseconds 1200 }
    if ($key -eq 'today') { Select-EmptyDay; Rest-Mouse }   # never the user's own day
    Shot $key $(if ($redactions.ContainsKey($key)) { $redactions[$key] } else { @() })
    if ($key -eq 'today') { Select-Today }
  }
}
finally {
  if ($before) { Write-Host "putting back $($before.Theme), mascot $($before.Mascot)"; Restore-Look $before }
}
