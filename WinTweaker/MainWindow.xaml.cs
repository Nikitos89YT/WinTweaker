using System.Windows;
using System.Windows.Input;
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
        L.Initialize();
        InitializeComponent();
        Closing += CloseRequested;
        notifyTimer.Tick+=(_,_)=>{notifyTimer.Stop();Toast.Visibility=Visibility.Collapsed;};
        saveTimer.Tick+=(_,_)=>Flush();
        ApplyAppSettings();
        SizeChanged+=(_,_)=>LayoutRail(false);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged+=PreferenceChanged;
        Closed+=(_,_)=>{
            notifyTimer.Stop();
            DisposeTray();
            Microsoft.Win32.SystemEvents.UserPreferenceChanged-=PreferenceChanged;
            Flush();
        };
        MainFrame.Navigated+=(_,e)=>{
            if(e.Content is not (DriverManagerPage or WindowsAppsPage or InventoryPage or ComponentsPage or DiagnosticsPage))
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
        if(!SettingsService.Save())MessageBox.Show(L.T("Не удалось сохранить настройки."),"WinTweaker");
    }
    private void LayoutRail(bool animate)
    {
        bool small=SettingsService.Current.NavigationCollapsed || (ActualWidth>0 && ActualWidth<1010);
        // Reserve the scrollbar gutter for the compact menu on short windows.
        double w=small && ActualHeight is > 0 and < 650 ? 80 : small ? 64 : 232;
        double from=Rail.ActualWidth;
        Rail.BeginAnimation(WidthProperty,null);
        Rail.Width=w;
        if(animate && ThemeService.Motion)Rail.BeginAnimation(WidthProperty,new DoubleAnimation(from,w,TimeSpan.FromMilliseconds(200)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        foreach(var link in Links.Children.OfType<Button>().Append(MenuToggle))
            if(link.Content is StackPanel panel) panel.Children[1].Visibility=small?Visibility.Collapsed:Visibility.Visible;
        foreach(var link in Links.Children.OfType<Button>())
            link.Visibility=Sections.Visible((string)link.Tag) ? Visibility.Visible : Visibility.Collapsed;
        VersionLabel.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        bool hasLinks = false;
        foreach (var element in Links.Children.Cast<UIElement>().Reverse())
        {
            if (element is Button { Visibility: Visibility.Visible }) hasLinks = true;
            if (element is not TextBlock heading) continue;
            heading.Visibility = small || !hasLinks ? Visibility.Collapsed : Visibility.Visible;
            hasLinks = false;
        }
    }
    private void Collapse_Click(object sender,RoutedEventArgs e){
        if(ActualWidth<1010)return;
        var s=SettingsService.Current;
        s.NavigationCollapsed=!s.NavigationCollapsed;LayoutRail(true);ScheduleSave();
    }
    private void Route(object sender,RoutedEventArgs e)=>Navigate((string)((Button)sender).Tag);
    private void RestoreCenterButton_Click(object sender,RoutedEventArgs e)=>Navigate("Restore");
    public void ShowAppearance()=>Navigate("Appearance");
    private void SearchKeys(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control)
        {
            OpenFinder(sender,e);
            e.Handled=true;
            return;
        }
        if (Finder.Visibility!=Visibility.Visible) return;
        if (e.Key==Key.Escape) CloseFinder(sender,e);
        else if (e.Key==Key.Enter && Found.SelectedItem is FeatureLink link) OpenResult(link);
        else if (e.Key is Key.Down or Key.Up && Found.Items.Count>0)
        {
            Found.SelectedIndex=Math.Clamp(Found.SelectedIndex+(e.Key==Key.Down ? 1 : -1),0,Found.Items.Count-1);
            Found.ScrollIntoView(Found.SelectedItem);
        }
        else return;
        e.Handled=true;
    }

    private void OpenFinder(object sender,RoutedEventArgs e)
    {
        Finder.Visibility=Visibility.Visible;
        MainFrame.IsEnabled=false;
        FindChanged(sender,e);
        FindBox.Focus();
        FindBox.SelectAll();
    }

    private void CloseFinder(object sender,RoutedEventArgs e)
    {
        Finder.Visibility=Visibility.Collapsed;
        MainFrame.IsEnabled=true;
        MainFrame.Focus();
    }

    private void FindChanged(object sender,RoutedEventArgs e)
    {
        Found.ItemsSource=FeatureLink.Find(FindBox.Text).ToList();
        Found.SelectedIndex=Found.Items.Count>0 ? 0 : -1;
        if (Found.SelectedItem!=null) Found.ScrollIntoView(Found.SelectedItem);
        FoundCount.Text=L.F($"Найдено {Found.Items.Count}   ·   ↑ ↓ выбрать   ·   Enter открыть раздел");
    }

    private void PickResult(object sender,MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FeatureLink link) OpenResult(link);
    }

    private void OpenResult(FeatureLink link)
    {
        if (!Sections.Searchable(link.Route)) return;
        Navigate(link.Route);
        if (link.Route=="Diagnostics") ((DiagnosticsPage)cache["Diagnostics"]).ShowSection(link.Filter);
        if (link.Route=="Tweaks") ((TweaksPage)cache["Tweaks"]).FindTweak(link.Filter,link.Category);
        if (link.Route=="Unlocker") ((UnlockerPage)cache["Unlocker"]).SearchFor(link.Filter);
        if (link.Route=="Home") ((HomePage)cache["Home"]).ShowDetails();
    }

    public void Navigate(string key)
    {
        if (Finder.Visibility==Visibility.Visible) CloseFinder(this,new RoutedEventArgs());
        bool tool=key is "Packages" or "Processes" or "ServiceList" or "Apps" or "Drivers" or "Components" or "Diagnostics";
        foreach(var b in Links.Children.OfType<Button>()){
            bool active=(string)b.Tag==(tool ? "Tools" : key);
            b.SetResourceReference(BackgroundProperty,active?"ThemeSelected":"Sidebar");
            b.SetResourceReference(BorderBrushProperty,active?"AccentText":"Sidebar");
        }
        var id=key=="Network"?"Tweaks":key;
        if(!cache.TryGetValue(id,out var page) || id is "Settings" or "Appearance")
            cache[id]=page=id switch{
                "Diagnostics"=>new DiagnosticsPage(),"Power"=>new PowerPage(),"Processes"=>new InventoryPage(false),"ServiceList"=>new InventoryPage(true),
                "Packages"=>new InventoryPage(InventoryKind.Packages),"Components"=>new ComponentsPage(),
                "Drivers"=>new DriverManagerPage(),"Apps"=>new WindowsAppsPage(),
                "Home"=>new HomePage(),"Tweaks"=>new TweaksPage(),"Unlocker"=>new UnlockerPage(),
                "Startup"=>new StartupPage(),"Tools"=>new ToolsPage(),"Restore"=>new RestoreCenterPage(),
                "Appearance"=>new AppearancePage(),"Monitor"=>new MonitorPage(),_=>new SettingsPage()
            };
        if(page is TweaksPage tweaks){if(key=="Network")tweaks.ShowNetwork();else tweaks.ShowTweaks();}
        if(MainFrame.Content!=page)MainFrame.Navigate(page);
    }
}
