using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WinTweaker.Services;

internal static class PhaseChecks
{
    internal static async Task Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS II " + name);
        }
        var dir = SettingsService.SettingsDirectory;
        if (Directory.GetParent(dir)?.Name != "TestProfiles" || !Guid.TryParseExact(Path.GetFileName(dir),"N",out _))
            throw new Exception("Test profile required");
        Directory.CreateDirectory(dir);
        var file = SettingsService.GetSettingsFilePath();
        var legacy = JsonSerializer.SerializeToNode(new AppSettings { Compact=true, AccentColor="Purple" })!.AsObject();
        foreach (var key in new[] {"Language","HiddenSections","CloseToTray","NetworkPrivacy"}) legacy.Remove(key);
        File.WriteAllText(file,legacy.ToJsonString());
        var old = SettingsService.ReadBackup(file);
        Check(old.Language=="ru" && !old.CloseToTray && !old.NetworkPrivacy && old.Compact &&
            old.AccentColor=="Purple" && old.HiddenSections.Length==0,"legacy 1.2 profile");
        old.Language="en";
        old.NetworkPrivacy=old.CloseToTray=true;
        old.HiddenSections=["Tools","Settings","Search","Tools"];
        SettingsService.ApplyBackup(old);
        SettingsService.Load();
        var current = SettingsService.Current;
        Check(current is { Language:"en", CloseToTray:true, NetworkPrivacy:true } && current.HiddenSections.SequenceEqual(["Tools"]) &&
            Sections.Visible("Settings") && !FeatureLink.Find("process manager").Any(x=>x.Route=="Processes"),"settings restart and hidden sections");
        current.HiddenSections=[];
        current.BackupBeforeChanges = true;
        Check(SettingsService.Save(), "save with backups enabled");
        current.Overlay.Opacity = 37;
        var previous = Path.Combine(dir, "settings.previous.json");
        Check(SettingsService.Save() && SettingsService.Save() &&
            SettingsService.ReadBackup(previous).Overlay.Opacity == old.Overlay.Opacity &&
            SettingsService.ReadBackup(file).Overlay.Opacity == 37, "autosave preserves previous settings across no-op save");
        var saved = File.ReadAllText(file);
        foreach (var bad in new[] { "{", saved + new string(' ',65536) })
        {
            File.WriteAllText(file, bad);
            SettingsService.Load();
            Check(SettingsService.Current.Language == "ru" && File.ReadAllText(file) == bad, "invalid profile ignored without rewriting");
        }
        File.WriteAllText(file,saved);
        SettingsService.Load();
        var links=FeatureLink.All;
        Check(links.All(l=>FeatureLink.Find(l.Name).Contains(l) && FeatureLink.Find(L.English(l.Name)).Contains(l)) &&
            UserRestriction.All.All(r=>links.Any(l=>l.Filter==r.Id)) &&
            ExplorerSettings.Options.All(o=>links.Any(l=>l.Filter==o.Target.Id)) &&
            new[]{"directx","планировщик","topmost","clipboard history","startup","scancode","журнал ошибок","winsock","tray","driver","активация","widgets","Task View","hibernate","pending","dns","store","services","restore point","order","disallowrun"}.All(q=>FeatureLink.Find(q).Any()),
            $"search {links.Length} named links, all Explorer and Unlocker filters");
        var assembly = typeof(FeatureLink).Assembly;
        int count=0;
        var known = new HashSet<string>();
        foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.EndsWith(".en.json")))
        {
            using var stream=assembly.GetManifestResourceStream(name)!;
            foreach(var pair in JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!)
            {
                static IEnumerable<string> Keys(string text) => Regex.Matches(text,@"\{\d+[^}]*\}").Select(m=>m.Value).Order();
                if (!known.Add(pair.Key) || !Keys(pair.Key).SequenceEqual(Keys(pair.Value)) || pair.Value.Length==0)
                    throw new Exception("Translation " + pair.Key);
                count++;
            }
        }
        Check(count>1000 && links.All(x=>!Regex.IsMatch(L.English(x.Name),@"\p{IsCyrillic}")), $"resources {count}, unique keys and placeholders");
        var mode = new OriginalDisplayMode { DeviceName="a", Width=1200, Height=800, RefreshRate=60, BitsPerPixel=32 };
        Check(DisplayService.Matches(mode,mode,mode,mode) &&
            !DisplayService.Matches(mode with { DeviceName="b" },mode,mode,mode) &&
            !DisplayService.Matches(mode,mode with { RefreshRate=120 },mode,mode) &&
            !DisplayService.Matches(null,mode,mode,mode),"active and saved mode conflict");
        Check(NetworkService.LiteralAdapter("Ethernet 1") && !NetworkService.LiteralAdapter("*") && !NetworkService.LiteralAdapter("Wi[1]"), "explicit adapter only");
        var adapter=new NetworkAdapterInfo{Name="SECRET",Description="PRIVATE",Number=4,IsEnabled=true};
        Check(!adapter.DisplayName.Contains("SECRET") && adapter.Summary(true,_=>throw new Exception("DNS read")).StartsWith("Адаптер 4\n") &&
            adapter.Summary(false,_=>"dns-test").Contains("dns-test"),"privacy and copy");
        var gpu = SystemInfoService.Graphics(new([new(new() {["PNPDeviceID"]="SECRET",["Name"]="GPU"})]),_=>42);
        var report=Sharing.Report([gpu,new("Display",[new("Private","SECRET",""), new("Mode","ID-01","4K")])]);
        Check(report.Contains("4K") && report.Contains("GPU") && !report.Contains("SECRET") && !report.Contains("ID-01"),"redacted PC report");
        Check(SystemInfoService.LicenseStatus(new([new(new() {["LicenseStatus"]=0}),new(new() {["LicenseStatus"]=1})]))=="Лицензирована"
            && SystemInfoService.LicenseStatus(new([]))=="Нет данных","license status only");
        var snap = new Snapshot(Microsoft.Win32.RegistryValueKind.None,"null");
        var entry=new ChangeEntry(1,Guid.NewGuid(),DateTimeOffset.UtcNow,"test","title","category","scope","Перезапустите Проводник",snap,snap,"Записано","Проверено");
        Check(PendingAction.From([entry,entry with { Verification="Ошибка проверки" },entry with { FollowUp="Без перезагрузки" },
            entry with { Undo="Восстановлено", FollowUp="Выйдите из учётной записи и войдите снова" },
            entry with { Reversible=false,Apply="Ожидает перезагрузки",FollowUp="Перезагрузите Windows вручную и обновите список." }]).Count()==3,"pending actions");
        ErrorLog.Clear();
        File.WriteAllText(Path.Combine(dir,"errors.log"),new string('a',ErrorLog.Limit));
        ErrorLog.Write("IO","PhaseChecks",new IOException("password=SECRET"));
        string log=ErrorLog.Read();
        Check(File.Exists(Path.Combine(dir,"errors.log.1")) && log.Length<=2*ErrorLog.Limit && log.Contains("IOException") &&
            log.Contains(assembly.GetName().Version!.ToString(3)) && !log.Contains("SECRET"),"log size, rotation and redaction");
        ErrorLog.Clear();
        Check(ErrorLog.Read()=="","log clear");
        Check(Release.Parse("v1.10.0",false)!.CompareTo(Release.Parse("1.9.9",false))>0 &&
            Release.Parse("1.3.0-rc.11",true)!.CompareTo(Release.Parse("v1.3.0-rc.2",true))>0 &&
            Release.Parse("1.2.0-rc",true)!.CompareTo(Release.Parse("1.2.0",false))<0 &&
            Release.Parse("https://example.com",false)==null,"release ordering and tags");
        static async Task<Release[]> Fetch(string json,HttpStatusCode code=HttpStatusCode.OK,Exception? error=null)
        {
            using var client = new HttpClient(new Fake(json,code,error));
            return await Releases.CheckAsync(client);
        }
        const string legacyTag = """{"draft":false,"tag_name":"WinTweaker","prerelease":true}""";
        const string published = """
          {"draft":false,"tag_name":"v1.2.0","prerelease":true},
          {"draft":false,"tag_name":"v1.1.1","prerelease":false},
          {"draft":false,"tag_name":"v1.1.0","prerelease":false}
          """;
        foreach (var json in new[] { $"[{legacyTag},{published}]", $"[{published},{legacyTag}]" })
        {
            var found = await Fetch(json);
            Check(assembly.GetName().Version!.ToString(3) == "1.1.1"
                ? found is [{ Tag: "v1.2.0", Preview: true }]
                : found.Length == 0, "legacy GitHub tag before or after versioned releases");
        }
        foreach (var tag in new[] { "null", "\" \"" })
        {
            try { await Fetch($$"""[{"draft":false,"tag_name":{{tag}},"prerelease":false}]"""); throw new Exception("Invalid tag accepted"); }
            catch (InvalidDataException) { }
        }
        Check(true, "null and empty tags remain invalid");
        var newer = await Fetch("""
          [{"draft":false,"tag_name":"WinTweaker","prerelease":true},
           {"draft":false,"tag_name":"v1.2.0","prerelease":false},
           {"draft":true,"tag_name":"v9.0.0","prerelease":false},
           {"draft":false,"tag_name":"v1.3.1","prerelease":false,"html_url":"https://example.org"},
           {"draft":false,"tag_name":"v1.4.0-rc.1","prerelease":true}]
          """);
        Check(newer.Length==2 && !newer[0].Preview && newer[1].Preview &&
            newer[0].Url=="https://github.com/Nikitos89YT/WinTweaker/releases/tag/v1.3.1" &&
            (await Fetch("[]")).Length==0,"manual GitHub only, preview, stable, no updates");
        foreach(var test in new Func<Task>[] {()=>Fetch("invalid"),()=>Fetch("[]",HttpStatusCode.TooManyRequests),
            ()=>Fetch("[]",error:new TaskCanceledException()),()=>Fetch("[]",error:new HttpRequestException())})
        {
            try { await test(); throw new Exception("Unexpected API success"); }
            catch(Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException) { }
        }
        Check(true,"malformed response, throttling, timeout, offline");
    }

    private sealed class Fake(string json,HttpStatusCode code,Exception? error):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
        {
            if(message.RequestUri?.AbsoluteUri!="https://api.github.com/repos/Nikitos89YT/WinTweaker/releases?per_page=100&page=1")
                throw new Exception("Unexpected endpoint");
            if(error!=null) throw error;
            return Task.FromResult(new HttpResponseMessage(code){Content=new StringContent(json)});
        }
    }
}
