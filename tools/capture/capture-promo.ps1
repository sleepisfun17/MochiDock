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
  [switch]$ListClips
)

# The desktop pass uses the running dock and an open capture backdrop. The game and taskbar each need a separate pass without the backdrop.
$ErrorActionPreference = 'Stop'
$cards = [ordered]@{
  'promo-media' = @('Media Player', 8)
  'promo-volume-mixer' = @('Media Player', 6)
  'promo-stats' = @('System Performance', 7, 'CPU')
  'promo-cpu-ready' = @('System Performance', 5, 'CPU')
  'promo-gpu' = @('System Performance', 6, 'GPU')
  'promo-memory' = @('System Performance', 6, 'Memory')
  'promo-drives' = @('System Performance', 6, 'Drives')
  'promo-network' = @('System Performance', 6, 'Network')
  'promo-power' = @('System Performance', 6, 'Power')
  'promo-weather' = @('Weather Forecast', 7)
  'promo-prayer' = @('Islamic Prayer Times', 5)
  'promo-fx' = @('FX Rates', 5)
  'promo-today' = @('Today calendar', 6)
  'promo-ai-usage' = @('Local AI Coding Plan Usage', 6)
  'promo-pomodoro' = @('Focus / Pomodoro Timer', 6)
}
$desktop = @('promo-hover', 'promo-compact-lyrics') + @($cards.Keys) + @('promo-theme', 'promo-mascot')
$legacy = @('promo-idle-hover', 'promo-idle-media', 'promo-stats-tour')
$separate = @('promo-taskbar', 'promo-gaming', 'promo-notifications', 'promo-audio-switch', 'promo-auto-hide')
if ($ListClips) {
  foreach ($name in $desktop) { [pscustomobject]@{ Clip = $name; Pass = 'Desktop' } }
  foreach ($name in $legacy) { [pscustomobject]@{ Clip = $name; Pass = 'Legacy' } }
  foreach ($name in $separate) { [pscustomobject]@{ Clip = $name; Pass = 'Separate' } }
  return
}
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
  $take = [pscustomobject]@{ Process = $process; Partial = $partial; Name = $name }
  $recordings.Add($take)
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
  $file = Get-Item -LiteralPath $take.Partial -ErrorAction SilentlyContinue
  if ($take.Process.ExitCode -ne 0 -or -not $file -or $file.Length -lt 1024) {
    throw "FFmpeg did not finish '$($take.Name)'."
  }
  $output = Join-Path $OutDir "$($take.Name).mp4"
  Move-Item -LiteralPath $take.Partial -Destination $output -Force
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
    $bottom = Find-ControlById 'MascotShiroRadio'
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

function Select-StatsChip([string]$label, [switch]$NoSettle) {
  $labels = @($label)
  if ($label -eq 'Power') { $labels += 'Battery' }
  $chip = Find-Controls 'ControlType.Text' | Where-Object {
    $_.Current.Name -in $labels -and -not $_.Current.IsOffscreen -and
    -not $_.Current.BoundingRectangle.IsEmpty
  } | Select-Object -First 1
  if (-not $chip) { throw "The Stats '$label' chip is unavailable." }
  Click-Rect $chip.Current.BoundingRectangle
  if (-not $NoSettle) { Rest-Mouse }
}

