# The clips that act on their own: they type, click and press shortcuts in the running dock, check that the right thing is on screen,
# and undo what they added. Dot-sourced by capture-promo.ps1, which owns Open-Card, Start-Clip, Start-RegionClip, Finish-Clip and Away.
# Text goes into a box through UI Automation, never through the keyboard, so nothing can land in another program.
$script:Toast = @{ App = 'Windows PowerShell'; Aumid = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
                   Title = 'Lunch on Friday?'; Text = 'The new place near the station has a table at 12:30.' }
$script:ClipboardSamples = @('Meeting notes: https://example.com/notes', '481 Garden Street, Springfield', 'Thanks, see you on Friday!',
  '#A6D189', 'npm run build', 'Order 20418', 'Milk, eggs, bread', 'hello@example.com', 'The quick brown fox jumps over the lazy dog',
  'Parking level B2, row 14', 'https://example.org/recipes/pancakes', 'Call the library about the book')

function Get-DemoWindow([string]$title, [int]$waitMs = 4000) {
  for ($waited = 0; ; $waited += 200) {
    $window = Get-DockWindows | Where-Object { $_.Title -eq $title } | Select-Object -First 1
    if ($window -or $waited -ge $waitMs) { return $window }
    Start-Sleep -Milliseconds 200
  }
}
function Find-InWindow($window, [scriptblock]$filter) {
  $root = [Windows.Automation.AutomationElement]::FromHandle($window.H)
  $root.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | Where-Object $filter
}
function Find-Tip([string]$tip) {
  Find-Controls 'ControlType.Button' | Where-Object { ($_.Current.HelpText -eq $tip -or $_.Current.Name -eq $tip) -and -not $_.Current.IsOffscreen } | Select-Object -First 1
}
function Assert-Found($element, [string]$what) {
  if (-not $element) { throw "$what was not found." }
  $element
}
function Type-Into($box, [string]$text, [int]$delayMs = 75) {
  $value = $box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
  for ($i = 1; $i -le $text.Length; $i++) { $value.SetValue($text.Substring(0, $i)); Start-Sleep -Milliseconds $delayMs }
}
function Clear-Box($box) { $box.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('') }
function Test-DockText([string]$text) {
  if ((Get-CapsuleText) -like "*$text*") { return $true }
  [bool](Find-Controls 'ControlType.Text' | Where-Object { $_.Current.Name -like "*$text*" -and -not $_.Current.IsOffscreen } | Select-Object -First 1)
}

# "Ctrl+Alt+T" as SendKeys writes it. The Windows key cannot be sent this way.
function ConvertTo-SendKeys([string]$hotkey) {
  $keys = ''
  foreach ($part in $hotkey -split '\+' | ForEach-Object { $_.Trim() }) {
    $keys += switch -Regex ($part) {
      '^(Ctrl|Control)$' { '^'; break }
      '^Alt$' { '%'; break }
      '^Shift$' { '+'; break }
      '^F\d{1,2}$' { "{$part}"; break }
      '^[A-Za-z0-9]$' { $part.ToLowerInvariant(); break }
      default { throw "The shortcut '$hotkey' cannot be sent by the script. Use Ctrl, Alt or Shift with a letter or digit for the recording." }
    }
  }
  $keys
}
function Send-Shortcut([string]$hotkey) { [Windows.Forms.SendKeys]::SendWait((ConvertTo-SendKeys $hotkey)) }

function Get-Region([double]$left, [double]$top, [double]$right, [double]$bottom) {
  $l = [Math]::Max($screen.Left, [int]$left); $t = [Math]::Max($screen.Top, [int]$top)
  $r = [Math]::Min($screen.Right, [int]$right); $b = [Math]::Min($screen.Bottom, [int]$bottom)
  [Drawing.Rectangle]::new($l, $t, $r - $l, $b - $t)
}
function Start-DemoRegion([string]$name, [int]$seconds, [Drawing.Rectangle]$region, [string]$filter = '') {
  $take = Start-RegionClip $name $seconds $region 1 $filter
  Start-Sleep -Milliseconds 900
  if ($take.Process.HasExited -and $take.Process.ExitCode -ne 0) { throw "FFmpeg could not start '$name'." }
  $take
}

