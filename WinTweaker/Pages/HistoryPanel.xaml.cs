using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class HistoryPanel : UserControl
{
    private HistoryList history = new([],0);
    public HistoryPanel()
    {
        InitializeComponent();
        Loaded += Reload;
    }

    private async void Reload(object sender, RoutedEventArgs e) => await Refresh();

    private async Task Refresh(Func<Task<ChangeResult>>? action = null)
    {
        if (!IsEnabled) return;
        IsEnabled = false;
        try
        {
            var outcome = action == null ? null : await action();
            Status.Text = L.T(outcome?.Message ?? "");
            Status.SetResourceReference(TextBlock.ForegroundProperty, outcome?.Success == true ? "SuccessBrush" : "WarningBrush");
            history = await ChangeHistory.ListAsync();
            var actions = PendingAction.From(history.Entries).ToList();
            Pending.ItemsSource = actions;
            FollowUps.Header = L.T("Ожидающие действия") + $" · {actions.Count}";
            FollowUps.IsEnabled = actions.Count > 0;
            SetFilter(Category, "Все категории", history.Entries.Select(x => x.DisplayCategory));
            SetFilter(Result, "Все результаты", history.Entries.Select(x => x.DisplayResult));
            ShowRows();
        }
        catch (Exception ex)
        {
            Status.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            Status.Text = L.T("Не удалось обработать историю. ") + ex.Message;
        }
        finally { IsEnabled = true; }
    }

    private static void SetFilter(ComboBox box, string label, IEnumerable<string> values)
    {
        var previous = box.SelectedItem as string;
        var options = values.Distinct().Order().Prepend(L.T(label)).ToList();
        box.ItemsSource = options;
        box.SelectedIndex = previous != null ? Math.Max(0,options.IndexOf(previous)) : 0;
    }

    private void Filter(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && IsEnabled) ShowRows();
    }

    private void PickPending(object sender, SelectionChangedEventArgs args)
    {
        if (Pending.SelectedItem is not PendingAction item) return;
        Result.SelectedIndex = Category.SelectedIndex = 0;
        Query.Text = item.Entry.Id.ToString();
        Pending.SelectedIndex = -1;
    }

    private void ShowRows()
    {
        var rows = history.Entries.Where(r => (Category.SelectedIndex <= 0 || r.DisplayCategory == Category.SelectedItem as string) &&
            (Result.SelectedIndex <= 0 || r.DisplayResult == Result.SelectedItem as string) &&
            $"{r.DisplayTitle} {r.Title} {r.Feature} {r.Scope} {r.Id}".Contains(Query.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToList();
        Summary.Text = L.F($"Найдено {rows.Count} из {history.Entries.Count}") +
            (history.Damaged > 0 ? L.F($" · Недоступных или повреждённых записей пропущено {history.Damaged}") : "");
        Rows.ItemsSource = rows;
        Rows.SelectedIndex = rows.Count > 0 ? 0 : -1;
        Rows.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string Value(ChangeEntry row, Snapshot snapshot) =>
        !row.Reversible && snapshot.Decode() is string status ? L.T(status) : snapshot.ToString();

    private void Choose(object sender, SelectionChangedEventArgs e)
    {
        var row = Rows.SelectedItem as ChangeEntry;
        Undo.IsEnabled = row?.CanUndo == true;
        Details.Text = row == null ? "" :
            row.Unlocks is { } items ? string.Join("\n", items.Select(x =>
                $"{x.Label} · DWORD {x.Value} → {L.T("Отсутствует")} · {L.T(x.Status)}")) + "\n" + L.T(row.FollowUp) :
            L.F($"{row.Feature} · {row.DisplayScope}\nБыло: {Value(row,row.Before)}\nВыбрано: {Value(row,row.After)}\n") +
            L.F($"Запись: {L.T(row.Apply)} · Проверка: {L.T(row.Verification)}") +
            (row.Undo.Length > 0 ? L.F($" · Откат: {L.T(row.Undo)}") : "") +
            (row.Reversible ? "" : L.T(" · Без отката")) + $"\n{L.T(row.FollowUp)}";
    }

    private static bool Confirm(string text, string title) => AppDialogs.Show(text, title,
        MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK;

    private async void Restore(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is ChangeEntry row && row.CanUndo &&
            Confirm(row.Unlocks is { } items
                ? L.T("Вернуть ограничения? Это может снова заблокировать доступ. Изменённые извне значения будут пропущены.") +
                  "\n\n" + string.Join("\n", items.Where(x => x.PendingUndo).Select(x => $"{x.Label} → DWORD {x.Value}"))
                : L.F($"{row.DisplayTitle}\n{row.After} → {row.Before}\n{L.T(row.FollowUp)}\nПри несовпадении текущего значения запись будет отменена."), L.T("Восстановить параметр?")))
            await Refresh(() => ChangeHistory.RestoreAsync(row.Id));
    }

    private async void Clear(object sender, RoutedEventArgs e)
    {
        if (Confirm(L.T("Удалить все записи, включая скрытые фильтрами и повреждённые? Настройки останутся без изменений. Восстановить их из этого журнала будет невозможно."), L.T("Очистить историю?")))
            await Refresh(ChangeHistory.ClearAsync);
    }

    private async void Export(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { FileName="WinTweaker-history.json", Filter="JSON (*.json)|*.json",
            Title=L.T("Экспорт всей доступной истории без шифрования") };
        if (dialog.ShowDialog() != true) return;
        await Refresh(async () =>
        {
            var data = await ChangeHistory.ListAsync();
            await File.WriteAllTextAsync(dialog.FileName, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented=true }));
            return new(true, L.F($"Экспортировано записей: {data.Entries.Count}. Пропущено: {data.Damaged}."));
        });
    }
}