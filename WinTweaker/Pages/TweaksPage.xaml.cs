using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinTweaker.Services;

namespace WinTweaker.Pages
{
    public partial class TweaksPage : Page
    {
        private readonly Brush GreenBrush =
            new SolidColorBrush(Color.FromRgb(80, 200, 120));

        private readonly Brush RedBrush =
            new SolidColorBrush(Color.FromRgb(255, 90, 90));

        private readonly Brush GrayBrush =
            new SolidColorBrush(Color.FromRgb(150, 150, 150));

        public TweaksPage()
        {
            InitializeComponent();
            BuildShellRows();

            Loaded += TweaksPage_Loaded;
            Search.TextChanged += (_, _) => ApplyFilters();
            Category.SelectionChanged += (_, _) => ApplyFilters();
            Unloaded += (_, _) => { LiveMetrics.Unsubscribe(UpdateTraffic); CancelShellRead(); adapterRead?.Cancel(); };
        }

        private void ApplyFilters()
        {
            string query = Search.Text.Trim();
            bool Match(params TextBlock[] labels) => labels.Any(label =>
                label.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase));
            bool games = Category.SelectedIndex is 0 or 1 && Match(GameCategory, GameTitle, GameDescription);
            bool display = Category.SelectedIndex is 0 or 2 && Match(DisplayCategory, MonitorTitle, StretchTitle, StretchDescription);
            GameSection.Visibility = games ? Visibility.Visible : Visibility.Collapsed;
            DisplaySection.Visibility = display ? Visibility.Visible : Visibility.Collapsed;
            bool shell = FilterShellRows(query);
            NoResults.Visibility = games || display || shell ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ResetFilters_Click(object sender, RoutedEventArgs e)
        {
            Search.Clear();
            Category.SelectedIndex = 0;
        }

        public void ShowNetwork()
        {
            CancelShellRead();
            TweaksView.Visibility = Visibility.Collapsed;
            ApplyPrivacy();
            NetworkView.Visibility = Visibility.Visible;

            if (IsLoaded) LiveMetrics.Subscribe(UpdateTraffic);
        }

        public void ShowTweaks()
        {
            NetworkView.Visibility = Visibility.Collapsed;
            TweaksView.Visibility = Visibility.Visible;
            if (IsLoaded) _ = RefreshShellAsync();

            LiveMetrics.Unsubscribe(UpdateTraffic);
        }

        private void UpdateTraffic(Metrics sample)
        {
            Download.Text = sample.Down is double down ? L.F($"{down:F1} Мбит/с") : "—";
            Upload.Text = sample.Up is double up ? L.F($"{up:F1} Мбит/с") : "—";
        }

        private async void TweaksPage_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            if (NetworkView.Visibility == Visibility.Visible) LiveMetrics.Subscribe(UpdateTraffic);
            UpdateGameMode();
            UpdateDisplayInfo();
            LoadDisplayModes();
            if (TweaksView.IsVisible) _ = RefreshShellAsync();

            if (adapterRead is null or { IsCancellationRequested: true }) await LoadNetworkAdapters();
            if (!IsLoaded) return;
            LoadDnsPresets();
            UpdateDnsInfo();
        }

        // =========================================================
        // GAME MODE
        // =========================================================

        private void UpdateGameMode()
        {
            bool? status = GameModeService.GetStatus();

            GameModeButton.Visibility = status.HasValue ? Visibility.Collapsed : Visibility.Visible;
            GameModeSwitch.Visibility = status.HasValue ? Visibility.Visible : Visibility.Collapsed;
            GameModeSwitch.IsChecked = status == true;
            if (status == true)
            {
                GameModeStatusText.Text = L.T("Включено");
                GameModeStatusText.Foreground = GreenBrush;
                GameModeButton.Content = L.T("Выключить");
            }
            else if (status == false)
            {
                GameModeStatusText.Text = L.T("Выключено");
                GameModeStatusText.Foreground = GrayBrush;
                GameModeButton.Content = L.T("Включить");
            }
            else
            {
                GameModeStatusText.Text = L.T("Неизвестно");
                GameModeStatusText.Foreground = GrayBrush;
                GameModeButton.Content = L.T("Переключить");
            }
        }