# What is missing for a clip, in words for the user; nothing when it can be recorded.
function Get-DemoProblem([string]$name, $settings) {
  switch ($name) {
    'promo-notifications' {
      $watched = $settings.WatchAllApps -or @($settings.WatchedApps | Where-Object { $_.Name -eq $script:Toast.App -or $_.Aumid -eq $script:Toast.Aumid }).Count
      if (-not $watched) { "Settings > Discord & Other Apps: add '$($script:Toast.App)' by name (or watch all apps) for this take" }
      if ($settings.MuteApps) { 'Unmute the Apps card in Settings for this take' }
      if ($settings.SnoozeUntilTicks -gt [DateTime]::Now.Ticks) { 'Clear Snooze in Quick Settings' }
    }
    'promo-command-box' { if (-not $settings.EnableQuickAddTaskHotkey) { 'Settings > Shortcuts: turn on the command box shortcut' } else { try { [void](ConvertTo-SendKeys $settings.QuickAddTaskHotkey) } catch { $_.Exception.Message } } }
    'promo-paste-box' {
      if (-not $settings.ShowClipboardTab) { 'Settings > Tabs: turn on Clipboard' }
      if (-not $settings.EnableClipboardPickerHotkey) { 'Settings > Shortcuts: turn on paste from history' } else { try { [void](ConvertTo-SendKeys $settings.ClipboardPickerHotkey) } catch { $_.Exception.Message } }
    }
    'promo-privacy-screen' {
      if (-not $settings.EnablePrivacyScreenHotkey) { 'Settings > Shortcuts: turn on the privacy screen shortcut' } else { try { [void](ConvertTo-SendKeys $settings.PrivacyScreenHotkey) } catch { $_.Exception.Message } }
      if ($settings.PrivacyScreenPinHash) { 'Settings > Privacy: clear the PIN for this take (the script cannot unlock it), then set it again' }
      if ($settings.PrivacyScreenPureBlack) { 'Settings > Privacy > Privacy screen look: choose Clock & sleeping Mochi' }
      if ($settings.PrivacyScreenNotificationDetail -ne 'CountsOnly') { 'Settings > Privacy > Privacy screen look: set notifications to Icons & counts only' }
    }
    'promo-controls' { if (-not $settings.ShowQuickControlsTab) { 'Settings > Tabs: turn on Controls' } }
    'promo-today-task' { if (-not $settings.ShowTodayTab) { 'Settings > Tabs: turn on Today' } }
  }
}

function Send-SampleToast {
  # MochiDock reads only the ToastGeneric layout. Windows PowerShell 5.1 still has the notification types; it is also the app the notice comes from.
  $code = @"
[void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]
[void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]
`$xml = [Windows.Data.Xml.Dom.XmlDocument]::new()
`$xml.LoadXml('<toast><visual><binding template="ToastGeneric"><text>$($script:Toast.Title)</text><text>$($script:Toast.Text)</text></binding></visual></toast>')
`$toast = [Windows.UI.Notifications.ToastNotification]::new(`$xml)
`$toast.ExpirationTime = [DateTimeOffset]::Now.AddMinutes(2)
[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('$($script:Toast.Aumid)').Show(`$toast)
"@
  $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))
  Start-Process "$env:SystemRoot/System32/WindowsPowerShell/v1.0/powershell.exe" -WindowStyle Hidden -ArgumentList '-NoProfile', '-EncodedCommand', $encoded
}

function Record-Notifications {
  # Windows' own pop-up sits in the bottom right corner, outside the picture.
  Away; Start-Sleep -Seconds 2
  $take = Start-Clip 'promo-notifications' 15
  Send-SampleToast
  $seen = $false
  for ($i = 0; $i -lt 30 -and -not $seen; $i++) { Start-Sleep -Milliseconds 200; $seen = Test-DockText 'Lunch on Friday' }
  if (-not $seen) { throw 'The sample notice did not reach the dock. Check that Windows shows notifications from Windows PowerShell.' }
  Add-ClipEvent 'notice' 'shown'
  Start-Sleep -Milliseconds 1500
  Move-Mouse $center $hoverY 24 13
  Start-Sleep -Milliseconds 2200
  Wait-ExpandedHeader
  if (-not (Test-DockText $script:Toast.Text.Substring(0, 20))) { throw 'The dock opened on another card instead of the sample notice.' }
  $dismiss = @(Find-Controls 'ControlType.Button' | Where-Object { $_.Current.Name -eq 'Dismiss notification' -and -not $_.Current.IsOffscreen })
  if ($dismiss.Count -ne 1) { throw 'The Apps card holds other messages. Dismiss them first, so they are not recorded.' }
  Click-Rect $dismiss[0].Current.BoundingRectangle
  Add-ClipEvent 'notice' 'dismissed'
  Start-Sleep -Milliseconds 900
  Away
  Finish-Clip $take
}

