using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Microsoft.Win32;

namespace WinTweaker.Services;

// Only application code may define destinations. History never supplies a path.
internal interface IChangeTarget
{
    string Id { get; }
    string Title { get; }
    string Category { get; }
    string Scope { get; }
    string FollowUp { get; }
    object? Read();
    long? Revision() => null;
    void Validate(object? value, bool restoring);
    void Write(object? value);
}

internal sealed record UserSetting(string Id, string Title, string Category, string Path, string Name,
    RegistryValueKind Kind, string FollowUp, Action<object?, bool> Check) : IChangeTarget
{
    public string Scope => $@"HKCU\{Path} · {Name}";

    [DllImport("advapi32.dll", ExactSpelling=true)]
    private static extern int RegQueryInfoKeyW(SafeRegistryHandle key, nint name, nint length, nint reserved,
        nint subkeys, nint maxSubkey, nint maxClass, nint values, nint maxName, nint maxValue, nint security, out long time);

    // A rewrite of the same policy value invalidates our permission to remove the test.
    public long? Revision()
    {
        if (Id != "UNLOCK-002") return null;
        using var key = Registry.CurrentUser.OpenSubKey(Path);
        if (key == null) return null;
        if (RegQueryInfoKeyW(key.Handle,0,0,0,0,0,0,0,0,0,0,out long time) != 0)
            throw new IOException(L.T("Не удалось проверить время последнего изменения раздела."));
        return time;
    }

    public object? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path);
        if (key == null || !key.GetValueNames().Contains(Name, StringComparer.OrdinalIgnoreCase)) return null;
        if (key.GetValueKind(Name) != Kind) throw new InvalidDataException(L.T("Неожиданный тип параметра."));
        return key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
            ?? throw new IOException(L.T("Не удалось прочитать параметр."));
    }

    public void Validate(object? value, bool restoring) => Check(value, restoring);

    public void Write(object? value)
    {
        if (value == null)
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path, writable:true);
            if (key == null) throw new IOException(L.T("Раздел отсутствует."));
            key.DeleteValue(Name);
        }
        else
        {
            using var key = Registry.CurrentUser.CreateSubKey(Path);
            key.SetValue(Name, value, Kind);
        }
    }
}

internal sealed record ChangeResult(bool Success, string Message);