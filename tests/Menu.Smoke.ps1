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
$type=[WinTweaker.LiveMonitorWindow]
 $toggle=$type.GetMethod("Toggle",[Reflection.BindingFlags]"Static,NonPublic")
 $refresh=$type.GetMethod("Refresh",[Reflection.BindingFlags]"Static,NonPublic")
 $toggle.Invoke($null,$null)
 $overlay=$type.GetField("_open",[Reflection.BindingFlags]"Static,NonPublic").GetValue($null)
 [Windows.EventManager]::RegisterClassHandler([Windows.Controls.ContextMenu],[Windows.Controls.ContextMenu]::OpenedEvent,[Windows.RoutedEventHandler]{param($sender,$ev) $script:menu=$sender})
 foreach($theme in 'Dark','Light'){
  $s.ThemeMode=$theme
  $w.ApplyAppSettings()
  $overlay.FindName('MetricsButton').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
  Pump 220
  if($menu.Items.Count -ne 7){throw 'Missing options'}
  $menu.Items[0].IsChecked=$true
  $menu.Items[3].IsChecked=$false
  [void]$menu.Items[3].Focus()
  Pump 120
  Shot "Menu-$theme" $menu
  $menu.IsOpen=$false
 }
 $toggle.Invoke($null,$null)
 $w.Close()
}catch{Write-Output $_.Exception.ToString();exit 1}