function Record-TodayTask {
  Open-Card 'Today'
  try {
    Select-EmptyDay
    $box = Assert-Found (Find-ControlById 'TaskInputBox') 'The task box'
    Clear-Box $box
    Rest-Mouse
    $take = Start-Clip 'promo-today-task' 10
    Type-Into $box 'Dentist 10:00' 95
    if (-not (Find-ControlById 'TaskPreviewText')) { throw 'The line under the task box did not appear.' }
    Start-Sleep -Milliseconds 1100
    Click-Rect (Assert-Found (Find-ControlById 'TaskSubmitButton') 'The Add button').Current.BoundingRectangle
    Add-ClipEvent 'task' 'added'
    Move-Mouse $center ($y + 3) 12
    Start-Sleep -Milliseconds 700
    if (-not (Test-DockText 'Dentist')) { throw 'The sample task did not appear in the list.' }
    Finish-Clip $take
  } finally {
    $box = Find-ControlById 'TaskInputBox'
    if ($box) { Clear-Box $box }
    $actions = @(Find-Controls 'ControlType.Button' | Where-Object { $_.Current.Name -eq 'Task actions' -and -not $_.Current.IsOffscreen })
    if ($actions.Count -eq 1 -and (Test-DockText 'Dentist')) {
      Invoke-DockButton $actions[0]
      Start-Sleep -Milliseconds 500
      $delete = Find-OverflowMenuItem 'Delete task'
      if ($delete) { $delete.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 500 }
    }
    if (Test-DockText 'Dentist 10') { Write-Warning "Delete the sample task 'Dentist' in Today." }
    Select-Today
  }
}

function Record-FocusTimer {
  Open-Card 'Focus'
  function Get-Clock { (Find-Controls 'ControlType.Text' | Where-Object { $_.Current.Name -match '^\d{1,3}:\d{2}$' -and -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name }) -join '|' }
  $clock = Get-Clock; Start-Sleep -Milliseconds 1300
  if ($clock -ne (Get-Clock)) { throw 'A focus timer is already running. Stop it first.' }
  if (Find-Control 'Remove this timer' 'ControlType.Button') { throw 'A quick timer is running. Remove it first.' }
  $play = Assert-Found (Find-Tip 'Start or pause') 'The Start button'
  $box = Assert-Found (Find-ControlById 'TimerBox') 'The quick timer box'
  $started = $false
  try {
    $take = Start-Clip 'promo-pomodoro' 11
    Click-Rect $play.Current.BoundingRectangle
    $started = $true
    Add-ClipEvent 'focus' 'start'
    Move-Mouse $center ($y + 3) 12
    Start-Sleep -Milliseconds 1200
    Type-Into $box 'tea 1 min' 95
    Start-Sleep -Milliseconds 500
    Click-Rect (Assert-Found (Find-ControlById 'StartTimerButton') 'The Start timer button').Current.BoundingRectangle
    Add-ClipEvent 'focus' 'timer'
    Move-Mouse $center ($y + 3) 12
    Start-Sleep -Milliseconds 600
    if (-not (Find-Control 'Remove this timer' 'ControlType.Button')) { throw 'The tea timer did not start.' }
    Finish-Clip $take
  } finally {
    Clear-Box $box
    $remove = Find-Control 'Remove this timer' 'ControlType.Button'
    if ($remove) { Invoke-DockButton $remove }
    if ($started) { $reset = Find-Control 'Reset timer' 'ControlType.Button'; if ($reset) { Invoke-DockButton $reset } }
  }
}

