using WinTweaker.Services;

internal static class ExplorerChecks
{
    public static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS Explorer " + name);
        }

        var targets = ExplorerSettings.All.ToArray();
        Check(targets.Select(t => t.Id).Distinct().Count() == 23 &&
            targets.Count(t => t.Category == ExplorerSettings.Explorer) == 10 &&
            targets.Count(t => t.Category == ExplorerSettings.Personal) == 13, "unique actions");
        Check(targets.OfType<UserSetting>().All(t => !t.Path.Contains("Policies", StringComparison.OrdinalIgnoreCase))
            && targets.Single(t => t.Id == "TWEAK-003") is not UserSetting, "no policy targets");
        var ext = ExplorerSettings.Options.Single(x => x.Target.Id == "TWEAK-001");
        Check(ext.Describe(0) == "Включено" && ext.Describe(1) == "Выключено" &&
            ext.Describe(null) == "Не настроено" && ext.Describe(7) == "Неизвестное значение", "inverted states");
        var hidden = ExplorerSettings.Options.Single(x => x.Target.Id == "TWEAK-002");
        Check(hidden.On is 1 && hidden.Off is 2 && hidden.Target is UserSetting { Name: "Hidden" }, "protected files unchanged");
        Check(ExplorerSettings.IsValid("F147", "Проект 24") &&
            new[] { "", "%s", "NUL", "con.log", "COM¹", "AUX .txt", "..", "a/b", @"a\b", "a:", "x ", "a\u202E" }
                .All(s => !ExplorerSettings.IsValid("F147", s)), "folder names");
        Check(ExplorerSettings.IsValid("F156", "0") && ExplorerSettings.IsValid("F156", "5000") &&
            new[] { "1.5", "5001", "-1", "    ", "1x" }.All(s => !ExplorerSettings.IsValid("F156", s)), "submenu delay");
        Check(ExplorerSettings.ParseInput("F148", "#00FF01") == "0 255 1" &&
            ExplorerSettings.ToInput("F148", "0 255 1") == "#00FF01" &&
            !ExplorerSettings.IsValid("F148", "256 0 1"), "color round trip");
        try
        {
            ExplorerSettings.ReadStates(new CancellationToken(true));
            throw new Exception("Cancellation ignored");
        }
        catch (OperationCanceledException) { Check(true, "cancel"); }
    }
}
