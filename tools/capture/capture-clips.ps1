param([Parameter(Mandatory)][ValidateSet('hover', 'tour', 'theme', 'mascot')][string]$Clip,
      [string]$RawDir = (Join-Path $env:TEMP 'mochidock-capture'),
      [string]$OutDir = (Join-Path $PSScriptRoot '..\..\promo\clips'))
# Records a short clip of the running dock with ffmpeg gdigrab while driving it, then converts it to a GIF. Needs an ELEVATED shell and
# the backdrop window. The region (660 x 395 around the dock) is fixed so the GIF does not jump between cards.
. (Join-Path $PSScriptRoot 'capture-lib.ps1')
# ffmpeg from PATH (WinGet installs it there), else the classic install folder.
$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $ffmpeg -and (Test-Path 'C:\Program Files\FFmpeg\bin\ffmpeg.exe')) { $ffmpeg = 'C:\Program Files\FFmpeg\bin\ffmpeg.exe' }
if (-not $ffmpeg) { throw 'ffmpeg not found: install it (winget install Gyan.FFmpeg) or put ffmpeg.exe on PATH.' }
$null = New-Item -ItemType Directory -Force $RawDir, $OutDir
$OutDir = (Resolve-Path $OutDir).Path
Raise-Dock
$dock = Get-MainDock
$x =$dock.L + 10; $y = 0; $w = 660; $h = 396   # even dimensions: libx264 refuses odd ones

function Get-QuickStatusBlur {
  $title = Find-Control 'MochiDock Preferences' 'ControlType.Text'
  if (-not $title -or $title.Current.IsOffscreen) { return '30:70:300:20' }
  $r = $title.Current.BoundingRectangle
  $bx = [Math]::Max(0, [int][Math]::Floor($r.Left - $x - 2))
  $by = [Math]::Max(0, [int][Math]::Floor($r.Bottom - $y + 1))
  $bw = [Math]::Min($w - $bx, 340)
  $bh = [Math]::Min($h - $by, 22)
  return "${bx}:${by}:${bw}:${bh}"
}

function Start-Recording([string]$name, [int]$seconds) {
  $mp4 = Join-Path $RawDir "$name.mp4"
  if (Test-Path $mp4) { Remove-Item $mp4 }
  $args_ = @('-y', '-f', 'gdigrab', '-framerate', '30', '-offset_x', $x, '-offset_y', $y, '-video_size', "${w}x${h}", '-draw_mouse', '1', '-i', 'desktop',
             '-t', $seconds, '-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-crf', '16', "`"$mp4`"")
  $p = Start-Process $ffmpeg -ArgumentList $args_ -PassThru -WindowStyle Hidden
  Start-Sleep -Milliseconds 900    # let ffmpeg open the grabber before the first move
  return $p
}
# $blur = 'x:y:w:h' in clip pixels: that region is blurred before the GIF is made (used to hide the integration status line in quick settings,
# which names the user's WhatsApp server and accounts).
function Convert-ToGif([string]$name, [int]$fps = 12, [string]$blur = '') {
  $mp4 = Join-Path $RawDir "$name.mp4"; $gif = Join-Path $OutDir "$name.gif"
  $pre = ''
  if ($blur) {
    $bx, $by, $bw, $bh = $blur -split ':'
    $pre = "split[a][b];[b]crop=${bw}:${bh}:${bx}:${by},boxblur=5:4:2:2[bl];[a][bl]overlay=${bx}:${by},"
  }
  $filter = "${pre}fps=$fps,scale=${w}:-1:flags=lanczos,split[s0][s1];[s0]palettegen=stats_mode=diff[p];[s1][p]paletteuse=dither=bayer:bayer_scale=5:diff_mode=rectangle"
  & $ffmpeg -y -loglevel error -i $mp4 -vf $filter -loop 0 $gif
  '{0}: {1:N1} MB' -f $gif, ((Get-Item $gif).Length / 1MB)
}

switch ($Clip) {
  'hover' {
    # Start on the Media card: expand, pick Media, collapse again, then record the real expand and collapse.
    Move-Mouse ($dock.L + 340) 3 15; Start-Sleep -Milliseconds 1800; Click-TabNamed 'Media'
    Move-Mouse ($dock.L - 150) 3 15; Move-Mouse ($dock.L - 150) 700 15; Start-Sleep -Milliseconds 2800
    $p = Start-Recording 'hover-expand' 10
    Start-Sleep -Milliseconds 800
    Move-Mouse ($dock.L + 340) 600 25 14; Move-Mouse ($dock.L + 340) 3 20 14; Start-Sleep -Milliseconds 3300
    Move-Mouse ($dock.L - 150) 3 20 14; Move-Mouse ($dock.L - 150) 700 15 12
    $p.WaitForExit(); Convert-ToGif 'hover-expand'
  }
  'tour' {
    Move-Mouse ($dock.L + 340) 12 20; Start-Sleep -Milliseconds 1600
    Click-TabNamed 'Media'; Rest-Mouse
    # Weather loads its hourly strip a moment after the page opens, so visit it once beforehand and give it extra time in the clip.
    Click-TabNamed 'Weather'; Rest-Mouse; Start-Sleep 3
    Click-TabNamed 'Stats'; Rest-Mouse; Select-StatsChip 'CPU'   # Stats on its CPU chip (live hardware page); put the Battery chip back afterwards
    Click-TabNamed 'Media'; Rest-Mouse
    $p = Start-Recording 'tab-tour' 17
    # Clipboard (your own history), Today (calendar titles) and AI usage (account line) are left out: a video cannot be redacted like the stills.
    foreach ($tab in 'Stats', 'Weather', 'Prayer', 'FX rates', 'Media') {
      Click-TabNamed $tab; Rest-Mouse; if ($tab -eq 'Weather') { Start-Sleep -Milliseconds 1300 }; Start-Sleep -Milliseconds 200 }
    $p.WaitForExit(); Convert-ToGif 'tab-tour' 10
  }
  'theme' {
    # Default -> Hojicha -> Matcha -> Kuro Night -> Penguin -> back to Default, in quick settings.
    $before = Get-Look
    $blur = Get-QuickStatusBlur
    $p = Start-Recording 'theme-switch' 13
    Start-Sleep -Milliseconds 800
    foreach ($key in 'hojicha', 'matcha', 'kuro-night', 'penguin', 'default') { Set-Theme $key 1800; Move-Mouse ($dock.L + 340) 3 10 }
    $p.WaitForExit(); Convert-ToGif 'theme-switch' 12 $blur
    Restore-Look $before
  }
  'mascot' {
    # The mascot picker in quick settings: Mochi spins through Kuro, Shiro, Pengu, Usagi, Shiba, Kuma, then back to Mochi.
    $before = Get-Look
    Set-Mascot 'mochi' 1500
    $blur = Get-QuickStatusBlur
    $p = Start-Recording 'mascot-switch' 16
    Start-Sleep -Milliseconds 800
    foreach ($key in 'kuro', 'shiro', 'pengu', 'usagi', 'shiba', 'kuma', 'mochi') { Set-Mascot $key 1900; Move-Mouse ($dock.L + 340) 3 10 }
    $p.WaitForExit(); Convert-ToGif 'mascot-switch' 12 $blur
    Restore-Look $before
  }
}