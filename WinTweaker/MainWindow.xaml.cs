using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinTweaker.Pages;
using WinTweaker.Services;

namespace WinTweaker;

public partial class MainWindow : Window
{
    private readonly Dictionary<string,Page> cache=new();
    private readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(450)};
    public static string Product => "WinTweaker "+typeof(App).Assembly.GetName().Version!.ToString(3);
    private readonly DispatcherTimer notifyTimer=new(){Interval=TimeSpan.FromSeconds(5)};
    internal void Notify(string message)
    {
        notifyTimer.Stop();
        Notification.Text=message;
        Toast.Visibility=Visibility.Visible;
        if(ThemeService.Motion)Toast.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(190)));
        notifyTimer.Start();
    }
    public MainWindow()
    {
        InitializeComponent();
        notifyTimer.Tick+=(_,_)=>{notifyTimer.Stop();Toast.Visibility=Visibility.Collapsed;};
        saveTimer.Tick+=(_,_)=>Flush();
        ApplyAppSettings();
        SizeChanged+=(_,_)=>LayoutRail(false);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged+=PreferenceChanged;
        Closed+=(_,_)=>{
            Microsoft.Win32.SystemEvents.UserPreferenceChanged-=PreferenceChanged;
            Flush();
        };
        MainFrame.Navigated+=(_,e)=>{
            if(e.Content is not (DriverManagerPage or WindowsAppsPage))
                while(MainFrame.CanGoBack) MainFrame.RemoveBackEntry();
            if(ThemeService.Motion) MainFrame.BeginAnimation(OpacityProperty,new DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(175)){FillBehavior=FillBehavior.Stop});
        };
        Navigate("Home");
    }
    private void PreferenceChanged(object sender,Microsoft.Win32.UserPreferenceChangedEventArgs e) =>
        Dispatcher.InvokeAsync(()=>ThemeService.Apply());
    public void ApplyAppSettings(){ ThemeService.Apply(); LayoutRail(false); LiveMonitorWindow.Refresh(); }
    public void ScheduleSave(){saveTimer.Stop();saveTimer.Start();}
    private void Flush(){
        if(!saveTimer.IsEnabled)return;
        saveTimer.Stop();
        if(!SettingsService.Save())MessageBox.Show("Не удалось сохранить настройки.","WinTweaker");
    }
    private void LayoutRail(bool animate)
    {
        bool small=SettingsService.Current.NavigationCollapsed || (ActualWidth>0 && ActualWidth<1010);
        double w=small?64:232;
        double from=Rail.ActualWidth;
        Rail.BeginAnimation(WidthProperty,null);
        Rail.Width=w;
        if(animate && ThemeService.Motion)Rail.BeginAnimation(WidthProperty,new DoubleAnimation(from,w,TimeSpan.FromMilliseconds(200)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        foreach(var link in Links.Children.OfType<Button>().Append(MenuToggle))
            if(link.Content is StackPanel panel) panel.Children[1].Visibility=small?Visibility.Collapsed:Visibility.Visible;
        VersionLabel.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        foreach(var t in Links.Children.OfType<TextBlock>())t.Visibility=small?Visibility.Collapsed:Visibility.Visible;
    }
    private void Collapse_Click(object sender,RoutedEventArgs e){
        if(ActualWidth<1010)return;
        var s=SettingsService.Current;
        s.NavigationCollapsed=!s.NavigationCollapsed;LayoutRail(true);ScheduleSave();
    }
    private void Route(object sender,RoutedEventArgs e)=>Navigate((string)((Button)sender).Tag);
    private void RestoreCenterButton_Click(object sender,RoutedEventArgs e)=>Navigate("Restore");
    public void ShowAppearance()=>Navigate("Appearance");
    public void Navigate(string key)
    {
        foreach(var b in Links.Children.OfType<Button>()){
            bool active=(string)b.Tag==key;
            b.SetResourceReference(BackgroundProperty,active?"ThemeSelected":"Sidebar");
            b.SetResourceReference(BorderBrushProperty,active?"AccentText":"Sidebar");
        }
        var id=key=="Network"?"Tweaks":key;
        if(!cache.TryGetValue(id,out var page) || id is "Settings" or "Appearance")
            cache[id]=page=id switch{
                "Home"=>new HomePage(),"Tweaks"=>new TweaksPage(),"Unlocker"=>new UnlockerPage(),
                "Startup"=>new StartupPage(),"Tools"=>new ToolsPage(),"Restore"=>new RestoreCenterPage(),
                "Appearance"=>new AppearancePage(),"Monitor"=>new MonitorPage(),_=>new SettingsPage()
            };
        if(page is TweaksPage tweaks){if(key=="Network")tweaks.ShowNetwork();else tweaks.ShowTweaks();}
        if(MainFrame.Content!=page)MainFrame.Navigate(page);
    }
}
