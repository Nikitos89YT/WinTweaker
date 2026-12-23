using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinTweaker.Services;

namespace WinTweaker.Components;

public sealed class OverlayView : Border
{
    readonly Dictionary<MetricKind,TextBlock> values=new();
    // The floating window shares a single rounded surface with the toolbar.
    // In the settings preview this control paints its own background.
    internal Border? SurfaceHost { get; set; }

    public OverlayView()
    {
        Loaded+=(_,_)=>{Refresh();LiveMetrics.Subscribe(Update);};
        Unloaded+=(_,_)=>LiveMetrics.Unsubscribe(Update);
    }
    public void Refresh()
    {
        var o=SettingsService.Current.Overlay;
        var inline=o.Preset=="Inline";
        var ink=new SolidColorBrush((Color)ColorConverter.ConvertFromString(o.Ink));
        var surface = SurfaceHost ?? this;
        surface.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(o.Surface)){Opacity=o.Opacity/100d};
        surface.CornerRadius=new CornerRadius(o.Radius);
        Padding = new Thickness(Math.Max(o.Padding, Math.Ceiling(o.Radius * 0.3)));
        var stack=new StackPanel{Orientation=inline?Orientation.Horizontal:Orientation.Vertical};
        if (inline) stack.HorizontalAlignment = HorizontalAlignment.Center;
        Child=stack;
        values.Clear();
        foreach(var k in o.Order)
        {
            if(!o.Includes(k) || (k==MetricKind.Fps && !LiveMonitorWindow.Capturing))continue;
            string label=k switch {MetricKind.Down=>"↓",MetricKind.Up=>"↑",_=>k.ToString().ToUpperInvariant()};
            var row=new StackPanel{MinWidth=inline?0:Math.Max(174,12*o.Size)};
            if(values.Count>0) row.Margin=inline?new Thickness(o.Spacing+6,0,0,0):new Thickness(0,o.Spacing,0,0);
            var line=new DockPanel();
            var text=new TextBlock{Text="—",Foreground=ink,FontSize=o.Size,FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Right};
            System.Windows.Documents.Typography.SetNumeralAlignment(text,FontNumeralAlignment.Tabular);
            if(o.Labels)line.Children.Add(new TextBlock{Text=label,Foreground=ink,Opacity=.8,FontSize=o.Size,Margin=new Thickness(0,0,7,0)});
            line.Children.Add(text);
            values.Add(k,text);
            row.Children.Add(line);
            if(o.Graphs)row.Children.Add(new Sparkline{Metric=k,Stroke=ink,Compact=true,Height=22,MinWidth=60});
            stack.Children.Add(row);
        }
        if(values.Count==0)stack.Children.Add(new TextBlock{Text=L.T("Выберите показатели"),Foreground=ink});
        if(LiveMetrics.Latest is {} sample)Update(sample);
    }
    private void Update(Metrics sample)
    {
        foreach(var (key,label) in values)
            label.Text=sample[key] is not double n ? "—" : key switch{
                MetricKind.Ram when SettingsService.Current.Overlay.RamInGb && sample.TotalRamGb is double total=>L.F($"{n*total/100:F1} / {total:F1} ГБ"),
                MetricKind.Down or MetricKind.Up=>L.F($"{n:F1} Мбит/с"),
                MetricKind.Fps=>$"{n:F0}",
                _=>$"{n:F0}%"
            };
    }
}

