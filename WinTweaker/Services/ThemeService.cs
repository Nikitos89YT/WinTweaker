using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal static class ThemeService
{
    public static bool Motion => SettingsService.Current.Animations && SystemParameters.ClientAreaAnimation;
    public static string ToHex(string key) => key switch {
        "Purple"=>"#9866E8","Green"=>"#16966C","Orange"=>"#DF871C","Red"=>"#DE4967",
        _ => OverlayOptions.IsColor(key) ? key : "#2477E6"
    };
    private static bool WindowsDark()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) is 0; }
        catch { return false; }
    }
    public static void Apply()
    {
        var s = SettingsService.Current;
        bool dark = s.DarkTheme = s.ThemeMode == "System" ? WindowsDark() : s.ThemeMode=="Dark";
        var r = Application.Current.Resources;
        var uri = new Uri("/WinTweaker;component/Themes/"+(dark?"Dark":"Light")+".xaml",UriKind.Relative);
        if(r.MergedDictionaries[0].Source!=uri) r.MergedDictionaries[0]=new ResourceDictionary {Source=uri};
        var c = s.AccentSource switch {
            "System"=>SystemParameters.WindowGlassColor,
            "Custom"=>(Color)ColorConverter.ConvertFromString(ToHex(s.AccentColor)),
            _=>(Color)ColorConverter.ConvertFromString(dark?"#818CF8":"#6366D9")
        };
        c.A=255;
        static double L(Color x)=>.2126*x.ScR+.7152*x.ScG+.0722*x.ScB;
        static Color Mix(Color a, Color b,double t)=>Color.FromScRgb(1,(float)(a.ScR*(1-t)+b.ScR*t),(float)(a.ScG*(1-t)+b.ScG*t),(float)(a.ScB*(1-t)+b.ScB*t));
        void Brush(string name,Color color) { var b=new SolidColorBrush(color); b.Freeze(); r[name]=b; }
        Brush("AccentBrush",c);
        Brush("OnAccentBrush",L(c)>.179?Colors.Black:Colors.White);
        var bg=((SolidColorBrush)r["ThemeCard"]).Color;
        var ink=c;
        for(int i=1;i<=20 && (Math.Max(L(bg),L(ink))+.05)/(Math.Min(L(bg),L(ink))+.05)<4.6;i++)
            ink=Mix(c,dark?Colors.White:Colors.Black,i/20d);
        Brush("AccentText",ink);
        Brush("ThemeSelected",Mix(bg,ink,dark?.09:.15));
        r["PagePadding"]=s.Compact?new Thickness(16,12,16,12):new Thickness(24,20,24,20);
        r["CardPadding"]=new Thickness(s.Compact?10:16);
        r["RowPadding"]=s.Compact?new Thickness(12,6,12,6):new Thickness(16,12,16,12);
        r["ButtonPadding"]=s.Compact?new Thickness(9,4,9,4):new Thickness(12,7,12,7);
        r["ControlHeight"]=s.Compact?29d:36d;
    }
}
