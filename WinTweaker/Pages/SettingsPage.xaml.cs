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


        private void LoadSettingsToInterface()
        {
            var settings = SettingsService.Current;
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
            settings.ConfirmDangerousActions = ConfirmDangerousActionsCheckBox.IsChecked == true;
            settings.RunAsAdministrator = RunAsAdministratorCheckBox.IsChecked == true;
            settings.ShowNotifications = ShowNotificationsCheckBox.IsChecked == true;
            settings.SaveStartupColumns = SaveStartupColumnsCheckBox.IsChecked == true;
            settings.SaveStartupColumnOrder = SaveStartupColumnOrderCheckBox.IsChecked == true;
            settings.ShowSystemStartupItems = ShowSystemStartupItemsCheckBox.IsChecked == true;
            settings.CreateRestorePointBeforeChanges = CreateRestorePointCheckBox.IsChecked == true;
            settings.BackupBeforeChanges = BackupBeforeChangesCheckBox.IsChecked == true;
            try { SettingsService.ApplyBackup(settings); }
            catch(Exception ex) { LoadSettingsToInterface(); MessageBox.Show(ex.Message,"Ошибка сохранения"); }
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
                    "Сбросить настройки WinTweaker к значениям по умолчанию?",
                    "Сброс настроек",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;


            try { SettingsService.ResetToDefaults(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка сохранения"); return; }

            LoadSettingsToInterface();

            ApplySettingsToWindow();


            if (SettingsService.Current.ShowNotifications) MessageBox.Show(
                "Настройки сброшены.",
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
                    "Не удалось открыть файл настроек.",
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}