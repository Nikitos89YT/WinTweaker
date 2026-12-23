param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$TestProfile,
      [Parameter(Mandatory)][string]$Build, [switch]$Baseline, [int]$Seconds=6)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/../.."
Add-Type -AssemblyName PresentationFramework
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/System.Management.dll"))
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/WinTweaker.dll"))
$settings=[WinTweaker.Services.SettingsService]
if(!$settings::GetSettingsFilePath().Contains("\TestProfiles\$TestProfile\") -or
   (Test-Path $settings::GetSettingsFilePath())){ throw 'Fresh test profile required' }
$settings::Load()
$settings::Current.Animations=$false
$settings::Current.SaveStartupColumns=$false
$settings::Current.SaveStartupColumnOrder=$false
if(!$settings::Save()){throw 'Profile unavailable'}
function Pump([int]$ms){
 $frame=[Windows.Threading.DispatcherFrame]::new()
 $timer=[Windows.Threading.DispatcherTimer]::new()
 $timer.Interval=[timespan]::FromMilliseconds($ms)
 $timer.add_Tick({$timer.Stop();$frame.Continue=$false})
 $timer.Start()
 [Windows.Threading.Dispatcher]::PushFrame($frame)
}
$app=[WinTweaker.App]::new()
$app.InitializeComponent()
Pump 900
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$w=$app.MainWindow
$w.ShowInTaskbar=$false
$w.Left=-12000
$w.Width=1024
$w.Height=700
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$toggle=[WinTweaker.LiveMonitorWindow].GetMethod('Toggle',$flags)
function Measure-View($name){
 Pump 2200
 $p=[Diagnostics.Process]::GetCurrentProcess()
 try {
  $cpu=$p.TotalProcessorTime.TotalSeconds
  $watch=[Diagnostics.Stopwatch]::StartNew()
  Pump ($Seconds * 1000)
  $p.Refresh()
  $percent=100*($p.TotalProcessorTime.TotalSeconds-$cpu)/$watch.Elapsed.TotalSeconds/[Environment]::ProcessorCount
  $count=$assembly.GetType('WinTweaker.Services.LiveMetrics').GetField('_listeners',$flags).GetValue($null)
  $listeners=if($count){$count.GetInvocationList().Count}else{0}
  $poll=if($Baseline){0}else{$assembly.GetType('WinTweaker.Services.ProcessFeed').GetProperty('Count',$flags).GetValue($null)}
  [pscustomobject]@{View=$name;Cpu=[math]::Round($percent,2);WorkingMiB=[math]::Round($p.WorkingSet64/1MB,1);PrivateMiB=[math]::Round($p.PrivateMemorySize64/1MB,1);Handles=$p.HandleCount;Threads=$p.Threads.Count;Live=$listeners;ProcessViews=$poll}
 }finally{$p.Dispose()}
}
try {
 $w.Navigate("Settings")
 Measure-View Idle
 $w.Navigate("Home")
 Measure-View Home
 $w.Navigate("Monitor")
 $toggle.Invoke($null,$null)
 $overlay=[WinTweaker.LiveMonitorWindow].GetField('_open',$flags).GetValue($null)
 $overlay.Left=-11000
 Measure-View Monitor
 $w.Navigate('Processes')
 Measure-View Both
 $toggle.Invoke($null,$null)
 Measure-View Processes
 for($i=0;$i -lt 6;$i++){
   $w.Navigate('Settings'); Pump 250
   $w.Navigate('Processes'); Pump 550
 }
 $w.Navigate('Settings')
 Measure-View AfterNavigation
 if(!$Baseline){
    $settings::Current.CloseToTray=$true
    $w.Navigate('Processes')
    Pump 700
    $toggle.Invoke($null,$null)
    $overlay=[WinTweaker.LiveMonitorWindow].GetField('_open',$flags).GetValue($null)
    $overlay.Left=-11000
    $w.Close()
    Pump 500
    if($w.IsVisible -or !$overlay.IsVisible){throw 'Tray or overlay state'}
    $tray=$w.GetType().GetField('tray','Instance,NonPublic').GetValue($w)
    if(!$tray.Visible){throw 'Tray icon missing'}
    Measure-View TrayWithOverlay
    $tray.ContextMenuStrip.Items[0].PerformClick()
    Pump 600
    if(!$w.IsVisible -or $tray.Visible){throw 'Tray restore'}
    $toggle.Invoke($null,$null)
    $w.Close()
    Pump 400
    Measure-View Tray
    $tray.ContextMenuStrip.Items[1].PerformClick()
    Pump 500
    if($w.IsLoaded -or $w.GetType().GetField('tray','Instance,NonPublic').GetValue($w)){throw 'Tray exit failed'}
 }
}finally{ if(!$Baseline){$settings::Current.CloseToTray=$false}; if($w.IsLoaded){$w.Close()} }

