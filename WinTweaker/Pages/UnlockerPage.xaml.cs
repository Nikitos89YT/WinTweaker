using System.Windows;
using System.Windows.Controls;
using WinTweaker.Components;
using WinTweaker.Services;

namespace WinTweaker.Pages;

public partial class UnlockerPage : Page
{
    private readonly List<UnlockerCard> _cards = [];
    private CancellationTokenSource? _scan;
    private bool _changing;
    private UnlockValue[] _plan = [];
    private List<PolicyFinding>? _findings;

    private void UpdateUnlockAll()
    {
        UnlockAll.Content = L.F($"Разблокировать всё ({_plan.Length})");
        UnlockAll.IsEnabled = !_changing && _scan == null && _plan.Length > 0;
    }

    public UnlockerPage()
    {
        InitializeComponent();
        States.Items.Add(L.T("Все состояния"));
        States.Items.Add(L.T("Возможный конфликт"));
        foreach (var state in Enum.GetValues<PolicyState>()) States.Items.Add(UnlockerCard.Label(state));
        States.SelectedIndex = 0;
        States.SelectionChanged += (_, _) => Filter();
        Sources.SelectionChanged += (_, _) => Filter();
        Search.TextChanged += (_, _) => Filter();
        OnlyIssues.Click += (_, _) => Filter();
        Loaded += async (_, _) => await RefreshAsync();
        Unloaded += (_, _) => _scan?.Cancel();
    }

    public void SearchFor(string query)
    {
        OnlyIssues.IsChecked = false;
        States.SelectedIndex = Sources.SelectedIndex = 0;
        Search.Text = query;
        Scroll.ScrollToTop();
    }

    private void Filter()
    {
        string query = Search.Text.Trim();
        int shown = 0;
        bool Matches(PolicyFinding row)
        {
            var rule = row.Rule;
            return (Sources.SelectedIndex == 0 || Sources.SelectedIndex == (int)row.Scope)
                && (States.SelectedIndex == 0 || (States.SelectedIndex == 1 ? row.Conflict : States.SelectedIndex - 2 == (int)row.State))
                && (OnlyIssues.IsChecked != true || row.Attention)
                && (query.Length == 0 || $"{rule.Title} {L.T(rule.Title)} {L.T(rule.Description)} {rule.Id} {rule.Description} {row.Location} {row.Detail}"
                    .Contains(query, StringComparison.OrdinalIgnoreCase));
        }
        foreach (var card in _cards)
        {
            card.FilterScopes(Matches);
            if (card.Visibility == Visibility.Visible) shown++;
        }
        Empty.Visibility = shown == 0 && _cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = _cards.Count == 0 ? "" : L.F($"Показано {shown} из {_cards.Count}");
    }

