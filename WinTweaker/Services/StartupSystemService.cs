using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace WinTweaker.Services
{
    public class StartupSystemItem
    {
        public string Name { get; set; } = "";

        public string Value { get; set; } = "";

        public string Source { get; set; } = "";

        public string Location { get; set; } = "";

        public string StatusText { get; set; } = "";

        public int LogonIndex { get; set; }
        public bool Enabled { get; set; } = true;
        public bool CanEdit { get; set; }

        public bool IsCritical { get; set; }

        public string DisplayName => Name;
        public string Details { get; init; } = "";
        public string TaskState { get; init; } = "";
    }

    public static class StartupSystemService
    {
        // =========================================================
        // WINLOGON
        // =========================================================

        private const string WinlogonSubKey =
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";

        // =========================================================
        // WINLOGON / SHELL / USERINIT
        // =========================================================

        public static List<StartupSystemItem> GetWinlogonItems()
        {
            var result =
                new List<StartupSystemItem>();

            try
            {
                using RegistryKey? key =
                    Registry.LocalMachine.OpenSubKey(
                        WinlogonSubKey,
                        writable: false);

                if (key == null)
                    return result;

                // -----------------------------------------------------
                // SHELL
                // -----------------------------------------------------

                string? shell =
                    key.GetValue(
                        "Shell",
                        null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames)
                    as string;

                if (!string.IsNullOrWhiteSpace(shell))
                {
                    result.Add(
                        new StartupSystemItem
                        {
                            Name =
                                "Winlogon → Shell",

                            Value =
                                shell,

                            Source =
                                "Winlogon",

                            Location =
                                @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\Shell",

                            StatusText =
                                L.T("🔒 Системный"),

                            CanEdit =
                                false,

                            IsCritical =
                                true
                        });
                }

                // -----------------------------------------------------
                // USERINIT
                // -----------------------------------------------------

                string? userinit =
                    key.GetValue(
                        "Userinit",
                        null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames)
                    as string;

                if (!string.IsNullOrWhiteSpace(userinit))
                {
                    result.Add(
                        new StartupSystemItem
                        {
                            Name =
                                "Winlogon → Userinit",

                            Value =
                                userinit,

                            Source =
                                "Winlogon",

                            Location =
                                @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\Userinit",

                            StatusText =
                                L.T("🔒 Системный"),

                            CanEdit =
                                false,

                            IsCritical =
                                true
                        });
                }
            }
            catch
            {
            }

            return result;
        }

        // =========================================================
        // USERINIT
        // =========================================================

        public static StartupSystemItem? GetUserinit()
        {
            try
            {
                using RegistryKey? key =
                    Registry.LocalMachine.OpenSubKey(
                        WinlogonSubKey,
                        writable: false);

                if (key == null)
                    return null;

                string? userinit =
                    key.GetValue(
                        "Userinit",
                        null,
                        RegistryValueOptions.DoNotExpandEnvironmentNames)
                    as string;

                if (string.IsNullOrWhiteSpace(userinit))
                    return null;

                return new StartupSystemItem
                {
                    Name =
                        "Userinit",

                    Value =
                        userinit,

                    Source =
                        "Winlogon",

                    Location =
                        @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\Userinit",

                    StatusText =
                        L.T("🔒 Системный"),

                    CanEdit =
                        false,

                    IsCritical =
                        true
                };
            }
            catch
            {
                return null;
            }
        }

        // =========================================================
        // LOGON TASKS
        // =========================================================

        /// <summary>
        /// Получает задачи Планировщика, имеющие LogonTrigger.
        /// Не зависит от языка Windows.
        /// </summary>
        public static List<StartupSystemItem> GetLogonTasks() =>
            GetLogonTasksAsync(default).GetAwaiter().GetResult();

        internal static async Task<List<StartupSystemItem>> GetLogonTasksAsync(CancellationToken token)
        {
            const string script = """
                function FormatTime($time) {
                    if ($time -and $time.Year -gt 1900) { $time.ToString('yyyy-MM-dd HH:mm:ss') }
                }
                $items = foreach ($task in Get-ScheduledTask) {
                    if ($task.Triggers.CimClass.CimClassName -notcontains 'MSFT_TaskLogonTrigger') { continue }
                    $info = $null
                    try { $info = Get-ScheduledTaskInfo -InputObject $task } catch { }
                    $actions = foreach ($a in $task.Actions) {
                        if ($a.Execute) { [string]$a.Execute }
                        else { [string]$a.CimClass.CimClassName }
                    }
                    $triggers = foreach ($t in $task.Triggers) {
                        $type = $t.CimClass.CimClassName -replace '^MSFT_Task','' -replace 'Trigger$',''
                        if (!$t.Enabled) { $type += ' (off)' }
                        if ($t.StartBoundary) { $type += ' ' + $t.StartBoundary }
                        $type
                    }
                    $index = 0
                    foreach ($t in $task.Triggers) {
                        $index++
                        if ($t.CimClass.CimClassName -ne 'MSFT_TaskLogonTrigger') { continue }
                        [PSCustomObject]@{
                            Index = $index
                            Enabled = [bool]$t.Enabled
                            Author = [string]$task.Author
                            TaskName = [string]$task.TaskName
                            TaskPath = [string]$task.TaskPath
                            State = [string]$task.State
                            Description = [string]$task.Description
                            Action = $actions -join ' | '
                            Triggers = $triggers -join ' | '
                            Last = FormatTime $info.LastRunTime
                            Result = $(if ($null -ne $info.LastTaskResult) { '0x{0:X8}' -f $info.LastTaskResult })
                            Next = FormatTime $info.NextRunTime
                        }
                    }
                }
                ConvertTo-Json -InputObject @($items) -Compress
                """;
            var output = await InventoryQuery.ReadAsync(script, token).ConfigureAwait(false);
            return ParseTasks(output);
        }

        internal static List<StartupSystemItem> ParseTasks(string output)
        {
            using var document = JsonDocument.Parse(output);
            var result = new List<StartupSystemItem>();
            foreach (var element in document.RootElement.EnumerateArray())
                AddLogonTask(result, element);
            return result;
        }

        private static void AddLogonTask(
            List<StartupSystemItem> result,
            JsonElement element)
        {
            string taskName =
                GetJsonString(
                    element,
                    "TaskName");

            string taskPath =
                GetJsonString(
                    element,
                    "TaskPath");

            string state =
                GetJsonString(
                    element,
                    "State");

            string action = string.Join(" | ", GetJsonString(element,"Action")
                .Split(" | ",StringSplitOptions.RemoveEmptyEntries)
                .Select(TaskLibrary.ExecutablePath));

            if (string.IsNullOrWhiteSpace(taskName))
                taskName =
                    L.T("Неизвестная задача");

            if (string.IsNullOrWhiteSpace(taskPath))
                taskPath =
                    @"\";

            string fullTaskPath =
                taskPath + taskName;

            bool disabled =
                state.Equals(
                    "Disabled",
                    StringComparison.OrdinalIgnoreCase);

            string Field(string name) =>
                string.IsNullOrWhiteSpace(GetJsonString(element, name)) ? "—" : GetJsonString(element, name);
            string details = L.F($"Состояние задачи · {Field("State")}    Автор · {Field("Author")}\n") +
                L.F($"Описание · {Field("Description")}\nТриггеры · {Field("Triggers")}\n") +
                L.F($"Последний запуск · {Field("Last")}    Код · {Field("Result")}\n") +
                L.F($"Следующий запуск · {Field("Next")}\nДействия без аргументов · {Field("Action")}");
            int index = element.GetProperty("Index").GetInt32();
            bool enabled = element.GetProperty("Enabled").GetBoolean();
            result.Add(
                new StartupSystemItem
                {
                    Name =
                        L.F($"Планировщик → {taskName}"),

                    Value =
                        string.IsNullOrWhiteSpace(action)
                            ? L.T("Команда не определена")
                            : action,

                    Source =
                        L.T("Планировщик задач"),

                    Location =
                        fullTaskPath,

                    StatusText =
                        disabled || !enabled
                            ? L.T("🟠 Отключено")
                            : L.T("🟣 При входе"),

                    LogonIndex = index,
                    Details = details,
                    TaskState = state,
                    Enabled = enabled && !disabled,
                    CanEdit = (state is "Ready" or "Running" or "Queued") &&
                        IsEditableTask(fullTaskPath, GetJsonString(element, "Author")),

                    IsCritical =
                        false
                });
        }

        private static bool IsEditableTask(string path, string author) =>
            path.StartsWith(@"\", StringComparison.Ordinal) &&
            !path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase) &&
            !author.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase);

        internal static void SetLogonEnabled(string path, int index, bool enabled)
        {
            int split = path.LastIndexOf('\\');
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true)!)!;
            scheduler.Connect();
            dynamic folder = scheduler.GetFolder(split == 0 ? @"\" : path[..split]);
            dynamic task = folder.GetTask(path[(split + 1)..]);
            dynamic definition = task.Definition;
            if (!task.Enabled || !IsEditableTask((string)task.Path, (string?)definition.RegistrationInfo.Author ?? ""))
                throw new InvalidOperationException(L.T("Задача защищена или отключена целиком."));
            dynamic trigger = definition.Triggers[index];
            if ((int)trigger.Type != 9 || (bool)trigger.Enabled == enabled)
                throw new InvalidOperationException(L.T("Триггер изменился. Обновите список."));
            trigger.Enabled = enabled;
            // TASK_UPDATE | TASK_DONT_ADD_PRINCIPAL_ACE | TASK_IGNORE_REGISTRATION_TRIGGERS
            folder.RegisterTaskDefinition(task.Name, definition, 4 | 16 | 32, null, null,
                definition.Principal.LogonType, null);
            dynamic updated = folder.GetTask(path[(split + 1)..]).Definition.Triggers[index];
            if ((int)updated.Type != 9 || (bool)updated.Enabled != enabled)
                throw new InvalidOperationException(L.T("Не удалось подтвердить состояние триггера."));
        }

        // =========================================================
        // ALL SYSTEM STARTUP
        // =========================================================

        public static List<StartupSystemItem> GetAllSystemStartup()
        {
            var result =
                new List<StartupSystemItem>();

            result.AddRange(
                GetWinlogonItems());

            result.AddRange(
                GetLogonTasks());

            return result;
        }

        // =========================================================
        // OPEN WINLOGON LOCATION
        // =========================================================

        public static bool OpenWinlogonLocation()
        {
            try
            {
                Process.Start(
                    new ProcessStartInfo
                    {
                        FileName =
                            "regedit.exe",

                        UseShellExecute =
                            true
                    });

                return true;
            }
            catch
            {
                return false;
            }
        }

        // =========================================================
        // JSON
        // =========================================================

        private static string GetJsonString(
            JsonElement element,
            string propertyName)
        {
            if (!element.TryGetProperty(
                    propertyName,
                    out JsonElement property))
            {
                return "";
            }

            if (property.ValueKind ==
                JsonValueKind.String)
            {
                return property.GetString() ?? "";
            }

            return property.ToString();
        }
    }
}