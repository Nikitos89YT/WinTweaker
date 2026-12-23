using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WinTweaker.Models;
using WinTweaker.Services;

namespace WinTweaker.Pages
{
    public partial class StartupPage : Page
    {
        private StartupItem? _selectedItem;
        private bool _changingTask;

        public StartupPage()
        {
            InitializeComponent();

            FindEntry.TextChanged += (_,_) => FilterItems();
            StatusFilter.SelectionChanged += (_,_) => FilterItems();
            StartupDataGrid.PreviewMouseRightButtonDown += (_,e) => {
                if (e.OriginalSource is DependencyObject source &&
                    ItemsControl.ContainerFromElement(StartupDataGrid, source) is DataGridRow row)
                    StartupDataGrid.SelectedItem = row.Item;
            };
            Loaded += StartupPage_Loaded;
            StartupDataGrid.ColumnReordered += (_, _) => SaveColumnLayout();
            StartupDataGrid.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,
                new System.Windows.Controls.Primitives.DragCompletedEventHandler((_, _) => SaveColumnLayout()), true);
            Unloaded += (_, _) => { _loading?.Cancel(); SaveColumnLayout(); };
        }

        // =========================================================
        // PAGE LOAD
        // =========================================================

        private void StartupPage_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            RestoreColumnLayout();
            LoadStartupItems();
        }

        // =========================================================
        // LOAD STARTUP ITEMS
        // =========================================================

        private static string ColumnLayoutPath => Path.Combine(
            Path.GetDirectoryName(SettingsService.GetSettingsFilePath())!, "startup-columns.json");

        private sealed record ColumnLayout(double[] Widths, int[] Order);

        private void RestoreColumnLayout()
        {
            try
            {
                if (!File.Exists(ColumnLayoutPath)) return;
                var layout = System.Text.Json.JsonSerializer.Deserialize<ColumnLayout>(File.ReadAllText(ColumnLayoutPath));
                var columns = StartupDataGrid.Columns;
                if (layout == null) return;
                if (SettingsService.Current.SaveStartupColumns && layout.Widths?.Length == columns.Count &&
                    layout.Widths.All(w => double.IsFinite(w) && w > 0))
                    for (int i = 0; i < columns.Count; i++) columns[i].Width = layout.Widths[i];
                if (SettingsService.Current.SaveStartupColumnOrder && layout.Order?.Length == columns.Count &&
                    layout.Order.Order().SequenceEqual(Enumerable.Range(0, columns.Count)))
                    foreach (int i in Enumerable.Range(0, columns.Count).OrderBy(i => layout.Order[i]))
                        columns[i].DisplayIndex = layout.Order[i];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        }

        private void SaveColumnLayout()
        {
            var settings = SettingsService.Current;
            if (!settings.SaveStartupColumns && !settings.SaveStartupColumnOrder) return;
            var columns = StartupDataGrid.Columns;
            var layout = new ColumnLayout(
                settings.SaveStartupColumns ? columns.Select(c => c.ActualWidth).ToArray() : [],
                settings.SaveStartupColumnOrder ? columns.Select(c => c.DisplayIndex).ToArray() : []);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ColumnLayoutPath)!);
                File.WriteAllText(ColumnLayoutPath, System.Text.Json.JsonSerializer.Serialize(layout));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        private void FilterItems()
        {
            if (StartupDataGrid.ItemsSource == null) return;
            string query = FindEntry.Text.Trim();
            int status = StatusFilter.SelectedIndex;
            StartupDataGrid.Items.Filter = x => x is StartupItem i && i.Matches(query, status);
        }

        private CancellationTokenSource? _loading;
        private async void LoadStartupItems(
            string? selectedName = null, string? location = null, int logonIndex = 0)
        {
            _loading?.Cancel();
            using var request = _loading = new CancellationTokenSource();
            var token = request.Token;
            bool system = SettingsService.Current.ShowSystemStartupItems;
            StartupDataGrid.IsEnabled = false;
            ToggleStartupButton.IsEnabled = false;
            TaskNotice.Text = system ? L.T("Чтение автозагрузки…") : L.T("Системные записи и задания скрыты в настройках.");
            try
            {
                var items = await Task.Run(() => {
                    var list = StartupService.GetStartupItems();
                    if (system) list.AddRange(StartupSystemService.GetWinlogonItems().Select(ConvertSystemItem));
                    return list;
                }, token);
                token.ThrowIfCancellationRequested();
                var entries = new System.Collections.ObjectModel.ObservableCollection<StartupItem>(items);
                StartupDataGrid.ItemsSource = entries;
                FilterItems();
                StartupDataGrid.IsEnabled = true;
                SelectEntry(items, selectedName, location, logonIndex);
                if (!system) return;

                // Do not delay registry and folder entries while Task Scheduler responds.
                TaskNotice.Text = L.T("Чтение заданий при входе…");
                try
                {
                    var tasks = await Task.Run(() => StartupSystemService.GetLogonTasksAsync(token), token);
                    token.ThrowIfCancellationRequested();
                    foreach (var task in tasks) entries.Add(ConvertSystemItem(task));
                    TaskNotice.Text = L.F($"Триггеры входа · {tasks.Count}. Аргументы действий скрыты. Выберите строку для просмотра сведений.");
                    if (StartupDataGrid.SelectedItem == null || logonIndex > 0)
                        SelectEntry(entries, selectedName, location, logonIndex);
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    TaskNotice.Text = L.F($"Не удалось прочитать задания. {ex.Message}");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    StartupDataGrid.ItemsSource = null;
                    TaskNotice.Text = L.F($"Ошибка чтения автозагрузки. {ex.Message}");
                }
            }
            finally
            {
                if (_loading == request)
                {
                    _loading = null;
                    StartupDataGrid.IsEnabled = true;
                    UpdateDetails();
                }
            }
        }

        private void SelectEntry(IEnumerable<StartupItem> items, string? selectedName, string? location, int logonIndex)
        {
            // RESTORE SELECTION
            // =====================================================

            if (!string.IsNullOrWhiteSpace(selectedName))
            {
                var itemToSelect =
                    items.FirstOrDefault(
                        x => (location == null || (x.Location == location && x.LogonIndex == logonIndex)) && x.Name.Equals(
                            selectedName,
                            StringComparison.OrdinalIgnoreCase));

                if (itemToSelect != null && StartupDataGrid.Items.Contains(itemToSelect))
                {
                    StartupDataGrid.SelectedItem =
                        itemToSelect;

                    StartupDataGrid.ScrollIntoView(
                        itemToSelect);
                }
            }

            // Если ничего не выбрано —
            // автоматически выбираем первую запись.
            if (StartupDataGrid.SelectedItem == null &&
                StartupDataGrid.Items.Count > 0)
            {
                StartupDataGrid.SelectedIndex = 0;
            }

            UpdateDetails();
        }

        // =========================================================
        // SYSTEM ITEM → STARTUP ITEM
        // =========================================================

        private static StartupItem ConvertSystemItem(
            StartupSystemItem systemItem)
        {
            return new StartupItem
            {
                Name =
                    systemItem.Name,

                Command =
                    systemItem.Value,

                Source =
                    systemItem.Source,

                Location =
                    systemItem.Location,

                // Системные записи нельзя включать/выключать
                // через обычный механизм StartupApproved.
                IsEnabled = systemItem.Enabled,
                LogonIndex = systemItem.LogonIndex,
                TaskDetails = systemItem.Details,
                TaskState = systemItem.TaskState,

                ItemType =
                    systemItem.IsCritical
                        ? L.T("Системный")
                        : L.T("Событие входа"),

                // Эти поля для системных записей
                // не используются, но оставляем
                // пустыми строками, чтобы не ломать
                // существующую модель StartupItem.
                RegistryRoot =
                    "",

                RegistrySubKey =
                    "",

                RegistryValueName =
                    "",

                RegistryValueKind =
                    0,

                StartupApprovedSubKey =
                    "",

                OriginalPath =
                    systemItem.Value,

                CanToggle = systemItem.CanEdit
            };
        }

        // =========================================================
        // SELECTION
        // =========================================================

        private void StartupDataGrid_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            UpdateDetails();
        }

        private void UpdateDetails()
        {
            _selectedItem =
                StartupDataGrid.SelectedItem
                as StartupItem;

            if (_selectedItem == null)
            {
                SelectedNameText.Text =
                    L.T("Ничего не выбрано");

                SelectedSourceText.Text =
                    "";

                SelectedLocationText.Text =
                    "";

                SelectedCommandText.Text =
                    "";

                ToggleStartupButton.IsEnabled =
                    false;

                ToggleStartupButton.Content =
                    L.T("Отключить");

                return;
            }

            // =====================================================
            // DETAILS
            // =====================================================

            SelectedNameText.Text =
                _selectedItem.Name;

            SelectedSourceText.Text =
                _selectedItem.DisplaySource;

            SelectedLocationText.Text =
                _selectedItem.Location;

            SelectedCommandText.Text = _selectedItem.LogonIndex > 0 ? _selectedItem.TaskDetails : _selectedItem.Command;
            SelectedCommandText.ScrollToHome();

            // =====================================================
            // TOGGLE BUTTON
            // =====================================================

            ToggleStartupButton.IsEnabled = !_changingTask && (_selectedItem.CanToggle || _selectedItem.IsLegacy);
            if (_selectedItem.IsLegacy)
            {
                ToggleStartupButton.Content = L.T("Перенести");
                ToggleStartupButton.ToolTip = L.T("Перенести из старой версии, оставив автозапуск отключённым");
                return;
            }

            if (_selectedItem.CanToggle)
            {
                ToggleStartupButton.ToolTip = _selectedItem.LogonIndex > 0 ? L.T("Переключить выбранный триггер входа") : null;
                ToggleStartupButton.Content =
                    _selectedItem.IsEnabled
                        ? L.T("Отключить")
                        : L.T("Включить");
            }
            else
            {
                ToggleStartupButton.Content =
                    L.T("Системная запись");
            }
        }

        // =========================================================
        // ENABLE / DISABLE
        // =========================================================

        private async void ToggleStartupButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var item = _selectedItem;
            if (_changingTask || item == null)
                return;

            if (item.IsLegacy)
            {
                if (AppDialogs.Show(L.F($"Перенести «{item.Name}» в Run? Автозапуск останется отключённым."),
                        L.T("Автозагрузка"), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel)
                    != MessageBoxResult.OK) return;
                try { StartupService.MigrateLegacyEntry(item); }
                catch (Exception ex) { AppDialogs.Show(ex.Message, L.T("Автозагрузка"), MessageBoxButton.OK, MessageBoxImage.Error); }
                LoadStartupItems(item.Name);
                return;
            }

            // Системные записи здесь специально защищены.
            if (!item.CanToggle)
            {
                AppDialogs.Show(
                    L.T("Эта запись является системной ") +
                    L.T("и не может быть отключена из WinTweaker."),
                    L.T("Автозагрузка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                return;
            }

            string itemName =
                item.Name;

            bool currentlyEnabled =
                item.IsEnabled;

            string action =
                currentlyEnabled
                    ? L.T("отключить")
                    : L.T("включить");

            MessageBoxResult confirmation =
                AppDialogs.Show(
                    L.F($"Подтвердите действие · {action} запись\n\n{itemName}") +
                    (item.LogonIndex > 0 ? L.F($"\n{item.Location}\nТриггер входа №{item.LogonIndex}") : ""),
                    L.T("Автозагрузка"),
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Question, MessageBoxResult.Cancel);

            if (confirmation !=
                MessageBoxResult.OK)
            {
                return;
            }

            if (item.LogonIndex > 0)
            {
                try
                {
                    _changingTask = true;
                    ToggleStartupButton.IsEnabled = false;
                    await Task.Run(() => StartupSystemService.SetLogonEnabled(item.Location, item.LogonIndex, !currentlyEnabled));
                }
                catch (Exception ex)
                {
                    AppDialogs.Show(L.F($"Не удалось изменить запуск при входе. {ex.Message}"), L.T("Автозагрузка"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally { _changingTask = false; }
                if (IsLoaded) LoadStartupItems(itemName, item.Location, item.LogonIndex);
                return;
            }

            bool success;

            if (currentlyEnabled)
            {
                success =
                    StartupService.Disable(
                        item);
            }
            else
            {
                success =
                    StartupService.Enable(
                        item);
            }

            if (!success)
            {
                AppDialogs.Show(
                    L.F($"Не удалось {action} запись:\n\n") +
                    itemName,
                    L.T("Автозагрузка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            // После изменения перезагружаем таблицу
            // и возвращаем выбор.
            LoadStartupItems(
                itemName);
        }

        // =========================================================
        // REFRESH
        // =========================================================

        private void RefreshButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            LoadStartupItems(_selectedItem?.Name, _selectedItem?.Location, _selectedItem?.LogonIndex ?? 0);
        }

        // =========================================================
        // OPEN STARTUP FOLDER
        // =========================================================

        private void OpenStartupFolderButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                string startupFolder =
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.Startup);

                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo
                    {
                        FileName =
                            startupFolder,

                        UseShellExecute =
                            true
                    });
            }
            catch
            {
                AppDialogs.Show(
                    L.T("Не удалось открыть папку автозагрузки."),
                    L.T("Автозагрузка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // =========================================================
        // COPY COMMAND
        // =========================================================

        private void CopyCommandButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_selectedItem == null)
                return;

            if (string.IsNullOrWhiteSpace(
                    _selectedItem.Command))
            {
                return;
            }

            try
            {
                Clipboard.SetText(
                    _selectedItem.Command);
            }
            catch
            {
                AppDialogs.Show(
                    L.T("Не удалось скопировать команду."),
                    L.T("Автозагрузка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // =========================================================
        // OPEN LOCATION
        // =========================================================

        private void OpenLocationButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_selectedItem == null)
                return;

            try
            {
                // =================================================
                // WINLOGON
                // =================================================

                if (_selectedItem.Source.Equals(
                        "Winlogon",
                        StringComparison.OrdinalIgnoreCase))
                {
                    bool opened =
                        StartupSystemService
                            .OpenWinlogonLocation();

                    if (!opened)
                    {
                        AppDialogs.Show(
                            L.T("Не удалось открыть редактор реестра."),
                            L.T("Автозагрузка"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    }

                    return;
                }

                // =================================================
                if (_selectedItem.LogonIndex > 0)
                {
                    AppDialogs.Show(_selectedItem.Location, L.T("Путь в планировщике заданий"));
                    return;
                }

                // Обычный элемент
                // =================================================

                string location =
                    _selectedItem.Location;

                if (string.IsNullOrWhiteSpace(
                        location))
                {
                    AppDialogs.Show(
                        L.T("Расположение неизвестно."),
                        L.T("Автозагрузка"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);

                    return;
                }

                // Папка.
                if (Directory.Exists(location))
                {
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo
                        {
                            FileName =
                                location,

                            UseShellExecute =
                                true
                        });

                    return;
                }

                // Файл.
                if (File.Exists(location))
                {
                    System.Diagnostics.Process.Start(
                        new System.Diagnostics.ProcessStartInfo
                        {
                            FileName =
                                "explorer.exe",

                            Arguments =
                                $"/select,\"{location}\"",

                            UseShellExecute =
                                true
                        });

                    return;
                }

                // Для некоторых типов записей Location —
                // это не физический путь, а, например,
                // раздел реестра или путь задачи.
                AppDialogs.Show(
                    L.T("Не удалось открыть расположение:\n\n") +
                    location,
                    L.T("Автозагрузка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch
            {
                AppDialogs.Show(
                    L.T("Не удалось открыть расположение."),
                    L.T("Автозагрузка"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}