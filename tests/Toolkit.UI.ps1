param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$TestProfile,
    [string]$Build='artifacts/WinTweaker-1.2.0-test',[switch]$Restart,[switch]$UnlockerOnly,[switch]$English)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
Add-Type -AssemblyName PresentationFramework
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/System.Management.dll"))
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/WinTweaker.dll"))
$dir=(New-Item -ItemType Directory -Force -Path artifacts/ui-smoke).FullName
function Pump([int]$ms){
 $frame=[Windows.Threading.DispatcherFrame]::new()
 $timer=[Windows.Threading.DispatcherTimer]::new()
 $timer.Interval=[timespan]::FromMilliseconds($ms)
 $timer.add_Tick({$timer.Stop();$frame.Continue=$false})
 $timer.Start()
 [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Shot($name,$element=$w.Content){
 if($English){$name="EN-$name"}
 $element.UpdateLayout()
 $b=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]$element.ActualWidth,[int]$element.ActualHeight,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $b.Render($element)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
 $f=[IO.File]::Create("$dir/$name.png")
 try{$encoder.Save($f)}finally{$f.Dispose()}
 Write-Output "PASS $name"
}
function Invoke-Private($obj,$method,$parameters){
 $obj.GetType().GetMethod($method,[Reflection.BindingFlags]"Instance,NonPublic").Invoke($obj,$parameters)
}
$settings=[WinTweaker.Services.SettingsService]
if(!$settings::GetSettingsFilePath().Contains("\TestProfiles\$TestProfile\")){throw "Profile isolation failed"}
$settings::Load()
if ($settings::Current.RunAsAdministrator){throw "Use a fresh profile"}
if($English){
 if($Restart -and $settings::Current.Language -ne 'en'){throw 'English preference lost'}
 $settings::Current.Language='en'
 $settings::Current.NetworkPrivacy=$true
 if(!$settings::Save()){throw 'Could not save English profile'}
}
$app=[WinTweaker.App]::new()
$app.InitializeComponent()
Pump 650
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$w=$app.MainWindow
$w.ShowInTaskbar=$false
$w.Left=-12000
$s=$settings::Current
if($Restart){
 if($s.ThemeMode -ne "Light" -or !$s.Compact -or $s.AccentColor -ne "#C34886"){throw 'Reload failed'}
 'PASS settings restarted'
 $w.Close()
 exit
}
if($English){$w.Width=900; $w.Height=560}
$s.ThemeMode='Dark'
$s.Compact=$false
$s.Animations=$false
$s.SaveStartupColumns=$false
$s.SaveStartupColumnOrder=$false
$w.ApplyAppSettings()
function Test-Unlocker($page,$theme){
 $cards=$page.FindName('PolicyCards').Children
 for($i=0;$i -lt 80 -and !$cards.Count;$i++){Pump 200}
 if($cards.Count -ne 30){throw $page.FindName('BatchResult').Text}
 $count=($cards | ForEach-Object {$_.FindName('Scopes').Children.Count} | Measure-Object -Sum).Sum
 if($count -ne 37){throw "Expected 37 scopes, got $count"}
 $scroll=$page.FindName('Scroll')
 $bar=$scroll.Template.FindName('PART_VerticalScrollBar',$scroll)
 if(!$bar.Style -or $bar.Visibility -ne 'Visible'){throw "No themed scrollbar"}
 $scroll.ScrollToEnd(); Pump 120
 if($scroll.VerticalOffset -le 0){throw 'Scroll failed'}
 $scroll.ScrollToTop()
 $page.SearchFor('POL-01')
 Pump 150
 $visible=@($cards | Where-Object IsVisible)
 if($visible.Count -ne 1){throw "POL-01 search"}
 $card=$visible[0]
 $scopes=$card.FindName('Scopes').Children
 if($scopes.Count -ne 2){throw 'Combined card'}
 foreach($index in 1,2){
    $page.FindName('Sources').SelectedIndex=$index
    if(!($scopes[$index-1].IsVisible) -or $scopes[2-$index].IsVisible){throw 'Scope mismatch'}
 }
 $page.FindName('Sources').SelectedIndex=0
 $states=$page.FindName('States')
 $missing=if($English){'No restriction set'}else{'Ограничение не задано'}
 if($states.Items[2] -ne $missing){throw 'Missing label'}
 $states.SelectedIndex=2
 Pump 100
 foreach($line in $scopes){
    if($line.IsVisible -ne $line.Text.Contains($missing)){throw 'Status filter'}
 }
 $states.SelectedIndex=0
 $script:dialogSeen=$false
 $watch=[Windows.Threading.DispatcherTimer]::new()
 $watch.Interval=[timespan]::FromMilliseconds(400)
 $watch.add_Tick({
   $watch.Stop()
   $dlg=$app.Windows | Where-Object Owner -eq $w | Select-Object -First 1
   if($dlg){
     try {Shot "Details-$theme" $dlg; $script:dialogSeen=$true}
     finally {$dlg.Close()}
   }
 })
 $watch.Start()
 $card.FindName('ActionButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
 if(!$script:dialogSeen){throw 'Details failed'}
 $page.SearchFor('')
 Pump 250
 "PASS $theme 30 cards / 37 scopes / filters / dialog / scrolling"
}
function Test-UnlockButtons($source) {
 # Detached page, synthetic HKCU data. Never invoke a write handler.
 $page=[WinTweaker.Pages.UnlockerPage]::new()
 $a=$page.GetType().Assembly
 $flags=[Reflection.BindingFlags]'Instance,NonPublic'
 $field=$page.GetType().GetField('_findings',$flags)
 $rows=[Activator]::CreateInstance($field.FieldType)
 $type=$a.GetType('WinTweaker.Services.PolicyFinding')
 $ctor=$type.GetConstructors()[0]
 foreach($row in $field.GetValue($source)){
    if($row.Rule.Id -ne 'POL-01'){continue}
    $state=$ctor.GetParameters()[2].ParameterType
    if($row.Scope -eq 'HKCU'){
        $rows.Add($ctor.Invoke(@($row.Rule,$row.Scope,[Enum]::Parse($state,'Restricted'),'DWORD = 1',1,$false)))
    }else{
        $rows.Add($ctor.Invoke(@($row.Rule,$row.Scope,[Enum]::Parse($state,'Missing'),'', $null,$false)))
    }
 }
 $batch=$page.FindName('UnlockAll')
 Invoke-Private $page 'UpdateUnlockAll' $null
 if($batch.IsEnabled -or $batch.Content -notlike '*(0)'){throw 'Empty batch enabled'}
 $value=$a.GetType('WinTweaker.Services.UnlockValue')
 $plan=[Array]::CreateInstance($value,1)
 $plan[0]=$value.GetConstructors()[0].Invoke(@('POL-01',1,'Ожидается'))
 $page.GetType().GetField('_plan',$flags).SetValue($page,$plan)
 Invoke-Private $page 'ShowResults' @($rows,$null,$null)
 Invoke-Private $page 'UpdateUnlockAll' $null
 $button=$page.FindName('PolicyCards').Children[0].FindName('UnlockButton')
 $one=if($English){'Unlock'}else{'Разблокировать'}
 $all=if($English){'Unlock all (1)'}else{'Разблокировать всё (1)'}
 if(!$batch.IsEnabled -or $batch.Content -cne $all -or $button.Content -cne $one -or $button.Visibility -ne 'Visible'){throw 'Unlock labels or eligibility'}
 $page.FindName('Sources').SelectedIndex=2
 if($button.Visibility -ne 'Collapsed'){throw 'Wrong scope for unlock'}
 'PASS Unlock buttons, counts 0/1 and HKLM filter'
}
if($UnlockerOnly){
 foreach($theme in 'Dark','Light'){
    $s.ThemeMode=$theme
    $s.Compact=$theme -eq 'Light'
    if($s.Compact){$s.AccentSource='Custom';$s.AccentColor='#C34886';$w.Width=900;$w.Height=560}
    $w.ApplyAppSettings()
    $w.Navigate('Unlocker')
    Pump 600
    Test-Unlocker $w.FindName('MainFrame').Content $theme
    Test-UnlockButtons $w.FindName('MainFrame').Content
    Shot "Unlocker-$theme"
    $w.Navigate('Processes')
    Pump 1400
    Shot "Table-$theme"
 }
 $w.Close()
 exit
}
# Simulated non-reversible operation in the test profile. No DISM or registry changes.
$history=[WinTweaker.App].Assembly.GetType('WinTweaker.Services.ChangeHistory')
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$id=$history.GetMethod('BeginInstallAsync',$flags).Invoke($null,@('DirectPlay','Выключено')).GetAwaiter().GetResult()
$history.GetMethod('EndInstallAsync',$flags).Invoke($null,@($id,'Ожидает перезагрузки','Не проверено','Перезагрузите Windows вручную и обновите список.')).GetAwaiter().GetResult()
$frame=$w.FindName("MainFrame")
foreach($key in 'Home','Tweaks','Unlocker','Restore','Power','Tools','Processes','ServiceList','Packages','Components','Startup','Monitor','Settings','Appearance','Network','Diagnostics','Apps','Drivers'){
 $w.Navigate($key)
 Pump 400
 $page=$frame.Content
 if ($key -eq 'Home') {
    Invoke-Private $page 'ShowDetails' $null
    for($i=0;$i -lt 50 -and !$page.FindName('HardwareCards').Items.Count;$i++){Pump 500}
    if(!$page.FindName('HardwareCards').Items.Count){throw $page.FindName('HardwareStatus').Text}
 }
 if($key -in 'Processes','ServiceList','Packages'){
    $rows=$page.FindName('Rows')
    for($i=0;$i -lt 65 -and !$rows.Items.Count;$i++){Pump 500}
    if(!$rows.Items.Count){throw $page.FindName('Notice').Text}
    $rows.SelectedIndex=0
    Pump 250
    "Rows $key $($rows.Items.Count)"
 }
 if($key -eq 'Restore'){
    $panel=$page.Content.Content.Children[1]
    Pump 300
    if(!$panel.FindName("Rows").Items.Count -or $panel.FindName("Undo").IsEnabled){throw "history list failed"}
    if($panel.FindName("Pending").Items.Count -ne 1){throw 'Pending reboot not displayed'}
    $panel.FindName('FollowUps').IsExpanded=$true
    Pump 150
    if(!$panel.FindName('Pending').IsVisible){throw 'Pending view not opened'}
    $panel.FindName('Pending').SelectedIndex=0
    if($panel.FindName('Query').Text -ne $id.ToString()){throw 'Pending link failed'}
    $panel.FindName('Query').Text='no matching change'
    if($panel.FindName("Rows").Items.Count){throw "history filter failed"}
    $panel.FindName('Query').Clear()
    Pump 200
 }
 if($key -eq 'Network' -and $English){
    Pump 1300
    if($page.FindName('CurrentDnsText').Text -ne '••••' -or $page.FindName('ApplyDnsButton').IsEnabled -or
       $page.FindName('NetworkAdapterToggleButton').IsEnabled){throw 'Privacy failure'}
    if($page.FindName('NetworkAdapterComboBox').Items.Count -and $page.FindName('NetworkAdapterStatusText').Text -notlike 'Adapter *'){throw 'Adapter label exposed'}
 }
 if($key -eq 'Settings'){
    if($English -and $page.FindName('CheckButton').Content -ne 'Check for updates'){throw 'Missing XAML translation'}
    $options=$page.FindName('NavigationOptions').Children
    foreach($check in $options){$check.IsChecked=$false}
    Invoke-Private $page 'Setting_Click' @($page,[Windows.RoutedEventArgs]::new())
    $links=$w.FindName('Links').Children | Where-Object {$_ -is [Windows.Controls.Button] -and $_.Visibility -eq 'Visible'}
    if($links.Count -ne 3 -or 'Settings' -notin $links.Tag){throw 'Settings inaccessible'}
    Invoke-Private $page 'ShowAll' @($page,[Windows.RoutedEventArgs]::new())
    if($settings::Current.HiddenSections.Length -ne 0){throw 'Section reset failed'}
    'PASS navigation hide and reset'
 }
 if($key -eq 'Power'){
    Pump 500
    if($page.FindName('Limits').Children.Count -ne 4){throw 'No CPU editor'}
    if(!$page.FindName('Plans').Items.Count -or $page.FindName('Timeouts').Children.Count -ne 4){throw $page.FindName('Status').Text}
 }
 if ($key -eq 'Unlocker'){
    Test-Unlocker $page 'Dark'
 }
 if($key -eq 'Components'){
    for($i=0;$i -lt 45 -and !$page.FindName('Catalog').Items.Count;$i++){Pump 500}
    if(!$page.FindName('Catalog').Items.Count){throw $page.FindName('Status').Text}
    $page.FindName('Counter').Text
 }
 if($key -eq 'Startup'){
    Pump 3500
    $page.FindName('TaskNotice').Text
    $table=$page.FindName('StartupDataGrid')
    $menu=$table.ContextMenu
    if(!$menu -or $menu.Items.Count -ne 2){throw 'Startup menu'}
    $menu.PlacementTarget=$table
    $menu.IsOpen=$true
    Pump 180
    if(!$menu.Style -or ($English -and $menu.Items[0].Header -ne 'Copy command')){throw 'Startup menu style/language'}
    $menu.IsOpen=$false
    'PASS startup context menu'
 }
 if($key -eq 'Tweaks'){$page.FindTweak('',3);Pump 600
    if($page.FindName('ExplorerRows').Children.Count -ne 10 -or $page.FindName('PersonalRows').Children.Count -ne 13){throw 'Missing shell settings'}}
 Shot $key
}
$overlay=[WinTweaker.LiveMonitorWindow]
$toggle=$overlay.GetMethod('Toggle',[Reflection.BindingFlags]'Static,NonPublic')
$toggle.Invoke($null,$null)
foreach($preset in "Inline","Compact Panel"){
 $s.Overlay.Preset=$preset
 $overlay.GetMethod('Refresh',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$null)
 Pump 450
 if(!$overlay.GetField('_open',[Reflection.BindingFlags]'Static,NonPublic').GetValue($null).IsVisible){throw 'Overlay hidden'}
 "PASS $preset"
}
$toggle.Invoke($null,$null)
$s=$settings::Current
$s.ThemeMode='System'
$w.ApplyAppSettings()
Pump 250
$s.ThemeMode='Light'
$s.AccentSource='Custom'
$s.AccentColor='#C34886'
$s.Compact=$true
$w.Width=900
$w.Height=560
$w.ApplyAppSettings()
foreach($key in 'Restore','Power','Unlocker','Tweaks','Processes','Components'){
 $w.Navigate($key)
 Pump 900
 if($key -eq 'Tweaks'){$frame.Content.FindTweak('',4); Pump 400}
 Shot "$key-Light"
}
Invoke-Private $w 'OpenFinder' @($w,[Windows.RoutedEventArgs]::new())
$w.FindName('FindBox').Text='extensions'
Pump 250
Shot 'Search'
Invoke-Private $w 'OpenResult' @( $w.FindName('Found').SelectedItem )
Pump 400
if($frame.Content.FindName('Search').Text -ne 'TWEAK-001'){throw 'Search destination'}
Shot 'Result'
if(!$settings::Save()){throw 'Settings failed'}
if($English){
  $w.Navigate('Settings')
  Pump 400
  $w.FindName('MainFrame').LayoutTransform=[Windows.Media.ScaleTransform]::new(1.25,1.25)
  Pump 250
  Shot 'Settings-125'
}
$w.Close()
'PASS navigation + settings'