function Record-Controls {
  Open-Card 'Controls'
  Start-Sleep -Seconds 3   # every monitor is asked for its brightness first
  $levels = @(Find-Controls 'ControlType.Slider' | Where-Object { $_.Current.Name -ne 'Output volume' } | ForEach-Object {
    $range = $_.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern)
    [pscustomobject]@{ Name = $_.Current.Name; Value = $range.Current.Value }
  })
  $presets = @(Find-Controls 'ControlType.Button' | Where-Object { $_.Current.Name -like '* brightness preset*' -and $_.Current.Name -notlike 'Add *' -and -not $_.Current.IsOffscreen })
  if (-not $levels.Count -or $presets.Count -lt 2) { throw 'Controls shows no monitor slider or fewer than two presets.' }
  try {
    $take = Start-Clip 'promo-controls' 10
    foreach ($i in 1, 0) {
      $label = ($presets[$i].Current.Name -split ' brightness preset')[0]
      $button = Find-Controls 'ControlType.Button' | Where-Object { $_.Current.Name -like "$label brightness preset*" } | Select-Object -First 1
      Click-Rect (Assert-Found $button "The $label preset").Current.BoundingRectangle
      Add-ClipEvent 'preset' $label
      Start-Sleep -Milliseconds 2600
    }
    Finish-Clip $take
  } finally {
    foreach ($level in $levels) {
      # A slider that moves by itself can make one reading fail, so it is tried again: the brightness must go back.
      $done = $false
      for ($try = 0; $try -lt 6 -and -not $done; $try++) {
        try {
          $slider = Find-Control $level.Name 'ControlType.Slider'
          if ($slider) { $slider.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue($level.Value); $done = $true }
        } catch { }
        if (-not $done) { Start-Sleep -Milliseconds 500 }
      }
      if (-not $done) { Write-Warning "Set '$($level.Name)' back to $($level.Value)." }
    }
    Start-Sleep -Seconds 1
  }
}

# Opens a box by its shortcut; the same shortcut closes it, so no other key is ever needed.
function Open-Box([string]$hotkey, [string]$title) {
  Send-Shortcut $hotkey
  Assert-Found (Get-DemoWindow $title) "The '$title' window"
}
function Close-Box([string]$hotkey, [string]$title) {
  if (Get-DemoWindow $title 0) { Send-Shortcut $hotkey; Start-Sleep -Milliseconds 500 }
}

