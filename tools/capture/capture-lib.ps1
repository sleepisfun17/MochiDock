# Helpers for capturing the RUNNING MochiDock (it is never launched from here). Dot-source this file from an ELEVATED shell:
# MochiDock runs as Administrator and Windows blocks simulated input and window queries from a normal process.
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
if (-not ('Cap' -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class Cap {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, int d, IntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  // Moves a window to the top of the topmost group without activating it or changing its size or position.
  public static void RaiseTopmost(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public class Win { public IntPtr H; public bool Visible; public int L, T, R, B; public string Title, Class; public bool TopMost; }
  public static List<Win> ForProcess(uint pid) {
    var list = new List<Win>();
    EnumWindows((h, l) => {
      uint p; GetWindowThreadProcessId(h, out p);
      if (p == pid) {
        RECT r; GetWindowRect(h, out r);
        var t = new StringBuilder(200); var c = new StringBuilder(200);
        GetWindowText(h, t, 200); GetClassName(h, c, 200);
        list.Add(new Win { H = h, Visible = IsWindowVisible(h), L = r.L, T = r.T, R = r.R, B = r.B, Title = t.ToString(), Class = c.ToString(), TopMost = (GetWindowLong(h, -20) & 0x8) != 0 });
      }
      return true;
    }, IntPtr.Zero);
    return list;
  }
  public static IEnumerable<RECT> TaskbarReadouts(uint pid) {
    IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
    if (taskbar == IntPtr.Zero) yield break;
    IntPtr child = IntPtr.Zero;
    while ((child = FindWindowEx(taskbar, child, "MochiDockTaskbarReadout", null)) != IntPtr.Zero) {
      uint owner;
      GetWindowThreadProcessId(child, out owner);
      RECT rect;
      if (owner == pid && IsWindowVisible(child) && GetWindowRect(child, out rect)) yield return rect;
    }
  }
  public static bool BackdropCovers(int left, int top, int right, int bottom) {
    IntPtr window = FindWindow(null, "MochiDock capture backdrop");
    RECT rect;
    return window != IntPtr.Zero && IsWindowVisible(window) && GetWindowRect(window, out rect)
      && rect.L <= left && rect.T <= top && rect.R >= right && rect.B >= bottom;
  }
  // Bounding box of pixels further than tol from the plane through the four corner pixels (BGRA bytes).
  public static int[] BBox(byte[] b, int stride, int w, int h, int tol) {
    int minX = w, minY = h, maxX = -1, maxY = -1;
    int[] tl = new int[3], tr = new int[3], bl = new int[3], br = new int[3];
    for (int c = 0; c < 3; c++) { tl[c] = b[c]; tr[c] = b[(w - 1) * 4 + c]; bl[c] = b[(h - 1) * stride + c]; br[c] = b[(h - 1) * stride + (w - 1) * 4 + c]; }
    for (int y = 0; y < h; y++) {
      double fy = y / (double)(h - 1);
      for (int x = 0; x < w; x++) {
        double fx = x / (double)(w - 1);
        for (int c = 0; c < 3; c++) {
          double pred = tl[c] * (1 - fx) * (1 - fy) + tr[c] * fx * (1 - fy) + bl[c] * (1 - fx) * fy + br[c] * fx * fy;
          if (Math.Abs(pred - b[y * stride + x * 4 + c]) > tol) {
            if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y; break;
          }
        }
      }
    }
    return new int[] { minX, minY, maxX, maxY };
  }
  public static void Down() { mouse_event(0x0002, 0, 0, 0, IntPtr.Zero); }
  public static void Up() { mouse_event(0x0004, 0, 0, 0, IntPtr.Zero); }
  public static void RightDown() { mouse_event(0x0008, 0, 0, 0, IntPtr.Zero); }
  public static void RightUp() { mouse_event(0x0010, 0, 0, 0, IntPtr.Zero); }
  public static void Wheel(int delta) { mouse_event(0x0800, 0, 0, delta, IntPtr.Zero); }
}
"@
}
[void][Cap]::SetProcessDPIAware()

function Get-DockWindows {
  $proc = Get-Process MochiDock -ErrorAction Stop | Select-Object -First 1
  [Cap]::ForProcess([uint32]$proc.Id) | Where-Object { $_.Visible -and ($_.R - $_.L) -gt 20 -and ($_.B - $_.T) -gt 10 }
}

function Save-Region([int]$x, [int]$y, [int]$w, [int]$h, [string]$path) {
  $b = [Drawing.Bitmap]::new($w, $h)
  $g = [Drawing.Graphics]::FromImage($b)
  $g.CopyFromScreen($x, $y, 0, 0, [Drawing.Size]::new($w, $h))
  $g.Dispose(); $b.Save($path, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}

function Get-MainDock([switch]$IncludeHidden) {
  if ($IncludeHidden) {
    $proc = Get-Process MochiDock -ErrorAction Stop | Select-Object -First 1
    [Cap]::ForProcess([uint32]$proc.Id) | Where-Object { $_.Title -eq 'Mochi Dock' -and $_.R -gt $_.L } | Select-Object -First 1
    return
  }
  Get-DockWindows | Where-Object { $_.Title -eq 'Mochi Dock' } | Select-Object -First 1
}
# The backdrop is topmost, so put the dock back above it (it is topmost too). Call once after starting the backdrop.
function Raise-Dock { $d = Get-MainDock; if ($d) { [Cap]::RaiseTopmost($d.H) } }

function Start-Backdrop([int]$monitor = 0, [int]$left = 0, [int]$top = 0, [int]$right = 1, [int]$bottom = 1) {
  if ([Cap]::BackdropCovers($left, $top, $right, $bottom)) { return $null }
  $script = Join-Path $PSScriptRoot 'backdrop.ps1'
  $exe = (Get-Process -Id $PID).Path
  $proc = Start-Process -FilePath $exe -WindowStyle Hidden -ArgumentList @('-NoProfile', '-STA', '-File', "`"$script`"", '-Monitor', $monitor) -PassThru
  for ($i = 0; $i -lt 100; $i++) {
    Start-Sleep -Milliseconds 150
    if ($proc.HasExited) { throw "Capture backdrop exited early (code $($proc.ExitCode))." }
    if ([Cap]::BackdropCovers($left, $top, $right, $bottom)) {
      Raise-Dock
      return $proc
    }
  }
  if ($proc -and -not $proc.HasExited) { $proc.Kill() }
  throw 'Capture backdrop did not open in time.'
}

function Stop-Backdrop($proc) {
  if ($proc -and -not $proc.HasExited) {
    try { $proc.Kill(); $proc.WaitForExit(2000) | Out-Null } catch {}
  }
}

# Captures the dock window, then crops to what the dock actually draws. The backdrop is a smooth gradient, so a plane fitted to the
# four corners of the capture predicts it; any pixel further than $Tolerance from that plane belongs to the dock.
function Save-Dock([string]$path, [int]$pad = 18, [int]$Tolerance = 14, [string[]]$Redact = @(), $Cover = $null) {
  $d = Get-MainDock
  $w = $d.R - $d.L; $h = $d.B - $d.T
  $bmp = [Drawing.Bitmap]::new($w, $h)
  $g = [Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($d.L, $d.T, 0, 0, [Drawing.Size]::new($w, $h)); $g.Dispose()
  # $Cover: one rectangle on the screen, painted over with the color just left of it.
  if ($Cover) {
    $cx = [int]($Cover.X - $d.L); $cy = [int]($Cover.Y - $d.T)
    $g3 = [Drawing.Graphics]::FromImage($bmp); $fill = [Drawing.SolidBrush]::new($bmp.GetPixel($cx - 2, $cy + 2))
    $g3.FillRectangle($fill, $cx, $cy, [int]$Cover.Width, [int]$Cover.Height); $fill.Dispose(); $g3.Dispose()
  }
  # Redaction: any Text element whose name matches one of the patterns is painted over with the colour just left of it.
  if ($Redact.Count -gt 0) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($d.H)
    $texts = $root.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' }
    $g2 = [Drawing.Graphics]::FromImage($bmp)
    foreach ($t in $texts) {
      $name = $t.Current.Name; $hit = $false
      foreach ($pat in $Redact) { if ($name -match $pat) { $hit = $true } }
      if (-not $hit) { continue }
      $r = $t.Current.BoundingRectangle
      $rx = [int]($r.X - $d.L) - 2; $ry = [int]($r.Y - $d.T) - 1; $rw = [int]$r.Width + 4; $rh = [int]$r.Height + 2
      if ($rw -le 4 -or $rw -gt 400 -or $rh -gt 40) { continue }
      $sx = [Math]::Max(0, $rx - 3); $sy = [Math]::Min($h - 1, [Math]::Max(0, $ry + [int]($rh / 2)))
      $brush = [Drawing.SolidBrush]::new($bmp.GetPixel($sx, $sy))
      $g2.FillRectangle($brush, $rx, $ry, $rw, $rh); $brush.Dispose()
      Write-Host "redacted a text ($rw x $rh)"
    }
    $g2.Dispose()
  }
  $rect = [Drawing.Rectangle]::new(0, 0, $w, $h)
  $data = $bmp.LockBits($rect, [Drawing.Imaging.ImageLockMode]::ReadOnly, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $bytes = New-Object byte[] ($data.Stride * $h); [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $bytes, 0, $bytes.Length); $bmp.UnlockBits($data)
  $stride = $data.Stride
  $box = [Cap]::BBox($bytes, $stride, $w, $h, $Tolerance)
  $minX = $box[0]; $minY = $box[1]; $maxX = $box[2]; $maxY = $box[3]
  if ($maxX -le $minX) { $bmp.Save($path, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); return }
  $x0 = [Math]::Max(0, $minX - $pad); $x1 = [Math]::Min($w - 1, $maxX + $pad)
  $y0 = 0; $y1 = [Math]::Min($h - 1, $maxY + $pad)   # the dock is attached to the top edge: no padding above
  $crop = $bmp.Clone([Drawing.Rectangle]::new($x0, $y0, $x1 - $x0 + 1, $y1 - $y0 + 1), $bmp.PixelFormat)
  $crop.Save($path, [Drawing.Imaging.ImageFormat]::Png); $crop.Dispose(); $bmp.Dispose()
}

function Move-Mouse([int]$x, [int]$y, [int]$steps = 18, [int]$delayMs = 12) {
  $p = [Windows.Forms.Cursor]::Position
  for ($i = 1; $i -le $steps; $i++) {
    $t = $i / $steps; $t = $t * $t * (3 - 2 * $t)   # smoothstep
    [void][Cap]::SetCursorPos([int]($p.X + ($x - $p.X) * $t), [int]($p.Y + ($y - $p.Y) * $t))
    Start-Sleep -Milliseconds $delayMs
  }
}

function Click-At([int]$x, [int]$y) {
  Move-Mouse $x $y
  Start-Sleep -Milliseconds 80
  [Cap]::Down(); Start-Sleep -Milliseconds 60; [Cap]::Up()
}
function RightClick-At([int]$x, [int]$y) {
  Move-Mouse $x $y
  Start-Sleep -Milliseconds 80
  [Cap]::RightDown(); Start-Sleep -Milliseconds 60; [Cap]::RightUp()
}

$script:LegacyTabNames = @{
  'Media Player' = 'Media'
  'System Performance' = 'Stats'
  'Weather Forecast' = 'Weather'
  'Focus / Pomodoro Timer' = 'Focus'
  'Islamic Prayer Times' = 'Prayer'
  'Today calendar' = 'Today'
  'Local AI Coding Plan Usage' = 'AI usage'
  'FX Rates' = 'FX rates'
}
function Resolve-TabName([string]$name) {
  if ($script:LegacyTabNames.ContainsKey($name)) { return $script:LegacyTabNames[$name] }
  return $name
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
function Read-Header {
  # Header buttons of the expanded dock in left-to-right order: visible tab buttons, optional More button, Pin, and Settings.
  $d = Get-MainDock
  if (-not $d) { throw 'MochiDock has no visible dock window.' }
  $root = [Windows.Automation.AutomationElement]::FromHandle($d.H)
  $btn = [Windows.Automation.Condition]::TrueCondition
  $headerBottom = $d.T + [Math]::Max(44, 35 * ($d.R - $d.L) / 680)
  $found = $root.FindAll([Windows.Automation.TreeScope]::Descendants, $btn) | Where-Object {
    $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and -not $_.Current.IsOffscreen -and
    $_.Current.BoundingRectangle.Top -lt $headerBottom -and $_.Current.BoundingRectangle.Width -gt 0 -and
    $_.Current.BoundingRectangle.Left -ge $d.L -and $_.Current.BoundingRectangle.Right -le $d.R }
  $sorted = @($found | Sort-Object { $_.Current.BoundingRectangle.X })
  $pinBtn = $sorted | Where-Object { $_.Current.Name -eq 'Pin dock' } | Select-Object -First 1
  $gearBtn = $sorted | Where-Object { $_.Current.Name -eq 'Dock Settings' } | Select-Object -First 1
  $moreBtn = $sorted | Where-Object { $_.Current.AutomationId -eq 'HeaderMoreButton' -or $_.Current.Name -eq 'More tabs' } | Select-Object -First 1
  $tabEls = @($sorted | Where-Object { $_ -ne $pinBtn -and $_ -ne $gearBtn -and $_ -ne $moreBtn })
  if (-not $pinBtn -or -not $gearBtn -or ($tabEls.Count -eq 0 -and -not $moreBtn)) { throw 'The expanded dock header is not visible.' }
  $tabs = @($tabEls | ForEach-Object { $_.Current.BoundingRectangle })
  $names = @($tabEls | ForEach-Object { $_.Current.Name })
  $tips = @($tabEls | ForEach-Object { $_.Current.HelpText })
  [pscustomobject]@{
    Tabs = $tabs
    Names = $names
    Tips = $tips
    More = $(if ($moreBtn) { $moreBtn.Current.BoundingRectangle } else { $null })
    Pin = $pinBtn.Current.BoundingRectangle
    Gear = $gearBtn.Current.BoundingRectangle
  }
}
# The buttons can be missing for a moment while the dock redraws, so one miss is not a failure.
function Get-Header([int]$attempts = 6) {
  for ($attempt = 1; ; $attempt++) {
    try { return Read-Header } catch { if ($attempt -ge $attempts) { throw } }
    Start-Sleep -Milliseconds 200
  }
}
function Click-Rect($r) { Click-At ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2)) }
function Click-Tab([int]$i) { Click-Rect ((Get-Header).Tabs[$i]) }
function Find-OverflowMenuItem([string]$target) {
  $proc = Get-Process MochiDock -ErrorAction Stop | Select-Object -First 1
  $pidCond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, [int]$proc.Id)
  $menuCond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::MenuItem)
  $windows = [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $pidCond)
  foreach ($win in $windows) {
    $items = $win.FindAll([Windows.Automation.TreeScope]::Descendants, $menuCond)
    $hit = $items | Where-Object { $_.Current.Name -eq $target } | Select-Object -First 1
    if ($hit) { return $hit }
  }
  return $null
}
# Clicks the tab whose AutomationProperties.Name (or legacy ToolTip) is $name, opening the More tabs menu if it overflowed.
function Click-TabNamed([string]$name) {
  $target = Resolve-TabName $name
  $h = Get-Header
  $i = [Array]::IndexOf($h.Names, $target)
  if ($i -lt 0 -and $h.Tips.Count -gt 0) { $i = [Array]::IndexOf($h.Tips, $name) }
  if ($i -ge 0) {
    Click-Rect $h.Tabs[$i]
    return
  }
  if ($h.More) {
    Click-Rect $h.More
    Start-Sleep -Milliseconds 350
    $item = Find-OverflowMenuItem $target
    if ($item) {
      $r = $item.Current.BoundingRectangle
      if (-not $r.IsEmpty -and $r.Width -gt 0) {
        Click-Rect $r
      } else {
        $item.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
      }
      return
    }
    [Windows.Forms.SendKeys]::SendWait('{ESC}')
  }
  throw "No '$target' tab in the header or More menu (visible tabs: $($h.Names -join ', ')). Switch it on in Settings > Tabs."
}
# Parks the pointer on the dock's top edge strip (above the header buttons, so no tooltip) while the card settles.
function Rest-Mouse {
  Raise-Dock
  $d = Get-MainDock
  $inset = [int][Math]::Max(7, 8 * ($d.R - $d.L) / 680)
  Move-Mouse ([int](($d.L + $d.R) / 2)) ($d.T + $inset) 10
  Start-Sleep -Milliseconds 1700
}
function Find-Controls([string]$type) {
  $d = Get-MainDock; $root = [Windows.Automation.AutomationElement]::FromHandle($d.H)
  $root.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq $type }
}
function Find-Control([string]$name, [string]$type = 'ControlType.CheckBox') {
  Find-Controls $type | Where-Object { $_.Current.Name -eq $name } | Select-Object -First 1
}
# Finds a control by its AutomationId (the x:Name in the XAML). Labels repeat in quick settings ("Matcha" and "Hojicha" are both a theme
# and a mascot), so the theme and mascot radios are always found by id.
function Find-ControlById([string]$id) {
  $d = Get-MainDock; $root = [Windows.Automation.AutomationElement]::FromHandle($d.H)
  $cond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
  $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $cond)
}

function Test-EmptyAgenda {
  $empty = Find-ControlById 'AgendaEmptyText'
  $empty -and -not $empty.Current.IsOffscreen -and -not $empty.Current.BoundingRectangle.IsEmpty
}
# Today must be open. Goes two months ahead to a day with nothing on it, so no real task or event is in the picture.
function Select-EmptyDay {
  function Press($button) { $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 500 }
  foreach ($i in 1, 2) {
    $next = Find-Control 'Next month' 'ControlType.Button'
    if (-not $next) { throw 'The Today calendar is not visible.' }
    Press $next
  }
  $target = [DateTime]::Today.AddMonths(2)
  for ($n = 9; $n -le 26; $n++) {
    # The exact name: a day with an entry has more words after the date.
    $day = Find-Control ([DateTime]::new($target.Year, $target.Month, $n).ToString('D', [Globalization.CultureInfo]::CurrentCulture)) 'ControlType.Button'
    if (-not $day) { continue }
    Press $day
    if (Test-EmptyAgenda) { return }
  }
  throw 'No empty day was found two months ahead.'
}
function Select-Today {
  $today = Find-Controls 'ControlType.Button' | Where-Object { $_.Current.HelpText -eq 'Jump back to current date' -and -not $_.Current.IsOffscreen } | Select-Object -First 1
  if ($today) { $today.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
}

# The quick-settings theme radios and mascot dropdown items (SettingsCardView.xaml). Theme keys match the file names (<card>-<theme>.png).
$script:ThemeRadios = [ordered]@{ default = 'ThemeClassicRadio'; hojicha = 'ThemeHojichaRadio'; 'kuro-night' = 'ThemeKuroNightRadio'; penguin = 'ThemePenguinRadio'; matcha = 'ThemeMatchaRadio' }
$script:MascotItems = [ordered]@{
  auto = "Auto (the theme's own)"
  mochi = 'Mochi'
  'matcha-mochi' = 'Matcha Mochi'
  'hojicha-mochi' = 'Hojicha Mochi'
  kuro = 'Kuro'
  shiro = 'Shiro'
  pengu = 'Pengu'
  usagi = 'Usagi'
  shiba = 'Shiba'
  kuma = 'Kuma'
}

# Opens the dock on its quick settings (the gear), so the appearance controls are available to UI Automation.
function Open-QuickSettings {
  for ($try = 0; $try -lt 3; $try++) {
    Raise-Dock; $d = Get-MainDock
    $inset = [int][Math]::Max(10, 17 * ($d.R - $d.L) / 680)
    Move-Mouse ([int](($d.L + $d.R) / 2)) ($d.T + $inset) 15; Start-Sleep -Milliseconds 1600
    if ($null -eq (Find-ControlById 'ThemeClassicRadio')) {
      try { Click-Rect (Get-Header).Gear; Start-Sleep -Milliseconds 1500 } catch { continue }
    }
    if ($null -ne (Find-ControlById 'ThemeClassicRadio')) { return }
  }
  throw 'Quick settings did not open (no theme radios found).'
}
# Which key of $map is selected now (quick settings must be open), or $null.
function Get-SelectedKey($map) {
  foreach ($key in $map.Keys) {
    $e = Find-ControlById $map[$key]
    if ($e -and $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) { return $key }
  }
  return $null
}
function Select-Radio($map, [string]$key, [int]$settleMs = 2200) {
  if (-not $map.Contains($key)) { throw "Unknown choice '$key' (one of: $($map.Keys -join ', '))." }
  $e = Find-ControlById $map[$key]
  if ($null -eq $e) {
    Open-QuickSettings
    $e = Find-ControlById $map[$key]
  }
  if ($null -eq $e) { throw "Radio $($map[$key]) is unavailable in quick settings." }
  # Selecting the radio works when the scroll viewer clips it. Clicking its bounds can hit another control.
  $selection = $e.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
  if ($selection.Current.IsSelected) { return }
  $selection.Select()
  Start-Sleep -Milliseconds $settleMs   # the theme repaints and the mascot spins (about 1 s) before the next step
  if ((Get-SelectedKey $map) -ne $key) { throw "Could not select appearance option '$key'." }
}
function Set-Theme([string]$key, [int]$settleMs = 2200) { Select-Radio $script:ThemeRadios $key $settleMs }
function Get-SelectedMascot {
  $combo = Find-ControlById 'MascotCombo'
  if ($null -eq $combo) { return $null }
  $sel = $combo.GetCurrentPattern([Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
  if (-not $sel -or $sel.Count -eq 0) { return $null }
  $name = $sel[0].Current.Name
  foreach ($key in $script:MascotItems.Keys) {
    if ($script:MascotItems[$key] -eq $name) { return $key }
  }
  return $null
}
function Set-Mascot([string]$key, [int]$settleMs = 2200) {
  if (-not $script:MascotItems.Contains($key)) { throw "Unknown mascot '$key' (one of: $($script:MascotItems.Keys -join ', '))." }
  $combo = Find-ControlById 'MascotCombo'
  if ($null -eq $combo) {
    Open-QuickSettings
    $combo = Find-ControlById 'MascotCombo'
  }
  if ($null -eq $combo) { throw 'MascotCombo is unavailable in quick settings.' }
  if ((Get-SelectedMascot) -eq $key) { return }
  $label = $script:MascotItems[$key]
  $expand = $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
  $expand.Expand()
  Start-Sleep -Milliseconds 150
  $itemCond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
  $item = $combo.FindAll([Windows.Automation.TreeScope]::Descendants, $itemCond) | Where-Object { $_.Current.Name -eq $label } | Select-Object -First 1
  if (-not $item) {
    $proc = Get-Process MochiDock -ErrorAction Stop | Select-Object -First 1
    $pidCond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, [int]$proc.Id)
    foreach ($win in [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $pidCond)) {
      $item = $win.FindAll([Windows.Automation.TreeScope]::Descendants, $itemCond) | Where-Object { $_.Current.Name -eq $label } | Select-Object -First 1
      if ($item) { break }
    }
  }
  if (-not $item) {
    try { $expand.Collapse() } catch {}
    throw "Mascot item '$label' is unavailable in MascotCombo."
  }
  $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
  try {
    if ($expand.Current.ExpandCollapseState -eq [Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Collapse() }
  } catch {}
  Start-Sleep -Milliseconds $settleMs
  if ((Get-SelectedMascot) -ne $key) { throw "Could not select mascot '$key'." }
}
function Select-StatsChip([string]$label, [switch]$NoSettle) {
  $labels = @($label)
  if ($label -eq 'Power') { $labels += 'Battery' }
  $d = Get-MainDock; $belowTabs = $d.T + 42 * ($d.R - $d.L) / 680   # "Games" is also a tab
  $chip = Find-Controls 'ControlType.Text' | Where-Object {
    $_.Current.BoundingRectangle.Top -gt $belowTabs -and $_.Current.Name -in $labels -and -not $_.Current.IsOffscreen -and
    -not $_.Current.BoundingRectangle.IsEmpty
  } | Select-Object -First 1
  if (-not $chip) { throw "The Stats '$label' chip is unavailable." }
  Click-Rect $chip.Current.BoundingRectangle
  if (-not $NoSettle) { Rest-Mouse }
}
# The theme and mascot now chosen, to put back after a capture that changed them.
function Get-Look { Open-QuickSettings; [pscustomobject]@{ Theme = Get-SelectedKey $script:ThemeRadios; Mascot = Get-SelectedMascot } }
function Restore-Look($look) {
  if ($null -eq $look) { return }
  Open-QuickSettings
  if ($look.Theme) { Set-Theme $look.Theme }
  if ($look.Mascot) { Set-Mascot $look.Mascot }
}
