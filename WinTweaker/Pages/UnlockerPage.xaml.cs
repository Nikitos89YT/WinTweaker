using Microsoft.Win32;
using WinTweaker.Components;
using System.Windows;
using WinTweaker.Services;

namespace WinTweaker.Pages
{
    public partial class UnlockerPage
    {
        private sealed record Policy(UnlockerCard Card, Func<bool?> Read, Action Restore, bool IsTaskManager)
        {
            public bool? Restricted { get; set; }
        }

        private readonly List<Policy> _policies = [];

        public UnlockerPage()
        {
            InitializeComponent();
            Add(new UnlockerCard { Title = "Диспетчер задач", Glyph = "\uE9D9",
                Description = "Доступ к списку процессов и показателям производительности." },
                TaskManagerUnlocker.IsLocked, () => SetTaskManager(false), true);
            foreach (var policy in UserRestriction.All)
                Add(new UnlockerCard { Title = policy.Title, Description = policy.Description,
                    Glyph = policy.ValueName switch
                    {
                        "DisableCMD" => "\uE756", "DisallowRun" => "\uE943", "NoRun" => "\uE768",
                        "NoControlPanel" => "\uE713", _ => "\uE8B7"
                    } }, () => policy.IsRestricted(Registry.CurrentUser),
                    () => policy.Restore(Registry.CurrentUser), false);
            Loaded += (_, _) => Refresh();
        }

        private void Add(UnlockerCard card, Func<bool?> read, Action restore, bool taskManager)
        {
            var policy = new Policy(card, read, restore, taskManager);
            PolicyCards.Children.Add(card);
            _policies.Add(policy);
            card.ActionClicked += async (_, _) =>
            {
                bool lockTest = policy.IsTaskManager && policy.Restricted == false;
                if (!lockTest && policy.Restricted != true)
                {
                    Refresh();
                    Report(policy.Restricted == null ? $"{card.Title} — {card.ToolTip}" : $"{card.Title} — проверено.",
                        policy.Restricted == null ? "DangerBrush" : "InfoBrush");
                    return;
                }
                if (!Confirm(lockTest ? "Тест заблокирует Диспетчер задач до ручного восстановления через Unlocker. Продолжить?"
                        : $"Снять ограничение для «{card.Title}»?")) return;
                await RunAsync(() =>
                {
                    if (lockTest) SetTaskManager(true);
                    else policy.Restore();
                    if (policy.Read() != lockTest)
                        throw new InvalidOperationException("Не удалось подтвердить изменение политики.");
                    return ($"{card.Title} — " + (lockTest ? "доступ ограничен." : "ограничение снято."), false);
                });
            };
        }

        private static void SetTaskManager(bool locked)
        {
            if (!(locked ? TaskManagerUnlocker.Lock() : TaskManagerUnlocker.Unlock()))
                throw new InvalidOperationException("Windows не разрешила изменение или запрос UAC отменён.");
        }

        private static bool Confirm(string message) => AppDialogs.Show(message, "Unlocker",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK;

        private void Refresh()
        {
            foreach (var p in _policies)
            {
                string? error = null;
                try { p.Restricted = p.Read(); }
                catch (Exception ex) { p.Restricted = null; error = ex.Message; }
                p.Card.SetState(p.Restricted, p.IsTaskManager,
                    p.Restricted == null ? error ?? "Не удалось прочитать политику." : null);
            }
            int restricted = _policies.Count(p => p.Restricted == true);
            int unknown = _policies.Count(p => p.Restricted == null);
            Summary.Text = $"Без запрета  {_policies.Count - restricted - unknown}   ·   Ограничено  {restricted}   ·   Недоступно  {unknown}";
            Report("Проверены политики текущего пользователя.", "ThemeMuted");
            Filter();
        }

        private void Filter()
        {
            foreach (var p in _policies)
                p.Card.Visibility = OnlyIssues.IsChecked == true && p.Restricted == false ? Visibility.Collapsed : Visibility.Visible;
            Empty.Visibility = _policies.All(p => p.Card.Visibility == Visibility.Collapsed) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Filter_Click(object sender, RoutedEventArgs e) => Filter();
        private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();

        private void Report(string text, string color)
        {
            BatchResult.Text = text;
            BatchResult.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, color);
        }

        private async void CheckAll_Click(object sender, RoutedEventArgs e)
        {
            if (Confirm("Проверить все перечисленные политики и снять обнаруженные ограничения?"))
                await RunAsync(CheckAndRestoreAll);
        }

        private async Task RunAsync(Func<(string Message, bool Error)> operation)
        {
            BatchActions.IsEnabled = PolicyCards.IsEnabled = false;
            BusyBar.Visibility = Visibility.Visible;
            BusyBar.IsIndeterminate = true;
            Report("Изменяем политики…", "InfoBrush");
            try
            {
                var result = await Task.Run(operation);
                Refresh();
                Report(result.Message, result.Error ? "DangerBrush" : "SuccessBrush");
            }
            catch (Exception ex)
            {
                Refresh();
                Report(ex.Message, "DangerBrush");
            }
            finally
            {
                BusyBar.IsIndeterminate = false;
                BusyBar.Visibility = Visibility.Collapsed;
                BatchActions.IsEnabled = PolicyCards.IsEnabled = true;
            }
        }

        private static (string, bool) CheckAndRestoreAll()
        {
            int available = 0, restored = 0;
            var failures = new List<string>();

            void Check(string title, Func<bool?> isLocked, Action restore)
            {
                try
                {
                    switch (isLocked())
                    {
                        case false:
                            available++;
                            return;
                        case null:
                            failures.Add($"{title} — не удалось прочитать политику.");
                            return;
                    }
                    restore();
                    if (isLocked() == false)
                        restored++;
                    else
                        failures.Add($"{title} — снятие ограничения не подтверждено.");
                }
                catch (Exception ex)
                {
                    failures.Add($"{title} — {ex.Message}");
                }
            }

            Check("Диспетчер задач", TaskManagerUnlocker.IsLocked, () =>
            {
                if (!TaskManagerUnlocker.Unlock())
                    throw new InvalidOperationException("Windows не разрешила изменение или запрос UAC отменён.");
            });
            foreach (var policy in UserRestriction.All)
                Check(policy.Title, () => policy.IsRestricted(Registry.CurrentUser),
                    () => policy.Restore(Registry.CurrentUser));

            string summary = $"Без запрета: {available}. Разблокировано: {restored}. Ошибок: {failures.Count}.";
            return (string.Join(Environment.NewLine, failures.Prepend(summary)), failures.Count > 0);
        }

    }
}
