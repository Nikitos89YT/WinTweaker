using System.Windows;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Pages
{
    public partial class SettingsPage : Page
    {


        public SettingsPage()
        {
            InitializeComponent();
            foreach (var pair in Sections.Optional)
            {
                var item = new CheckBox { Content = L.T(pair.Value), Tag = pair.Key, Margin = new Thickness(0,0,16,12) };
                item.Click += Setting_Click;
                NavigationOptions.Children.Add(item);
            }

            Loaded += SettingsPage_Loaded;
        }


        // =========================================================
        // LOAD
        // =========================================================

        private void SettingsPage_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            LoadSettingsToInterface();
        }


        private bool loading;
        private void ChooseLanguage(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !loading) Setting_Click(sender,e);
        }

        private void ShowAll(object sender, RoutedEventArgs e)
        {
            foreach (var item in NavigationOptions.Children.OfType<CheckBox>()) item.IsChecked = true;
            Setting_Click(sender,e);
        }

        private void LoadSettingsToInterface()
        {
            var settings = SettingsService.Current;
            loading = true;
            LanguagePicker.SelectedIndex = settings.Language == "en" ? 1 : 0;
            TrayOption.IsChecked = settings.CloseToTray;
            foreach (var item in NavigationOptions.Children.OfType<CheckBox>())
                item.IsChecked = Sections.Visible((string)item.Tag);
            loading = false;
            ConfirmDangerousActionsCheckBox.IsChecked = settings.ConfirmDangerousActions;
            RunAsAdministratorCheckBox.IsChecked = settings.RunAsAdministrator;
            ShowNotificationsCheckBox.IsChecked = settings.ShowNotifications;
            SaveStartupColumnsCheckBox.IsChecked = settings.SaveStartupColumns;
            SaveStartupColumnOrderCheckBox.IsChecked = settings.SaveStartupColumnOrder;
            ShowSystemStartupItemsCheckBox.IsChecked = settings.ShowSystemStartupItems;
            CreateRestorePointCheckBox.IsChecked = settings.CreateRestorePointBeforeChanges;
            BackupBeforeChangesCheckBox.IsChecked = settings.BackupBeforeChanges;
        }

        private void SaveSettingsButton_Click(object sender, RoutedEventArgs e) => Setting_Click(sender,e);

        private void Setting_Click(object sender, RoutedEventArgs e)
        {
            var settings = SettingsService.Current.Copy();
            settings.Language = LanguagePicker.SelectedIndex == 1 ? "en" : "ru";
            settings.CloseToTray = TrayOption.IsChecked == true;
            settings.HiddenSections = NavigationOptions.Children.OfType<CheckBox>().Where(item => item.IsChecked != true)
                .Select(item => (string)item.Tag).ToArray();
            settings.ConfirmDangerousActions = ConfirmDangerousActionsCheckBox.IsChecked == true;
            settings.RunAsAdministrator = RunAsAdministratorCheckBox.IsChecked == true;
            settings.ShowNotifications = ShowNotificationsCheckBox.IsChecked == true;
            settings.SaveStartupColumns = SaveStartupColumnsCheckBox.IsChecked == true;
            settings.SaveStartupColumnOrder = SaveStartupColumnOrderCheckBox.IsChecked == true;
            settings.ShowSystemStartupItems = ShowSystemStartupItemsCheckBox.IsChecked == true;
            settings.CreateRestorePointBeforeChanges = CreateRestorePointCheckBox.IsChecked == true;
            settings.BackupBeforeChanges = BackupBeforeChangesCheckBox.IsChecked == true;
            try { SettingsService.ApplyBackup(settings); ApplySettingsToWindow(); }
            catch(Exception ex) { LoadSettingsToInterface(); MessageBox.Show(ex.Message,L.T("Ошибка сохранения")); }
        }

        private async void CheckUpdates(object sender, RoutedEventArgs args)
        {
            CheckButton.IsEnabled = false;
            UpdateStatus.Text = L.T("Проверка…");
            ReleaseLinks.Children.Clear();
            try
            {
                var releases = await Releases.CheckAsync();
                UpdateStatus.Text = L.T(releases.Length == 0 ? "Новых версий нет." : "Открыть страницу релиза на GitHub");
                foreach (var release in releases)
                {
                    var link = new Button { Content = L.T(release.Preview ? "Предварительная" : "Стабильная") + " · " + release.Tag,
                        Margin = new Thickness(0,8,8,0) };
                    link.Click += (_,_) =>
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(release.Url) { UseShellExecute=true })?.Dispose(); }
                        catch (Exception ex) { ErrorLog.Write("UI", nameof(Releases), ex); UpdateStatus.Text = L.T("Не удалось открыть браузер."); }
                    };
                    ReleaseLinks.Children.Add(link);
                }
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Network", nameof(Releases), ex);
                UpdateStatus.Text = L.T(ex switch
                {
                    OperationCanceledException => "Время ожидания истекло. Повторите чтение.",
                    System.Net.Http.HttpRequestException { StatusCode: System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests } => "GitHub ограничил запросы. Повторите позже.",
                    System.Net.Http.HttpRequestException => "Нет связи с GitHub. Проверьте подключение.",
                    _ => "Некорректный ответ GitHub."
                });
            }
            finally { CheckButton.IsEnabled = true; }
        }

        private void ViewLog(object sender, RoutedEventArgs e)
        {
            try
            {
                var text = ErrorLog.Read();
                LogView.Text = text.Length == 0 ? L.T("Журнал пуст.") : text;
                LogView.Visibility = Visibility.Visible;
                LogView.ScrollToEnd();
            }
            catch (Exception ex) { Sharing.Failure(ex); }
        }

        private async void ExportLog(object sender, RoutedEventArgs e)
        {
            try { await Sharing.Export(ErrorLog.Read(), "WinTweaker-errors.txt"); }
            catch (Exception ex) { Sharing.Failure(ex); }
        }

        private void ClearLog(object sender, RoutedEventArgs e)
        {
            if (AppDialogs.Show(L.T("Удалить локальный журнал ошибок?"), "WinTweaker", MessageBoxButton.OKCancel,
                MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            try { ErrorLog.Clear(); ViewLog(sender,e); }
            catch (Exception ex) { Sharing.Failure(ex); }
        }

        private void ApplySettingsToWindow()
        {
            Window? window =
                Window.GetWindow(this);

            if (window is MainWindow mainWindow)
            {
                mainWindow.ApplyAppSettings();
            }
        }


        // =========================================================
        // LIVE ACCENT COLOR
        // =========================================================

        private void OpenAppearance(object sender, RoutedEventArgs e) =>
            (Window.GetWindow(this) as MainWindow)?.ShowAppearance();

        // =========================================================
        // RESET
        // =========================================================

        private void ResetSettingsButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            MessageBoxResult result =
                MessageBox.Show(
                    L.T("Сбросить настройки WinTweaker к значениям по умолчанию?"),
                    L.T("Сброс настроек"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;


            try { SettingsService.ResetToDefaults(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, L.T("Ошибка сохранения")); return; }

            LoadSettingsToInterface();

            ApplySettingsToWindow();


            if (SettingsService.Current.ShowNotifications) MessageBox.Show(
                L.T("Настройки сброшены."),
                "WinTweaker",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }


        // =========================================================
        // SETTINGS FILE
        // =========================================================

        private void OpenSettingsFileButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                string path =
                    SettingsService.GetSettingsFilePath();


                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo
                    {
                        FileName =
                            "explorer.exe",

                        Arguments =
                            $"/select,\"{path}\"",

                        UseShellExecute =
                            true
                    });
            }
            catch
            {
                MessageBox.Show(
                    L.T("Не удалось открыть файл настроек."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}