        private async Task<bool> PrepareTweakAsync()
        {
            if (!SettingsService.Current.CreateRestorePointBeforeChanges) return true;
            IsEnabled = false;
            try
            {
                string status = await RestorePointService.CreateAsync();
                if (status == RestorePointService.Created) return IsLoaded;
                MessageBox.Show(status, L.T("Твик не применён"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, L.T("Ошибка создания точки")); }
            finally { IsEnabled = true; }
            return false;
        }

        private async void GameModeButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (!await PrepareTweakAsync()) { UpdateGameMode(); return; }
            bool? status = GameModeService.GetStatus();

            try
            {
                GameModeService.SetStatus(status != true);
            }
            catch (Exception ex)
            {
                AppDialogs.Show(L.T("Не удалось изменить игровой режим:\n") + ex.Message,
                    "WinTweaker", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            UpdateGameMode();
        }

        // =========================================================
        // DISPLAY
        // =========================================================

        private void UpdateDisplayInfo()
        {
            var currentMode = DisplayService.GetCurrentMode();

            if (currentMode == null)
            {
                CurrentResolutionText.Text =
                    L.T("Не удалось определить монитор");

                return;
            }

            CurrentResolutionText.Text =
                L.F($"Текущий: {currentMode.Width} × {currentMode.Height} @ {currentMode.RefreshRate} Гц");
        }

        private void LoadDisplayModes()
        {
            StretchResolutionComboBox.Items.Clear();

            var modes =
                DisplayService.GetAvailableModes();

            var usefulModes =
                modes
                    .Where(x =>
                        x.Width >= 800 &&
                        x.Height >= 600)
                    .OrderByDescending(x =>
                        x.Width == 1440 &&
                        x.Height == 1080)
                    .ThenByDescending(x => x.Width)
                    .ThenByDescending(x => x.Height)
                    .ThenByDescending(x => x.RefreshRate)
                    .ToList();

            foreach (var mode in usefulModes)
            {
                StretchResolutionComboBox.Items.Add(mode);
            }

            var preferredMode =
                usefulModes
                    .Where(x =>
                        x.Width == 1440 &&
                        x.Height == 1080)
                    .OrderByDescending(x => x.RefreshRate)
                    .FirstOrDefault();

            if (preferredMode != null)
            {
                StretchResolutionComboBox.SelectedItem =
                    preferredMode;
            }
            else if (StretchResolutionComboBox.Items.Count > 0)
            {
                StretchResolutionComboBox.SelectedIndex = 0;
            }
        }

        private async void StretchButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (StretchResolutionComboBox.SelectedItem
                is not DisplayModeInfo selectedMode)
            {
                AppDialogs.Show(
                    L.T("Сначала выбери разрешение."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            if (!await PrepareTweakAsync()) return;
            bool success =
                DisplayService.SetResolution(
                    selectedMode.Width,
                    selectedMode.Height,
                    selectedMode.RefreshRate);

            if (!success)
            {
                AppDialogs.Show(
                    DisplayService.ResultWarning,
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            UpdateDisplayInfo();

            AppDialogs.Show(
                L.F($"Разрешение изменено на ") +
                L.F($"{selectedMode.Width} × {selectedMode.Height} @ {selectedMode.RefreshRate} Гц."),
                "WinTweaker",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async void RestoreResolutionButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (!await PrepareTweakAsync()) return;
            bool success =
                DisplayService.RestoreOriginalMode();

            if (!success)
            {
                AppDialogs.Show(
                    DisplayService.ResultWarning,
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            UpdateDisplayInfo();

            AppDialogs.Show(
                L.T("Исходное разрешение восстановлено."),
                "WinTweaker",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        // =========================================================
        // NETWORK ADAPTER
        // =========================================================

        private CancellationTokenSource? adapterRead;

        private async Task LoadNetworkAdapters(
            string? selectedAdapterName = null)
        {
            adapterRead?.Cancel();
            using var request = adapterRead = new CancellationTokenSource();
            var token = request.Token;
            NetworkAdapterComboBox.Items.Clear();

            NetworkAdapterStatusText.Text = L.T("Поиск адаптеров…");
            RefreshNetworkButton.IsEnabled = false;
            List<NetworkAdapterInfo> adapters;
            try
            {
                adapters = await Task.Run(() => NetworkService.GetAdaptersAsync(token), token);
                token.ThrowIfCancellationRequested();
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) return;
                ErrorLog.Write("Network", nameof(LoadNetworkAdapters), ex);
                NetworkAdapterStatusText.Text = SettingsService.Current.NetworkPrivacy ? L.T("Ошибка чтения") : ex.Message;
                return;
            }
            finally
            {
                if (adapterRead == request)
                {
                    adapterRead = null;
                    RefreshNetworkButton.IsEnabled = true;
                }
            }

            foreach (var adapter in adapters)
            {
                NetworkAdapterComboBox.Items.Add(adapter);
            }

            if (!string.IsNullOrWhiteSpace(
                    selectedAdapterName))
            {
                var adapterToSelect =
                    adapters.FirstOrDefault(x =>
                        x.Name.Equals(
                            selectedAdapterName,
                            StringComparison.OrdinalIgnoreCase));

                if (adapterToSelect != null)
                {
                    NetworkAdapterComboBox.SelectedItem =
                        adapterToSelect;
                }
            }

            if (NetworkAdapterComboBox.SelectedItem == null &&
                NetworkAdapterComboBox.Items.Count > 0)
            {
                NetworkAdapterComboBox.SelectedIndex = 0;
            }

            UpdateNetworkAdapterInfo();
        }

        private void PrivacyChanged(object sender, RoutedEventArgs e)
        {
            SettingsService.Current.NetworkPrivacy = Privacy.IsChecked == true;
            ApplyPrivacy();
            if (!SettingsService.Save()) AppDialogs.Show(L.T("Не удалось сохранить настройки."), L.T("Сеть"));
        }

        private void ApplyPrivacy()
        {
            bool hidden = SettingsService.Current.NetworkPrivacy;
            Privacy.IsChecked = hidden;
            DnsPresetComboBox.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
            var index = NetworkAdapterComboBox.SelectedIndex;
            NetworkAdapterComboBox.SelectedIndex = -1;
            NetworkAdapterComboBox.Items.Refresh();
            NetworkAdapterComboBox.SelectedIndex = index;
            UpdateNetworkAdapterInfo();
            UpdateDnsInfo();
        }

        private void CopyNetwork(object sender, RoutedEventArgs e)
        {
            if (NetworkAdapterComboBox.SelectedItem is NetworkAdapterInfo item)
                Sharing.Copy(item.Summary(SettingsService.Current.NetworkPrivacy, NetworkService.GetCurrentDns));
        }

        private void UpdateNetworkAdapterInfo()
        {
            var selected = NetworkAdapterComboBox.SelectedItem as NetworkAdapterInfo;
            bool hidden = SettingsService.Current.NetworkPrivacy;
            AdapterDescription.Text = hidden ? L.T("Данные скрыты. Для изменения настроек покажите данные сети.") : selected?.Description ?? "";
            NetworkAdapterToggleButton.IsEnabled = ApplyDnsButton.IsEnabled = selected != null && !hidden;
            if (NetworkAdapterComboBox.SelectedItem
                is not NetworkAdapterInfo adapter)
            {
                NetworkAdapterStatusText.Text =
                    L.T("Адаптер не выбран");

                NetworkAdapterStatusText.Foreground =
                    GrayBrush;

                NetworkAdapterToggleButton.Content =
                    L.T("Включить / выключить");

                return;
            }

            if (adapter.IsEnabled)
            {
                NetworkAdapterStatusText.Text =
                    L.F($"{adapter.DisplayName} — включён");

                NetworkAdapterStatusText.Foreground =
                    GreenBrush;

                NetworkAdapterToggleButton.Content =
                    L.T("Выключить адаптер");
            }
            else
            {
                NetworkAdapterStatusText.Text =
                    L.F($"{adapter.DisplayName} — отключён");

                NetworkAdapterStatusText.Foreground =
                    RedBrush;

                NetworkAdapterToggleButton.Content =
                    L.T("Включить адаптер");
            }
        }

        private void NetworkAdapterComboBox_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            UpdateNetworkAdapterInfo();
            UpdateDnsInfo();
        }

        private async void NetworkAdapterToggleButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (NetworkAdapterComboBox.SelectedItem
                is not NetworkAdapterInfo adapter)
            {
                AppDialogs.Show(
                    L.T("Сначала выбери сетевой адаптер."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            string selectedAdapterName =
                adapter.Name;

            if (adapter.IsEnabled && AppDialogs.Show(L.T("Отключить выбранный сетевой адаптер?"), L.T("Сеть"), MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!await PrepareTweakAsync()) return;
            bool success = await NetworkOperation(() => adapter.IsEnabled
                ? NetworkService.DisableAdapter(selectedAdapterName)
                : NetworkService.EnableAdapter(selectedAdapterName));

            if (!success)
            {
                AppDialogs.Show(
                    adapter.IsEnabled
                        ? L.F($"Не удалось отключить адаптер «{adapter.DisplayName}».")
                        : L.F($"Не удалось включить адаптер «{adapter.DisplayName}»."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            await LoadNetworkAdapters(
                selectedAdapterName);

            var updatedAdapter =
                NetworkAdapterComboBox.SelectedItem
                    as NetworkAdapterInfo;

            if (updatedAdapter?.Name != selectedAdapterName || updatedAdapter.IsEnabled == adapter.IsEnabled)
            {
                AppDialogs.Show(L.T("Не удалось подтвердить изменение состояния. Обновите список."), L.T("Сеть"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (updatedAdapter != null)
            {
                AppDialogs.Show(
                    updatedAdapter.IsEnabled
                        ? L.F($"Адаптер «{adapter.DisplayName}» включён.")
                        : L.F($"Адаптер «{adapter.DisplayName}» отключён."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            UpdateDnsInfo();
        }

        // =========================================================
        // DNS
        // =========================================================

        private void LoadDnsPresets()
        {
            DnsPresetComboBox.Items.Clear();

            var presets =
                NetworkService.GetDnsPresets();

            foreach (var preset in presets)
            {
                DnsPresetComboBox.Items.Add(preset);
            }

            if (DnsPresetComboBox.Items.Count > 0)
            {
                DnsPresetComboBox.SelectedIndex = 0;
            }
        }

        private async void ApplyDnsButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (NetworkAdapterComboBox.SelectedItem
                is not NetworkAdapterInfo adapter)
            {
                AppDialogs.Show(
                    L.T("Сначала выбери сетевой адаптер."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            if (DnsPresetComboBox.SelectedItem
                is not DnsPreset preset)
            {
                AppDialogs.Show(
                    L.T("Сначала выбери DNS-пресет."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            if (!await PrepareTweakAsync()) return;
            bool success =
                await NetworkOperation(() => NetworkService.SetDnsPreset(adapter.Name, preset));

            if (!success)
            {
                AppDialogs.Show(
                    L.F($"Не удалось применить DNS-пресет «{preset.Name}».\n\n") +
                    L.T("Проверь, что сетевой адаптер включён."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            UpdateDnsInfo();

            AppDialogs.Show(
                string.IsNullOrEmpty(preset.PrimaryDns) ? L.T("Запрос автоматического DNS отправлен. Проверьте адреса после обновления подключения.") :
                L.F($"DNS-пресет «{preset.Name}» применён к адаптеру «{adapter.DisplayName}»."),
                "WinTweaker",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async Task<bool> NetworkOperation(Func<bool> operation)
        {
            IsEnabled = false;
            OperationStatus.Text = L.T("Выполняется сетевая операция…");
            OperationStatus.Visibility = Visibility.Visible;
            try { return await Task.Run(operation); }
            catch (Exception ex) { AppDialogs.Show(SettingsService.Current.NetworkPrivacy ? L.T("Ошибка операции") : ex.Message,L.T("Сеть"),MessageBoxButton.OK,MessageBoxImage.Error); return false; }
            finally { IsEnabled = true; OperationStatus.Visibility = Visibility.Collapsed; }
        }

        private async void FlushDnsButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            bool result =
                await NetworkOperation(NetworkService.FlushDns);

            AppDialogs.Show(
                result
                    ? L.T("DNS-кэш успешно очищен.")
                    : L.T("Не удалось очистить DNS-кэш."),
                "WinTweaker",
                MessageBoxButton.OK,
                result
                    ? MessageBoxImage.Information
                    : MessageBoxImage.Error);

            UpdateDnsInfo();
        }

        private async void ResetWinsockButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (AppDialogs.Show(L.T("Сбросить Winsock?"), L.T("Сеть"), MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!await PrepareTweakAsync()) return;
            bool result =
                await NetworkOperation(NetworkService.ResetWinsock);

            AppDialogs.Show(
                result
                    ? L.T("Winsock успешно сброшен.\n\nДля применения изменений может потребоваться перезагрузка Windows.")
                    : L.T("Не удалось сбросить Winsock."),
                "WinTweaker",
                MessageBoxButton.OK,
                result
                    ? MessageBoxImage.Information
                    : MessageBoxImage.Error);
        }

        private async void ResetTcpIpButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (AppDialogs.Show(L.T("Сбросить настройки TCP/IP?"), L.T("Сеть"), MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!await PrepareTweakAsync()) return;
            bool result =
                await NetworkOperation(NetworkService.ResetTcpIp);

            AppDialogs.Show(
                result
                    ? L.T("TCP/IP успешно сброшен.\n\nДля применения изменений может потребоваться перезагрузка Windows.")
                    : L.T("Не удалось сбросить TCP/IP."),
                "WinTweaker",
                MessageBoxButton.OK,
                result
                    ? MessageBoxImage.Information
                    : MessageBoxImage.Error);
        }

        private void UpdateDnsInfo()
        {
            CurrentDnsText.Text = SettingsService.Current.NetworkPrivacy ? "••••" :
                NetworkService.GetCurrentDns((NetworkAdapterComboBox.SelectedItem as NetworkAdapterInfo)?.Name);
        }

        private async void RefreshNetworkButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            string? selectedAdapterName =
                (NetworkAdapterComboBox.SelectedItem
                    as NetworkAdapterInfo)?.Name;

            await LoadNetworkAdapters(
                selectedAdapterName);

            UpdateDnsInfo();
        }
    }
}
