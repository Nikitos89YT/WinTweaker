using System.Windows.Controls;
using System.Windows;

namespace WinTweaker.Services;

internal static class AppDialogs
{
    public static MessageBoxResult Show(string text, string title, MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
        => Show(null, text, title, buttons, icon, defaultResult);

    public static MessageBoxResult Show(Window? owner, string text, string title, MessageBoxButton buttons,
        MessageBoxImage icon, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        if (icon == MessageBoxImage.Error) ErrorLog.Write("UI",nameof(AppDialogs),null);
        text = L.T(text);
        title = L.T(title);
        if (buttons == MessageBoxButton.YesNo && !SettingsService.Current.ConfirmDangerousActions)
            return MessageBoxResult.Yes;
        if (buttons == MessageBoxButton.OK && icon == MessageBoxImage.Information && !SettingsService.Current.ShowNotifications)
            return MessageBoxResult.OK;
        if (Application.Current?.MainWindow is MainWindow main && main.IsVisible && main.Dispatcher.CheckAccess())
        {
            if (buttons == MessageBoxButton.OK && icon == MessageBoxImage.Information && text.Length < 150)
            {
                main.Notify(text);
                return MessageBoxResult.OK;
            }
            if (buttons is MessageBoxButton.OK or MessageBoxButton.YesNo or MessageBoxButton.OKCancel)
                return Modal(owner ?? main, text, title, buttons, icon, defaultResult);
        }
        return owner is null ? MessageBox.Show(text, title, buttons, icon, defaultResult)
            : MessageBox.Show(owner, text, title, buttons, icon, defaultResult);
    }

    private static MessageBoxResult Modal(Window owner, string text, string title, MessageBoxButton buttons,
        MessageBoxImage icon, MessageBoxResult defaultResult)
    {
        bool confirm = buttons != MessageBoxButton.OK;
        bool yes = buttons == MessageBoxButton.YesNo;
        var result = !confirm ? MessageBoxResult.OK : yes ? MessageBoxResult.No : MessageBoxResult.Cancel;
        var dialog = new Window { Owner=owner, Title=title, Width=460, SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize };
        dialog.SetResourceReference(Window.BackgroundProperty,"ThemeCard");
        dialog.SetResourceReference(Window.ForegroundProperty,"ThemeText");
        var content=new StackPanel{Margin=new Thickness(22)};
        var heading=new TextBlock{Text=title,FontSize=18,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
        heading.SetResourceReference(TextBlock.ForegroundProperty,icon==MessageBoxImage.Error?"DangerBrush":icon==MessageBoxImage.Warning?"WarningBrush":"AccentText");
        content.Children.Add(heading);
        content.Children.Add(new ScrollViewer{MaxHeight=320,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,12,0,20),
            Content=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=14}});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        void Add(string label,MessageBoxResult choice,bool primary){
            var b=new Button{Content=label,MinWidth=96,Margin=new Thickness(8,0,0,0),IsDefault=choice==defaultResult || (!confirm && primary),IsCancel=!primary};
            if(primary)b.SetResourceReference(Button.StyleProperty,confirm?"DangerButton":"PrimaryButton");
            b.Click+=(_,_)=>{result=choice;dialog.Close();};
            actions.Children.Add(b);
        }
        if(confirm)Add(yes?L.T("Нет"):L.T("Отмена"),result,false);
        Add(yes?L.T("Да"):L.T("ОК"),yes?MessageBoxResult.Yes:MessageBoxResult.OK,true);
        content.Children.Add(actions);
        dialog.Content=content;
        dialog.ShowDialog();
        return result;
    }
}
