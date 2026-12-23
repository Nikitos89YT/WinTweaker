param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$TestProfile,
      [string]$Build='artifacts/WinTweaker-1.2.0-test',
      [ValidateSet('en','ru')][string]$Language='en')

$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/../.."
Add-Type -AssemblyName PresentationFramework
[void][Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/System.Management.dll"))
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path "$Build/WinTweaker.dll"))
$settings=[WinTweaker.Services.SettingsService]
if(!$settings::GetSettingsFilePath().Contains("\TestProfiles\$TestProfile\") -or
   (Test-Path $settings::GetSettingsFilePath())){ throw 'Use an isolated, fresh -TestProfile' }
$settings::Load()
$settings::Current.Language=$Language
$settings::Current.Animations=$false
$settings::Current.CloseToTray=$false
$settings::Current.Compact=$true
$settings::Current.ThemeMode='Light'
if($settings::Current.RunAsAdministrator){throw 'Unexpected elevated profile'}
if(!$settings::Save()){throw 'Failed to prepare isolated settings'}
function Pump([int]$ms){
    $frame=[Windows.Threading.DispatcherFrame]::new()
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[timespan]::FromMilliseconds($ms)
    $timer.add_Tick({$timer.Stop();$frame.Continue=$false})
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
function Press($button){
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
function Feed([int]$n){
    $feed=$assembly.GetType("WinTweaker.Services.ProcessFeed")
    $flags=[Reflection.BindingFlags]'Static,NonPublic'
    $count=$feed.GetProperty("Count",$flags).GetValue($null)
    $running=$feed.GetProperty("Running",$flags).GetValue($null)
    if($count -ne $n -or $running -ne ($n -gt 0)){throw "Feed failure $count/$n, running=$running"}
}
function WaitRows($page){
    for($i=0;$i -lt 180 -and !$page.FindName('Rows').Items.Count;$i++){Pump 200}
    if(!$page.FindName('Rows').Items.Count){throw $page.FindName('Notice').Text}
}
$app=[WinTweaker.App]::new()
$app.InitializeComponent()
Pump 600
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$w=$app.MainWindow
$w.ShowInTaskbar=$false
$w.Left=-12000
$w.Width=900
$w.Height=560
$frameControl=$w.FindName('MainFrame')
try {
    $w.Navigate('Processes')
    Pump 300
    $page=$frameControl.Content
    WaitRows $page
    Feed 1
    $rows=$page.FindName('Rows')
    if(!$rows.EnableRowVirtualization -or !$rows.EnableColumnVirtualization){throw 'Missing virtualization'}
    if($Language -eq 'en' -and $rows.Columns[0].Header -ne 'Process'){throw 'Header language'}
    $rows.Items.SortDescriptions.Add([ComponentModel.SortDescription]::new('Pid','Descending'))
    $rows.SelectedItem=$rows.Items | Where-Object Pid -eq $PID | Select-Object -First 1
    if(!$rows.SelectedItem -or $page.FindName('End').IsEnabled){throw 'Self guard'}
    $scroll=$rows.Template.FindName('DG_ScrollViewer',$rows)
    $scroll.ScrollToVerticalOffset(12)
    $scroll.ScrollToHorizontalOffset(100)
    Pump 200
    $initial=$rows.ItemsSource
    Press $page.FindName('Pause')
    Feed 0
    Pump 200
    $pausedNotice=$page.FindName('Notice').Text
    Press $page.FindName('Pause')
    Feed 1
    Pump 1400
    if(![object]::ReferenceEquals($rows.ItemsSource,$initial)){throw 'Process collection replaced'}
    if($page.FindName('Notice').Text -eq $pausedNotice -or $page.FindName('Notice').Text -notmatch '\d+:\d+'){throw 'Missing refresh'}
    if($rows.SelectedItem.Pid -ne $PID -or $rows.Items.SortDescriptions.Count -ne 1 -or
       $scroll.VerticalOffset -ne 12 -or $scroll.HorizontalOffset -ne 100){
        throw "Selection, sort or scroll lost ($($rows.SelectedItem.Pid -eq $PID), $($rows.Items.SortDescriptions.Count), $($scroll.VerticalOffset), $($scroll.HorizontalOffset))"
    }
    $page.FindName('Ram').SelectedIndex=1
    if(@($rows.Items | Where-Object {$_.Memory -lt 100}).Count){throw 'RAM filter'}
    'PASS Inventory refresh, sorting, scroll, selection, self guard, RAM, pause'
    function Detach{
        Press $page.FindName('Detach')
        $window=$app.Windows | Where-Object {$_.GetType().Name -eq 'ProcessWindow'} | Select-Object -First 1
        $window.Opacity=0
        Pump 400
        Feed 2
        return $window
    }
    $window=Detach
    $standalone=$window.Content.Content
    WaitRows $standalone
    $window.Width=831
    $window.Height=577
    $standalone.FindName('Pin').IsChecked=$true
    Press $standalone.FindName('Pin')
    $column=$standalone.FindName('Rows').Columns[0]
    $column.Width=[Windows.Controls.DataGridLength]::new(175)
    $column.DisplayIndex=1
    Pump 150
    if(!$window.Topmost){throw 'Topmost not applied'}
    $window.Close()
    Pump 200
    Feed 1
    $window=Detach
    $column=$window.Content.Content.FindName('Rows').Columns[0]
    if(!$window.Topmost -or $column.DisplayIndex -ne 1 -or [math]::Abs($column.ActualWidth-175) -gt 1 -or
       [math]::Abs($window.Width-831) -gt 1 -or [math]::Abs($window.Height-577) -gt 1){throw 'Window layout lost'}
    $window.Close()
    Pump 200
    Feed 1
    'PASS Shared process polling, standalone window, layout, topmost and close'
    $w.Navigate('Diagnostics')
    Pump 300
    Feed 0
    $diag=$frameControl.Content
    if($diag.FindName('Section').Items.Count -ne 3){throw 'Diagnostics unavailable'}
    foreach($key in 'Associations','Tasks'){
        $diag.ShowSection($key)
        WaitRows $diag
        $list=$diag.FindName('Rows')
        $n=$list.Items.Count
        $diag.FindName('Search').Text=[guid]::NewGuid().ToString()
        if($list.Items.Count -ne 0){throw 'Search ignored'}
        $diag.FindName('Search').Clear()
        if($list.Items.Count -ne $n){throw 'Search reset failed'}
        "PASS $key read-only rows $n"
    }
    $w.Navigate('Processes')
    Pump 200
    Feed 1
    $w.Navigate('Home')
    Pump 700
    Feed 0
    'PASS Repeated navigation and process poll cancellation'
}
finally {
    if($window -and $window.IsVisible){$window.Close()}
    $w.Close()
}