    private void ShowResults(List<PolicyFinding> findings, Guid? testId, string? unavailable)
    {
        var user = findings.Single(r => r.Rule.Id == "POL-01" && r.Scope == PolicyScope.HKCU);
        var machine = findings.Single(r => r.Rule.Id == "POL-01" && r.Scope == PolicyScope.HKLM);
        (PolicyFinding Row, string Recovery, TestAction Action) Present(PolicyFinding row)
        {
            TestAction action = row == user && unavailable == null
                ? PolicySettings.Allowed(user, machine, testId) : TestAction.None;
            if (action == TestAction.Start) action = TestAction.None;
            string recovery = action switch
            {
                TestAction.Restore => L.T("Запись совпадает с подтверждённым тестом WinTweaker. При восстановлении состояние будет проверено повторно."),
                _ when row.Scope == PolicyScope.HKLM => L.T("Системная область. Доступен только просмотр."),
                _ when _plan.Any(x => x.Id == row.Rule.Id) => L.T("Можно удалить только указанное значение HKCU с сохранением снимка."),
                _ when row.State == PolicyState.Restricted && unavailable != null => L.T("Только чтение. ") + unavailable,
                _ when row.State == PolicyState.Missing => L.T("Нет параметра для восстановления."),
                _ when row.State == PolicyState.Restricted && PolicyUnlock.Targets.ContainsKey(row.Rule.Id) =>
                    L.T("Только чтение. Проверьте права на запись, системную политику и источник ограничения."),
                _ => L.T("Только чтение. Происхождение записи не подтверждено.")
            };
            return (row, recovery, action);
        }

        var groups = findings.GroupBy(row => row.Rule.Id)
            .OrderByDescending(group => group.Any(row => row.Attention)).ToArray();
        foreach (var group in groups)
        {
            var card = new UnlockerCard();
            var items = group.Select(Present).ToArray();
            card.SetFindings(items);
            if (_plan.SingleOrDefault(x => x.Id == group.Key) is { } value)
                card.EnableUnlock(async (_, _) => await UnlockAsync([value], 0));
            var action = items.SingleOrDefault(item => item.Action != TestAction.None).Action;
            if (action != TestAction.None) card.ActionClicked += async (_, _) => await ChangeAsync(action, testId);
            _cards.Add(card);
            PolicyCards.Children.Add(card);
        }

        int restricted = groups.Count(g => g.Any(r => r.State == PolicyState.Restricted));
        int conflicts = groups.Count(g => g.Any(r => r.Conflict));
        int uncertain = findings.Count(r => r.Uncertain);
        Summary.Text = restricted > 0 ? L.F($"Политик с ограничениями: {restricted}") :
            uncertain > 0 ? L.T("Не все ограничения удалось проверить") :
            findings.Any(r => r.State == PolicyState.Detected) ? L.T("Есть записи для проверки") : L.T("Ограничения не обнаружены");
        var notes = new List<string>();
        if (uncertain > 0) notes.Add(L.F($"Проверка неполная. Без оценки: {uncertain}"));
        if (conflicts > 0) notes.Add(L.F($"Возможные конфликты: {conflicts}"));
        if (findings.Any(r => r.State == PolicyState.Detected)) notes.Add(L.T("Есть записи для проверки"));
        BatchResult.Text = notes.Count == 0 ? L.T("Проверено 28 политик, DisallowRun и IFEO") : string.Join("   ·   ", notes);
        BatchResult.SetResourceReference(TextBlock.ForegroundProperty, notes.Count > 0 ? "WarningBrush" : "ThemeMuted");
        Filter();
    }

    private void Busy(bool busy)
    {
        RefreshButton.IsEnabled = PolicyCards.IsEnabled = !busy;
        BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BusyBar.IsIndeterminate = busy;
        UpdateUnlockAll();
    }