function Test-EmptyAgenda {
  $empty = Find-ControlById 'AgendaEmptyText'
  $empty -and -not $empty.Current.IsOffscreen -and -not $empty.Current.BoundingRectangle.IsEmpty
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
      'promo-weather' { Start-Sleep -Seconds 3 }
      'promo-ai-usage' { Start-Sleep -Seconds 2 }
      'promo-today' {
        if (-not $DemoCalendar -and -not (Test-EmptyAgenda)) {
          throw 'Select an empty calendar day, or use -DemoCalendar with sample entries.'
        }
      }
    }
    $mask = Get-CardMask $name
    $take = Start-Clip $name $seconds 0 -filter $mask
    $take.Process.WaitForExit()
    Wait-ExpandedHeader -attempts 2
    if ($name -in 'promo-ai-usage', 'promo-today') {
      if ($name -eq 'promo-ai-usage' -and $mask -ne (Get-CardMask $name)) {
        throw 'AI Usage refreshed during the take. Let the provider cards settle and retry.'
      }
      if ($name -eq 'promo-today' -and -not $DemoCalendar -and -not (Test-EmptyAgenda)) {
        throw 'The calendar was no longer empty after recording.'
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
  if ($tab -eq 'System Performance') { Select-StatsChip 'CPU' }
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
$saved = Read-DockSettings
try {
  if ($special -contains 'promo-taskbar') {
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $strips = @([Cap]::TaskbarReadouts([uint32]$proc.Id) | Where-Object {
      $_.Right - $_.Left -gt 20 -and $_.Bottom - $_.Top -gt 10 -and
      $screen.Contains([Drawing.Rectangle]::FromLTRB($_.Left, $_.Top, $_.Right, $_.Bottom))
    } | Sort-Object Left)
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
  $Width -= $Width % 2
  $Height -= $Height % 2
  $desktopRegion = [Drawing.Rectangle]::new($x, $y, $Width, $Height)
  if (-not $screen.Contains($desktopRegion) -or $Width -lt [Math]::Ceiling(647 * $scale) -or $Height -lt [Math]::Ceiling(410 * $scale)) {
    throw 'The capture rectangle does not fit the dock and its monitor. Adjust -Width and -Height.'
  }
  if (-not [Cap]::BackdropCovers($desktopRegion.Left, $desktopRegion.Top, $desktopRegion.Right, $desktopRegion.Bottom)) {
    throw 'Open backdrop.ps1 on the dock monitor before taking desktop clips.'
  }
  $layout = Join-Path $OutDir 'promo-layout.json'
  if (Test-Path -LiteralPath $layout) {
    $previous = Get-Content -LiteralPath $layout -Raw | ConvertFrom-Json
    if ([Math]::Abs($previous.scale - $scale) -gt 0.01 -or $previous.style -ne $saved.DockStyle) {
      throw 'The capture folder contains a different dock size or style. Use a separate -OutDir for this layout.'
    }
  }
  [IO.File]::WriteAllText($layout, (@{ scale = $scale; style = $saved.DockStyle } | ConvertTo-Json -Compress))

  if ($special.Count) {
    $name = $special[0]
    [Cap]::RaiseTopmost($dock.H)
    switch ($name) {
      'promo-notifications' {
        if ($saved.SnoozeUntilTicks -gt [DateTime]::Now.Ticks) { throw 'Clear Snooze before recording the test notification.' }
        Wait-ForTake $ManualCountdown 'Use a test inbox or demo source. Trigger a sample notice after Recording starts, then hover it.'
      }
      'promo-audio-switch' {
        Open-Card 'Media Player'
        Wait-ForTake $ManualCountdown 'After Recording starts, click the Media audio output chip to switch devices. Restore the original output after the take.'
      }
      'promo-auto-hide' {
        if ($saved.DockVisibilityMode -ne 'AutoHide') { throw 'Select Auto-hide before recording this take.' }
        Away
        Start-Sleep -Seconds 2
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

  $before = Get-Look
  if ($saved.SnoozeUntilTicks -le [DateTime]::Now.Ticks) {
    Invoke-DockButton (Find-Control 'Snooze 1h' 'ControlType.Button')
    $enabledSnooze = $true
    for ($attempt = 0; $attempt -lt 12 -and (Read-DockSettings).SnoozeUntilTicks -le [DateTime]::Now.Ticks; $attempt++) {
      Start-Sleep -Milliseconds 300
    }
    if ((Read-DockSettings).SnoozeUntilTicks -le [DateTime]::Now.Ticks) { throw 'MochiDock did not enable Snooze.' }
  }

  if (@($selected | Where-Object { $_ -in 'promo-hover', 'promo-idle-media', 'promo-media' }).Count) {
    Open-Card 'Media Player'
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
          Open-Card 'Media Player'
          Away
          Start-Sleep -Milliseconds 2200
          $take = Start-Clip $name 9
          Start-Sleep -Milliseconds 1200
          Move-Mouse $center $hoverY 24 14
          Wait-ExpandedHeader
          Move-Mouse $center ($dock.T + [int][Math]::Max(7, 8 * $scale)) 4
          Start-Sleep -Milliseconds 3500
          Away
          Finish-Clip $take
        }
        'promo-compact-lyrics' {
          Open-Card 'Media Player'
          Away
          Start-Sleep -Seconds 3
          Finish-Clip (Start-Clip $name 8 0)
        }
        'promo-idle-hover' { Record-IdleHover $name 'System Performance' }
        'promo-idle-media' { Record-IdleHover $name 'Media Player' }
        'promo-stats-tour' {
          Open-Card 'System Performance'
          Select-StatsChip 'CPU'
          $take = Start-Clip $name 15
          foreach ($chip in 'GPU', 'Memory', 'Drives', 'Power') {
            Start-Sleep -Milliseconds 2200
            Select-StatsChip $chip -NoSettle
            Move-Mouse $center ($y + 3) 10
          }
          Finish-Clip $take
        }
        { $_ -in 'promo-theme', 'promo-mascot' } {
          Show-AppearanceControls
          if ($name -eq 'promo-theme') { Set-Theme 'default' } else { Set-Mascot 'mochi' }
          $mask = Get-AppearanceMask
          $take = Start-Clip $name 12 0 -filter $mask
          Start-Sleep -Milliseconds 800
          if ($name -eq 'promo-theme') {
            foreach ($key in 'matcha', 'kuro-night', 'default') { Set-Theme $key }
          } else {
            foreach ($key in 'kuro', 'shiro', 'mochi') { Set-Mascot $key 2600 }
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
  if ($before) {
    try {
      Open-Card 'Media Player'
      if ($restoreMixer) { Invoke-DockButton (Find-ControlById 'MixerToggleButton') }
      Away
    } catch { Write-Warning 'Could not return the dock to its prior Media view.' }
  }
}
