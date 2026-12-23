using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.Principal;
using Microsoft.Win32;

namespace WinTweaker.Services;

internal sealed record PowerPlan(Guid Id, string Name)
{
    public override string ToString() => Name;
}

internal static class PowerSettings
{
    private const string Dll = "powrprof.dll";
    private const int Scheme = 16, ActiveScheme = 19;
    [DllImport(Dll)] private static extern uint PowerGetActiveScheme(nint root, out nint guid);
    [DllImport(Dll)] private static extern uint PowerSetActiveScheme(nint root, in Guid guid);
    [DllImport(Dll)] private static extern uint PowerEnumerate(nint root, nint plan, nint sub, int what, uint index, out Guid guid, ref uint size);
    [DllImport(Dll)] private static extern uint PowerReadFriendlyName(nint root, in Guid plan, nint sub, nint setting, [Out] byte[] data, ref uint size);
    [DllImport(Dll)] private static extern uint PowerReadACValueIndex(nint root, in Guid plan, in Guid sub, in Guid setting, out uint seconds);
    [DllImport(Dll)] private static extern uint PowerReadDCValueIndex(nint root, in Guid plan, in Guid sub, in Guid setting, out uint seconds);
    [DllImport(Dll)] private static extern uint PowerWriteACValueIndex(nint root, in Guid plan, in Guid sub, in Guid setting, uint seconds);
    [DllImport(Dll)] private static extern uint PowerWriteDCValueIndex(nint root, in Guid plan, in Guid sub, in Guid setting, uint seconds);
    [DllImport(Dll)] private static extern uint PowerSettingAccessCheck(int what, in Guid setting);
    [DllImport(Dll)] private static extern uint PowerSettingAccessCheck(int what, nint setting);
    [DllImport(Dll)] private static extern byte GetPwrCapabilities(out Capabilities caps);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint pointer);

    // SYSTEM_POWER_CAPABILITIES, Windows 10+
    [StructLayout(LayoutKind.Explicit, Size = 76)]
    internal struct Capabilities
    {
        [FieldOffset(3)] internal byte S1;
        [FieldOffset(4)] internal byte S2;
        [FieldOffset(5)] internal byte S3;
        [FieldOffset(6)] internal byte S4;
        [FieldOffset(8)] internal byte HiberFile;
        [FieldOffset(20)] internal byte Modern;
        [FieldOffset(22)] internal byte FileType;
        [FieldOffset(30)] internal byte Battery;

        public readonly bool ClassicSleep => Modern == 0 && (S1 | S2 | S3) != 0;
        public readonly string Hibernate => HiberFile == 0 ? "файл отсутствует" :
            FileType == 1 ? "сокращённый файл, только быстрый запуск" :
            FileType == 2 && S4 != 0 ? "полный файл, S4 поддерживается" : "файл есть, доступность S4 не подтверждена";
    }

    internal static Capabilities Inspect() => GetPwrCapabilities(out var caps) != 0 ? caps :
        throw new InvalidOperationException(L.T("Windows не вернула сведения о режимах питания."));

    private static void Check(uint code)
    {
        if (code != 0) throw new Win32Exception((int)code);
    }

    internal static Guid Active()
    {
        Check(PowerGetActiveScheme(0, out var ptr));
        try { return Marshal.PtrToStructure<Guid>(ptr); }
        finally { LocalFree(ptr); }
    }

    internal static List<PowerPlan> Plans()
    {
        List<PowerPlan> plans = [];
        for (uint i = 0; ; i++)
        {
            uint size = 16;
            var result = PowerEnumerate(0, 0, 0, Scheme, i, out var plan, ref size);
            if (result == 259) return plans;
            Check(result);
            byte[] data = new byte[2048];
            size = (uint)data.Length;
            var name = PowerReadFriendlyName(0, plan, 0, 0, data, ref size) == 0
                ? Encoding.Unicode.GetString(data, 0, (int)size).TrimEnd('\0') : plan.ToString();
            plans.Add(new(plan, name));
        }
    }

    internal static IChangeTarget Current { get; } = new Selection();
    private sealed class Selection : IChangeTarget
    {
        public string Id => "F193";
        public string Title => "Активная схема";
        public string Scope => "Windows · активная схема";
        public string Category => "Электропитание";
        public string FollowUp => "Без перезагрузки";
        public object Read() => Active().ToString();
        public void Validate(object? value, bool restoring)
        {
            ManagementGuard.RequireLocal();
            Check(PowerSettingAccessCheck(ActiveScheme, 0));
            if (!Guid.TryParse(value as string, out var id) || !Plans().Any(x => x.Id == id))
                throw new InvalidOperationException(L.T("Выбранная схема больше недоступна."));
        }
        public void Write(object? value) => Check(PowerSetActiveScheme(0, Guid.Parse((string)value!)));
    }

    internal abstract record PlanSetting(Guid Plan, bool Battery) : IChangeTarget
    {
        protected abstract Guid Group { get; }
        protected abstract Guid Key { get; }
        public abstract string Id { get; }
        public abstract string Title { get; }
        public abstract string Scope { get; }
        public string Category => "Электропитание";
        public string FollowUp => "Без перезагрузки. Для отката должна быть активна та же схема.";
        public object Read()
        {
            uint index;
            Check(Battery ? PowerReadDCValueIndex(0, Plan, Group, Key, out index)
                : PowerReadACValueIndex(0, Plan, Group, Key, out index));
            return unchecked((int)index);
        }

        protected abstract void CheckValue(object? value, bool restoring);

        public void Validate(object? value, bool restoring)
        {
            ManagementGuard.RequireLocal();
            if (Battery && Inspect().Battery == 0)
                throw new InvalidOperationException(L.T("Нет аккумулятора"));
            if (Active() != Plan) throw new InvalidOperationException(L.T("Изменилась активная схема. Обновите сведения."));
            Check(PowerSettingAccessCheck(ActiveScheme, 0));
            Check(PowerSettingAccessCheck(Battery ? 1 : 0, Key));
            CheckValue(value, restoring);
        }

        public void Write(object? value)
        {
            CheckValue(value, restoring: true);
            if (Active() != Plan) throw new InvalidOperationException(L.T("Схема изменилась."));
            uint index = unchecked((uint)(int)value!);
            Check(Battery ? PowerWriteDCValueIndex(0, Plan, Group, Key, index)
                : PowerWriteACValueIndex(0, Plan, Group, Key, index));
            if (Active() != Plan) throw new InvalidOperationException(L.T("Параметр записан, но активная схема изменилась."));
            Check(PowerSetActiveScheme(0, Plan));
            if (Active() != Plan) throw new InvalidOperationException(L.T("Схема изменилась."));
        }
    }

    internal sealed record Timeout(Guid Plan, bool Sleep, bool Battery) : PlanSetting(Plan, Battery)
    {
        protected override Guid Group => Sleep ? new("238c9fa8-0aad-41ed-83f4-97be242c8f20") : new("7516b95f-f776-4464-8c53-06167f40cc99");
        protected override Guid Key => Sleep ? new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da") : new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        public override string Id => $"F192.{Plan:D}.{(Sleep ? "sleep" : "screen")}.{(Battery ? "dc" : "ac")}";
        public override string Title => (Sleep ? "Сон" : "Экран") + (Battery ? " · аккумулятор" : " · сеть");
        public override string Scope => $"Схема {Plan} · секунды · {Title}";
        protected override void CheckValue(object? value, bool restoring)
        {
            if (Sleep && !Inspect().ClassicSleep) throw new InvalidOperationException(L.T("Режим не поддерживается."));
            if (value is not int seconds || !restoring && (seconds < 0 || seconds > 86400 || seconds % 60 != 0))
                throw new ArgumentException(L.T("Допустимо от 0 до 1440 минут."));
        }
    }

    internal sealed record CpuLimit(Guid Plan, bool Maximum, bool Battery) : PlanSetting(Plan, Battery)
    {
        protected override Guid Group => new("54533251-82be-4824-96c1-47b60b740d00");
        protected override Guid Key => Maximum ? new("bc5038f7-23e0-4960-96da-33abaf5935ec") : new("893dee8e-2bef-41e0-89c6-b55d0929964c");
        public override string Id => $"F194.{Plan:D}.{(Maximum ? "max" : "min")}.{(Battery ? "dc" : "ac")}";
        public override string Title => (Maximum ? "Максимум ЦП" : "Минимум ЦП") + (Battery ? " · аккумулятор" : " · сеть");
        public override string Scope => $"Схема {Plan} · % · {Title}";

        internal static bool Valid(int min, int max) => min >= 0 && max <= 100 && min <= max;

        protected override void CheckValue(object? value, bool restoring)
        {
            int other = (int)(this with { Maximum = !Maximum }).Read();
            int current = (int)Read();
            if (value is not int percent || current is < 0 or > 100 ||
                !(Maximum ? Valid(other, percent) : Valid(percent, other)))
                throw new ArgumentException(L.T("Проверьте пределы ЦП. Минимум не должен превышать максимум (0–100 %)."));
        }
    }

    internal static IEnumerable<CpuLimit> Limits(Guid plan) =>
        [new(plan,false,false),new(plan,true,false),new(plan,false,true),new(plan,true,true)];

    internal static IChangeTarget Hibernate { get; } = new HibernateSwitch();

    internal static int HibernateState(Capabilities caps)
    {
        if (caps.S4 == 0) throw new PlatformNotSupportedException(L.T("Поддержка S4 не подтверждена."));
        if (caps.HiberFile == 0) return 0;
        if (caps.FileType != 2) throw new PlatformNotSupportedException(L.T("Изменение сокращённого или неизвестного файла не поддерживается."));
        return 1;
    }

    private sealed class HibernateSwitch : IChangeTarget
    {
        public string Id => "F186";
        public string Title => "Гибернация";
        public string Category => "Электропитание";
        public string Scope => "Windows · powercfg /hibernate";
        public string FollowUp => "Без перезагрузки";
        public object Read() => HibernateState(Inspect());
        public void Validate(object? value, bool restoring)
        {
            if (value is not (0 or 1)) throw new InvalidDataException();
            _ = Read();
            ManagementGuard.RequireLocal();
            using var identity = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                throw new UnauthorizedAccessException(L.T("Требуются права администратора."));
            using var power = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power");
            if (power == null || power.GetValue("HiberFileSizePercent") is not (null or 0) || power.GetValue("HiberFileType") is not (null or 0 or 2))
                throw new InvalidOperationException(L.T("Нестандартные параметры файла гибернации. Изменение заблокировано."));
            foreach (var path in new[] { @"SOFTWARE\Policies\Microsoft\Windows\System",
                @"SOFTWARE\Policies\Microsoft\Windows\Explorer", @"SOFTWARE\Policies\Microsoft\Power\PowerSettings",
                @"SOFTWARE\Microsoft\PolicyManager\current\device\Power" })
            {
                using var key = Registry.LocalMachine.OpenSubKey(path);
                if (key?.GetValueNames().Any(n => n.Contains("Hiber", StringComparison.OrdinalIgnoreCase)) == true)
                    throw new InvalidOperationException(L.T("Обнаружена политика питания. Изменение заблокировано."));
            }
        }

        public void Write(object? value)
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"powercfg.exe"),
                value is 1 ? "/hibernate on" : "/hibernate off") { UseShellExecute = false, CreateNoWindow = true };
            using var process = Process.Start(start) ?? throw new IOException(L.T("Не удалось запустить системную команду."));
            // Do not kill Windows while it is allocating or removing the hibernation file.
            process.WaitForExit();
            if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
        }
    }

    internal static IEnumerable<Timeout> Timeouts(Guid plan) =>
        [new(plan,false,false),new(plan,false,true),new(plan,true,false),new(plan,true,true)];

    internal static IChangeTarget? Resolve(string id)
    {
        if (id == Current.Id) return Current;
        if (id == Hibernate.Id) return Hibernate;
        var parts = id.Split('.');
        if (parts.Length != 4 || !Guid.TryParseExact(parts[1],"D",out var plan) || plan == Guid.Empty) return null;
        return parts[0] switch
        {
            "F192" => Timeouts(plan).SingleOrDefault(t => t.Id == id),
            "F194" => Limits(plan).SingleOrDefault(t => t.Id == id),
            _ => null
        };
    }
}

internal static class ShutdownTimer
{
    // No positive shutdown.exe timeout: Windows would imply /f.
    internal static async Task RequestAsync()
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),
            "/s /t 0") { UseShellExecute = false, CreateNoWindow = true })
            ?? throw new IOException(L.T("Не удалось запустить системную команду."));
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
        if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
    }
}