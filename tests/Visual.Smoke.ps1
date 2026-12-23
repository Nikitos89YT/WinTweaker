param([switch]$OverlayOnly,[string]$Build='WinTweaker/bin/Debug/net10.0-windows/win-x64')
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
Add-Type -AssemblyName PresentationFramework
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/System.Management.dll"))
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/WinTweaker.dll"))
$dir=(New-Item -ItemType Directory -Force -Path screenshots).FullName
function Pump([int]$ms){
 $frame=[Windows.Threading.DispatcherFrame]::new()
 $timer=[Windows.Threading.DispatcherTimer]::new()
 $timer.Interval=[timespan]::FromMilliseconds($ms)
 $timer.add_Tick({$timer.Stop();$frame.Continue=$false})
 $timer.Start()
 [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Shot($name,$element){
 $element.UpdateLayout()
 $b=[Windows.Media.Imaging.RenderTargetBitmap]::new([int]$element.ActualWidth,[int]$element.ActualHeight,96,96,[Windows.Media.PixelFormats]::Pbgra32)
 $dv=[Windows.Media.DrawingVisual]::new()
 $ctx=$dv.RenderOpen()
 $ctx.DrawRectangle([Windows.Media.VisualBrush]::new($element),$null,[Windows.Rect]::new(0,0,$element.ActualWidth,$element.ActualHeight))
 $ctx.Close()
 $b.Render($dv)
 $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
 $f=[IO.File]::Create("$dir/$name.png")
 try{$encoder.Save($f)}finally{$f.Dispose()}
 Write-Output "PASS $name"
}
try{
 [WinTweaker.Services.SettingsService]::Load(); if([WinTweaker.Services.SettingsService]::Current.RunAsAdministrator){throw "Test requires non-elevated startup"}; $app=[WinTweaker.App]::new()
 $app.InitializeComponent()
 Pump 600
 $s=[WinTweaker.Services.SettingsService]::Current
 $s.SaveStartupColumns=$false
 $s.SaveStartupColumnOrder=$false
 $w=$app.MainWindow

 $w.ShowInTaskbar=$false
 $w.Left=-12000
 $w.Top=100


 Pump 3200
 if(!$OverlayOnly){foreach($key in 'Home','Tweaks','Network','Unlocker','Startup','Restore','Tools','Settings','Appearance','Monitor'){
  $w.Navigate($key)
  if($key -in "Home","Network","Startup","Monitor"){Pump 4800}else{Pump 700}
  Shot $key $w.Content
  if($key -eq "Settings"){
   $version=[WinTweaker.MainWindow]::Product
   $page=$w.FindName("MainFrame").Content
   $txt=[Windows.LogicalTreeHelper]::GetChildren($page)
   if($w.Title -ne $version -or $w.FindName("VersionLabel").Text -ne $version){throw "Version mismatch"}
   Write-Output "PASS $version"
  }
  if($key -eq "Appearance"){
   $page=$w.FindName("MainFrame").Content
   $page.GetType().GetMethod("BuildOverlay",[Reflection.BindingFlags]"Instance,NonPublic").Invoke($page,$null)
   Pump 500
   Shot Editor $w.Content
  }
 }
 }; $type=[WinTweaker.LiveMonitorWindow]
 $toggle=$type.GetMethod("Toggle",[Reflection.BindingFlags]"Static,NonPublic")
 $refresh=$type.GetMethod("Refresh",[Reflection.BindingFlags]"Static,NonPublic")
 $toggle.Invoke($null,$null)
 $overlay=$type.GetField("_open",[Reflection.BindingFlags]"Static,NonPublic").GetValue($null)
 foreach($preset in "Inline","Compact Panel"){
   $s.Overlay.Preset=$preset
   $refresh.Invoke($null,$null)
   Pump 450
   Shot $preset ($overlay.FindName("View"))
 }
 $toggle.Invoke($null,$null)
 $s.ThemeMode='Light' ;$s.AccentSource='Custom';$s.AccentColor='#FFCC55';$s.Compact=$true
 $w.ApplyAppSettings();$w.Navigate('Home');Pump 500; Shot Light $w.Content
 $s.NavigationCollapsed=$true;$w.Width=900;$w.Height=560;$w.ApplyAppSettings();Pump 400;Shot Collapsed $w.Content
 $s.ThemeMode='System';$w.ApplyAppSettings();Pump 300
 $w.Close()
}catch{Write-Output $_.Exception.ToString();exit 1}




