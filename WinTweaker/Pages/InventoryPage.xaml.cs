using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class InventoryPage : Page
{
    private readonly InventoryKind kind;
    private CancellationTokenSource? query;
    private string summary = "";
    private int selectionVersion;

    public InventoryPage(bool services) : this(services ? InventoryKind.Services : InventoryKind.Processes) { }

    private readonly ObservableCollection<InventoryProcess> processes = [];
    private bool paused;
    private bool ending;

    internal InventoryPage(InventoryKind kind, bool standalone = false)
    {
        this.kind = kind;
        InitializeComponent();
        Location.Visibility = Properties.Visibility = kind == InventoryKind.Processes ? Visibility.Visible : Visibility.Collapsed;
        Services.Visibility = kind == InventoryKind.Services ? Visibility.Visible : Visibility.Collapsed;
        switch (kind)
        {
            case InventoryKind.Processes:
                Heading.Text = L.T("Процессы");
                ProcessTools.Visibility = End.Visibility = Visibility.Visible;
                ReadOnlyLabel.Visibility = Visibility.Collapsed;
                if (standalone)
                {
                    Back.Visibility = Detach.Visibility = Visibility.Collapsed;
                    Pin.Visibility = Visibility.Visible;
                }
                Ram.ItemsSource = new[] { "Любая RAM", "≥ 100 МиБ", "≥ 500 МиБ", "≥ 1 ГиБ", "< 100 МиБ" }.Select(L.T).ToArray();
                Ram.SelectedIndex = 0;
                Ram.SelectionChanged += (_, _) => ApplyFilter();
                Filter.ItemsSource = new[] { "Все процессы", "Путь доступен", "Без пути" };
                Column("Процесс", "Name", 200);
                Column("PID", "Pid", 86);
                Column("CPU, %", "Cpu", 96, "N1");
                Column("RAM, МиБ", "Memory", 116, "N1");
                Column("Состояние", "Status", 132);
                Column("Владелец", "Owner", 166);
                Column("Потоки", "Threads", 98);
                Column("Запуск", "Start", 162, "g");
                break;
            case InventoryKind.Services:
                Heading.Text = L.T("Службы Windows");
                Filter.ItemsSource = new[] { "Все службы", "Работают", "Остановлены", "Запуск отключён" };
                Column("Название", "DisplayName", 252);
                Column("Состояние", "Status", 140);
                Column("Тип запуска", "Startup", 152);
                Column("Имя", "Name", 180);
                Column("Зависимости", "Dependencies", 202);
                Column("Описание", "Description", 340);
                break;
            case InventoryKind.Packages:
                Back.Content = L.T("‹ Приложения Windows");
                Heading.Text = L.T("AppX текущего пользователя");
                Filter.ItemsSource = new[] { "Все пакеты", "Приложения", "Платформы", "Статус кроме OK" };
                Column("Имя", "Name", 264);
                Column("Версия", "Version", 156);
                Column("Состояние", "Status", 124);
                Column("Издатель", "Publisher", 250);
                Column("Идентификатор", "FullName", 340);
                break;
        }
        Column("Путь", "Path", 380);
        Filter.ItemsSource = Filter.ItemsSource.Cast<string>().Select(L.T).ToArray();
        Filter.SelectedIndex = 0;
        Search.TextChanged += (_, _) => ApplyFilter();
        Filter.SelectionChanged += (_, _) => ApplyFilter();
        if (kind == InventoryKind.Processes)
        {
            Loaded += (_, _) => MonitorVisibility();
            IsVisibleChanged += (_, _) => MonitorVisibility();
            Unloaded += (_, _) => ProcessFeed.Unsubscribe(Receive);
        }
        else
        {
            Loaded += async (_, _) => await LoadAsync();
            Unloaded += (_, _) => { selectionVersion++; query?.Cancel(); };
        }
    }

    private void Column(string label, string property, double width, string? format = null)
    {
        var style = new Style(typeof(TextBlock));
        style.Setters.Add(new Setter(MarginProperty, new Thickness(8, 0, 6, 0)));
        style.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
        style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        Rows.Columns.Add(new DataGridTextColumn
        {
            Header = L.T(label), Width = width, SortMemberPath = property, ElementStyle = style,
            Binding = new Binding(property) { StringFormat = format, TargetNullValue = "—" }
        });
    }

    private void ApplyFilter()
    {
        if (Rows.ItemsSource == null || query != null) return;
        string text = Search.Text.Trim();
        int filter = Filter.SelectedIndex;
        int ram = Ram.SelectedIndex;
        Rows.Items.Filter = item => item is InventoryRow row && row.Matches(text, filter)
            && (row is not InventoryProcess p || p.MatchesMemory(ram));
        UpdateNotice();
    }

    private void UpdateNotice() =>
        Notice.Text = Rows.ItemsSource == null ? summary : $"{L.T("Показано")} · {Rows.Items.Count}   {summary}";

    private void MonitorVisibility()
    {
        if (IsLoaded && IsVisible && !paused)
        {
            if (Rows.ItemsSource == null) Notice.Text = L.T("Чтение данных Windows…");
            ProcessFeed.Subscribe(Receive);
        }
        else ProcessFeed.Unsubscribe(Receive);
    }

    private void Receive(InventoryProcess[]? rows, string? error)
    {
        if (rows == null || error != null) { Notice.Text = error; return; }
        var selected = Rows.SelectedItem as InventoryProcess;
        var scroll = Rows.Template?.FindName("DG_ScrollViewer", Rows) as ScrollViewer;
        var offset = scroll?.VerticalOffset ?? 0;
        var horizontal = scroll?.HorizontalOffset ?? 0;
        summary = $"{DateTime.Now:T} · {L.T("Автообновление каждые 3 с. RAM — рабочий набор.")}";
        // Keep a separate view per window. Both snapshots are ordered by name and PID.
        var keys = rows.Select(p => (p.Pid, p.Created, p.Name)).ToHashSet();
        for (int i = processes.Count - 1; i >= 0; i--)
        {
            var p = processes[i];
            if (!keys.Contains((p.Pid, p.Created, p.Name))) processes.RemoveAt(i);
        }
        for (int i = 0; i < rows.Length; i++)
        {
            var p = rows[i];
            if (i == processes.Count || processes[i].Pid != p.Pid) processes.Insert(i, p);
            else if (processes[i] != p) processes[i] = p;
        }
        if (Rows.ItemsSource == null)
        {
            Rows.ItemsSource = processes;
            ApplyFilter();
        }
        else UpdateNotice();
        if (selected != null && !ReferenceEquals(Rows.SelectedItem, selected))
            Rows.SelectedItem = Rows.Items.OfType<InventoryProcess>().FirstOrDefault(p =>
                p.Pid == selected.Pid && p.Created == selected.Created && p.Name == selected.Name);
        scroll?.ScrollToVerticalOffset(offset);
        scroll?.ScrollToHorizontalOffset(horizontal);
    }

    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        paused = !paused;
        Refresh.IsEnabled = !paused;
        Pause.Content = L.T(paused ? "Продолжить" : "Пауза");
        summary = paused ? L.T("Автообновление приостановлено.") : L.T("Чтение данных Windows…");
        UpdateNotice();
        MonitorVisibility();
    }

    private void Detach_Click(object sender, RoutedEventArgs e) => ProcessWindow.Open();

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is ProcessWindow window) window.Topmost = Pin.IsChecked == true;
    }

    private async void End_Click(object sender, RoutedEventArgs e)
    {
        if (ending || Rows.SelectedItem is not InventoryProcess { CanEnd: true } process) return;
        var title = L.T("Завершить процесс?");
        string prompt = $"{process.Name} · PID {process.Pid} · {process.Start:g}\n{process.Path}\n\n" +
            L.T("Принудительное завершение необратимо. Несохранённые данные могут быть потеряны.");
        if (AppDialogs.Show(Window.GetWindow(this), prompt, title, MessageBoxButton.OKCancel,
                MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        var completed = false;
        ending = true;
        End.IsEnabled = false;
        ActionNote.Visibility = Visibility.Visible;
        ActionNote.Text = L.T("Проверка процесса…");
        try
        {
            await Task.Run(() => ProcessInspection.End(process));
            completed = true;
            ActionNote.Text = $"{process.Name} · PID {process.Pid} · {L.T("Завершён")}";
        }
        catch (Exception ex) { ErrorLog.Write("Processes", "End", ex); ActionNote.Text = ex.Message; }
        finally
        {
            ending = false;
            End.IsEnabled = Rows.SelectedItem is InventoryProcess { CanEnd: true } row &&
                (!completed || row.Pid != process.Pid || row.Created != process.Created);
            if (!paused) ProcessFeed.Refresh();
        }
    }

    private async Task LoadAsync()
    {
        query?.Cancel();
        using var request = query = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var token = request.Token;
        Refresh.Content = L.T("Отменить");
        Rows.ItemsSource = null;
        Notice.Text = L.T("Чтение данных Windows…");
        try
        {
            var rows = await Task.Run(() => InventoryService.ReadAsync(kind, token), token).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            Rows.ItemsSource = rows;
            summary = $"{DateTime.Now:T} · {rows.Length}   " + L.T(kind == InventoryKind.Services
                ? "Аргументы запуска скрыты." : "Для размера выберите пакет.");
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException) ErrorLog.Write("Inventory", kind.ToString(), ex);
            if (query == request)
                Notice.Text = ex is OperationCanceledException ? L.T("Чтение отменено или истекло время ожидания.") : ex.Message;
        }
        finally
        {
            if (query == request)
            {
                query = null;
                Refresh.Content = L.T("Обновить");
                ApplyFilter();
            }
        }
    }

    private async void Rows_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var version = ++selectionVersion;
        var row = Rows.SelectedItem as InventoryRow;
        Details.Text = row?.Details ?? L.T("Выберите строку");
        Copy.IsEnabled = row != null;
        End.IsEnabled = !ending && row is InventoryProcess { CanEnd: true };
        End.ToolTip = End.IsEnabled ? null : L.T("Доступно только для обычных процессов текущего пользователя.");
        Location.IsEnabled = Properties.IsEnabled = row is InventoryProcess process && process.Path != "—";
        if (row is InventoryPackage package)
        {
            try
            {
                await Task.Delay(180);
                if (version != selectionVersion) return;
                var size = await Task.Run(() => WindowsAppsService.PackageSize(package.Path)).WaitAsync(TimeSpan.FromSeconds(4));
                if (version == selectionVersion) Details.Text += $"\n{L.T("Размер")} · {size}";
            }
            catch (Exception) { if (version == selectionVersion) Details.Text += "\n" + L.T("Размер недоступен"); }
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (kind == InventoryKind.Processes) ProcessFeed.Refresh();
        else if (query != null) query.Cancel();
        else await LoadAsync();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (NavigationService?.CanGoBack == true) NavigationService.GoBack();
        else NavigationService?.Navigate(new ToolsPage());
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Details.Text); }
        catch (Exception ex) { ErrorLog.Write("Inventory", kind.ToString(), ex); Notice.Text = ex.Message; }
    }

    private async void Location_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not InventoryProcess process) return;
        try { await Task.Run(() => InventoryService.OpenLocation(process)); }
        catch (Exception ex) { ErrorLog.Write("Inventory", kind.ToString(), ex); Notice.Text = ex.Message; }
    }

    private async void Properties_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not InventoryProcess process) return;
        try
        {
            var details = await Task.Run(() => InventoryService.FileDetails(process)).WaitAsync(TimeSpan.FromSeconds(8));
            if (IsLoaded && Rows.SelectedItem is InventoryProcess selected && selected.Pid == process.Pid &&
                selected.Created == process.Created && selected.Path == process.Path)
                AppDialogs.Show(Window.GetWindow(this), details, L.T("Свойства файла"), MessageBoxButton.OK, MessageBoxImage.None);
        }
        catch (Exception ex) { ErrorLog.Write("Inventory", kind.ToString(), ex); Notice.Text = ex.Message; }
    }

    private void Services_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            using var mmc = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mmc.exe"))
            {
                UseShellExecute = false, ArgumentList = { Path.Combine(Environment.SystemDirectory, "services.msc") }
            });
        }
        catch (Exception ex) { ErrorLog.Write("Inventory", kind.ToString(), ex); Notice.Text = ex.Message; }
    }
}