    private async Task RefreshAsync()
    {
        if (_changing) return;
        _scan?.Cancel();
        using var scan = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        _scan = scan;
        var token = scan.Token;
        _plan = [];
        _findings = null;
        Busy(true);
        Summary.Text = L.T("Проверка ограничений…");
        BatchResult.Text = L.T("Только чтение");
        PolicyCards.Children.Clear();
        _cards.Clear();
        Filter();
        try
        {
            var findings = await Task.Run(() => PolicyDiagnostics.Scan(token), token).WaitAsync(token);
            Guid? testId = null;
            string? unavailable = null;
            try
            {
                await Task.Run(PolicySettings.RequireLocal, token).WaitAsync(token);
                testId = await ChangeHistory.FindAsync(PolicySettings.Test.Id).WaitAsync(token);
                var plan = await ChangeHistory.PlanAsync(findings, token).WaitAsync(token);
                token.ThrowIfCancellationRequested();
                _plan = plan;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { unavailable = ex.Message; }
            token.ThrowIfCancellationRequested();
            _findings = findings;
            ShowResults(findings, testId, unavailable);
        }
        catch (Exception ex)
        {
            if (_scan != scan) return;
            Summary.Text = L.T("Проверка не завершена");
            BatchResult.Text = ex is OperationCanceledException ? L.T("Проверка прервана. Повторите позже.") : ex.Message;
        }
        finally
        {
            if (_scan == scan)
            {
                _scan = null;
                Busy(false);
            }
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void UnlockAll_Click(object sender, RoutedEventArgs e)
    {
        int active = _findings?.Where(r => r.State is PolicyState.Restricted or PolicyState.Detected)
            .DistinctBy(r => r.Rule.Id).Count() ?? 0;
        await UnlockAsync(_plan.ToArray(), active - _plan.Length);
    }

    private async Task UnlockAsync(UnlockValue[] plan, int excluded)
    {
        if (_changing || _scan != null || plan.Length == 0) return;
        _changing = true;
        Busy(true);
        var id = Guid.NewGuid();
        bool confirmed = false;
        string? error = null;
        try
        {
            var prepared = await ChangeHistory.PrepareAsync(id, plan);
            if (!prepared.Success) error = prepared.Message;
            else
            {
                string question = L.T("Подтвердите, что вы вправе изменить эти локальные ограничения и знаете их источник. Если источник неизвестен или ограничение задано организацией, нажмите «Отмена».") +
                    "\n\n" + string.Join("\n\n", plan.Select(x => x.Preview)) + "\n\n" +
                    L.T("Снимок сохранён в центре восстановления. Удалить перечисленные значения?");
                confirmed = IsLoaded && AppDialogs.Show(question, L.T("Разблокировать"), MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK;
                var result = await ChangeHistory.FinishAsync(id, plan, confirmed);
                if (!result.Success && result.Message.Length > 0) error = result.Message;
            }
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Unlocker", nameof(UnlockAsync), ex);
            error = L.T("Проверьте состояние ограничений и журнал восстановления.");
        }
        finally { _changing = false; Busy(false); }

        if (!IsLoaded)
        {
            if (confirmed) await Task.Run(() => PolicyDiagnostics.Scan(default));
            return;
        }
        await RefreshAsync();
        if (!IsLoaded) return;
        if (!confirmed)
        {
            if (error != null)
                AppDialogs.Show(L.T(error), "Unlocker", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        int success = plan.Count(x => x.Status == "Записано" && PolicyUnlock.Cleared(x.Id, _findings));
        int skipped = plan.Count(x => x.Status == "Отменено");
        int failed = plan.Length - success - skipped;
        string report = L.F($"Снято: {success}. Пропущено: {skipped + excluded}. Ошибок: {failed}.");
        foreach (var item in plan.Where(x => x.Status != "Записано" || !PolicyUnlock.Cleared(x.Id, _findings)))
            report += $"\n{item.Label} · {L.T(item.Status == "Записано" ? "Ошибка проверки" : item.Status)}";
        if (error != null) report += "\n" + L.T(error);
        if (success > 0) report += "\n" + L.T("Проверены значения реестра. Доступ могут ограничивать и другие правила.") +
            " " + L.T(PolicyUnlock.FollowUp);
        AppDialogs.Show(report, "Unlocker", MessageBoxButton.OK,
            failed > 0 || error != null ? MessageBoxImage.Warning : MessageBoxImage.None);
    }

    private async Task ChangeAsync(TestAction action, Guid? testId)
    {
        if (_changing || _scan != null || action != TestAction.Restore || testId == null) return;
        string question = L.T("Восстановить исходное состояние после собственного теста? Подтвердите, что после теста ограничение не менялось извне.\n\nDWORD 1 → отсутствует");
        if (AppDialogs.Show(question + "\n" + PolicySettings.Test.Scope, L.T(PolicySettings.Test.Title),
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        _changing = true;
        Busy(true);
        ChangeResult result;
        try
        {
            result = await ChangeHistory.RestoreAsync(testId.Value);
        }
        catch (Exception ex) { result = new(false, ex.Message); }
        finally { _changing = false; Busy(false); }
        if (!IsLoaded) return;
        await RefreshAsync();
        if (IsLoaded) AppDialogs.Show(result.Message, "Unlocker", MessageBoxButton.OK,
            result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }
}
