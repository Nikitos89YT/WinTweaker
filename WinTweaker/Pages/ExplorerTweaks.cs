using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class TweaksPage
{
    private sealed record ShellRow(ExplorerOption Option, Border Card, TextBlock State, WrapPanel Actions);
    private readonly List<ShellRow> shellRows = [];
    private CancellationTokenSource? shellRead;
    private bool shellWriting;

    public void FindTweak(string query, int category = 0)
    {
        Category.SelectedIndex = category;
        Search.Text = query;
        TweaksView.ScrollToTop();
    }

    private static TextBlock Label(string text, string style = "Hint")
    {
        var label = new TextBlock { Text = L.T(text), TextWrapping = TextWrapping.Wrap };
        label.SetResourceReference(StyleProperty, style);
        return label;
    }

    private void BuildShellRows()
    {
        foreach (var option in ExplorerSettings.Options)
        {
            var target = option.Target;
            var content = new StackPanel();
            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,8,0,0) };
            var title = Label(target.Title, "ItemTitle");
            var status = Label("Проверка…");
            var header = new DockPanel();
            if (option.InputHint == null)
            {
                actions.Margin = new Thickness(12,0,0,0);
                DockPanel.SetDock(actions, Dock.Right);
                header.Children.Add(actions);
            }
            var labels = new StackPanel();
            labels.Children.Add(title);
            labels.Children.Add(status);
            header.Children.Add(labels);
            content.Children.Add(header);
            content.Children.Add(Label(option.Description));
            var risk = option.Caution ? "Средний риск" : "Низкий риск";
            content.Children.Add(Label($"{option.Versions}   ·   {L.T(risk)}   ·   {L.T(target.FollowUp)}"));
            if (option.InputHint != null) content.Children.Add(actions);
            var card = new Border { Child = content, Margin = new Thickness(0,0,0,8) };
            card.SetResourceReference(StyleProperty, "CardStyle");
            shellRows.Add(new(option, card, status, actions));
            (target.Category == ExplorerSettings.Explorer ? ExplorerRows : PersonalRows).Children.Add(card);
        }
    }

    private bool FilterShellRows(string query)
    {
        bool explorer = false, personal = false;
        foreach (var row in shellRows)
        {
            var target = row.Option.Target;
            bool isExplorer = target.Category == ExplorerSettings.Explorer;
            string keywords = $"{target.Title} {target.Category} {row.Option.Description} {target.Id} {target.Scope} {target.FollowUp}";
            bool match = (Category.SelectedIndex == 0 || Category.SelectedIndex == (isExplorer ? 3 : 4)) &&
                         (keywords.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                          L.T(target.Title).Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                          L.T(row.Option.Description).Contains(query, StringComparison.CurrentCultureIgnoreCase));
            row.Card.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match && isExplorer) explorer = true;
            if (match && !isExplorer) personal = true;
        }
        ExplorerGroup.Visibility = explorer ? Visibility.Visible : Visibility.Collapsed;
        PersonalGroup.Visibility = personal ? Visibility.Visible : Visibility.Collapsed;
        ShellPanel.Visibility = explorer || personal ? Visibility.Visible : Visibility.Collapsed;
        return explorer || personal;
    }

    private void CancelShellRead() => shellRead?.Cancel();

    private async void RefreshShell_Click(object sender, RoutedEventArgs args) => await RefreshShellAsync();

    private async void RestartShell_Click(object sender, RoutedEventArgs args)
    {
        ShellPanel.IsEnabled = false;
        try { await ExplorerRestart.ConfirmAsync(); }
        finally { ShellPanel.IsEnabled = true; }
        if (IsLoaded && TweaksView.IsVisible) await RefreshShellAsync();
    }

    private async Task RefreshShellAsync(ChangeResult? last = null)
    {
        if (shellWriting) return;
        CancelShellRead();
        using var source = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        shellRead = source;
        var token = source.Token;
        ShellStatus.Text = L.T("Чтение параметров…");
        ShellStatus.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
        foreach (var row in shellRows) row.Actions.IsEnabled = false;
        try
        {
            var states = await Task.Run(() => ExplorerSettings.ReadStates(token), token).WaitAsync(token);
            for (int i = 0; i < shellRows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var row = shellRows[i];
                var state = states[i];
                row.Actions.Children.Clear();
                row.State.Text = L.T(state.Text);
                row.State.SetResourceReference(TextBlock.ForegroundProperty, state.Enabled ? "AccentText" : "WarningBrush");
                row.Actions.IsEnabled = state.Enabled;
                if (state.Enabled) BuildEditor(row, state.Value);
            }
            ShellStatus.Text = L.T(last?.Message ?? "Проверяются сохранённые параметры. Оболочка может применять их после обновления.");
            ShellStatus.SetResourceReference(TextBlock.ForegroundProperty,
                last == null ? "ThemeMuted" : last.Success ? "SuccessBrush" : "DangerBrush");
        }
        catch (Exception ex)
        {
            if (source != shellRead) return;
            ShellStatus.Text = L.T(ex is OperationCanceledException ? "Чтение прервано. Обновите значения." : ex.Message);
            ShellStatus.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        }
        finally { if (source == shellRead) shellRead = null; }
    }

    private void BuildEditor(ShellRow row, object? current)
    {
        var option = row.Option;
        var target = option.Target;

        void Add(string label, Func<object?> getValue)
        {
            var button = new Button { Content = L.T(label), Margin = new Thickness(4,0,0,0) };
            AutomationProperties.SetName(button, $"{L.T(label)} · {L.T(target.Title)}");
            button.Click += async (_, _) =>
            {
                try { await ApplyShellAsync(option, current, getValue()); }
                catch (Exception ex) { AppDialogs.Show(L.T(ex.Message), L.T(target.Title), MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            row.Actions.Children.Add(button);
        }

        if (option.InputHint == null)
        {
            if (!Equals(current, option.On)) Add("Включить", () => option.On);
            if (!Equals(current, option.Off)) Add("Выключить", () => option.Off);
            return;
        }

        var input = new TextBox
        {
            Tag = L.T(option.InputHint), Text = ExplorerSettings.ToInput(target.Id, current), Width = target.Id == "F147" ? 242 : 120,
            MaxLength = target.Id == "F147" ? 80 : target.Id == "F148" ? 7 : 4, VerticalAlignment = VerticalAlignment.Center
        };
        input.SetResourceReference(StyleProperty, "SearchInput");
        input.SetResourceReference(TextBox.SelectionBrushProperty, "AccentBrush");
        AutomationProperties.SetName(input, $"{L.T(target.Title)} · {L.T(option.InputHint)}");
        if (target.Id == "F148")
        {
            foreach (var hex in new[] { "#818CF8", "#2477E6", "#9866E8", "#DE4967", "#16966C", "#0C96AA", "#DF871C", "#727887" })
            {
                var swatch = new Button
                {
                    ToolTip = hex, Width = 32, Height = 32, Padding = new Thickness(0), Margin = new Thickness(0,0,6,0),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))
                };
                AutomationProperties.SetName(swatch, string.Format(L.T("Выбрать {0}"),hex));
                swatch.Click += (_, _) => input.Text = hex;
                row.Actions.Children.Add(swatch);
            }
        }
        row.Actions.Children.Add(input);
        Add("Применить", () => ExplorerSettings.ParseInput(target.Id, input.Text));
    }

    private async Task ApplyShellAsync(ExplorerOption option, object? expected, object? desired)
    {
        if (shellWriting || Equals(expected, desired)) return;
        var target = option.Target;
        var message = $"{L.T(option.Description)}\n\n{L.T(target.Scope)}\n{L.T(option.Describe(expected))} → {L.T(option.Describe(desired))}\n\n" +
                      string.Format(L.T("После изменения: {0}.\nОткат параметра будет доступен в разделе «Восстановление»."), L.T(target.FollowUp));
        if (AppDialogs.Show(message, L.T(target.Title), MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel) != MessageBoxResult.OK) return;

        shellWriting = true;
        ShellPanel.IsEnabled = false;
        ChangeResult result;
        try
        {
            if (!await PrepareTweakAsync() || !IsLoaded || !TweaksView.IsVisible) return;
            result = await ChangeHistory.ApplyAsync(target, expected, desired);
        }
        finally
        {
            shellWriting = false;
            ShellPanel.IsEnabled = true;
        }
        if (!IsLoaded || !TweaksView.IsVisible) return;
        await RefreshShellAsync(result);
        if (IsLoaded && TweaksView.IsVisible)
            AppDialogs.Show(L.T(result.Message), L.T(target.Title), MessageBoxButton.OK,
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
