using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using WinTweaker.Services;

namespace WinTweaker.Pages
{
    public partial class ToolsPage : Page
    {
        private bool _operationRunning;

        public ToolsPage()
        {
            InitializeComponent();
        }


        // =========================================================
        // OUTPUT
        // =========================================================

        private void SetOutput(string text)
        {
            OutputTextBox.Text = text;
            OutputTextBox.ScrollToEnd();
        }


        // =========================================================
        // OPERATION STATE
        // =========================================================

        private void SetOperationState(bool running)
        {
            _operationRunning = running;

            CheckDiskButton.IsEnabled = !running;
            RepairDiskButton.IsEnabled = !running;

            FullRepairButton.IsEnabled = !running;
        }


        // =========================================================
        // DISK CHECK
        // =========================================================

        private async void CheckDiskButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_operationRunning)
                return;


            SetOutput(
                L.T("Запуск проверки диска...\n\n") +
                L.T("Может появиться запрос UAC."));

            SetOperationState(true);

            try
            {
                string result =
                    await WindowsToolsService.CheckDiskAsync();

                SetOutput(
                    L.T("ПРОВЕРКА ДИСКА\n") +
                    "==============================\n\n" +
                    result);
            }
            catch (Exception ex)
            {
                SetOutput(
                    L.F($"Ошибка:\n{ex.Message}"));
            }
            finally
            {
                SetOperationState(false);
            }
        }


        // =========================================================
        // DISK REPAIR
        // =========================================================

        private async void RepairDiskButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_operationRunning)
                return;


            MessageBoxResult result =
                AppDialogs.Show(
                    L.T("Запустить проверку и исправление системного диска?\n\n") +
                    L.T("Windows может запросить выполнение операции ") +
                    L.T("при следующей перезагрузке."),
                    L.T("Проверка и исправление диска"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;


            SetOutput(
                L.T("Запуск проверки и исправления диска...\n\n") +
                L.T("Может появиться запрос UAC."));

            SetOperationState(true);

            try
            {
                string output =
                    await WindowsToolsService.RepairDiskAsync();

                SetOutput(
                    L.T("ПРОВЕРКА И ИСПРАВЛЕНИЕ ДИСКА\n") +
                    "==============================\n\n" +
                    output);
            }
            catch (Exception ex)
            {
                SetOutput(
                    L.F($"Ошибка:\n{ex.Message}"));
            }
            finally
            {
                SetOperationState(false);
            }
        }


        // =========================================================
        // SFC
        // =========================================================

        private async void SfcButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            await RunSingleOperation(
                "SFC /scannow",
                WindowsToolsService.RunSfcAsync);
        }


        // =========================================================
        // DISM CHECK HEALTH
        // =========================================================

        private async void DismCheckHealthButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            await RunSingleOperation(
                "DISM /CheckHealth",
                WindowsToolsService.RunDismCheckHealthAsync);
        }


        // =========================================================
        // DISM SCAN HEALTH
        // =========================================================

        private async void DismScanHealthButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            await RunSingleOperation(
                "DISM /ScanHealth",
                WindowsToolsService.RunDismScanHealthAsync);
        }


        // =========================================================
        // DISM RESTORE HEALTH
        // =========================================================

        private async void DismRestoreHealthButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            await RunSingleOperation(
                "DISM /RestoreHealth",
                WindowsToolsService.RunDismRestoreHealthAsync);
        }


        // =========================================================
        // SINGLE OPERATION
        // =========================================================

        private async Task RunSingleOperation(
            string operationName,
            Func<Task<string>> operation)
        {
            if (_operationRunning)
                return;


            SetOutput(
                L.F($"ЗАПУСК: {operationName}\n") +
                "==============================\n\n" +
                L.T("Может появиться запрос UAC.\n\n") +
                L.T("Ожидание результата..."));

            SetOperationState(true);

            try
            {
                string result =
                    await operation();

                SetOutput(
                    $"{operationName}\n" +
                    "==============================\n\n" +
                    result);
            }
            catch (Exception ex)
            {
                SetOutput(
                    $"{operationName}\n\n" +
                    L.F($"Ошибка:\n{ex.Message}"));
            }
            finally
            {
                SetOperationState(false);
            }
        }


        // =========================================================
        // FULL REPAIR
        // =========================================================

        private async void FullRepairButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_operationRunning)
                return;


            MessageBoxResult confirm =
                AppDialogs.Show(
                    L.T("Будет последовательно выполнено:\n\n") +
                    "1. DISM /RestoreHealth\n" +
                    "2. SFC /scannow\n\n" +
                    L.T("Операция может занять значительное время.\n") +
                    L.T("Продолжить?"),
                    L.T("Комплексная проверка Windows"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
                return;


            SetOutput(
                L.T("КОМПЛЕКСНАЯ ПРОВЕРКА WINDOWS\n") +
                "==============================\n\n" +
                L.T("Запускается DISM → SFC.\n") +
                L.T("Не закрывайте WinTweaker до завершения."));

            SetOperationState(true);

            try
            {
                string result =
                    await WindowsToolsService.RunFullRepairAsync();

                SetOutput(result);
            }
            catch (Exception ex)
            {
                SetOutput(
                    L.F($"Ошибка:\n{ex.Message}"));
            }
            finally
            {
                SetOperationState(false);
            }
        }


        // =========================================================
        // SERVICES
        // =========================================================

        private void OpenServicesButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                WindowsToolsService.OpenWindowsServices();
            }
            catch (Exception ex)
            {
                AppDialogs.Show(
                    L.T("Не удалось открыть службы Windows.\n\n") +
                    ex.Message,
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // =========================================================
        // CLEANUP
        // =========================================================

        private void ShowCleanupResult(
            CleanupResult result)
        {
            string skippedText =
                result.SkippedItems > 0
                    ? L.F($"\nПропущено: {result.SkippedItems}")
                    : "";

            AppDialogs.Show(
                $"{result.Name}\n\n" +
                L.F($"Удалено файлов: {result.DeletedFiles}\n") +
                L.F($"Удалено папок: {result.DeletedDirectories}\n") +
                L.F($"Освобождено: {FormatBytes(result.FreedBytes)}") +
                skippedText,
                result.Success
                    ? L.T("Очистка завершена")
                    : L.T("Ошибка очистки"),
                MessageBoxButton.OK,
                result.Success
                    ? MessageBoxImage.Information
                    : MessageBoxImage.Warning);
        }

        private static string FormatBytes(
            long bytes)
        {
            if (bytes < 1024)
                return L.F($"{bytes} Б");

            if (bytes < 1024 * 1024)
                return L.F($"{bytes / 1024.0:F1} КБ");

            if (bytes < 1024 * 1024 * 1024)
                return L.F($"{bytes / 1024.0 / 1024.0:F1} МБ");

            return L.F($"{bytes / 1024.0 / 1024.0 / 1024.0:F2} ГБ");
        }

        private void CleanUserTempButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var result =
                CleanupService.CleanUserTemp();

            ShowCleanupResult(result);
        }

        private void CleanWindowsTempButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var result =
                CleanupService.CleanWindowsTemp();

            ShowCleanupResult(result);
        }

        private void CleanDirectXShaderCacheButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var result =
                CleanupService.CleanDirectXShaderCache();

            ShowCleanupResult(result);
        }

        private void CleanThumbnailCacheButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var result =
                CleanupService.CleanThumbnailCache();

            ShowCleanupResult(result);
        }

        private void CleanIconCacheButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var result =
                CleanupService.CleanIconCache();

            ShowCleanupResult(result);
        }

        private void CleanDeliveryOptimizationButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var result =
                CleanupService.CleanDeliveryOptimization();

            ShowCleanupResult(result);
        }

        private void EmptyRecycleBinButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var confirmation =
                AppDialogs.Show(
                    L.T("Очистить корзину Windows?\n\n") +
                    L.T("Файлы из корзины будут удалены окончательно."),
                    "WinTweaker",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

            if (confirmation != MessageBoxResult.Yes)
                return;

            var result =
                CleanupService.EmptyRecycleBin();

            ShowCleanupResult(result);
        }

        private async void PreviewCleanupButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (!CleanupPanel.IsEnabled) return;
            CleanupPanel.IsEnabled = false;
            CleanupPreviewTextBox.Text = L.T("Чтение данных Windows…");
            List<CleanupPreviewResult> previews;
            try { previews = await Task.Run(CleanupService.PreviewSafeCleanup); }
            catch (Exception ex)
            {
                ErrorLog.Write("Cleanup", nameof(PreviewCleanupButton_Click), ex);
                CleanupPreviewTextBox.Text = L.T("Ошибка чтения");
                return;
            }
            finally { CleanupPanel.IsEnabled = true; }
            var builder = new StringBuilder();
            long estimatedBytes = 0;
            int estimatedFiles = 0;
            int unestimatedItems = 0;

            builder.AppendLine(L.T("ПРЕДПРОСМОТР БЕЗОПАСНОЙ ОЧИСТКИ"));
            builder.AppendLine("==============================");
            builder.AppendLine(L.T("Файлы не удалялись и не изменялись."));
            builder.AppendLine();

            foreach (CleanupPreviewResult preview in previews)
            {
                builder.AppendLine(preview.Name);

                if (preview.EstimateAvailable)
                {
                    builder.AppendLine(L.F($"  Файлов: {preview.EstimatedFiles}"));
                    builder.AppendLine(L.F($"  Примерный объём: {FormatBytes(preview.EstimatedBytes)}"));
                    estimatedFiles += preview.EstimatedFiles;
                    estimatedBytes += preview.EstimatedBytes;
                }
                else
                {
                    builder.AppendLine(L.F($"  Оценка недоступна: {preview.Message}"));
                }

                if (preview.UnestimatedItems > 0)
                {
                    builder.AppendLine(L.F($"  Не удалось оценить: {preview.UnestimatedItems}"));
                    unestimatedItems += preview.UnestimatedItems;
                }

                builder.AppendLine();
            }

            builder.AppendLine(L.F($"Итого оценено: {estimatedFiles} файлов, {FormatBytes(estimatedBytes)}"));
            if (unestimatedItems > 0)
                builder.AppendLine(L.F($"Не удалось оценить элементов: {unestimatedItems}"));

            CleanupPreviewTextBox.Text = builder.ToString();
            CleanupPreviewTextBox.ScrollToEnd();
        }

        private void SafeCleanupButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            var confirmation =
                AppDialogs.Show(
                    L.T("Запустить безопасную очистку?\n\n") +
                    L.T("Будут очищены временные файлы и системные кэши. ") +
                    L.T("Пользовательские документы, изображения, видео, ") +
                    L.T("музыка, рабочий стол и загрузки не затрагиваются.\n\n") +
                    L.T("Корзина также будет очищена."),
                    L.T("Безопасная очистка"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

            if (confirmation != MessageBoxResult.Yes)
                return;

            var results =
                CleanupService.SafeCleanup();

            int totalFiles = 0;
            int totalDirectories = 0;
            int totalSkipped = 0;
            long totalFreedBytes = 0;

            var failed =
                new List<string>();

            foreach (CleanupResult result in results)
            {
                totalFiles +=
                    result.DeletedFiles;

                totalDirectories +=
                    result.DeletedDirectories;

                totalSkipped +=
                    result.SkippedItems;

                totalFreedBytes +=
                    result.FreedBytes;

                if (!result.Success)
                {
                    failed.Add(result.Name);
                }
            }

            var builder =
                new StringBuilder();

            builder.AppendLine(
                L.T("Безопасная очистка завершена."));

            builder.AppendLine();

            builder.AppendLine(
                L.F($"Удалено файлов: {totalFiles}"));

            builder.AppendLine(
                L.F($"Удалено папок: {totalDirectories}"));

            builder.AppendLine(
                L.F($"Освобождено: {FormatBytes(totalFreedBytes)}"));

            if (totalSkipped > 0)
            {
                builder.AppendLine(
                    L.F($"Пропущено: {totalSkipped}"));
            }

            if (failed.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine(
                    L.T("Не удалось полностью очистить:"));

                foreach (string name in failed)
                {
                    builder.AppendLine(
                        $"• {name}");
                }
            }

            AppDialogs.Show(
                builder.ToString(),
                "WinTweaker",
                MessageBoxButton.OK,
                failed.Count == 0
                    ? MessageBoxImage.Information
                    : MessageBoxImage.Warning);
        }

        // =========================================================
        // SYSTEM
        // =========================================================

        private async void RestartExplorerButton_Click(object sender, RoutedEventArgs e) =>
            await ExplorerRestart.ConfirmAsync();

        private async void BatteryReport(object sender, RoutedEventArgs e) => await HardwareReport.CreateAsync();

        private void OpenToolkit(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow window && sender is Button { Tag: string route })
                window.Navigate(route);
        }

        private void OpenWindowsApps_Click(object sender, RoutedEventArgs e)
        {
            NavigationService?.Navigate(new WindowsAppsPage());
        }

        private void OpenDriverManagerButton_Click(object sender, RoutedEventArgs e)
        {
            NavigationService?.Navigate(new DriverManagerPage());
        }

        private void LaunchSystemComponentButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (sender is not Button button)
                return;

            if (button.Tag is not string componentName)
                return;

            if (!Enum.TryParse(
                    componentName,
                    out SystemComponent component))
            {
                return;
            }

            bool success =
                SystemTweaksService.LaunchSystemComponent(
                    component);

            if (!success)
            {
                AppDialogs.Show(
                    L.T("Не удалось запустить системный компонент."),
                    "WinTweaker",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}
