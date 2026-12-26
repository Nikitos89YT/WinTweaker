using System.Diagnostics;
using System.IO;
using System.Text;

namespace WinTweaker.Services;

// Queries are constant scripts. No discovered name, command or path goes into script text.
internal static class InventoryQuery
{
    internal static async Task<string> ReadAsync(string script, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        // Use encoded script for multiline code and Unicode under Windows PowerShell 5.1.
        const string preamble = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); ";
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand",
                     Convert.ToBase64String(Encoding.Unicode.GetBytes(preamble + script)) })
            info.ArgumentList.Add(arg);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var process = Process.Start(info) ?? throw new InvalidOperationException(L.T("Не удалось запустить Windows PowerShell."));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            // Pipe reads can still be waiting for EOF when the child stops responding.
            await Task.WhenAll(output, error, process.WaitForExitAsync(timeout.Token))
                .WaitAsync(timeout.Token).ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output.Result))
                throw new InvalidOperationException(string.Format(L.T("Нет данных. Проверьте доступ к системной службе и модулю PowerShell (код {0})."), process.ExitCode));
            return output.Result;
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            token.ThrowIfCancellationRequested();
            throw new TimeoutException(L.T("Превышено время ожидания Windows (30 с)."));
        }
    }
}