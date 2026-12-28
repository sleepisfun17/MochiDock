$ErrorActionPreference='Stop'
# Renders the capsule from MainWindow.xaml with the running AI agents inside it (AgentsCapsuleReadout, placed by MochiDock.Core.CapsuleAgentsSlot
# as MainWindow.AgentsBubble.cs does) and checks that the logos never touch the clock, the badge or the rim, and that the clock is never
# clipped, also while the capsule still grows. Never starts MochiDock. Output: MochiDock/obj/agents-capsule (one PNG per theme).
$setup=(Get-Content (Join-Path $PSScriptRoot 'verify-prayer-capsule.ps1') -Raw).Split('$checks=0')[0]
$setup=$setup.Replace('$PSScriptRoot',('{0}{1}{0}' -f [char]39,$PSScriptRoot))
Invoke-Expression $setup
$output=Join-Path $repo 'MochiDock/obj/agents-capsule';$null=New-Item -ItemType Directory -Force $output
$core=[Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $assembly.Location) 'MochiDock.Core.dll'))
$arranger=$assembly.GetType('MochiDock.Controls.CapsuleClockWeatherArranger');$slotType=$core.GetType('MochiDock.Core.CapsuleAgentsSlot');$widths=$core.GetType('MochiDock.Core.CapsuleWidths')
$sessionType=$core.GetType('MochiDock.Core.AiAgentSession');$stateType=$core.GetType('MochiDock.Core.AiAgentState');$readoutType=$assembly.GetType('MochiDock.Controls.AgentsCapsuleReadout')
$centered=[Enum]::Parse($core.GetType('MochiDock.Core.CapsuleClockAlignment'),'EqualEdges')
function Get-Bounds($element,$root){$p=$element.TransformToAncestor($root).Transform([Windows.Point]::new(0,0));[Windows.Rect]::new($p.X,$p.Y,$element.ActualWidth,$element.ActualHeight)}
function New-Session($provider,$name,$state){[Activator]::CreateInstance($sessionType,@($provider,$provider,$name,'','',[Enum]::Parse($stateType,$state),[DateTimeOffset]::UtcNow))}
$one=@(,@('claude','Claude Code','Working'));$three=@(@('claude','Claude Code','Working'),@('codex','Codex','Working'),@('cursor','Cursor','Working'));$ask=@(@('claude','Claude Code','WaitingForInput'),@('codex','Codex','Working'))
$sizes=@{}
$checked=0
foreach($theme in @('Default','Matcha')){
 $assembly.GetType('MochiDock.Services.ThemeService').GetMethod('ApplyTheme').Invoke($null,@([Windows.Window]::new(),$theme))
 $pictures=[Collections.Generic.List[object]]::new()
 foreach($kind in @('Weather','WeatherNoMochi','Prayer','Clock','ClockNoMochi','Focus','Music')){foreach($who in @(@('one',$one),@('three',$three),@('asks',$ask),@('thinks',$one),@('runs',$one),@('works',$three))){foreach($part in @(1,0.5,0)){
  $case="$theme $kind $($who[0]) at $part"
  $vm=New-Model ($kind -like 'Weather*') 'Maghrib'
  $settings=$vmType.GetField('_settings',$flags).GetValue($vm);$settings.EnablePrayerPreNotification=$false;$settings.ShowPrayerInCapsule=($kind -eq 'Prayer');$settings.ShowMascot=($kind -notlike '*NoMochi')
  $says=$who[0] -in 'thinks','runs','works';$settings.ShowAgentStatusInCapsule=$says
  if($kind -ne 'Focus'){Set-Field $vm '_pomodoroService' $null}
  if($kind -eq 'Music'){$media=$vmType.GetField('_currentMedia',$flags).GetValue($vm);$media.Title='A song title';$media.Artist='Artist';$media.IsPlaying=$true}
  $list=[Array]::CreateInstance($sessionType,$who[1].Count);for($i=0;$i -lt $who[1].Count;$i++){$s=$who[1][$i];$list.SetValue((New-Session $s[0] $s[1] $s[2]),$i)
   $sessionType.GetProperty('Step').SetValue($list.GetValue($i),[Enum]::Parse($core.GetType('MochiDock.Core.AiAgentStep'),$(if($who[0] -eq 'runs'){'Running'}else{'Thinking'})))}
  $vmType.GetMethod('ShowAgentSessions',$flags).Invoke($vm,[object[]](,$list))
  if(!$vm.IsAgentsBubbleVisible){throw "$case`: the agents are not shown"}
  $grid=[Windows.Markup.XamlReader]::Parse($normal,$context);$grid.DataContext=$vm
  $readout=[Activator]::CreateInstance($readoutType);$words=[Activator]::CreateInstance($readoutType);$words.HorizontalAlignment='Right';$words.Visibility='Collapsed'
  $stage=[Windows.Controls.Grid]::new();$null=$stage.Children.Add($grid);$null=$stage.Children.Add($words);$null=$stage.Children.Add($readout)
  $surface=[Activator]::CreateInstance($assembly.GetType('MochiDock.Controls.IslandChrome'));$surface.Height=36;$surface.Child=$stage;$surface.CornerRadius=[Windows.CornerRadius]::new(18);$surface.BorderThickness=[Windows.Thickness]::new(1.2)
  $surface.SetResourceReference([Windows.Documents.TextElement]::FontFamilyProperty,'IslandUiFont');[Windows.Controls.TextBlock]::SetFontSize($surface,12)
  $asks=$who[0] -eq 'asks'
  $surface.Background=$app.Resources['IslandGroundBrush'];$surface.BorderBrush=$app.Resources[$(if($asks){'IslandWarningBrush'}else{'IslandBorderBrush'})];$surface.UseLayoutRounding=$true
  $parameters=[Windows.Interop.HwndSourceParameters]::new('Isolated agents capsule');$parameters.WindowStyle=-2147483648;$parameters.PositionX=-32000;$parameters.PositionY=-32000;$parameters.Width=1;$parameters.Height=1
  $native=[Windows.Interop.HwndSource]::new($parameters);$native.RootVisual=$surface
  try{
   [Windows.Media.VisualTreeHelper]::SetRootDpi($surface,[Windows.DpiScale]::new(1.5,1.5))
   $surface.Width=400;$surface.Measure([Windows.Size]::new(400,36));$surface.Arrange([Windows.Rect]::new(0,0,400,36));$surface.UpdateLayout()
   [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Windows.Threading.DispatcherPriority]::Loaded,[Action]{})
   $marquee=$grid.FindName('CapsuleMarquee');$mascot=$grid.FindName('PillMascotHost');$badge=$null
   if($vm.IsWeatherInMainPill){$badge=$grid.FindName('PillWeatherBadge')}elseif($vm.IsPrayerBesideClock){$badge=$grid.FindName('PillPrayerBadge')}
   if($asks -and $badge){throw "$case`: a badge is beside `"needs you`""}
   if($says -and $kind -like 'Weather*' -and $badge){throw "$case`: the weather is beside the status"}
   if(!$asks -and ($kind -eq 'Prayer' -or ($kind -like 'Weather*' -and !$says)) -and !$badge){throw "$case`: the badge is missing"}
   $text=[string]$vm.CompactCapsuleText;$textWidth=$arranger.GetMethod('MeasureTextWidth').Invoke($null,@($marquee,$text))
   $hasWords=$vm.AgentCapsuleWords.Length -gt 0 -and $vm.IsRestingClockPill
   if($says -and $kind -match 'Weather|Clock' -and (!$hasWords -or $vm.AgentCapsuleWords -ne @{thinks='Thinking';runs='Running';works='3 working'}[$who[0]])){throw "$case`: the status is missing"}
   $content=$readout.ShowLogos($vm.AgentsBubbleState,$hasWords)
   $mochi=if($settings.ShowMascot){22}else{0};$layout=$null
   if($badge){
    $plain=$arranger.GetMethod('Measure').Invoke($null,@($marquee,$text,$mascot,$badge,2.4,$centered,$settings.ShowMascot))
    $base=$plain.PillWidth;$from=@($plain.LeftColumn,$plain.RightColumn);$rightWidth=$slotType.GetMethod('RightWidth').Invoke($null,@($plain))
   }elseif($kind -eq 'Music'){$base=340}elseif($kind -eq 'Focus'){$base=260}
   elseif($settings.ShowMascot){$base=$widths.GetMethod('ForClock').Invoke($null,@([double]$textWidth,[double]14));$from=@(48,48)}
   else{$base=[Math]::Max(78,[Math]::Ceiling($textWidth+40));$from=@(14,14);foreach($n in 0,2){$grid.ColumnDefinitions[$n].Width=[Windows.GridLength]::new(14)}}
   if($hasWords){$rightWidth=$words.ShowWords($vm.AgentsBubbleState,$vm.AgentCapsuleWords);$words.Visibility='Visible';$words.Margin=[Windows.Thickness]::new(0,0,6,0)}
   if($badge -or $hasWords){
    $layout=$slotType.GetMethod('BesideMochi').Invoke($null,@([double]$textWidth,[double]$mochi,[double]$content,[double]$rightWidth,$centered,[double]2.4))
    $arranger.GetMethod('Apply').Invoke($null,@($layout,$grid.ColumnDefinitions[0],$grid.ColumnDefinitions[2],$mascot,$grid.FindName('PillRightAnchors'),$grid.FindName('PillWeatherBadge'),$grid.FindName('PillTickerContent')))
    $extra=[Math]::Max(0,$layout.PillWidth-$base)
    $readout.HorizontalAlignment='Left';$readout.Margin=[Windows.Thickness]::new($(if($mochi){12+22+8-6}else{6}),0,0,0)
   }else{
    $free=if(!$vm.IsRestingClockPill){12}elseif($settings.ShowMascot){48}else{14}
    $slot=$slotType.GetMethod('AtRim').Invoke($null,@([double]$content,[double]$free));$extra=$slot.Extra
    $readout.HorizontalAlignment='Right';$readout.Margin=[Windows.Thickness]::new(0,0,[Math]::Max(0,$slot.RightMargin-6),0)
   }
   $width=$base+$extra*$part
   $reserve=$slotType.GetMethod('Reserve').Invoke($null,@([double]$extra,[double]$width,[double]$base))
   if($layout){$p=if($extra -gt 0){$reserve/$extra}else{1}
    $grid.ColumnDefinitions[0].Width=[Windows.GridLength]::new($from[0]+($layout.LeftColumn-$from[0])*$p);$grid.ColumnDefinitions[2].Width=[Windows.GridLength]::new($from[1]+($layout.RightColumn-$from[1])*$p)
   }else{$grid.Margin=[Windows.Thickness]::new(0,0,$reserve,0)}
   $surface.Width=$width;$surface.Measure([Windows.Size]::new($width,36));$surface.Arrange([Windows.Rect]::new(0,0,$width,36));$surface.UpdateLayout()
   $marquee.Text=$text;$marquee.UpdateMarquee($true);$surface.UpdateLayout()
   $column=Get-Bounds $marquee $surface
   if($kind -ne 'Music' -and $column.Width -lt $textWidth-0.7){throw "$case`: the text has $($column.Width) of $textWidth"}
   if($part -eq 1){
    $logos=Get-Bounds $readout $surface;$left=$logos.Left+6;$right=$logos.Right-6
    $slack=($column.Width-$textWidth)/2;if($kind -eq 'Music'){$slack=0};$clockLeft=$column.Left+$slack;$clockRight=$column.Right-$slack
    if($layout){
     if($clockLeft -lt $right+6){throw "$case`: the logos end at $right, the clock starts at $clockLeft"}
     if($mochi){$m=Get-Bounds $mascot $surface;if($left -lt $m.Right+5){throw "$case`: the logos touch Mochi"}
      if([Math]::Abs(($clockLeft+$clockRight-$width)/2) -gt 1){throw "$case`: the clock is not centered"}}
     $r=Get-Bounds $(if($badge){$badge}else{$words}) $surface;$rightLeft=$r.Left+$(if($badge){0}else{6});$rightRight=$r.Right-$(if($badge){0}else{6})
     if($rightLeft -lt $clockRight+6){throw "$case`: the right item touches the clock"}
     if($width-1.2-$rightRight -lt 8){throw "$case`: the right item ends $($width-1.2-$rightRight) from the rim"}
    }else{
     if($left -lt $clockRight+6){throw "$case`: the logos start at $left, the text ends at $clockRight"}
     if($width-1.2-$right -lt 8){throw "$case`: the logos end $($width-1.2-$right) from the rim"}
    }
    if($kind -eq 'Music'){$a=Get-Bounds $grid.FindName('PillRightAnchors') $surface;if($left -lt $a.Right+4){throw "$case`: the logos touch the waveform"}}
    if($who[0] -eq 'thinks'){$sizes[$kind]=$width}elseif($who[0] -eq 'runs' -and $sizes[$kind] -ne $width){throw "$case`: another word changes the capsule from $($sizes[$kind]) to $width"}
    Write-Output ('{0,-7} {1,-15} {2,-6} capsule {3,6:N1} -> {4,6:N1}' -f $theme,$kind,$who[0],$base,$width)
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new([int][Math]::Ceiling($width*1.5),54,144,144,[Windows.Media.PixelFormats]::Pbgra32);$bitmap.Render($surface);$pictures.Add($bitmap)
   }
   $checked++
  }finally{$native.Dispose()}
 }}}
 # One sheet: a row per capsule state, a column per agents state.
 $visual=[Windows.Media.DrawingVisual]::new();$dc=$visual.RenderOpen();$rows=$pictures.Count/6
 $dc.DrawRectangle([Windows.Media.Brushes]::SlateGray,$null,[Windows.Rect]::new(0,0,2476,$rows*48+12))
 for($i=0;$i -lt $pictures.Count;$i++){$p=$pictures[$i];$dc.DrawImage($p,[Windows.Rect]::new(12+($i%6)*410,12+[Math]::Floor($i/6)*48,$p.Width,36))}
 $dc.Close()
 $sheet=[Windows.Media.Imaging.RenderTargetBitmap]::new(3714,[int](($rows*48+12)*1.5),144,144,[Windows.Media.PixelFormats]::Pbgra32);$sheet.Render($visual)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new();$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($sheet));$stream=[IO.File]::Create((Join-Path $output "$theme.png"));try{$encoder.Save($stream)}finally{$stream.Dispose()}
}
Write-Output "Verified $checked capsules with agents inside: nothing touches and the clock keeps its width while the capsule grows. Pictures: $output"
$app.Shutdown()
