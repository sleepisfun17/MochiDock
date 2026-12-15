param(
  [string]$OutDir = (Join-Path $PSScriptRoot '../../promo/clips'),
  [ValidateRange(100, 7680)][int]$Width = 660,
  [ValidateRange(100, 4320)][int]$Height = 420,
  [string[]]$Only = @(),
  [switch]$Gaming,
  [ValidateRange(0, 120)][int]$GamingCountdown = 20,
  [ValidateRange(4, 90)][int]$GamingSeconds = 12,
  [ValidateRange(100, 7680)][int]$GamingWidth = 1100,
  [ValidateRange(100, 4320)][int]$GamingHeight = 420,
  [ValidateRange(0, 120)][int]$ManualCountdown = 12,
  [ValidateRange(5, 90)][int]$ManualSeconds = 15,
  [switch]$DemoCalendar,
  [switch]$ListClips,
  [switch]$Preflight,
  [ValidateSet('default', 'hojicha', 'kuro-night', 'penguin', 'matcha')][string]$Theme = 'default',
  [ValidateSet('auto', 'mochi', 'matcha-mochi', 'hojicha-mochi', 'kuro', 'shiro', 'pengu', 'usagi', 'shiba', 'kuma')][string]$Mascot = 'mochi'
)

# The desktop pass uses the running dock and an open capture backdrop. The game and taskbar each need a separate pass without the backdrop.
$ErrorActionPreference = 'Stop'
$cards = [ordered]@{
  'promo-media' = @('Media', 8)
  'promo-volume-mixer' = @('Media', 6)
  'promo-stats' = @('Stats', 7, 'CPU')
  'promo-cpu-ready' = @('Stats', 5, 'CPU')
  'promo-gpu' = @('Stats', 6, 'GPU')
  'promo-memory' = @('Stats', 6, 'Memory')
  'promo-drives' = @('Stats', 6, 'Drives')
  'promo-network' = @('Stats', 6, 'Network')
  'promo-power' = @('Stats', 6, 'Power')
  'promo-games' = @('Stats', 6, 'Games')
  'promo-weather' = @('Weather', 7)
  'promo-prayer' = @('Prayer', 5)
  'promo-fasting' = @('Prayer', 6)
  'promo-fx' = @('FX rates', 5)
  'promo-today' = @('Today', 6)
  'promo-countdowns' = @('Countdowns', 6)
  'promo-week' = @('Week', 6)
  'promo-room' = @('Room', 6)
  'promo-games-tab' = @('Games', 6)
  'promo-ai-usage' = @('AI usage', 6)
  'promo-pomodoro' = @('Focus', 6)
}
$desktop = @('promo-hover', 'promo-compact-lyrics') + @($cards.Keys) + @('promo-header-menu', 'promo-tab-tour', 'promo-stats-tour', 'promo-room-pet', 'promo-countdowns-habit', 'promo-theme', 'promo-mascot')
$legacy = @('promo-idle-hover', 'promo-idle-media')
$separate = @('promo-taskbar', 'promo-gaming', 'promo-notifications', 'promo-audio-switch', 'promo-auto-hide', 'promo-popup', 'promo-settings')
if ($ListClips) {
  foreach ($name in $desktop) { [pscustomobject]@{ Clip = $name; Pass = 'Desktop' } }
  foreach ($name in $legacy) { [pscustomobject]@{ Clip = $name; Pass = 'Legacy' } }
  foreach ($name in $separate) { [pscustomobject]@{ Clip = $name; Pass = 'Separate' } }
  return
}
$Only = @($Only | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($Gaming) {
  if (@($Only | Where-Object { $_ -ne 'promo-gaming' }).Count) { throw 'Run the gaming take by itself.' }
  $Only = @('promo-gaming')
}
$selected = if ($Only.Count) { @($Only | Select-Object -Unique) } else { $desktop }
$unknown = @($selected | Where-Object { $_ -notin ($desktop + $legacy + $separate) })
if ($unknown.Count) { throw "Unknown clip: $($unknown -join ', '). Use -ListClips." }
$special = @($selected | Where-Object { $_ -in $separate })
if ($special.Count -and @($selected).Count -ne 1) { throw 'Run each separate take by itself from -ListClips.' }

$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  throw 'Run the capture in an Administrator PowerShell with MochiDock already open.'
}
. (Join-Path $PSScriptRoot 'capture-lib.ps1')
$proc = Get-Process MochiDock -ErrorAction Stop | Select-Object -First 1
$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $ffmpeg -and (Test-Path 'C:/Program Files/FFmpeg/bin/ffmpeg.exe')) { $ffmpeg = 'C:/Program Files/FFmpeg/bin/ffmpeg.exe' }
if (-not $ffmpeg) {
  $package = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Microsoft/WinGet/Packages') -Filter ffmpeg.exe -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($package) { $ffmpeg = $package.FullName }
}
if (-not $ffmpeg) { throw 'Put ffmpeg.exe on PATH before recording.' }
[void][IO.Directory]::CreateDirectory($OutDir)
$OutDir = (Resolve-Path -LiteralPath $OutDir).Path
$settingsPath = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'MochiDock/settings.json'
$recordings = [Collections.Generic.List[object]]::new()

