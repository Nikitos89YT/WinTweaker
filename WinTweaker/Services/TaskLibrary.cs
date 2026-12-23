using System.IO;
using System.Text.Json;

namespace WinTweaker.Services;

// The full library has no mutation path. In particular it never produces an editable StartupSystemItem.
// GetTasks(1) includes hidden tasks. Arguments, subscriptions and COM handler data are never requested.
internal static class TaskLibrary
{
    private const string Query = """
        $scheduler = New-Object -ComObject 'Schedule.Service'
        $scheduler.Connect()
        $folders = New-Object System.Collections.Stack
        $folders.Push($scheduler.GetFolder('\'))
        $failed = 0
        function FormatTime($time) {
            if ($time -and $time.Year -gt 1900) { $time.ToString('yyyy-MM-dd HH:mm:ss') }
        }
        $rows = while ($folders.Count) {
            $folder = $folders.Pop()
            try { foreach ($sub in $folder.GetFolders(0)) { $folders.Push($sub) } } catch { $failed++ }
            try { $tasks = $folder.GetTasks(1) } catch { $failed++; continue }
            foreach ($task in $tasks) {
                try {
                    $row = [ordered]@{
                        Name=[string]$task.Name; Path=[string]$task.Path; State=[int]$task.State
                        Last=FormatTime $task.LastRunTime; Next=FormatTime $task.NextRunTime
                        Result='0x{0:X8}' -f [int]$task.LastTaskResult
                    }
                    try {
                        $definition = $task.Definition
                        $row.Author = [string]$definition.RegistrationInfo.Author
                        $row.Actions = @(foreach ($action in $definition.Actions) {
                            $item = @{ Type=[int]$action.Type }
                            if ($item.Type -eq 0) { $item.Path=[string]$action.Path }
                            if ($item.Type -eq 5) { $item.Id=[string]$action.ClassId }
                            $item
                        })
                        $row.Triggers = @(foreach ($trigger in $definition.Triggers) {
                            @{
                                Type=[int]$trigger.Type; Enabled=[bool]$trigger.Enabled
                                Start=[string]$trigger.StartBoundary; End=[string]$trigger.EndBoundary
                                Interval=[string]$trigger.Repetition.Interval; Duration=[string]$trigger.Repetition.Duration
                                Delay=[string]$trigger.Delay; Days=[string]$trigger.DaysInterval
                                Weeks=[string]$trigger.WeeksInterval
                            }
                        })
                    } catch { $failed++; $row.Partial = $true }
                    [PSCustomObject]$row
                } catch { $failed++ }
            }
        }
        ConvertTo-Json -InputObject @{ Rows=@($rows); Failed=$failed } -Depth 6 -Compress
        """;

    internal static async Task<DiagnosticResult> ReadAsync(CancellationToken token) =>
        Parse(await InventoryQuery.ReadAsync(Query, token).ConfigureAwait(false), token);

    internal static DiagnosticResult Parse(string json, CancellationToken token = default)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var rows = new List<DiagnosticEntry>();
        foreach (var task in root.GetProperty("Rows").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string name = Field(task, "Name");
            string path = Field(task, "Path");
            if (name == "" || path == "") throw new InvalidDataException(L.T("Неполный ответ планировщика."));
            int group = task.GetProperty("State").GetInt32();
            var state = L.T(group switch
            {
                1 => "Отключена", 2 => "В очереди", 3 => "Готова", 4 => "Выполняется", _ => "Неизвестно"
            });
            string Text(string key) => Field(task, key) is { Length: > 0 } s ? s : "—";
            string List(string key, Func<JsonElement, string> format) =>
                task.TryGetProperty(key, out var array) && array.GetArrayLength() > 0
                    ? string.Join("\n  ", array.EnumerateArray().Select(format)) : "—";
            var details = $"{L.T("Путь")} · {path}\n{L.T("Автор")} · {Text("Author")}\n" +
                $"{L.T("Последний запуск")} · {Text("Last")}    {L.T("Результат")} · {Text("Result")}\n" +
                $"{L.T("Следующий запуск")} · {Text("Next")}\n" +
                $"{L.T("Триггеры")}\n  {List("Triggers", Trigger)}\n" +
                $"{L.T("Действия без аргументов")}\n  {List("Actions", ActionText)}";
            if (task.TryGetProperty("Partial", out _)) details += "\n" + L.T("Часть сведений недоступна.");
            rows.Add(new(name, $"{state}  ·  {Text("Author")}", details, group is >= 1 and <= 4 ? group : 5));
        }
        return new(rows.OrderBy(x => x.Title).ToList(),
            L.T("Доступные задания, включая скрытые. Аргументы и данные обработчиков скрыты."),
            root.GetProperty("Failed").GetInt32());
    }

    private static string Field(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static string ActionText(JsonElement action)
    {
        switch (action.GetProperty("Type").GetInt32())
        {
            case 0:
                return L.T("Запуск программы") + " · " + ExecutablePath(Field(action,"Path"));
            case 5: return "COM · " + (Guid.TryParse(Field(action, "Id"), out var id) ? id.ToString("B") : "—");
            case 6: return L.T("Электронная почта");
            case 7: return L.T("Сообщение");
            default: return L.T("Неизвестно");
        }
    }

    internal static string ExecutablePath(string value)
    {
        string path = value.Trim().Trim('"');
        // A malformed executable property could contain arguments. Suppress ambiguous values.
        if (path.Length == 0 || path.IndexOfAny(['"', '\r', '\n']) >= 0 ||
            !(path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
              path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
              path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)) ||
            System.Text.RegularExpressions.Regex.IsMatch(path, @"(?i)\.(exe|cmd|bat)\s"))
            return "—";
        return path;
    }

    private static string Trigger(JsonElement trigger)
    {
        var type = L.T(trigger.GetProperty("Type").GetInt32() switch
        {
            0 => "Событие", 1 => "По времени", 2 => "Ежедневно", 3 => "Еженедельно",
            4 => "Ежемесячно", 5 => "По дням недели месяца", 6 => "При простое",
            7 => "При регистрации", 8 => "При загрузке", 9 => "При входе",
            11 => "Изменение сеанса", 12 => "Особый триггер", _ => "Неизвестно"
        });
        var labels = new List<string> { type };
        if (trigger.TryGetProperty("Enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False)
            labels.Add(L.T("Отключён"));
        void Add(string key, string label)
        {
            if (Field(trigger, key) is { Length: > 0 } value) labels.Add($"{L.T(label)} {value}");
        }
        Add("Start", "с");
        Add("End", "до");
        Add("Days", "Интервал в днях");
        Add("Weeks", "Интервал в неделях");
        Add("Delay", "Задержка");
        Add("Interval", "Повтор");
        Add("Duration", "Длительность");
        return string.Join(" · ", labels);
    }
}
