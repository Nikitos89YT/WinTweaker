using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinTweaker.Components;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public sealed class AppearancePage : Page
{
    private readonly AppSettings s=SettingsService.Current;
    private readonly StackPanel body=new();
    private readonly ScrollViewer scroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    private void Apply(){
        ThemeService.Apply();
        ((MainWindow)Application.Current.MainWindow).ScheduleSave();
    }
    private T StyleOf<T>(T control,string key) where T:FrameworkElement {
        control.SetResourceReference(StyleProperty,key); return control;
    }
    private void Row(string title,FrameworkElement input){
        DockPanel.SetDock(input,Dock.Right);
        var panel=new DockPanel();
        panel.Children.Add(input);
        panel.Children.Add(new TextBlock{Text=title,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        body.Children.Add(StyleOf(new Border{Child=panel,Margin=new Thickness(0,0,0,8)},"CardStyle"));
    }
    private ComboBox Choice(string[] names,string[] keys,string value,Action<string> change){
        var box=new ComboBox{ItemsSource=names,SelectedIndex=Array.IndexOf(keys,value),Width=194};
        box.SelectionChanged+=(_,_)=>{change(keys[box.SelectedIndex]);Apply();};
        return box;
    }
    public AppearancePage(){
        SetResourceReference(BackgroundProperty,"ThemeWindow");
        SetResourceReference(ForegroundProperty,"ThemeText");
        body.SetResourceReference(MarginProperty,"PagePadding");
        scroll.Content=body;Content=scroll;
        Build();
    }
    private void Build(){
        body.Children.Clear();
        body.Children.Add(StyleOf(new TextBlock{Text="Внешний вид",Margin=new Thickness(0,0,0,16)},"PageTitle"));
        Row("Тема приложения",Choice(["Светлая","Тёмная","Как в Windows"],["Light","Dark","System"],s.ThemeMode,v=>s.ThemeMode=v));
        var source=Choice(["Signature Indigo","Акцент Windows","Свой цвет"],["Default","System","Custom"],s.AccentSource,v=>s.AccentSource=v);
        Row("Акцент",source);
        var strip=new StackPanel{Orientation=Orientation.Horizontal};
        var hex=StyleOf(new TextBox{Text=ThemeService.ToHex(s.AccentColor),Width=104,MaxLength=7,ToolTip="Введите #RRGGBB"},"SearchInput");
        void SetColor(string value){
            if(!OverlayOptions.IsColor(value)){hex.BorderBrush=Brushes.OrangeRed;return;}
            hex.ClearValue(Control.BorderBrushProperty);
            s.AccentColor=value;source.SelectedIndex=2;Apply();
        }
        foreach(var color in new[]{"#818CF8","#2477E6","#9866E8","#DE4967","#16966C","#0C96AA","#DF871C","#727887"}){
            var button=new Button{ToolTip=color,Width=32,Height=32,Padding=new Thickness(0),Margin=new Thickness(0,0,6,0),
                Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color))};
            button.Click+=(_,_)=>{hex.Text=color;SetColor(color);};
            strip.Children.Add(button);
        }
        hex.TextChanged+=(_,_)=>SetColor(hex.Text);
        strip.Children.Add(hex);
        Row("Палитра и HEX",strip);
        Row("Плотность",Choice(["Комфортная","Компактная"],["normal","small"],s.Compact?"small":"normal",v=>s.Compact=v=="small"));
        var motion=StyleOf(new CheckBox{Content="Анимации",IsChecked=s.Animations,VerticalAlignment=VerticalAlignment.Center},"SwitchStyle");
        motion.Click+=(_,_)=>{s.Animations=motion.IsChecked==true;Apply();};
        Row("Учитываются настройки Windows",motion);
        var preview=new StackPanel{Orientation=Orientation.Horizontal};
        var chart=new Sparkline{Metric=MetricKind.Cpu,Height=42,Width=138,Margin=new Thickness(12,0,12,0)};
        chart.SetResourceReference(Sparkline.StrokeProperty,"AccentText");
        preview.Children.Add(chart);
        var monitor=StyleOf(new Button{Content="Мониторинг"},"PrimaryButton");
        monitor.Click+=(_,_)=>((MainWindow)Window.GetWindow(this)).Navigate("Monitor");
        preview.Children.Add(monitor);
        var reset=new Button{Content="Сбросить оформление",Margin=new Thickness(8,0,0,0)};
        reset.Click+=(_,_)=>{s.ThemeMode="Dark";s.AccentSource="Default";s.AccentColor="Blue";s.Compact=false;s.Animations=true;Apply();Build();};
        preview.Children.Add(reset);
        var status=StyleOf(new Border{Child=new TextBlock{Text="CPU",VerticalAlignment=VerticalAlignment.Center},VerticalAlignment=VerticalAlignment.Center},"BadgeStyle");
        status.SetResourceReference(TextBlock.ForegroundProperty,"InfoBrush");
        preview.Children.Insert(0,status);
        Row("Предпросмотр",preview);
        var edit=new Button{Content="Настроить оверлей",HorizontalAlignment=HorizontalAlignment.Left};
        edit.Click+=(_,_)=>BuildOverlay();
        body.Children.Add(edit);
    }

    private void BuildOverlay(){
        body.Children.Clear();
        scroll.ScrollToTop();
        var o=s.Overlay;
        var view=new OverlayView{HorizontalAlignment=HorizontalAlignment.Left};
        var back=new Button{Content="К оформлению"};
        back.Click+=(_,_)=>Build();
        Row("Оверлей Live Monitor",back);
        var show=StyleOf(new Button{Content="Показать / скрыть"},"PrimaryButton");
        show.Click+=(_,_)=>LiveMonitorWindow.Toggle();
        Row("Предпросмотр по текущим данным",show);
        body.Children.Add(new ScrollViewer{Content=view,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,4,0,14)});
        void Change(){view.Refresh();LiveMonitorWindow.Refresh();((MainWindow)Window.GetWindow(this)).ScheduleSave();}
        string[] presets=["Inline","Compact Panel"];
        Row("Режим",Choice(presets,presets,o.Preset,v=>{o.Preset=v;Change();}));
        Row("Положение · перетащите за заголовок для ручного выбора",Choice(["Слева сверху","Справа сверху","Слева снизу","Справа снизу","Вручную"],["TopLeft","TopRight","BottomLeft","BottomRight","Custom"],o.Position,v=>{o.Position=v;Change();}));
        var toggles=new WrapPanel();
        void Flag(string name,bool value,Action<bool> set){
            var check=new CheckBox{Content=name,IsChecked=value,Margin=new Thickness(0,4,12,6)};
            check.SetResourceReference(Control.ForegroundProperty,"ThemeText");
            check.Click+=(_,_)=>{set(check.IsChecked==true);Change();};
            toggles.Children.Add(check);
        }
        Flag("CPU",o.Cpu,v=>o.Cpu=v);Flag("GPU",o.Gpu,v=>o.Gpu=v);Flag("RAM",o.Ram,v=>o.Ram=v);
        Flag("Приём",o.Download,v=>o.Download=v);Flag("Передача",o.Upload,v=>o.Upload=v);
        Flag("ГБ",o.RamInGb,v=>o.RamInGb=v);Flag("Подписи",o.Labels,v=>o.Labels=v);Flag("Графики",o.Graphs,v=>o.Graphs=v);
        body.Children.Add(toggles);
        var order=new StackPanel{Orientation=Orientation.Horizontal};
        var pick=new ComboBox{ItemsSource=o.Order,SelectedIndex=0,Width=116};
        order.Children.Add(pick);
        foreach(int delta in new[]{-1,1}){
            var move=new Button{Content=delta<0?"Раньше":"Позже",Margin=new Thickness(6,0,0,0)};
            move.Click+=(_,_)=>{
                int a=pick.SelectedIndex,b=a+delta;
                if(a<0 || b<0 || b>=o.Order.Length)return;
                (o.Order[a],o.Order[b])=(o.Order[b],o.Order[a]);
                pick.Items.Refresh();pick.SelectedIndex=b;Change();
            };
            order.Children.Add(move);
        }
        Row("Порядок показателей",order);
        void ColorRow(string name,string value,Action<string> set){
            var box=StyleOf(new TextBox{Text=value,Width=120,MaxLength=7},"SearchInput");
            box.TextChanged+=(_,_)=>{
                if(!OverlayOptions.IsColor(box.Text)){box.BorderBrush=Brushes.OrangeRed;return;}
                box.ClearValue(Control.BorderBrushProperty);set(box.Text);Change();
            };
            Row(name,box);
        }
        ColorRow("Цвет текста · HEX",o.Ink,v=>o.Ink=v);
        ColorRow("Цвет фона · HEX",o.Surface,v=>o.Surface=v);
        void Range(string name,int value,int min,int max,Action<int> set){
            var slider=new Slider{Width=260,Minimum=min,Maximum=max,Value=value,IsSnapToTickEnabled=true,TickFrequency=1,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft};
            slider.ValueChanged+=(_,_)=>{set((int)slider.Value);Change();};
            Row(name,slider);
        }
        Range("Размер текста",o.Size,10,26,v=>o.Size=v);
        Range("Непрозрачность фона",o.Opacity,0,100,v=>o.Opacity=v);
        Range("Внутренний отступ",o.Padding,0,24,v=>o.Padding=v);
        Range("Интервал",o.Spacing,0,24,v=>o.Spacing=v);
        Range("Радиус углов",o.Radius,0,20,v=>o.Radius=v);
        var reset=new Button{Content="Сбросить параметры оверлея"};
        reset.Click+=(_,_)=>{s.Overlay=new();Change();BuildOverlay();};
        body.Children.Add(reset);
    }
}
