using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class PowerPage : Page
{
    private readonly System.Windows.Threading.DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private TimerRecord? timer;
    private readonly SemaphoreSlim timerGate = new(1,1);
    private int hibernate;
    private Guid current;
    private bool busy;

    public PowerPage()
    {
        InitializeComponent();
        clock.Tick += async (_, _) => await ShowTimer();
        Loaded += Refresh;
        Unloaded += (_, _) => clock.Stop();
    }

    private async void Refresh(object sender, RoutedEventArgs e)
    {
        clock.Start();
        _ = ShowTimer();
        if (!busy) await Load();
    }

    private async Task Load(ChangeResult? message = null)
    {
        busy = true;
        Editor.IsEnabled = false;
        Timeouts.Children.Clear();
        Limits.Children.Clear();
        HibernateButton.Visibility = Visibility.Collapsed;
        HibernateState.Text = "";
        Active.Text = L.T("Чтение параметров…");
        Plans.ItemsSource = null;
        try
        {
            var (active, plans, caps, rows, hib, restriction) = await Task.Run(() =>
            {
                var id = PowerSettings.Active();
                var capabilities = PowerSettings.Inspect();
                var items = new List<(PowerSettings.PlanSetting setting, int? value, string? reason)>();
                foreach (var t in PowerSettings.Timeouts(id).Cast<PowerSettings.PlanSetting>().Concat(PowerSettings.Limits(id)))
                {
                    try
                    {
                        if (t.Battery && capabilities.Battery == 0) items.Add((t,null,"Нет аккумулятора"));
                        else if (t is PowerSettings.Timeout { Sleep: true } && !capabilities.ClassicSleep) items.Add((t,null,
                            capabilities.Modern != 0 ? "Управляется Modern Standby" : "Сон не поддерживается"));
                        else
                        {
                            int value = (int)t.Read();
                            try { t.Validate(value,true); items.Add((t,value,null)); }
                            catch (Exception ex) { items.Add((t,value,ex.Message)); }
                        }
                    }
                    catch (Exception ex) { items.Add((t,null,L.T("Ошибка чтения.") + " " + L.T(ex.Message))); }
                }
                int state = -1;
                string? error = null;
                try
                {
                    state = PowerSettings.HibernateState(capabilities);
                    PowerSettings.Hibernate.Validate(1-state, false);
                }
                catch (Exception ex) { error = ex.Message; }
                return (id,PowerSettings.Plans(),capabilities,items,state,error);
            }).WaitAsync(TimeSpan.FromSeconds(12));
            current = active;
            Plans.ItemsSource = plans;
            var selected = plans.Find(p => p.Id == current);
            Plans.SelectedItem = selected;
            Active.Text = $"{L.T("Активна")} · {selected?.Name ?? active.ToString()}" +
                (caps.Modern != 0 ? "\n" + L.T("Modern Standby · доступные схемы могут быть ограничены") : "");
            foreach (var (setting, value, reason) in rows) AddRow(setting,value,reason);
            hibernate = hib;
            HibernateState.Text = L.T(caps.Hibernate) + (restriction == null ? "" : " · " + L.T(restriction));
            HibernateButton.Content = L.T(hib == 1 ? "Выключить" : "Включить");
            if (restriction == null) HibernateButton.Visibility = Visibility.Visible;
            Status.Text = L.T(message?.Message ?? "");
            Status.SetResourceReference(TextBlock.ForegroundProperty, message?.Success == true ? "SuccessBrush" : "WarningBrush");
            Editor.IsEnabled = true;
        }
        catch (Exception ex)
        {
            Active.Text = L.T("Не удалось загрузить параметры питания.");
            Status.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            Status.Text = L.T(message?.Message ?? "") + " " + L.T(ex.Message);
        }
        finally { busy = false; }
    }

    private async void ToggleHibernate(object sender, RoutedEventArgs e)
    {
        if (hibernate is 0 or 1)
            await Apply(PowerSettings.Hibernate, hibernate, 1-hibernate,
                L.T(hibernate == 1 ? "Выключить" : "Включить") + "\n" + HibernateHint.Text);
    }

    private void AddRow(PowerSettings.PlanSetting setting, int? seconds, string? reason)
    {
        bool cpu = setting is PowerSettings.CpuLimit;
        var row = new DockPanel { Margin = new Thickness(0,6,0,0) };
        string value = cpu ? (seconds.HasValue ? $"{seconds} %" : "") : seconds switch
        {
            null => "", 0 => L.T("никогда"), > 0 when seconds % 60 == 0 => $"{seconds/60} {L.T("мин")}",
            _ => $"{unchecked((uint)seconds.Value)} {(L.IsEnglish ? "s" : "с")}"
        };
        if (reason == null)
        {
            var input = new TextBox { Width=90, MaxLength=cpu ? 3 : 4, Tag=cpu ? "%" : L.T("Минуты"), Margin=new Thickness(8,0,8,0) };
            AutomationProperties.SetName(input,L.T(setting.Title) + (cpu ? " · %" : " · " + L.T("Минуты")));
            input.SetResourceReference(StyleProperty,"SearchInput");
            var apply = new Button { Content=L.T("Применить") };
            apply.Click += async (_,_) =>
            {
                if (!int.TryParse(input.Text,out var amount) || amount < 0 || amount > (cpu ? 100 : 1440))
                {
                    AppDialogs.Show(L.T(cpu ? "Введите целое число от 0 до 100." : "Введите целое число от 0 до 1440."), L.T(setting.Title));
                    return;
                }
                string next = cpu ? $"{amount} %" : amount == 0 ? L.T("никогда") : amount + " " + L.T("мин");
                await Apply(setting,seconds!,cpu ? amount : amount*60,$"{value} → {next}");
            };
            DockPanel.SetDock(apply,Dock.Right);
            DockPanel.SetDock(input,Dock.Right);
            row.Children.Add(apply);
            row.Children.Add(input);
        }
        row.Children.Add(new TextBlock { Text = $"{L.T(setting.Title)} · {value} {L.T(reason ?? "")}", TextWrapping=TextWrapping.Wrap,
            VerticalAlignment=VerticalAlignment.Center });
        (cpu ? Limits : Timeouts).Children.Add(row);
    }

    private async void Switch(object sender, RoutedEventArgs e)
    {
        if (Plans.SelectedItem is PowerPlan plan && plan.Id != current)
            await Apply(PowerSettings.Current,current.ToString(),plan.Id.ToString(),$"{current} → {plan.Name}");
        else AppDialogs.Show(L.T("Выберите другую доступную схему."),L.T("Электропитание"));
    }

    private static bool Confirm(string text) => AppDialogs.Show(text,L.T("Электропитание"),
        MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel) == MessageBoxResult.OK;

    private async Task Apply(IChangeTarget target, object expected, object desired, string preview)
    {
        if (busy || !Confirm($"{L.T(target.Title)}\n{preview}\n" + L.T("Изменение вступит в силу сразу. Продолжить?"))) return;
        busy = true;
        Editor.IsEnabled = false;
        try
        {
            if (SettingsService.Current.CreateRestorePointBeforeChanges)
            {
                string status = await RestorePointService.CreateAsync();
                if (status != RestorePointService.Created || !IsLoaded)
                {
                    if (IsLoaded) await Load(new(false,status));
                    return;
                }
            }
            await Load(await ChangeHistory.ApplyAsync(target,expected,desired));
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Power",nameof(Apply),ex);
            await Load(new(false,ex.Message));
        }
        finally { busy = false; }
    }

    private async Task ShowTimer(Func<Task>? action = null)
    {
        if (action != null)
        {
            Start.IsEnabled = Stop.IsEnabled = false;
            await timerGate.WaitAsync();
        }
        else if (!timerGate.Wait(0)) return;
        try
        {
            if (action != null) await action();
            timer = await Task.Run(ShutdownWorker.Read);
            Stop.IsEnabled = timer?.Status == TimerStatus.Pending;
            Start.IsEnabled = timer?.Status is not (TimerStatus.Pending or TimerStatus.Sending);
            TimerInfo.SetResourceReference(TextBlock.ForegroundProperty,
                timer?.Status is TimerStatus.Failed or TimerStatus.Interrupted or TimerStatus.Conflict or TimerStatus.Expired
                ? "WarningBrush" : "ThemeText");
            TimerInfo.Text = timer?.Status switch
            {
                TimerStatus.Pending => string.Format(L.T("Выключение {0:g} · осталось {1}"),
                    timer.Deadline.LocalDateTime,
                    TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((timer.Deadline - DateTimeOffset.UtcNow).TotalSeconds))).ToString("c")),
                TimerStatus.Cancelled => L.T("Таймер отменён."),
                TimerStatus.Sending => L.T("Запрос передаётся Windows…"),
                TimerStatus.Requested => L.T("Запрос отправлен. Завершение работы не подтверждено."),
                TimerStatus.Failed => string.Format(L.T("Запрос не подтверждён. Код ошибки {0}."),timer.Error),
                TimerStatus.Conflict => L.T("Windows уже завершает работу или запланировано другое выключение. Чужой таймер не отменён."),
                TimerStatus.Expired => L.T("Срок таймера пропущен. Запрос не отправлен."),
                TimerStatus.Interrupted => L.T("Работа таймера прервана. Проверьте состояние Windows."),
                _ => L.T("Таймер не запущен")
            };
        }
        catch (Exception ex)
        {
            Start.IsEnabled = Stop.IsEnabled = false;
            TimerInfo.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            TimerInfo.Text = L.T("Проверьте состояние таймера.") + " " + ex.Message;
            if (action != null) AppDialogs.Show(TimerInfo.Text,L.T("Таймер"),MessageBoxButton.OK,MessageBoxImage.Error);
        }
        finally { timerGate.Release(); }
    }

    private async void Schedule(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Minutes.Text, out int delay) || delay is < 1 or > 1440)
        {
            AppDialogs.Show(L.T("Введите целое число от 1 до 1440 минут."), L.T("Таймер"));
            return;
        }
        if (!Confirm(string.Format(L.T("Выключить компьютер через {0} мин? Сохраните документы. Закрытие окна не отменит таймер. Для отмены вернитесь в раздел «Электропитание»."),delay))) return;
        await ShowTimer(() => ShutdownWorker.StartAsync(delay));
    }

    private async void Cancel(object sender, RoutedEventArgs e)
    {
        if (timer is { Status: TimerStatus.Pending } expected)
            await ShowTimer(() => Task.Run(() => ShutdownWorker.Cancel(expected)));
    }
}
