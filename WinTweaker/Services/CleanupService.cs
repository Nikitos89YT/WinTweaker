using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace WinTweaker.Services
{
    public class CleanupResult
    {
        public string Name { get; set; } = "";

        public int DeletedFiles { get; set; }

        public int DeletedDirectories { get; set; }

        public long FreedBytes { get; set; }

        public int SkippedItems { get; set; }

        public bool Success { get; set; }

        public string Message
        {
            get
            {
                if (!Success)
                    return L.T("Не удалось выполнить очистку.");

                return L.F($"Удалено файлов: {DeletedFiles}, ") +
                       L.F($"освобождено: {FormatBytes(FreedBytes)}");
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024)
                return L.F($"{bytes} Б");

            if (bytes < 1024 * 1024)
                return L.F($"{bytes / 1024.0:F1} КБ");

            if (bytes < 1024 * 1024 * 1024)
                return L.F($"{bytes / 1024.0 / 1024.0:F1} МБ");

            return L.F($"{bytes / 1024.0 / 1024.0 / 1024.0:F2} ГБ");
        }
    }

    public class CleanupPreviewResult
    {
        public string Name { get; set; } = "";

        public int EstimatedFiles { get; set; }

        public long EstimatedBytes { get; set; }

        public int UnestimatedItems { get; set; }

        public bool EstimateAvailable { get; set; } = true;

        public string Message { get; set; } = "";
    }

    public static class CleanupService
    {
        // =========================================================
        // WINDOWS API — RECYCLE BIN
        // =========================================================

        private const uint SHERB_NOCONFIRMATION = 0x00000001;
        private const uint SHERB_NOPROGRESSUI = 0x00000002;
        private const uint SHERB_NOSOUND = 0x00000004;

        [DllImport(
            "Shell32.dll",
            CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(
            IntPtr hwnd,
            string? pszRootPath,
            uint dwFlags);

        [DllImport(
            "Shell32.dll",
            CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(
            string? pszRootPath,
            ref SHQUERYRBINFO pSHQueryRBInfo);

        [StructLayout(LayoutKind.Sequential)]
        private struct SHQUERYRBINFO
        {
            public uint cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        // =========================================================
        // USER TEMP
        // =========================================================

        // Preview and cleanup must not follow junctions out of a temporary directory.
        private static EnumerationOptions Options(string path, bool recursive)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException();
            return new EnumerationOptions
            {
                RecurseSubdirectories = recursive,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false
            };
        }

        public static CleanupResult CleanUserTemp()
        {
            string path = Path.GetTempPath();

            return CleanDirectory(
                L.T("Временные файлы пользователя"),
                path);
        }

        // =========================================================
        // WINDOWS TEMP
        // =========================================================

        public static CleanupResult CleanWindowsTemp()
        {
            string windowsDirectory =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.Windows);

            string path =
                Path.Combine(
                    windowsDirectory,
                    "Temp");

            return CleanDirectory(
                "Windows Temp",
                path);
        }

        // =========================================================
        // DIRECTX SHADER CACHE
        // =========================================================

        public static CleanupResult CleanDirectXShaderCache()
        {
            string localAppData =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);

            string path =
                Path.Combine(
                    localAppData,
                    "D3DSCache");

            return CleanDirectory(
                "DirectX Shader Cache",
                path);
        }

        // =========================================================
        // THUMBNAIL CACHE
        // =========================================================

        public static CleanupResult CleanThumbnailCache()
        {
            string localAppData =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);

            string explorerPath =
                Path.Combine(
                    localAppData,
                    "Microsoft",
                    "Windows",
                    "Explorer");

            if (!Directory.Exists(explorerPath))
            {
                return new CleanupResult
                {
                    Name = L.T("Кэш миниатюр"),
                    Success = true
                };
            }

            IEnumerable<string> files;

            try
            {
                files = Directory.GetFiles(explorerPath, "thumbcache_*.db", Options(explorerPath, false));
            }
            catch
            {
                return new CleanupResult
                {
                    Name = L.T("Кэш миниатюр"),
                    Success = false
                };
            }

            return DeleteFiles(
                L.T("Кэш миниатюр"),
                files);
        }

        // =========================================================
        // ICON CACHE
        // =========================================================

        public static CleanupResult CleanIconCache()
        {
            string localAppData =
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);

            string explorerPath =
                Path.Combine(
                    localAppData,
                    "Microsoft",
                    "Windows",
                    "Explorer");

            if (!Directory.Exists(explorerPath))
            {
                return new CleanupResult
                {
                    Name = L.T("Кэш значков"),
                    Success = true
                };
            }

            IEnumerable<string> files;

            try
            {
                files = Directory.GetFiles(explorerPath, "iconcache*.db", Options(explorerPath, false));
            }
            catch
            {
                return new CleanupResult
                {
                    Name = L.T("Кэш значков"),
                    Success = false
                };
            }

            return DeleteFiles(
                L.T("Кэш значков"),
                files);
        }

        // =========================================================
        // DELIVERY OPTIMIZATION
        // =========================================================

        public static CleanupResult CleanDeliveryOptimization()
        {
            try
            {
                int exitCode =
                    RunPowerShellCommand(
                        "Delete-DeliveryOptimizationCache -Force");

                return new CleanupResult
                {
                    Name = "Delivery Optimization",
                    Success = exitCode == 0
                };
            }
            catch
            {
                return new CleanupResult
                {
                    Name = "Delivery Optimization",
                    Success = false
                };
            }
        }

        // =========================================================
        // RECYCLE BIN
        // =========================================================

        public static CleanupResult EmptyRecycleBin()
        {
            try
            {
                long itemCountBefore = 0;
                long totalSizeBefore = 0;

                // Смотрим содержимое корзины ДО очистки.
                SHQUERYRBINFO before =
                    new SHQUERYRBINFO
                    {
                        cbSize =
                            (uint)Marshal.SizeOf<SHQUERYRBINFO>()
                    };

                int queryBeforeResult =
                    SHQueryRecycleBin(
                        null,
                        ref before);

                if (queryBeforeResult == 0)
                {
                    itemCountBefore =
                        before.i64NumItems;

                    totalSizeBefore =
                        before.i64Size;
                }

                // Очищаем корзину.
                int clearResult =
                    SHEmptyRecycleBin(
                        IntPtr.Zero,
                        null,
                        SHERB_NOCONFIRMATION |
                        SHERB_NOPROGRESSUI |
                        SHERB_NOSOUND);

                // Проверяем корзину ПОСЛЕ очистки.
                SHQUERYRBINFO after =
                    new SHQUERYRBINFO
                    {
                        cbSize =
                            (uint)Marshal.SizeOf<SHQUERYRBINFO>()
                    };

                int queryAfterResult =
                    SHQueryRecycleBin(
                        null,
                        ref after);

                bool isEmptyAfter =
                    queryAfterResult == 0 &&
                    after.i64NumItems == 0;

                // Если после операции корзина пуста —
                // считаем очистку успешной независимо
                // от вспомогательного кода Shell.
                bool success =
                    clearResult == 0 ||
                    isEmptyAfter;

                if (!success)
                {
                    return new CleanupResult
                    {
                        Name = L.T("Корзина"),
                        Success = false
                    };
                }

                return new CleanupResult
                {
                    Name = L.T("Корзина"),
                    Success = true,
                    DeletedFiles =
                        itemCountBefore > int.MaxValue
                            ? int.MaxValue
                            : (int)itemCountBefore,
                    FreedBytes =
                        totalSizeBefore
                };
            }
            catch
            {
                return new CleanupResult
                {
                    Name = L.T("Корзина"),
                    Success = false
                };
            }
        }

        // =========================================================
        // CLEANUP PREVIEW
        // =========================================================

        public static List<CleanupPreviewResult> PreviewSafeCleanup()
        {
            return new List<CleanupPreviewResult>
            {
                PreviewUserTemp(),
                PreviewWindowsTemp(),
                PreviewDirectXShaderCache(),
                PreviewThumbnailCache(),
                PreviewIconCache(),
                PreviewDeliveryOptimization(),
                PreviewRecycleBin()
            };
        }

        private static CleanupPreviewResult PreviewUserTemp()
        {
            return PreviewDirectory(
                L.T("Временные файлы пользователя"),
                Path.GetTempPath());
        }

        private static CleanupPreviewResult PreviewWindowsTemp()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Temp");

            return PreviewDirectory("Windows Temp", path);
        }

        private static CleanupPreviewResult PreviewDirectXShaderCache()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "D3DSCache");

            return PreviewDirectory("DirectX Shader Cache", path);
        }

        private static CleanupPreviewResult PreviewThumbnailCache()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft",
                "Windows",
                "Explorer");

            return PreviewFiles(
                L.T("Кэш миниатюр"),
                path,
                "thumbcache_*.db");
        }

        private static CleanupPreviewResult PreviewIconCache()
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft",
                "Windows",
                "Explorer");

            return PreviewFiles(
                L.T("Кэш значков"),
                path,
                "iconcache*.db");
        }

        private static CleanupPreviewResult PreviewDeliveryOptimization()
        {
            return new CleanupPreviewResult
            {
                Name = "Delivery Optimization",
                EstimateAvailable = false,
                Message = L.T("Размер нельзя оценить без запуска очистки.")
            };
        }

        private static CleanupPreviewResult PreviewRecycleBin()
        {
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO
                {
                    cbSize = (uint)Marshal.SizeOf<SHQUERYRBINFO>()
                };

                if (SHQueryRecycleBin(null, ref info) != 0)
                {
                    return new CleanupPreviewResult
                    {
                        Name = L.T("Корзина"),
                        EstimateAvailable = false,
                        Message = L.T("Не удалось оценить содержимое корзины.")
                    };
                }

                return new CleanupPreviewResult
                {
                    Name = L.T("Корзина"),
                    EstimatedFiles = info.i64NumItems > int.MaxValue
                        ? int.MaxValue
                        : (int)info.i64NumItems,
                    EstimatedBytes = info.i64Size
                };
            }
            catch
            {
                return new CleanupPreviewResult
                {
                    Name = L.T("Корзина"),
                    EstimateAvailable = false,
                    Message = L.T("Не удалось оценить содержимое корзины.")
                };
            }
        }

        private static CleanupPreviewResult PreviewDirectory(
            string name,
            string path)
        {
            var result = new CleanupPreviewResult { Name = name };

            if (!Directory.Exists(path))
                return result;

            try
            {
                foreach (string file in Directory.EnumerateFiles(
                             path,
                             "*",
                             Options(path, true)))
                {
                    AddFileToPreview(file, result);
                }
            }
            catch
            {
                result.EstimateAvailable = false;
                result.Message = L.T("Не удалось полностью оценить содержимое.")
                    + L.T(" Часть файлов может быть недоступна.");
            }

            return result;
        }

        private static CleanupPreviewResult PreviewFiles(
            string name,
            string path,
            string pattern)
        {
            var result = new CleanupPreviewResult { Name = name };

            if (!Directory.Exists(path))
                return result;

            try
            {
                foreach (string file in Directory.EnumerateFiles(
                             path,
                             pattern,
                             Options(path, false)))
                {
                    AddFileToPreview(file, result);
                }
            }
            catch
            {
                result.EstimateAvailable = false;
                result.Message = L.T("Не удалось полностью оценить содержимое.")
                    + L.T(" Часть файлов может быть недоступна.");
            }

            return result;
        }

        private static void AddFileToPreview(
            string file,
            CleanupPreviewResult result)
        {
            try
            {
                result.EstimatedBytes += new FileInfo(file).Length;
                result.EstimatedFiles++;
            }
            catch
            {
                result.UnestimatedItems++;
            }
        }

        // =========================================================
        // SAFE CLEANUP
        // =========================================================

        public static List<CleanupResult> SafeCleanup()
        {
            var results =
                new List<CleanupResult>();

            results.Add(
                CleanUserTemp());

            results.Add(
                CleanWindowsTemp());

            results.Add(
                CleanDirectXShaderCache());

            results.Add(
                CleanThumbnailCache());

            results.Add(
                CleanIconCache());

            results.Add(
                CleanDeliveryOptimization());

            results.Add(
                EmptyRecycleBin());

            return results;
        }

        // =========================================================
        // DIRECTORY CLEANUP
        // =========================================================

        private static CleanupResult CleanDirectory(
            string name,
            string path)
        {
            var result =
                new CleanupResult
                {
                    Name = name,
                    Success = true
                };

            if (!Directory.Exists(path))
                return result;

            try
            {
                foreach (string file in Directory.EnumerateFiles(
                             path,
                             "*",
                             Options(path, true)))
                {
                    TryDeleteFile(
                        file,
                        result);
                }

                var directories =
                    Directory.EnumerateDirectories(
                        path,
                        "*",
                        Options(path, true))
                    .OrderByDescending(
                        x => x.Length)
                    .ToList();

                foreach (string directory in directories)
                {
                    try
                    {
                        if (!Directory.EnumerateFileSystemEntries(
                                directory).Any())
                        {
                            Directory.Delete(
                                directory,
                                false);

                            result.DeletedDirectories++;
                        }
                    }
                    catch
                    {
                        result.SkippedItems++;
                    }
                }
            }
            catch
            {
                result.Success = false;
                result.SkippedItems++;
            }

            return result;
        }

        // =========================================================
        // DELETE FILES
        // =========================================================

        private static CleanupResult DeleteFiles(
            string name,
            IEnumerable<string> files)
        {
            var result =
                new CleanupResult
                {
                    Name = name,
                    Success = true
                };

            foreach (string file in files)
            {
                TryDeleteFile(
                    file,
                    result);
            }

            return result;
        }

        // =========================================================
        // SAFE FILE DELETE
        // =========================================================

        private static void TryDeleteFile(
            string file,
            CleanupResult result)
        {
            try
            {
                if (!File.Exists(file))
                    return;

                long size = 0;

                try
                {
                    size =
                        new FileInfo(file).Length;
                }
                catch
                {
                }

                File.Delete(file);

                result.DeletedFiles++;
                result.FreedBytes += size;
            }
            catch
            {
                // Занятый/защищённый файл пропускаем.
                result.SkippedItems++;
            }
        }

        // =========================================================
        // POWERSHELL
        // =========================================================

        private static int RunPowerShellCommand(
            string command)
        {
            try
            {
                using var process =
                    new Process();

                process.StartInfo =
                    new ProcessStartInfo
                    {
                        FileName =
                            "powershell.exe",

                        Arguments =
                            $"-NoProfile -ExecutionPolicy Bypass -Command \"{command}\"",

                        UseShellExecute =
                            true,

                        CreateNoWindow =
                            true,

                        WindowStyle =
                            ProcessWindowStyle.Hidden,

                        Verb =
                            "runas"
                    };

                process.Start();

                process.WaitForExit();

                return process.ExitCode;
            }
            catch
            {
                return -1;
            }
        }
    }
}