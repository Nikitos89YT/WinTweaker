using System.Windows;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Components;

public partial class UnlockerCard : UserControl
{
    public UnlockerCard() => InitializeComponent();

    internal static string Label(PolicyState state) => state switch
    {
        PolicyState.Missing => L.T("Ограничение не задано"),
        PolicyState.Disabled => L.T("Выключено"),
        PolicyState.Restricted => L.T("Ограничение"),
        PolicyState.Detected => L.T("Обнаружено"),
        PolicyState.Unknown => L.T("Неизвестно"),
        PolicyState.Denied => L.T("Нет доступа"),
        PolicyState.Unsupported => L.T("Не поддерживается"),
        _ => L.T("Ошибка чтения")
    };

    private readonly List<(PolicyFinding Row, string Recovery, TestAction Action, TextBlock Line)> _items = [];

    private static string StatusBrush(PolicyFinding row) =>
        row.Conflict || row.State == PolicyState.Restricted ? "WarningBrush" :
        row.State is PolicyState.Denied or PolicyState.Error ? "DangerBrush" :
        row.State == PolicyState.Detected ? "InfoBrush" : "ThemeMuted";

    private static TextBlock Text(string text, string brush = "ThemeText", bool bold = false)
    {
        var line = new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
            FontSize = 13, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };
        line.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return line;
    }

    internal void SetFindings(IReadOnlyList<(PolicyFinding Row, string Recovery, TestAction Action)> items)
    {
        var rule = items[0].Row.Rule;
        TitleText.Text = L.T(rule.Title);
        GlyphText.Text = rule.Id switch
        {
            "POL-01" => "\uE9D9", "POL-03" => "\uE756", "F401" or "F402" => "\uE943",
            "POL-06" => "\uE768", "POL-05" => "\uE713", _ => "\uE8B7"
        };
        DescriptionText.Text = $"{rule.Id}   ·   {rule.ValueName}";
        foreach (var (row, recovery, action) in items)
        {
            string conflict = row.Conflict ? L.T("  ·  Возможный конфликт") : "";
            var line = Text($"{row.Scope}   ·   {Label(row.State)}{conflict}", StatusBrush(row), row.Attention);
            Scopes.Children.Add(line);
            _items.Add((row, recovery, action, line));
        }
    }

    private bool canUnlock;

    internal void EnableUnlock(RoutedEventHandler handler)
    {
        canUnlock = true;
        UnlockButton.Click += handler;
    }

    internal void FilterScopes(Func<PolicyFinding, bool> matches)
    {
        foreach (var item in _items)
            item.Line.Visibility = matches(item.Row) ? Visibility.Visible : Visibility.Collapsed;
        UnlockButton.Visibility = canUnlock && _items.Any(i => i.Row.Scope == PolicyScope.HKCU &&
            i.Line.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        Visibility = _items.Any(item => item.Line.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
    }

    public event RoutedEventHandler? ActionClicked;

    private void ActionButton_Click(object sender, RoutedEventArgs e)
    {
        var visible = _items.Where(item => item.Line.Visibility == Visibility.Visible).ToArray();
        if (visible.Length == 0) return;
        var rule = visible[0].Row.Rule;
        var dialog = new Window
        {
            Title = L.T(rule.Title), Owner = Window.GetWindow(this), Width = Math.Min(570, SystemParameters.WorkArea.Width),
            SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false
        };
        dialog.SetResourceReference(BackgroundProperty, "ThemeWindow");
        dialog.SetResourceReference(ForegroundProperty, "ThemeText");
        var root = new DockPanel { Margin = new Thickness(20) };
        var close = new Button
        {
            Content = L.T("Закрыть"), IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right,
            MinWidth = 100, Margin = new Thickness(0, 16, 0, 0)
        };
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);
        var body = new StackPanel();
        var heading = Text(L.T(rule.Title));
        heading.SetResourceReference(StyleProperty, "SectionTitle");
        heading.ClearValue(FontSizeProperty);
        heading.ClearValue(FontWeightProperty);
        body.Children.Add(heading);
        body.Children.Add(Text(L.T(rule.Description)));
        body.Children.Add(Text(L.T("Ветвь реестра показывает область действия. По ней нельзя установить, кто задал ограничение."), "ThemeMuted"));
        foreach (var (row, recovery, action, _) in visible)
        {
            var group = new StackPanel();
            var card = new Border { Child = group, Margin = new Thickness(0, 12, 0, 0) };
            card.SetResourceReference(StyleProperty, "CardStyle");
            string scope = row.Scope == PolicyScope.HKCU ? L.T("Текущий пользователь") : L.T("Весь компьютер");
            group.Children.Add(Text($"{row.Scope}   ·   {scope}", "ThemeText", true));
            group.Children.Add(Text(Label(row.State), StatusBrush(row), true));
            group.Children.Add(Text(row.Location, "ThemeMuted"));
            group.Children.Add(Text(row.Detail));
            if (row.Conflict)
                group.Children.Add(Text(L.T("Данные HKCU и HKLM различаются. Итоговое ограничение неизвестно."), "WarningBrush"));
            group.Children.Add(Text(recovery, "ThemeMuted"));
            if (action == TestAction.Restore)
            {
                var button = new Button
                {
                    Name = "TestButton", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
                    Content = L.T("Восстановить после теста…")
                };
                button.SetResourceReference(StyleProperty, "PrimaryButton");
                button.Click += (_, _) => dialog.DialogResult = true;
                group.Children.Add(button);
            }
            body.Children.Add(card);
        }
        root.Children.Add(new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = SystemParameters.WorkArea.Height * .70
        });
        dialog.Content = root;
        if (dialog.ShowDialog() == true) ActionClicked?.Invoke(this, e);
    }
}