function Read-DockSettings { Get-Content -LiteralPath $settingsPath -Raw | ConvertFrom-Json }
function Assert-NoDockBanner {
  $bannerTips = @('Dismiss welcome banner', 'Hide this reminder for this version', 'Cancel the download')
  $button = Find-Controls 'ControlType.Button' | Where-Object {
    $_.Current.HelpText -in $bannerTips -and -not $_.Current.IsOffscreen
  } | Select-Object -First 1
  if ($button) { throw 'Clear the visible welcome or update banner before recording.' }
}
function Wait-ExpandedHeader([int]$attempts = 12) {
  for ($attempt = 0; $attempt -lt $attempts; $attempt++) {
    try {
      Get-Header | Out-Null
      return
    } catch {
      Start-Sleep -Milliseconds 200
    }
  }
  throw 'The expanded dock header is not visible.'
}
function Open-Card([string]$tab) {
  Raise-Dock
  Move-Mouse $center $hoverY 15
  try {
    Wait-ExpandedHeader
  } catch {
    Away
    Start-Sleep -Milliseconds 1300
    Raise-Dock
    Move-Mouse $center $hoverY 15
    Wait-ExpandedHeader
  }
  Click-TabNamed $tab
  Rest-Mouse
  Wait-ExpandedHeader
  Assert-NoDockBanner
}
function Away { Move-Mouse $awayX ($y + 3) 15; Move-Mouse $awayX $awayY 15 }
function Invoke-DockButton($button) {
  if (-not $button -or -not $button.Current.IsEnabled) { throw 'The required dock button is unavailable.' }
  $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

$script:activeTake = $null
function Add-ClipEvent([string]$kind, [string]$label = '') {
  if (-not $script:activeTake) { return }
  $script:activeTake.Events.Add([pscustomobject]@{
    t = [Math]::Round($script:activeTake.Timer.Elapsed.TotalSeconds, 3)
    kind = $kind
    label = $label
  })
}

function Start-RegionClip([string]$name, [int]$seconds, [Drawing.Rectangle]$region, [int]$cursor = 1, [string]$filter = '') {
  $width = $region.Width - $region.Width % 2
  $height = $region.Height - $region.Height % 2
  if ($width -lt 2 -or $height -lt 2) { throw "The $name capture region is empty." }
  $partial = Join-Path $OutDir "$name.$PID.partial.mp4"
  $arguments = @('-hide_banner', '-loglevel', 'error', '-y', '-f', 'gdigrab', '-framerate', '30',
    '-offset_x', $region.X, '-offset_y', $region.Y, '-video_size', "${width}x${height}",
    '-draw_mouse', $cursor, '-i', 'desktop', '-t', $seconds, '-an')
  if ($filter) { $arguments += @('-vf', $filter) }
  $arguments += @('-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-crf', '14', '-preset', 'fast',
    '-movflags', '+faststart', ('"{0}"' -f $partial))
  $process = Start-Process -FilePath $ffmpeg -ArgumentList $arguments -PassThru -WindowStyle Hidden
  $timer = [Diagnostics.Stopwatch]::StartNew()
  $take = [pscustomobject]@{ Process = $process; Partial = $partial; Name = $name; Timer = $timer; Events = [Collections.Generic.List[object]]::new() }
  $recordings.Add($take)
  $script:activeTake = $take
  return $take
}

function Start-Clip([string]$name, [int]$seconds, [int]$cursor = 1, [string]$filter = '') {
  $take = Start-RegionClip $name $seconds $desktopRegion $cursor $filter
  Start-Sleep -Milliseconds 900
  if ($take.Process.HasExited -and $take.Process.ExitCode -ne 0) { throw "FFmpeg could not start '$name'." }
  return $take
}

function Finish-Clip($take) {
  $take.Process.WaitForExit()
  if ($script:activeTake -eq $take) { $script:activeTake = $null }
  $file = Get-Item -LiteralPath $take.Partial -ErrorAction SilentlyContinue
  if ($take.Process.ExitCode -ne 0 -or -not $file -or $file.Length -lt 1024) {
    throw "FFmpeg did not finish '$($take.Name)'."
  }
  $output = Join-Path $OutDir "$($take.Name).mp4"
  Move-Item -LiteralPath $take.Partial -Destination $output -Force
  $eventsPath = Join-Path $OutDir "$($take.Name).events.json"
  if ($take.Events.Count -gt 0) {
    [IO.File]::WriteAllText($eventsPath, (ConvertTo-Json -InputObject @($take.Events) -Compress))
  } elseif (Test-Path -LiteralPath $eventsPath) {
    Remove-Item -LiteralPath $eventsPath -Force
  }
  Write-Host "Recorded $output"
}

function Wait-ForTake([int]$seconds, [string]$instruction) {
  Write-Host $instruction
  for ($remaining = $seconds; $remaining -gt 0; $remaining--) {
    Write-Host "Recording in $remaining s"
    Start-Sleep -Seconds 1
  }
}

function Read-PixelColor([int]$pixelX, [int]$pixelY) {
  $pixel = [Drawing.Bitmap]::new(1, 1)
  $graphics = [Drawing.Graphics]::FromImage($pixel)
  try {
    $graphics.CopyFromScreen($pixelX, $pixelY, 0, 0, [Drawing.Size]::new(1, 1))
    $rgb = $pixel.GetPixel(0, 0)
    return ('0x{0:X2}{1:X2}{2:X2}' -f $rgb.R, $rgb.G, $rgb.B)
  } finally { $graphics.Dispose(); $pixel.Dispose() }
}

function New-CaptureBox([double]$left, [double]$top, [double]$right, [double]$bottom) {
  $bx = [int][Math]::Floor($left - $x)
  $by = [int][Math]::Floor($top - $y)
  $bw = [int][Math]::Ceiling($right - $x) - $bx
  $bh = [int][Math]::Ceiling($bottom - $y) - $by
  if ($bx -lt 0 -or $by -lt 0 -or $bw -le 0 -or $bh -le 0 -or $bx + $bw -gt $Width -or $by + $bh -gt $Height) {
    throw 'A privacy mask does not fit the capture. Widen the capture or check the dock layout.'
  }
  [pscustomobject]@{ X = $bx; Y = $by; W = $bw; H = $bh }
}

function New-FillMask($box, [string]$color = '0x000000') {
  "drawbox=x=$($box.X):y=$($box.Y):w=$($box.W):h=$($box.H):color=${color}:t=fill"
}

function Get-CardMask([string]$name) {
  switch ($name) {
    'promo-weather' {
      $change = Find-Control 'Change city' 'ControlType.Button'
      if (-not $change -or $change.Current.IsOffscreen) { throw 'The Weather location line could not be located.' }
      $rect = $change.Current.BoundingRectangle
      $left = $dock.L + 115 * $scale
      if ($rect.Left -le $left + 2) { throw 'The Weather location line is outside its expected area.' }
      $box = New-CaptureBox $left ($rect.Top - 2 * $scale) ($rect.Left - 1) ($rect.Bottom + $scale)
      New-FillMask $box (Read-PixelColor ([int]($left - 3 * $scale)) ([int]$rect.Top))
    }
    'promo-prayer' {
      $countdown = Find-ControlById 'CountdownTextBlock'
      if (-not $countdown -or $countdown.Current.IsOffscreen) { throw 'The Prayer location line could not be located.' }
      $rect = $countdown.Current.BoundingRectangle
      $top = $rect.Bottom + $scale
      $box = New-CaptureBox ($rect.Left - 2 * $scale) $top ($rect.Left + 226 * $scale) ($top + 18 * $scale)
      New-FillMask $box (Read-PixelColor ([int]($rect.Left - 4 * $scale)) ([int]$top))
    }
    'promo-network' {
      $filters = foreach ($label in 'Address','MAC') {
        $element = Find-Control $label 'ControlType.Text'
        if (-not $element -or $element.Current.IsOffscreen) { throw "The Network $label row could not be located." }
        $rect = $element.Current.BoundingRectangle
        $box = New-CaptureBox ($rect.Left - 3 * $scale) ($rect.Top - 2 * $scale) ($dock.L + 224 * $scale) ($rect.Bottom + 2 * $scale)
        New-FillMask $box (Read-PixelColor ([int]($rect.Left - 5 * $scale)) ([int]$rect.Top))
      }
      $filters -join ','
    }
    'promo-ai-usage' {
      $filters = foreach ($element in Find-Controls 'ControlType.Text') {
        if ($element.Current.IsOffscreen -or $element.Current.Name -notmatch '@') { continue }
        $rect = $element.Current.BoundingRectangle
        if ($rect.IsEmpty) { continue }
        $box = New-CaptureBox ($rect.Left - 1) ($rect.Top - 1) ($rect.Right + 1) ($rect.Bottom + 1)
        New-FillMask $box (Read-PixelColor ([int]($rect.Left - 3 * $scale)) ([int]$rect.Top))
      }
      $filters -join ','
    }
  }
}

function Get-AppearanceMask {
  $title = Find-Control 'MochiDock Preferences' 'ControlType.Text'
  $update = Find-ControlById 'UpdateChip'
  if (-not $update -or $update.Current.IsOffscreen) { $update = Find-ControlById 'UpdateChipAccent' }
  if (-not $title -or -not $update -or $title.Current.IsOffscreen -or $update.Current.IsOffscreen) {
    throw 'The quick-settings header could not be located for masking.'
  }
  $heading = $title.Current.BoundingRectangle
  $version = $update.Current.BoundingRectangle
  $status = New-CaptureBox ($heading.Left - 3 * $scale) ($heading.Bottom + 1) ($version.Right + 2 * $scale) ($heading.Bottom + 23 * $scale)
  $chip = New-CaptureBox ([Math]::Min($version.Left - 2 * $scale, $version.Right - 155 * $scale)) ($version.Top - 2 * $scale) ($version.Right + 2 * $scale) ($version.Bottom + 2 * $scale)
  $sample = New-CaptureBox ($heading.Left - 7 * $scale) $heading.Top ($heading.Left - 7 * $scale + 2) ($heading.Top + 2)
  # Sample the panel on every frame so the masks follow the changing theme.
  "split=3[base][a][b];[a]crop=2:2:$($sample.X):$($sample.Y),scale=$($status.W):$($status.H):flags=neighbor[status];[b]crop=2:2:$($sample.X):$($sample.Y),scale=$($chip.W):$($chip.H):flags=neighbor[chip];[base][status]overlay=$($status.X):$($status.Y)[clean];[clean][chip]overlay=$($chip.X):$($chip.Y)"
}

function Show-AppearanceControls {
  Open-QuickSettings
  Assert-NoDockBanner
  Move-Mouse $center ([int]($y + 275 * $scale)) 10
  for ($attempt = 0; $attempt -lt 10; $attempt++) {
    $top = Find-ControlById 'ThemeClassicRadio'
    $bottom = Find-ControlById 'MascotCombo'
    if ($top -and $bottom -and -not $top.Current.IsOffscreen -and -not $bottom.Current.IsOffscreen -and
        $top.Current.BoundingRectangle.Top -gt ($y + 104 * $scale) -and
        $bottom.Current.BoundingRectangle.Bottom -lt ($y + 337 * $scale)) {
      Rest-Mouse
      return
    }
    $up = $top -and $top.Current.BoundingRectangle.Top -lt ($y + 100 * $scale)
    [Cap]::Wheel($(if ($up) { 120 } else { -120 }))
    Start-Sleep -Milliseconds 200
  }
  throw 'Could not scroll Look & Mascot into view.'
}

function Test-EmptyAgenda {
  $empty = Find-ControlById 'AgendaEmptyText'
  $empty -and -not $empty.Current.IsOffscreen -and -not $empty.Current.BoundingRectangle.IsEmpty
}

function Test-EmptyCountdowns {
  $empty = Find-ControlById 'CountdownEmpty'
  $empty -and -not $empty.Current.IsOffscreen -and -not $empty.Current.BoundingRectangle.IsEmpty
}

function Get-CapsuleText {
  $m = Find-ControlById 'CapsuleMarquee'
  if (-not $m) { return '' }
  $name = $m.Current.Name
  if ($name) { return $name.Trim() }
  $txt = $m.FindFirst([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Text))
  if ($txt -and $txt.Current.Name) { return $txt.Current.Name.Trim() }
  return ''
}

function Test-CapsuleShowingMedia {
  $text = Get-CapsuleText
  if ([string]::IsNullOrWhiteSpace($text)) { return $false }
  if ($text -match '^\d{1,2}:\d{2}(\s*[AP]M)?$') { return $false }
  if ($text -match '^CPU\s+\d+%') { return $false }
  return $true
}

function Ensure-MediaPlaying {
  if ((Read-DockSettings).IsStatsPinnedToCapsule) {
    throw 'Unpin stats from the capsule in Quick Settings so the capsule can show lyrics.'
  }
  Away
  Start-Sleep -Milliseconds 2500
  if (Test-CapsuleShowingMedia) { return }
  Open-Card 'Media'
  $playBtn = Find-Control 'Play or pause' 'ControlType.Button'
  if (-not $playBtn) { throw 'The Media Play/Pause button is unavailable.' }
  Invoke-DockButton $playBtn
  $script:startedPlayback = $true
  Start-Sleep -Milliseconds 1200
  Away
  Start-Sleep -Milliseconds 2500
  if (-not (Test-CapsuleShowingMedia)) {
    throw 'The collapsed capsule is still showing the clock instead of lyrics. Start a track with synced lyrics in your player and retry.'
  }
}

function Record-Card([string]$name, [string]$tab, [int]$seconds, [string]$module) {
  Open-Card $tab
  if ($module) { Select-StatsChip $module }
  $openedMixer = $false
  try {
    switch ($name) {
      'promo-volume-mixer' {
        $back = Find-Control 'Lyrics' 'ControlType.Button'
        if (-not $back -or $back.Current.IsOffscreen) {
          Invoke-DockButton (Find-ControlById 'MixerToggleButton')
          $openedMixer = $true
          Rest-Mouse
        }
      }
      'promo-fasting' {
        $btn = Find-ControlById 'FastingTabBtn'
        if (-not $btn -or $btn.Current.IsOffscreen) { throw 'FastingTabBtn is unavailable in Prayer.' }
        Invoke-DockButton $btn
        Rest-Mouse
      }
      'promo-weather' { Start-Sleep -Seconds 3 }
      'promo-ai-usage' { Start-Sleep -Seconds 2 }
      'promo-today' {
        if (-not $DemoCalendar -and -not (Test-EmptyAgenda)) {
          throw 'Select an empty calendar day, or use -DemoCalendar with sample entries.'
        }
      }
      'promo-countdowns' {
        if (-not $DemoCalendar -and -not (Test-EmptyCountdowns)) {
          throw 'Clear personal countdowns, or use -DemoCalendar with sample entries.'
        }
      }
    }
    $mask = Get-CardMask $name
    $take = Start-Clip $name $seconds 0 -filter $mask
    $take.Process.WaitForExit()
    Wait-ExpandedHeader -attempts 2
    if ($name -in 'promo-ai-usage', 'promo-today', 'promo-countdowns') {
      if ($name -eq 'promo-ai-usage' -and $mask -ne (Get-CardMask $name)) {
        throw 'AI Usage refreshed during the take. Let the provider cards settle and retry.'
      }
      if ($name -eq 'promo-today' -and -not $DemoCalendar -and -not (Test-EmptyAgenda)) {
        throw 'The calendar was no longer empty after recording.'
      }
      if ($name -eq 'promo-countdowns' -and -not $DemoCalendar -and -not (Test-EmptyCountdowns)) {
        throw 'Countdowns were no longer empty after recording.'
      }
    }
    Finish-Clip $take
  } finally {
    if ($openedMixer) {
      $back = Find-Control 'Lyrics' 'ControlType.Button'
      if ($back) { Invoke-DockButton $back }
    }
  }
}

function Record-IdleHover([string]$name, [string]$tab) {
  Open-Card $tab
  if ((Resolve-TabName $tab) -eq 'Stats') { Select-StatsChip 'CPU' }
  Away
  Start-Sleep -Milliseconds 2200
  $take = Start-Clip $name 8
  Start-Sleep -Milliseconds 1200
  Move-Mouse $center $hoverY 28 13
  Wait-ExpandedHeader
  Finish-Clip $take
}

$before = $null
$enabledSnooze = $false
$restoreMixer = $false
$script:startedPlayback = $false
$backdropProc = $null
$saved = Read-DockSettings
try {
  if ($special -contains 'promo-taskbar') {
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $strips = @([Cap]::TaskbarReadouts([uint32]$proc.Id) | Where-Object {
      $_.Right - $_.Left -gt 20 -and $_.Bottom - $_.Top -gt 10 -and
      $screen.Contains([Drawing.Rectangle]::FromLTRB($_.Left, $_.Top, $_.Right, $_.Bottom))
    } | Sort-Object Left)
    if ($Preflight) {
      if (-not $strips.Count) { throw 'Preflight failed: no MochiDock readouts are visible on the primary taskbar.' }
      Write-Host "[PASS] promo-taskbar ($($strips.Count) readout strip(s) visible on primary taskbar)"
      return
    }
    if (-not $strips.Count) { throw 'No MochiDock readouts are visible on the primary taskbar.' }
    $names = @()
    for ($i = 0; $i -lt $strips.Count; $i++) {
      $strip = $strips[$i]
      $region = [Drawing.Rectangle]::FromLTRB($strip.Left, $strip.Top, $strip.Right, $strip.Bottom)
      $name = 'promo-taskbar-{0:d2}' -f ($i + 1)
      Finish-Clip (Start-RegionClip $name 7 $region 0)
      $names += "$name.mp4"
    }
    [IO.File]::WriteAllText((Join-Path $OutDir 'promo-taskbar.json'), (ConvertTo-Json -InputObject $names -Compress))
    return
  }

  if ($special -contains 'promo-gaming') {
    if ($Preflight) {
      $gameDock = Get-MainDock
      if (-not $gameDock) { throw 'Preflight failed: no visible MochiDock window.' }
      Write-Host '[PASS] promo-gaming (dock window visible; switch to borderless game when recording)'
      return
    }
    Wait-ForTake $GamingCountdown 'Switch to the borderless game and check that the FPS capsule is visible.'
    $gameDock = Get-MainDock
    if (-not $gameDock) { throw 'The gaming dock is not visible.' }
    $screen = [Windows.Forms.Screen]::FromPoint([Drawing.Point]::new($gameDock.L, $gameDock.T)).Bounds
    $width = [Math]::Min($GamingWidth, $screen.Width)
    $middle = [int](($gameDock.L + $gameDock.R) / 2)
    $left = [Math]::Max($screen.Left, [Math]::Min($screen.Right - $width, $middle - [int]($width / 2)))
    $region = [Drawing.Rectangle]::new($left, $screen.Top, $width, [Math]::Min($GamingHeight, $screen.Height))
    Finish-Clip (Start-RegionClip 'promo-gaming' $GamingSeconds $region 0)
    return
  }

  $dock = Get-MainDock -IncludeHidden:($special -contains 'promo-auto-hide')
  if (-not $dock) { throw 'MochiDock has no visible dock window.' }
  $scale = ($dock.R - $dock.L) / 680.0
  $center = [int](($dock.L + $dock.R) / 2)
  $hoverY = $dock.T + [int][Math]::Max(10, 17 * $scale)
  $screen = [Windows.Forms.Screen]::FromPoint([Drawing.Point]::new($center, $dock.T)).Bounds
  $x = $dock.L + 10
  $y = $screen.Top
  $awayX = [Math]::Max($screen.Left, $dock.L - 150)
  $awayY = [Math]::Min($screen.Bottom - 1, $y + 700)
  if (-not $PSBoundParameters.ContainsKey('Width')) { $Width = [int][Math]::Ceiling(660 * $scale) }
  if (-not $PSBoundParameters.ContainsKey('Height')) { $Height = [int][Math]::Ceiling(420 * $scale) }
  $Width += $Width % 2
  $Height += $Height % 2
  $desktopRegion = [Drawing.Rectangle]::new($x, $y, $Width, $Height)
  if (-not $Preflight) {
    $minW = [int][Math]::Ceiling(647 * $scale)
    $minH = [int][Math]::Ceiling(410 * $scale)
    if (-not $screen.Contains($desktopRegion) -or $Width -lt $minW -or $Height -lt $minH) {
      throw "The capture rectangle (${Width}x${Height} at ${x},${y}) does not fit the dock (scale $([Math]::Round($scale, 2)), min ${minW}x${minH}) and its monitor ($($screen.Width)x$($screen.Height)). Adjust -Width and -Height."
    }
    if (-not [Cap]::BackdropCovers($desktopRegion.Left, $desktopRegion.Top, $desktopRegion.Right, $desktopRegion.Bottom)) {
      $screens = [Windows.Forms.Screen]::AllScreens
      $monIdx = [Array]::IndexOf($screens, ($screens | Where-Object { $_.Bounds.Contains([Drawing.Point]::new($center, $dock.T)) } | Select-Object -First 1))
      if ($monIdx -lt 0) { $monIdx = 0 }
      $backdropProc = Start-Backdrop $monIdx $desktopRegion.Left $desktopRegion.Top $desktopRegion.Right $desktopRegion.Bottom
    }
    $layout = Join-Path $OutDir 'promo-layout.json'
    if (Test-Path -LiteralPath $layout) {
      $previous = Get-Content -LiteralPath $layout -Raw | ConvertFrom-Json
      if ([Math]::Abs($previous.scale - $scale) -gt 0.01 -or $previous.style -ne $saved.DockStyle) {
        throw 'The capture folder contains a different dock size or style. Use a separate -OutDir for this layout.'
      }
    }
    [IO.File]::WriteAllText($layout, (@{ scale = $scale; style = $saved.DockStyle } | ConvertTo-Json -Compress))
  }

  if ($Preflight) {
    $missing = [Collections.Generic.List[string]]::new()
    $checkedTabs = @{}
    function Report-Check([string]$label, [bool]$ok, [string]$detail = '') {
      if ($ok) {
        Write-Host "[PASS] $label"
      } else {
        $msg = if ($detail) { "$label ($detail)" } else { $label }
        Write-Warning "[MISSING] $msg"
        $missing.Add($msg)
      }
    }
    try {
      Raise-Dock
      Move-Mouse $center $hoverY 15
      Wait-ExpandedHeader
      Report-Check 'Expanded dock header' $true
    } catch {
      Report-Check 'Expanded dock header' $false $_.Exception.Message
    }
    try {
      Assert-NoDockBanner
      Report-Check 'No blocking welcome/update banner' $true
    } catch {
      Report-Check 'No blocking welcome/update banner' $false $_.Exception.Message
    }
    foreach ($name in $selected) {
      if ($cards.Contains($name)) {
        $card = $cards[$name]
        $tab = $card[0]
        $module = $card[2]
        if (-not $checkedTabs.ContainsKey($tab)) {
          try {
            Open-Card $tab
            $checkedTabs[$tab] = $true
            Report-Check "Tab '$tab'" $true
          } catch {
            $checkedTabs[$tab] = $false
            Report-Check "Tab '$tab'" $false $_.Exception.Message
          }
        }
        if (-not $checkedTabs[$tab]) { continue }
        Open-Card $tab
        if ($module) {
          $labels = @($module)
          if ($module -eq 'Power') { $labels += 'Battery' }
          $chip = Find-Controls 'ControlType.Text' | Where-Object {
            $_.Current.Name -in $labels -and -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty
          } | Select-Object -First 1
          Report-Check "$name chip '$module'" ($null -ne $chip)
          if ($chip) { Select-StatsChip $module }
        }
        switch ($name) {
          'promo-volume-mixer' {
            $mixerBtn = Find-ControlById 'MixerToggleButton'
            Report-Check "$name MixerToggleButton" ($null -ne $mixerBtn -and -not $mixerBtn.Current.IsOffscreen)
          }
          'promo-weather' {
            $change = Find-Control 'Change city' 'ControlType.Button'
            Report-Check "$name 'Change city' button" ($null -ne $change -and -not $change.Current.IsOffscreen)
          }
          'promo-prayer' {
            $countdown = Find-ControlById 'CountdownTextBlock'
            Report-Check "$name CountdownTextBlock" ($null -ne $countdown -and -not $countdown.Current.IsOffscreen)
          }
          'promo-fasting' {
            $fastBtn = Find-ControlById 'FastingTabBtn'
            Report-Check "$name FastingTabBtn" ($null -ne $fastBtn -and -not $fastBtn.Current.IsOffscreen)
          }
          'promo-network' {
            foreach ($lbl in 'Address', 'MAC') {
              $el = Find-Control $lbl 'ControlType.Text'
              Report-Check "$name '$lbl' row" ($null -ne $el -and -not $el.Current.IsOffscreen)
            }
          }
        }
      } elseif ($name -eq 'promo-compact-lyrics') {
        Report-Check "$name stats not pinned to capsule" (-not $saved.IsStatsPinnedToCapsule) 'Unpin stats from capsule in Quick Settings'
        try {
          Open-Card 'Media'
          $playBtn = Find-Control 'Play or pause' 'ControlType.Button'
          Report-Check "$name Play/Pause button" ($null -ne $playBtn -and $playBtn.Current.IsEnabled) 'Load a track with synced lyrics in your media player'
        } catch {
          Report-Check "$name Media tab" $false $_.Exception.Message
        }
      } elseif ($name -eq 'promo-tab-tour') {
        foreach ($tab in 'Media', 'Stats', 'Weather', 'Prayer', 'FX rates', 'Room') {
          if ($checkedTabs.ContainsKey($tab)) { continue }
          try { Open-Card $tab; $checkedTabs[$tab] = $true; Report-Check "Tab '$tab'" $true }
          catch { $checkedTabs[$tab] = $false; Report-Check "Tab '$tab'" $false $_.Exception.Message }
        }
      } elseif ($name -eq 'promo-stats-tour') {
        try {
          Open-Card 'Stats'
          foreach ($chipName in 'CPU', 'GPU', 'Memory', 'Drives', 'Network', 'Power', 'Games') {
            $labels = @($chipName); if ($chipName -eq 'Power') { $labels += 'Battery' }
            $chip = Find-Controls 'ControlType.Text' | Where-Object {
              $_.Current.Name -in $labels -and -not $_.Current.IsOffscreen -and -not $_.Current.BoundingRectangle.IsEmpty
            } | Select-Object -First 1
            Report-Check "$name chip '$chipName'" ($null -ne $chip)
          }
        } catch {
          Report-Check "$name Stats tab" $false $_.Exception.Message
        }
      } elseif ($name -eq 'promo-room-pet') {
        try {
          Open-Card 'Room'
          $mascotCtrl = Find-ControlById 'RoomMascot'
          Report-Check "$name RoomMascot" ($null -ne $mascotCtrl -and -not $mascotCtrl.Current.IsOffscreen)
        } catch {
          Report-Check "$name Room tab" $false $_.Exception.Message
        }
      } elseif ($name -eq 'promo-countdowns-habit') {
        try {
          Open-Card 'Countdowns'
          $habit = Find-Controls 'ControlType.Button' | Where-Object {
            $_.Current.Name -match ', (not )?done$' -and -not $_.Current.IsOffscreen
          } | Select-Object -First 1
          Report-Check "$name sample habit chip" ($null -ne $habit) 'Add 2-3 sample habits in Countdowns for this take'
        } catch {
          Report-Check "$name Countdowns tab" $false $_.Exception.Message
        }
      } elseif ($name -eq 'promo-notifications') {
        Report-Check "$name Snooze clear" ($saved.SnoozeUntilTicks -le [DateTime]::Now.Ticks) 'Clear Snooze in Quick Settings'
      } elseif ($name -eq 'promo-audio-switch') {
        try {
          Open-Card 'Media'
          $chip = Find-Controls 'ControlType.Button' | Where-Object {
            $_.Current.Name -like 'Audio output:*' -and -not $_.Current.IsOffscreen
          } | Select-Object -First 1
          Report-Check "$name audio output chip" ($null -ne $chip)
        } catch {
          Report-Check "$name Media tab" $false $_.Exception.Message
        }
      } elseif ($name -eq 'promo-auto-hide') {
        Report-Check "$name Auto-hide mode" ($saved.DockVisibilityMode -eq 'AutoHide') "Current mode: $($saved.DockVisibilityMode)"
      } elseif ($name -eq 'promo-settings') {
        try {
          Open-QuickSettings
          $openBtn = Find-Control 'Open all settings' 'ControlType.Button'
          Report-Check "$name 'Open all settings' button" ($null -ne $openBtn -and -not $openBtn.Current.IsOffscreen)
        } catch {
          Report-Check "$name Quick Settings" $false $_.Exception.Message
        }
      } elseif ($name -eq 'promo-popup') {
        Report-Check "$name dock visible" ($null -ne (Get-MainDock))
      } elseif ($name -eq 'promo-header-menu') {
        Report-Check "$name expanded header" $true
      } elseif ($name -in 'promo-theme', 'promo-mascot') {
        try {
          Show-AppearanceControls
          Report-Check "$name Look & Mascot scroll" $true
          foreach ($id in 'ThemeClassicRadio', 'ThemePenguinRadio', 'MascotCombo') {
            $ctrl = Find-ControlById $id
            Report-Check "$name control '$id'" ($null -ne $ctrl -and -not $ctrl.Current.IsOffscreen)
          }
          $title = Find-Control 'MochiDock Preferences' 'ControlType.Text'
          $update = Find-ControlById 'UpdateChip'
          if (-not $update -or $update.Current.IsOffscreen) { $update = Find-ControlById 'UpdateChipAccent' }
          Report-Check "$name quick-settings header mask" ($null -ne $title -and $null -ne $update -and -not $title.Current.IsOffscreen -and -not $update.Current.IsOffscreen)
        } catch {
          Report-Check "$name quick settings" $false $_.Exception.Message
        }
      }
    }
    try { Open-Card 'Media'; Away } catch {}
    if ($missing.Count) { throw "Preflight failed: $($missing.Count) item(s) missing." }
    Write-Host 'Preflight passed: all requested tabs and controls are ready.'
    return
  }

  if ($special -notcontains 'promo-auto-hide') {
    $before = Get-Look
    if ($before.Theme -ne $Theme) { Set-Theme $Theme }
    if ($before.Mascot -ne $Mascot) { Set-Mascot $Mascot }
    $actual = Get-Look
    if ($actual.Theme -ne $Theme -or $actual.Mascot -ne $Mascot) {
      throw "Could not switch look to $Theme / $Mascot (got $($actual.Theme) / $($actual.Mascot))."
    }
  }

  if ($special.Count) {
    $name = $special[0]
    [Cap]::RaiseTopmost($dock.H)
    switch ($name) {
      'promo-notifications' {
        if ($saved.SnoozeUntilTicks -gt [DateTime]::Now.Ticks) { throw 'Clear Snooze before recording the test notification.' }
        Wait-ForTake $ManualCountdown 'Use a test inbox or demo source. Trigger a sample notice after Recording starts, then hover it.'
      }
      'promo-audio-switch' {
        Open-Card 'Media'
        Wait-ForTake $ManualCountdown 'After Recording starts, click the Media audio output chip to switch devices. Restore the original output after the take.'
      }
      'promo-auto-hide' {
        if ($saved.DockVisibilityMode -ne 'AutoHide') { throw 'Select Auto-hide before recording this take.' }
        Away
        Start-Sleep -Seconds 2
      }
      'promo-popup' {
        Write-Host "Trigger a themed MochiDock pop-up within $ManualCountdown s (waiting for pop-up window)..."
        $popupWin = $null
        for ($i = 0; $i -lt ($ManualCountdown * 4); $i++) {
          Start-Sleep -Milliseconds 250
          $popupWin = Get-DockWindows | Where-Object { $_.Title -ne 'Mochi Dock' -and $_.Title -ne 'MochiDock Settings' } | Select-Object -First 1
          if ($popupWin) { break }
        }
        if (-not $popupWin) { throw 'No themed pop-up window appeared.' }
        [Cap]::RaiseTopmost($popupWin.H)
        Start-Sleep -Milliseconds 300
        $left = [Math]::Max($screen.Left, [Math]::Min($dock.L, $popupWin.L) - 8)
        $top = [Math]::Max($screen.Top, [Math]::Min($dock.T, $popupWin.T))
        $right = [Math]::Min($screen.Right, [Math]::Max($dock.R, $popupWin.R) + 8)
        $bottom = [Math]::Min($screen.Bottom, [Math]::Max($dock.B, $popupWin.B) + 8)
        $pw = ($right - $left) - (($right - $left) % 2)
        $ph = ($bottom - $top) - (($bottom - $top) % 2)
        $region = [Drawing.Rectangle]::new($left, $top, $pw, $ph)
        Finish-Clip (Start-RegionClip 'promo-popup' 6 $region 1)
        return
      }
      'promo-settings' {
        Open-QuickSettings
        $openBtn = Find-Control 'Open all settings' 'ControlType.Button'
        if (-not $openBtn) { throw "'Open all settings' button not found." }
        Invoke-DockButton $openBtn
        Away
        $sw = $null
        for ($attempt = 0; $attempt -lt 15; $attempt++) {
          Start-Sleep -Milliseconds 250
          $sw = Get-DockWindows | Where-Object { $_.Title -eq 'MochiDock Settings' } | Select-Object -First 1
          if ($sw) { break }
        }
        if (-not $sw) { throw 'MochiDock Settings window did not open.' }
        [Cap]::RaiseTopmost($sw.H)
        Start-Sleep -Milliseconds 500
        $rw = ($sw.R - $sw.L) - (($sw.R - $sw.L) % 2)
        $rh = ($sw.B - $sw.T) - (($sw.B - $sw.T) % 2)
        $region = [Drawing.Rectangle]::new($sw.L, $sw.T, $rw, $rh)
        Finish-Clip (Start-RegionClip 'promo-settings' 8 $region 1)
        return
      }
    }
    Write-Host 'Recording starts now.'
    $take = Start-Clip $name $ManualSeconds
    if ($name -eq 'promo-auto-hide') {
      Start-Sleep -Seconds 1
      Move-Mouse $center ($y + 2) 24 12
      Start-Sleep -Seconds 2
      Away
    }
    Finish-Clip $take
    return
  }

  if ($saved.SnoozeUntilTicks -le [DateTime]::Now.Ticks) {
    Invoke-DockButton (Find-Control 'Snooze 1h' 'ControlType.Button')
    $enabledSnooze = $true
    for ($attempt = 0; $attempt -lt 12 -and (Read-DockSettings).SnoozeUntilTicks -le [DateTime]::Now.Ticks; $attempt++) {
      Start-Sleep -Milliseconds 300
    }
    if ((Read-DockSettings).SnoozeUntilTicks -le [DateTime]::Now.Ticks) { throw 'MochiDock did not enable Snooze.' }
  }

  if (@($selected | Where-Object { $_ -in 'promo-hover', 'promo-idle-media', 'promo-media' }).Count) {
    Open-Card 'Media'
    $back = Find-Control 'Lyrics' 'ControlType.Button'
    if ($back -and -not $back.Current.IsOffscreen) {
      Invoke-DockButton $back
      $restoreMixer = $true
    }
  }

  $skipped = [Collections.Generic.List[string]]::new()
  foreach ($name in $selected) {
    try {
      if ($cards.Contains($name)) {
        $card = $cards[$name]
        Record-Card $name $card[0] $card[1] $card[2]
        continue
      }
      switch ($name) {
        'promo-hover' {
          Open-Card 'Media'
          Away
          Start-Sleep -Milliseconds 2200
          $take = Start-Clip $name 9
          Start-Sleep -Milliseconds 1200
          Move-Mouse $center $hoverY 24 14
          Wait-ExpandedHeader
          Add-ClipEvent 'hover' 'expand'
          Move-Mouse $center ($dock.T + [int][Math]::Max(7, 8 * $scale)) 4
          Start-Sleep -Milliseconds 3500
          Away
          Finish-Clip $take
        }
        'promo-compact-lyrics' {
          Open-Card 'Media'
          Ensure-MediaPlaying
          Finish-Clip (Start-Clip $name 8 0)
        }
        'promo-idle-hover' { Record-IdleHover $name 'Stats' }
        'promo-idle-media' { Record-IdleHover $name 'Media' }
        'promo-header-menu' {
          Open-Card 'Media'
          $take = Start-Clip $name 6
          Start-Sleep -Milliseconds 800
          RightClick-At $center $hoverY
          Add-ClipEvent 'menu' 'header'
          Start-Sleep -Milliseconds 2400
          [Windows.Forms.SendKeys]::SendWait('{ESC}')
          Start-Sleep -Milliseconds 600
          Finish-Clip $take
          Away
          Start-Sleep -Milliseconds 800
        }
        'promo-tab-tour' {
          Open-Card 'Media'
          $take = Start-Clip $name 16
          foreach ($tab in 'Stats', 'Weather', 'Prayer', 'FX rates', 'Room', 'Media') {
            Start-Sleep -Milliseconds 1400
            Click-TabNamed $tab
            Add-ClipEvent 'tab' $tab
            Move-Mouse $center ($y + 3) 10
          }
          Start-Sleep -Milliseconds 1200
          Finish-Clip $take
        }
        'promo-stats-tour' {
          Open-Card 'Stats'
          Select-StatsChip 'Network'
          # Read the Address/MAC boxes now; they are applied afterwards, timed from the logged chip clicks.
          $netMask = Get-CardMask 'promo-network'
          if (-not $netMask) { throw 'The Network privacy mask could not be built.' }
          Select-StatsChip 'CPU'
          $take = Start-Clip $name 21
          foreach ($chip in 'GPU', 'Memory', 'Drives', 'Network', 'Power', 'Games') {
            Start-Sleep -Milliseconds 1800
            Select-StatsChip $chip -NoSettle
            Add-ClipEvent 'chip' $chip
            Move-Mouse $center ($y + 3) 10
          }
          Start-Sleep -Milliseconds 1500
          $events = @($take.Events)
          $netEvent = $events | Where-Object { $_.label -eq 'Network' } | Select-Object -First 1
          $nextEvent = $events | Where-Object { $_.label -eq 'Power' } | Select-Object -First 1
          if (-not $netEvent -or -not $nextEvent) { throw 'The Network segment was not logged; the clip cannot be masked.' }
          # Event times run from ffmpeg launch, slightly ahead of the first frame, so pad both ends generously.
          $from = [Math]::Max(0, $netEvent.t - 0.15); $to = $nextEvent.t + 0.2
          $timed = $netMask -replace 't=fill', ("t=fill:enable='between(t,{0},{1})'" -f $from.ToString([Globalization.CultureInfo]::InvariantCulture), $to.ToString([Globalization.CultureInfo]::InvariantCulture))
          $take.Process.WaitForExit()
          $masked = "$($take.Partial).masked.mp4"
          & $ffmpeg -hide_banner -loglevel error -y -i $take.Partial -vf $timed -an -c:v libx264 -pix_fmt yuv420p -crf 14 -preset fast -movflags +faststart $masked
          if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $masked)) { throw 'Could not apply the Network privacy mask.' }
          Move-Item -LiteralPath $masked -Destination $take.Partial -Force
          Finish-Clip $take
        }
        'promo-room-pet' {
          Open-Card 'Room'
          $mascotCtrl = Find-ControlById 'RoomMascot'
          if (-not $mascotCtrl -or $mascotCtrl.Current.IsOffscreen) { throw 'RoomMascot is unavailable.' }
          $take = Start-Clip $name 7
          Start-Sleep -Milliseconds 1100
          Click-Rect $mascotCtrl.Current.BoundingRectangle
          Add-ClipEvent 'pet' 'RoomMascot'
          Move-Mouse $center ($y + 3) 10
          Start-Sleep -Milliseconds 1600
          Finish-Clip $take
        }
        'promo-countdowns-habit' {
          Open-Card 'Countdowns'
          if (-not $DemoCalendar -and -not (Test-EmptyCountdowns)) {
            throw 'Clear personal countdowns, or use -DemoCalendar with sample entries.'
          }
          $habit = Find-Controls 'ControlType.Button' | Where-Object {
            $_.Current.Name -match ', not done$' -and -not $_.Current.IsOffscreen
          } | Select-Object -First 1
          if (-not $habit) {
            $habit = Find-Controls 'ControlType.Button' | Where-Object {
              $_.Current.Name -match ', done$' -and -not $_.Current.IsOffscreen
            } | Select-Object -First 1
          }
          if (-not $habit) { throw 'No habit chip found in Countdowns.' }
          $take = Start-Clip $name 7
          Start-Sleep -Milliseconds 1100
          Click-Rect $habit.Current.BoundingRectangle
          Add-ClipEvent 'habit' $habit.Current.Name
          Move-Mouse $center ($y + 3) 10
          Start-Sleep -Milliseconds 1600
          Finish-Clip $take
        }
        { $_ -in 'promo-theme', 'promo-mascot' } {
          Show-AppearanceControls
          if ($name -eq 'promo-theme') { Set-Theme 'default' } else { Set-Mascot 'mochi' }
          $mask = Get-AppearanceMask
          $duration = if ($name -eq 'promo-theme') { 13 } else { 16 }
          $take = Start-Clip $name $duration 0 -filter $mask
          Start-Sleep -Milliseconds 800
          if ($name -eq 'promo-theme') {
            foreach ($key in 'hojicha', 'matcha', 'kuro-night', 'penguin', 'default') { Set-Theme $key 1800; Add-ClipEvent 'theme' $key }
          } else {
            foreach ($key in 'kuro', 'shiro', 'pengu', 'usagi', 'shiba', 'kuma', 'mochi') { Set-Mascot $key 1900; Add-ClipEvent 'mascot' $key }
          }
          Finish-Clip $take
          Restore-Look $before
        }
      }
    } catch {
      Write-Warning "$name was skipped. $($_.Exception.Message)"
      $skipped.Add($name)
    }
  }
  if ($skipped.Count) { throw "Some requested clips could not be captured: $($skipped -join ', ')." }
  Write-Host "The desktop clips are in $OutDir"
} finally {
  foreach ($take in $recordings) {
    if (-not $take.Process.HasExited) { $take.Process.Kill(); $take.Process.WaitForExit() }
    if (Test-Path -LiteralPath $take.Partial) { Remove-Item -LiteralPath $take.Partial }
  }
  Stop-Backdrop $backdropProc
  if ($before) {
    try { Restore-Look $before } catch { Write-Warning "Appearance could not be restored. $($_.Exception.Message)" }
  }
  if ($enabledSnooze) {
    try {
      Open-QuickSettings
      # The Focus & Alerts controls may be scrolled offscreen when the appearance shots finish.
      $clear = Find-ControlById 'ClearSnoozeBtn'
      if (-not $clear) { throw 'The Clear Snooze button is unavailable.' }
      Invoke-DockButton $clear
      for ($attempt = 0; $attempt -lt 12 -and (Read-DockSettings).SnoozeUntilTicks -gt [DateTime]::Now.Ticks; $attempt++) {
        Start-Sleep -Milliseconds 300
      }
      if ((Read-DockSettings).SnoozeUntilTicks -gt [DateTime]::Now.Ticks) { throw 'Snooze is still active.' }
    } catch { Write-Warning "Clear Snooze in Quick Settings. $($_.Exception.Message)" }
  }
  Stop-Backdrop $backdropProc
  if ($before) {
    try {
      Open-Card 'Media'
      if ($script:startedPlayback) {
        $playBtn = Find-Control 'Play or pause' 'ControlType.Button'
        if ($playBtn) { Invoke-DockButton $playBtn }
      }
      if ($restoreMixer) { Invoke-DockButton (Find-ControlById 'MixerToggleButton') }
      Away
    } catch { Write-Warning 'Could not return the dock to its prior Media view.' }
  }
}
