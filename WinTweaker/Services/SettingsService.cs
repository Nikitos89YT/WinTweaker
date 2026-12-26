using System;
using System.IO;
using System.Text.Json;

namespace WinTweaker.Services
{
    public class AppSettings
    {
        public OverlayOptions Overlay { get; set; } = new();
        // =========================================================
        // INTERFACE
        // =========================================================

        public string ThemeMode { get; set; } = "Dark";
        public string AccentSource { get; set; } = "Default";
        public bool Compact { get; set; }
        public bool Animations { get; set; } = true;
        public bool NavigationCollapsed { get; set; }
        public string Language { get; set; } = "ru";
        public string[] HiddenSections { get; set; } = [];
        public bool CloseToTray { get; set; }
        public bool NetworkPrivacy { get; set; }

        internal AppSettings Copy() => (AppSettings)MemberwiseClone();

        public bool DarkTheme { get; set; } = true;

        public string AccentColor { get; set; } = "Blue";

        public double UiScale { get; set; } = 1.0;

        // =========================================================
        // BEHAVIOR
        // =========================================================

        public bool ConfirmDangerousActions { get; set; } = true;

        public bool RunAsAdministrator { get; set; } = false;

        public bool ShowNotifications { get; set; } = true;

        // =========================================================
        // STARTUP PAGE
        // =========================================================

        public bool SaveStartupColumns { get; set; } = true;

        public bool SaveStartupColumnOrder { get; set; } = true;

        public bool ShowSystemStartupItems { get; set; } = true;

        // =========================================================
        // SECURITY
        // =========================================================

        public bool CreateRestorePointBeforeChanges { get; set; } = false;

        public bool BackupBeforeChanges { get; set; } = false;
    }

    public static class SettingsService
    {
        // =========================================================
        // PATH
        // =========================================================

        internal static readonly string SettingsDirectory = ProfileDirectory();

        private static string ProfileDirectory()
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinTweaker");
            // QA uses a separate profile for startup, settings and history. Never accept a path.
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-TestProfile");
            return index > 0 && index + 1 < args.Length && Guid.TryParseExact(args[index+1], "N", out var id)
                ? Path.Combine(root, "TestProfiles", id.ToString("N")) : root;
        }

        private static readonly string SettingsFile =
            Path.Combine(
                SettingsDirectory,
                "settings.json");

        // =========================================================
        // CURRENT SETTINGS
        // =========================================================

        public static AppSettings Current { get; private set; }
            = new AppSettings();

        // =========================================================
        // LOAD
        // =========================================================

        public static void Load()
        {
            try
            {
                if (!File.Exists(SettingsFile))
                {
                    Current =
                        new AppSettings();

                    return;
                }

                Current = ReadSettings(SettingsFile, false);
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Settings",nameof(Load),ex);
                Current =
                    new AppSettings();
            }
        }

        // =========================================================
        // SAVE
        // =========================================================

        public static bool Save()
        {
            try
            {
                ApplyBackup(Current);

                return true;
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Settings",nameof(Save),ex);
                return false;
            }
        }

        public static void ExportBackup(string path) =>
            WriteBackupFile(path, Current);

        public static AppSettings ReadBackup(string path) => ReadSettings(path, true);

        private static AppSettings ReadSettings(string path, bool backup)
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 65536)
                throw new InvalidDataException(L.T("Файл настроек слишком большой."));

            using var reader = new StreamReader(stream);
            using var document = backup ? JsonDocument.Parse(stream) : JsonDocument.Parse(reader.ReadToEnd());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException(L.T("Ожидалась копия настроек WinTweaker."));

            return Parse(root, backup);
        }

        private static AppSettings Parse(JsonElement root, bool backup)
        {
            if (backup)
            {
                var expected = JsonSerializer.SerializeToElement(new AppSettings())
                    .EnumerateObject().Select(p => p.Name).ToHashSet();
                foreach (var property in root.EnumerateObject())
                    if (!expected.Remove(property.Name))
                        throw new InvalidDataException(L.F($"Неизвестный или повторяющийся параметр: {property.Name}."));
                expected.ExceptWith(["Language", "HiddenSections", "CloseToTray", "NetworkPrivacy", "Overlay", "ThemeMode", "AccentSource", "Compact", "Animations", "NavigationCollapsed"]);
                if (expected.Count != 0) throw new InvalidDataException(L.T("Неполная копия настроек."));
            }
            var value = root.Deserialize<AppSettings>() ?? throw new InvalidDataException();
            if (value.Language != "en") value.Language = "ru";
            value.HiddenSections = (value.HiddenSections ?? []).Intersect(Sections.Optional.Keys).ToArray();
            if (value.AccentColor is not ("Blue" or "Purple" or "Green" or "Orange" or "Red") &&
                !OverlayOptions.IsColor(value.AccentColor))
            {
                if (backup) throw new InvalidDataException(L.T("Недопустимый цвет."));
                value.AccentColor = "Blue";
            }
            if (!double.IsFinite(value.UiScale) || value.UiScale <= 0)
            {
                if (backup) throw new InvalidDataException(L.T("Недопустимый масштаб."));
                value.UiScale = 1;
            }
            if (!root.TryGetProperty("ThemeMode", out _) || value.ThemeMode is not ("Dark" or "Light" or "System"))
                value.ThemeMode = value.DarkTheme ? "Dark" : "Light";
            if (!root.TryGetProperty("AccentSource", out _))
                value.AccentSource = root.TryGetProperty("AccentColor", out _) ? "Custom" : "Default";
            if (value.AccentSource is not ("Custom" or "Default" or "System")) value.AccentSource = "Default";
            (value.Overlay ??= new()).Normalize();
            return value;
        }

        public static void ApplyBackup(AppSettings settings)
        {
            Directory.CreateDirectory(SettingsDirectory);
            if (Current.BackupBeforeChanges && File.Exists(SettingsFile))
            {
                // Autosave edits Current in place. Only the file still contains the previous values.
                var previous = ReferenceEquals(Current, settings) ? ReadSettings(SettingsFile, false) : Current;
                if (JsonSerializer.Serialize(previous) != JsonSerializer.Serialize(settings))
                    WriteBackupFile(Path.Combine(SettingsDirectory, "settings.previous.json"), previous);
            }
            WriteBackupFile(SettingsFile, settings);
            Current = settings;
        }

        private static void WriteBackupFile(string path, AppSettings settings)
        {
            string destination = Path.GetFullPath(path);
            string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".wintweaker-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew))
                    JsonSerializer.Serialize(stream, settings, new JsonSerializerOptions { WriteIndented = true });
                File.Move(temporary, destination, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        // =========================================================
        // RESET
        // =========================================================

        public static void ResetToDefaults()
        {
            ApplyBackup(new AppSettings());
        }

        // =========================================================
        // SETTINGS PATH
        // =========================================================

        public static string GetSettingsFilePath()
        {
            return SettingsFile;
        }
    }
}