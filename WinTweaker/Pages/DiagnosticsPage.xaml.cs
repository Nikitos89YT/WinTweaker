using System.Windows;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class DiagnosticsPage : Page
{
    private CancellationTokenSource? active;
    private DiagnosticResult? current;
    private string Key => Section.SelectedIndex switch { 1 => "Associations", 2 => "Tasks", _ => "Keys" };

    public DiagnosticsPage()
    {
        InitializeComponent();
        Section.ItemsSource = new[] { "Переназначение клавиш", "Ассоциации файлов", "Библиотека планировщика" }.Select(L.T).ToArray();
        Section.SelectedIndex = 0;
        Section.SelectionChanged += async (_, _) => { if (IsLoaded) await LoadAsync(true); };
        Search.TextChanged += (_, _) => FilterRows();
        Filter.SelectionChanged += (_, _) => FilterRows();
        Loaded += async (_, _) => await LoadAsync(true);
        Unloaded += (_, _) => { active?.Cancel(); active = null; current = null; Rows.ItemsSource = null; };
    }

    public void ShowSection(string section)
    {
        Section.SelectedIndex = section switch { "Tasks" => 2, "Associations" => 1, _ => 0 };
        Search.Clear();
        Filter.SelectedIndex = 0;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (active != null) active.Cancel();
        else await LoadAsync(false);
    }

    private async Task LoadAsync(bool reset)
    {
        active?.Cancel();
        using var request = active = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var token = request.Token;
        string key = Key;
        current = null;
        Rows.ItemsSource = null;
        if (reset)
        {
            Search.Clear();
            string[] filters = key switch
            {
                "Tasks" => ["Все задания", "Отключена", "В очереди", "Готова", "Выполняется", "Неизвестно"],
                "Associations" => ["Все расширения", "Выбор пользователя", "Системный тип", "Тип не найден", "Недоступно"],
                _ => ["Все клавиши", "Переназначены", "Отключены"]
            };
            Filter.ItemsSource = filters.Select(L.T).ToArray();
            Filter.SelectedIndex = 0;
        }
        Refresh.Content = L.T("Отменить");
        Notice.Text = L.T("Чтение данных Windows…");
        Notice.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
        try
        {
            var result = await Task.Run(() => DiagnosticsService.ReadAsync(key, token), token).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if (request != active) return;
            current = result;
            if (result.Incomplete > 0) Notice.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
            FilterRows();
        }
        catch (Exception ex)
        {
            if (request != active) return;
            if (ex is not OperationCanceledException) ErrorLog.Write("Diagnostics", key, ex);
            Notice.Text = ex is OperationCanceledException ? L.T("Чтение отменено или истекло время ожидания.") : ex.Message;
            Notice.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush");
        }
        finally
        {
            if (request == active)
            {
                active = null;
                Refresh.Content = L.T("Обновить");
            }
        }
    }

    private void FilterRows()
    {
        if (current == null) return;
        var query = Search.Text.Trim();
        var group = Filter.SelectedIndex;
        Rows.ItemsSource = current.Rows.Where(r => r.Matches(query, group)).ToList();
        Notice.Text = $"{L.T("Показано")} · {Rows.Items.Count}/{current.Rows.Count}    {current.Hint}" +
            (current.Incomplete == 0 ? "" : $"  {L.T("Ошибок чтения")} · {current.Incomplete}");
        Rows.SelectedIndex = Rows.Items.Count == 0 ? -1 : 0;
        if (Rows.SelectedItem != null) Rows.ScrollIntoView(Rows.SelectedItem);
        else Show(null);
    }

    private void Choose(object sender, SelectionChangedEventArgs e) => Show(Rows.SelectedItem as DiagnosticEntry);

    private void Show(DiagnosticEntry? item)
    {
        ItemName.Text = item?.Title ?? "";
        Summary.Text = item?.Subtitle ?? "";
        Details.Text = item?.Details ?? "—";
        Scroll.ScrollToTop();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (NavigationService?.CanGoBack == true) NavigationService.GoBack();
        else NavigationService?.Navigate(new ToolsPage());
    }
}