function Record-CommandBox {
  $hotkey = $saved.QuickAddTaskHotkey; $title = 'Command box'
  Away; Start-Sleep -Seconds 2
  try {
    $box = Open-Box $hotkey $title
    $unit = ($box.R - $box.L) / 588.0
    $region = Get-Region ($box.L - 30 * $unit) ($box.T - 30 * $unit) ($box.R + 30 * $unit) ($box.T + 300 * $unit)
    Close-Box $hotkey $title
    $take = Start-DemoRegion 'promo-command-box' 13 $region
    $box = Open-Box $hotkey $title
    $entry = Assert-Found (Find-InWindow $box { $_.Current.AutomationId -eq 'Input' } | Select-Object -First 1) 'The box to type in'
    Start-Sleep -Milliseconds 700
    foreach ($text in '5000 yen', '18% of 240', 'tea 4 min') {
      Clear-Box $entry
      Type-Into $entry $text 90
      Start-Sleep -Milliseconds 1500
      if (-not @(Find-InWindow $box { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' }).Count) { throw "The command box had no answer for '$text'." }
    }
    Finish-Clip $take
  } finally { Close-Box $hotkey $title }   # nothing was confirmed, so nothing was started
}

function Record-PasteBox {
  $hotkey = $saved.ClipboardPickerHotkey; $title = 'Paste from the clipboard history'
  $had = Get-Clipboard -Raw -ErrorAction SilentlyContinue
  Away
  try {
    $samples = @($script:ClipboardSamples); [Array]::Reverse($samples)
    # Nothing the user copied may be in the picture: every row on screen must be one of the samples. MochiDock can miss a copy while
    # another program holds the clipboard, so all of them are copied again, more slowly, before giving up.
    foreach ($pause in 700, 1100, 1600) {
      foreach ($text in $samples) { Set-Clipboard -Value $text; Start-Sleep -Milliseconds $pause }
      Start-Sleep -Seconds 1
      $box = Open-Box $hotkey $title
      Start-Sleep -Milliseconds 500
      $names = @(Find-InWindow $box { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' -and -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name })
      $own = @($names | Where-Object { $name = $_; -not ($samples | Where-Object { $name.Contains($_) }) })
      if (($own -match ', Pinned$').Count) { throw 'The paste box also shows your own pinned texts. Unpin them in the Clipboard tab for this take.' }
      if ($names.Count -ge 4 -and -not $own.Count) { break }
      Close-Box $hotkey $title
    }
    if ($own.Count -or $names.Count -lt 4) {
      # Says how many, never what they are.
      $seen = @($samples | Where-Object { $text = $_; $names | Where-Object { $_.Contains($text) } }).Count
      throw "The paste box shows $($names.Count) rows: $seen sample texts and $($own.Count) of your own. MochiDock did not keep all the sample texts."
    }
    $unit = ($box.R - $box.L) / 588.0
    $region = Get-Region ($box.L - 30 * $unit) ($box.T - 30 * $unit) ($box.R + 30 * $unit) ($box.B + 30 * $unit)
    Close-Box $hotkey $title
    $take = Start-DemoRegion 'promo-paste-box' 8 $region
    $box = Open-Box $hotkey $title
    Start-Sleep -Milliseconds 700
    $rows = @(Find-InWindow $box { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' -and -not $_.Current.IsOffscreen })
    foreach ($i in 0, 1, 2) {
      $r = $rows[$i].Current.BoundingRectangle
      Move-Mouse ([int]($r.X + $r.Width * 0.6)) ([int]($r.Y + $r.Height / 2)) 14
      Start-Sleep -Milliseconds 800
    }
    Finish-Clip $take
  } finally {
    Close-Box $hotkey $title
    if ($had) { Set-Clipboard -Value $had }
    Away
  }
}

function Record-PrivacyScreen {
  Away; Start-Sleep -Seconds 1
  $hotkey = $saved.PrivacyScreenHotkey
  function Test-Up {
    [bool](Get-DockWindows | Where-Object { $_.Title -ne 'MochiDock capture backdrop' -and $_.L -le $screen.Left -and $_.T -le $screen.Top -and $_.R -ge $screen.Right -and $_.B -ge $screen.Bottom } | Select-Object -First 1)
  }
  if (Test-Up) { throw 'The privacy screen is already up.' }
  try {
    $take = Start-DemoRegion 'promo-privacy-screen' 13 $screen 'scale=1600:-2'
    Send-Shortcut $hotkey
    Start-Sleep -Milliseconds 1500
    if (-not (Test-Up)) { throw 'The privacy screen did not open.' }
    Finish-Clip $take
  } finally {
    if (Test-Up) { Send-Shortcut $hotkey; Start-Sleep -Milliseconds 800 }
    if (Test-Up) { Write-Warning 'Press Esc to close the privacy screen.' }
    Raise-Dock
  }
}

function Open-SettingsWindow {
  Open-QuickSettings
  Invoke-DockButton (Find-Control 'Open all settings' 'ControlType.Button')
  Away
  $window = Assert-Found (Get-DemoWindow 'MochiDock Settings') 'The Settings window'
  [Cap]::RaiseTopmost($window.H)
  Start-Sleep -Milliseconds 700
  $window
}
function Close-SettingsWindow {
  $window = Get-DemoWindow 'MochiDock Settings' 0
  if ($window) { [Windows.Automation.AutomationElement]::FromHandle($window.H).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() }
}
function Get-SearchHit($window, [string]$query, [int]$delayMs) {
  $box = Assert-Found (Find-InWindow $window { $_.Current.AutomationId -eq 'SidebarSearchBox' } | Select-Object -First 1) 'The Settings search'
  Type-Into $box $query $delayMs
  Start-Sleep -Milliseconds 900
  $list = Find-InWindow $window { $_.Current.AutomationId -eq 'SearchResultsList' } | Select-Object -First 1
  $hit = if ($list) { $list.FindFirst([Windows.Automation.TreeScope]::Children, [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)) }
  Assert-Found $hit "A result for '$query'"
}

function Record-Settings {
  $window = Open-SettingsWindow
  try {
    $take = Start-DemoRegion 'promo-settings' 10 (Get-Region $window.L $window.T $window.R $window.B)
    Start-Sleep -Milliseconds 700
    $hit = Get-SearchHit $window 'ocr' 220
    Click-Rect $hit.Current.BoundingRectangle
    Add-ClipEvent 'settings' 'open result'
    Finish-Clip $take
  } finally { Close-SettingsWindow; Away }
}

# The question before the network totals are cleared. The script only ever presses its Cancel button.
function Record-Popup {
  $window = Open-SettingsWindow
  $title = 'Reset network usage totals?'
  $cancel = {
    $dialog = Get-DemoWindow $title 0
    if ($dialog) { (Find-InWindow $dialog { $_.Current.AutomationId -eq 'CancelButton' } | Select-Object -First 1).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700 }
  }
  try {
    $hit = Get-SearchHit $window 'network usage totals' 10
    $hit.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1500
    $button = Assert-Found (Find-InWindow $window { $_.Current.Name -eq 'Reset usage totals' -and -not $_.Current.IsOffscreen } | Select-Object -First 1) 'The Reset usage totals button'
    $press = $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
    $press.Invoke()
    $dialog = Assert-Found (Get-DemoWindow $title) 'The pop-up'
    $region = Get-Region ($dialog.L - 24) ($dialog.T - 24) ($dialog.R + 24) ($dialog.B + 24)
    & $cancel
    $take = Start-DemoRegion 'promo-popup' 7 $region
    $press.Invoke()
    $dialog = Assert-Found (Get-DemoWindow $title) 'The pop-up'
    [Cap]::RaiseTopmost($dialog.H)
    $rect = (Find-InWindow $dialog { $_.Current.AutomationId -eq 'CancelButton' } | Select-Object -First 1).Current.BoundingRectangle
    Start-Sleep -Milliseconds 1200
    Move-Mouse ([int]($rect.X + $rect.Width / 2)) ([int]($rect.Y + $rect.Height / 2)) 24 13
    Start-Sleep -Milliseconds 900
    & $cancel
    Finish-Clip $take
  } finally { & $cancel; Close-SettingsWindow; Away }
}

function Record-AudioSwitch {
  Open-Card 'Media'
  function Get-Output { Find-Controls 'ControlType.Button' | Where-Object { $_.Current.Name -like 'Audio output:*' -and -not $_.Current.IsOffscreen } | Select-Object -First 1 }
  $first = (Assert-Found (Get-Output) 'The audio output chip').Current.Name
  try {
    $take = Start-Clip 'promo-audio-switch' 9
    Start-Sleep -Milliseconds 800
    Click-Rect (Get-Output).Current.BoundingRectangle
    Start-Sleep -Milliseconds 2200
    if ((Get-Output).Current.Name -eq $first) { throw 'The output did not change. Set up two outputs in Settings > Media.' }
    Finish-Clip $take
  } finally {
    # The chip goes round the outputs, so keep clicking until the first one is back.
    for ($i = 0; $i -lt 8 -and (Get-Output).Current.Name -ne $first; $i++) { Click-Rect (Get-Output).Current.BoundingRectangle; Start-Sleep -Milliseconds 1500 }
    if ((Get-Output).Current.Name -ne $first) { Write-Warning "Set the output back by hand: $first" }
  }
}

function Record-Demo([string]$name) {
  $problems = @(Get-DemoProblem $name (Read-DockSettings) | Where-Object { $_ })
  if ($name -ne 'promo-notifications') { $problems = @($problems | Where-Object { $_ -notlike 'Clear Snooze*' }) }
  if ($problems.Count) { throw ($problems -join '; ') }
  switch ($name) {
    'promo-notifications' { Record-Notifications }
    'promo-today-task' { Record-TodayTask }
    'promo-pomodoro' { Record-FocusTimer }
    'promo-controls' { Record-Controls }
    'promo-command-box' { Record-CommandBox }
    'promo-paste-box' { Record-PasteBox }
    'promo-privacy-screen' { Record-PrivacyScreen }
    'promo-settings' { Record-Settings }
    'promo-popup' { Record-Popup }
    'promo-audio-switch' { Record-AudioSwitch }
  }
}
