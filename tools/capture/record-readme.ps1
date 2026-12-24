param([string]$OutDir = (Join-Path $PSScriptRoot '../../promo/clips/readme'), [switch]$CheckOnly, [switch]$SkipClips, [switch]$SkipStills)
# One run for everything the README and the website show: checks the dock, records the clips, then takes the card pictures in three
# looks. Results go to promo/clips/readme (not in git) to be looked at first; nothing in docs/ changes. Needs an Administrator PowerShell with
# MochiDock open and a song playing. Leave the mouse and keyboard alone while it runs.
$ErrorActionPreference = 'Stop'
$promo = Join-Path $PSScriptRoot 'capture-promo.ps1'
$clips = Join-Path $OutDir 'clips'
$stills = Join-Path $OutDir 'stills'
if (-not $SkipClips) {
  Write-Host 'Checking the dock first. This takes a minute or two.'
  & $promo -Demos -Preflight -OutDir $clips
}
if ($CheckOnly) { return }
$problems = @()
[void][IO.Directory]::CreateDirectory($OutDir)
$log = Join-Path $OutDir 'recording.log'   # everything printed, so a problem can be read afterwards
Start-Transcript -Path $log -Force | Out-Null
try {
if (-not $SkipClips) {
  Write-Host 'Recording. Please leave the mouse and keyboard alone until it says Done.'
  try { & $promo -Demos -OutDir $clips } catch {
    $problems += $_.Exception.Message
    Write-Warning "Clips: $($_.Exception.Message) ($($_.InvocationInfo.ScriptName | Split-Path -Leaf):$($_.InvocationInfo.ScriptLineNumber))"
  }
}
if (-not $SkipStills) {
  . (Join-Path $PSScriptRoot 'capture-lib.ps1')
  $dock = Get-MainDock
  if (-not $dock) { throw 'MochiDock has no visible dock window.' }
  $screens = [Windows.Forms.Screen]::AllScreens
  $middle = [Drawing.Point]::new([int](($dock.L + $dock.R) / 2), $dock.T + 5)
  $index = 0
  for ($i = 0; $i -lt $screens.Count; $i++) { if ($screens[$i].Bounds.Contains($middle)) { $index = $i } }
  $backdrop = Start-Backdrop $index $dock.L $dock.T $dock.R $dock.B
  try {
    foreach ($look in @('default', 'auto'), @('matcha', 'auto'), @('kuro-night', 'kuro')) {
      try {
        & (Join-Path $PSScriptRoot 'capture-stills.ps1') -Theme $look[0] -Mascot $look[1] -Apply -OutDir $stills -Cards media, stats, weather, pomodoro, prayer, today, ai-usage, fx
      } catch { $problems += "Pictures in $($look[0]): $($_.Exception.Message)" }
    }
  } finally { Stop-Backdrop $backdrop }
}
if ($problems.Count) { $problems | ForEach-Object { Write-Warning $_ } }
$made = @(Get-ChildItem -LiteralPath $clips -Filter 'promo-*.mp4' -ErrorAction SilentlyContinue).Count
Write-Host "Done. $made clips are in $((Resolve-Path $OutDir).Path)"
} finally { Stop-Transcript | Out-Null }
