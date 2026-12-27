using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PCTweaker;

// Writes to the real registry of whatever machine runs it. Intended for Mono, whose registry is a folder of files.
static class Tests
{
    const string GameBar = @"Software\Microsoft\GameBar";
    const string Dvr = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok   " : "FAIL ") + what);
        if (!ok) Environment.ExitCode = 1;
    }

    static object Read(string path, string name)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(path)) return key == null ? null : key.GetValue(name);
    }

    static void Write(string path, string name, object value, RegistryValueKind kind)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(path)) key.SetValue(name, value, kind);
    }

    static Tweak Find(string id) { return Catalog.System().Concat(Catalog.Background()).Concat(Catalog.Startup()).Single(t => t.Id == id); }

    static string Slots(string text)
    {
        return string.Concat(Regex.Matches(text, @"\{\d\}").Cast<Match>().Select(m => m.Value).OrderBy(v => v));
    }

    static void Main()
    {
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            Console.WriteLine("Refusing to run on Windows: this would change your settings.");
            Environment.ExitCode = 1;
            return;
        }

        var english = Lang.Table("en");
        foreach (var language in Lang.All)
        {
            var table = Lang.Table(language.Key);
            Check(english.Keys.OrderBy(k => k).SequenceEqual(table.Keys.OrderBy(k => k)), language.Key + " has every text");
            Check(english.Keys.All(k => table.ContainsKey(k) && table[k] != "" && Slots(table[k]) == Slots(english[k])),
                language.Key + " keeps every {0} placeholder");
        }
        Lang.Set("ru");
        Lang.Set("de");
        Lang.Load();
        Check(Lang.Code == "de" && Find("gamemode").Name == Lang.Table("de")["gamemode.name"], "chosen language is remembered");

        Check(Catalog.Background().All(t => t.Id != "printing"), "a service this PC does not have is not offered");
        foreach (string service in new[] { "WSearch", "DiagTrack", "MapsBroker", "lfsvc", "Spooler", "WSAIFabricSvc" })
            using (var key = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Services\" + service))
                key.SetValue("Start", 2, RegistryValueKind.DWord);

        const string card = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}\0001";
        using (var key = Registry.LocalMachine.CreateSubKey(card)) key.SetValue("*EEE", "1", RegistryValueKind.String);

        foreach (var tweak in Catalog.System().Concat(Catalog.Background()))
        {
            Check(!tweak.IsApplied && !tweak.CanUndo, tweak.Id + " starts unapplied");
            tweak.Apply();
            Check(tweak.IsApplied && tweak.CanUndo, tweak.Id + " applies");
            tweak.Undo();
            Check(!tweak.IsApplied && !tweak.CanUndo, tweak.Id + " undoes");
        }
        Check(Read(GameBar, "AutoGameModeEnabled") == null, "undo removes values that did not exist");

        Write(GameBar, "AutoGameModeEnabled", 0, RegistryValueKind.DWord);
        Find("gamemode").Apply();
        Find("gamemode").Apply();
        Find("gamemode").Undo();
        Check(Equals(Read(GameBar, "AutoGameModeEnabled"), 0), "undo restores the original after applying twice");

        Write(Dvr, "AppCaptureEnabled", 0, RegistryValueKind.DWord);
        Write(Dvr, "HistoricalCaptureEnabled", 1, RegistryValueKind.DWord);
        Find("recording").Apply();
        Find("recording").Undo();
        Check(Equals(Read(Dvr, "AppCaptureEnabled"), 0) && Equals(Read(Dvr, "HistoricalCaptureEnabled"), 1),
            "undo leaves values the user had already set");

        Write(GameBar, "AutoGameModeEnabled", 1, RegistryValueKind.DWord);
        Find("gamemode").Apply();
        Check(!Find("gamemode").CanUndo, "already-set tweak records nothing to undo");

        var enabled = new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Write(Run, "Chat App", @"C:\Chat\chat.exe", RegistryValueKind.String);
        Write(Approved, "Chat App", enabled, RegistryValueKind.Binary);
        var app = Find("startup:TrueRunChat App");
        app.Apply();
        Check(app.IsApplied && ((byte[])Read(Approved, "Chat App"))[0] == 3, "startup app is disabled");
        Check(Read(Run, "Chat App") != null, "startup entry itself is kept");
        app.Undo();
        Check(!app.IsApplied && enabled.SequenceEqual((byte[])Read(Approved, "Chat App")), "startup app is restored");

        const string graphics = @"Software\Microsoft\DirectX\UserGpuPreferences", sticky = @"Control Panel\Accessibility\StickyKeys";
        Write(graphics, "DirectXUserGlobalSettings", "VRROptimizeEnable=0;SwapEffectUpgradeEnable=0;", RegistryValueKind.String);
        Find("windowed").Apply();
        Check(Equals(Read(graphics, "DirectXUserGlobalSettings"), "VRROptimizeEnable=0;SwapEffectUpgradeEnable=1;"),
            "windowed games keeps the other graphics settings");
        Find("windowed").Undo();
        Check(Equals(Read(graphics, "DirectXUserGlobalSettings"), "VRROptimizeEnable=0;SwapEffectUpgradeEnable=0;"),
            "windowed games is restored");

        Write(sticky, "Flags", "511", RegistryValueKind.String);
        Find("sticky").Apply();
        Check(Equals(Read(sticky, "Flags"), "507"), "sticky keys only loses its shortcut");
        Write(sticky, "Flags", "26", RegistryValueKind.String);
        Check(Find("sticky").IsApplied, "sticky keys shortcut already off is recognised");

        const string ai = @"SYSTEM\CurrentControlSet\Services\WSAIFabricSvc";
        Find("ai").Apply();
        using (var key = Registry.LocalMachine.OpenSubKey(ai))
            Check(Equals(key.GetValue("Start"), 3), "AI service can still start on demand");
        using (var key = Registry.LocalMachine.CreateSubKey(ai)) key.SetValue("Start", 4, RegistryValueKind.DWord);
        Check(Find("ai").IsApplied, "a service the user turned off stays off");
        using (var key = Registry.LocalMachine.OpenSubKey(card))
            Check(Equals(key.GetValue("*EEE"), "1") && key.GetValue("PowerSavingMode") == null,
                "network card keeps its original values and gains none");
        Check(Checks.ParseBar("    BAR1 Memory Usage\n        Total   : 256 MiB\n") == false, "Resizable BAR off is detected");
        Check(Checks.ParseBar("    BAR1 Memory Usage\n        Total   : 16384 MiB\n") == true, "Resizable BAR on is detected");
        Check(Checks.ParseBar("N/A") == null, "unknown Resizable BAR state is not guessed");

        var refused = new RegValue { PerUser = true, Path = GameBar, Name = "Refused", Target = 1, Change = v => { throw new UnauthorizedAccessException(); } };
        try { refused.Apply(); } catch (UnauthorizedAccessException) { }
        Check(!refused.HasBackup, "a change Windows refuses leaves nothing to undo");
        TestGames();
    }

    static void TestGames()
    {
        string root = Path.Combine(Path.GetTempPath(), "pctweaker-games-" + Guid.NewGuid());
        string fortnite = Path.Combine(root, "FortniteGame", "Saved", "Config", "WindowsClient", "GameUserSettings.ini");
        string video = Path.Combine(root, "userdata", "1", "570", "local", "cfg", "video.txt");
        string convars = Path.Combine(Path.GetDirectoryName(video), "machine_convars.vcfg");
        Directory.CreateDirectory(Path.GetDirectoryName(fortnite));
        Directory.CreateDirectory(Path.GetDirectoryName(video));
        Directory.CreateDirectory(Path.Combine(root, "userdata", "2"));
        const string shell = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders";
        Write(shell, "Local AppData", root, RegistryValueKind.String);
        Write(@"Software\Valve\Steam", "SteamPath", root, RegistryValueKind.String);

        string ini = ";METADATA=(Diff=true)\r\n[/Script/FortniteGame.FortGameUserSettings]\r\nbShowGrass=True\r\nName=Игрок\r\n"
            + "LatencyTweak2=0\r\nFrameRateLimit=60.000000\r\nbUseVSync=True\r\n\r\n[ScalabilityGroups]\r\nsg.ShadowQuality=3\r\n"
            + "sg.TextureQuality=2\r\n\r\n[D3DRHIPreference]\r\nPreferredFeatureLevel=sm6\r\n";
        string dota = "\"video.cfg\"\r\n{\r\n\t\"setting.r_ssao\"\t\t\"true\"\r\n\t\"setting.dota_cheap_water\"\t\t\"0\"\r\n"
            + "\t\"setting.useadvanced\"\t\t\"0\"\r\n\t\"setting.mat_vsync\"\t\t\"1\"\r\n\t\"setting.r_low_latency\"\t\t\"0\"\r\n}\r\n";
        string engine = "\"config\"\r\n{\r\n\t\"fps_max\"\t\t\"120.000000\"\r\n\t\"fps_max_ui\"\t\t\"0\"\r\n}\r\n";
        File.WriteAllText(fortnite, ini, Encoding.Unicode);
        File.WriteAllText(video, dota);
        File.WriteAllText(convars, engine);

        Func<string, RegistryTweak> game = id => Games.Find(144, true).Single(t => t.Id == id);
        var ids = Games.Find(144, true).Select(t => t.Id).ToList();
        foreach (string id in ids)
        {
            Check(!game(id).IsApplied, id + " starts unapplied");
            game(id).Apply();
            Check(game(id).IsApplied && game(id).CanUndo, id + " applies");
        }
        string changed = File.ReadAllText(fortnite, Encoding.Unicode);
        Check(changed.Contains("FrameRateLimit=144.000000\r\n") && changed.Contains("[PerformanceMode]\r\nMeshQuality=0\r\n")
            && changed.Contains("Name=Игрок\r\n") && changed.Contains("sg.TextureQuality=2\r\n"), "Fortnite file is changed correctly");
        string changedVideo = File.ReadAllText(video);
        Check(changedVideo.Contains("\"setting.r_ssao\"\t\t\"false\"\r\n") && changedVideo.Contains("\"setting.dota_cheap_water\"\t\t\"1\"")
            && !changedVideo.Contains("r_grass_quality"), "Dota file keeps its own style and gains no options");
        Check(File.ReadAllText(convars).Contains("\"fps_max\"\t\t\"144\"\r\n\t\"fps_max_ui\"\t\t\"0\""), "only the in-game FPS limit changes");

        foreach (string id in ids) game(id).Undo();
        Check(File.ReadAllText(video) == dota && File.ReadAllText(convars) == engine, "Dota files are restored exactly");
        string restored = File.ReadAllText(fortnite, Encoding.Unicode);
        Check(restored.Contains("LatencyTweak2=0\r\n") && restored.Contains("sg.ShadowQuality=3\r\n") && !restored.Contains("MeshQuality")
            && !restored.Contains("bMotionBlur") && restored.StartsWith(ini.Substring(0, 60)), "Fortnite file is restored");

        File.WriteAllText(convars, engine.Replace("120.000000", "240"));
        File.WriteAllText(video, dota.Replace("mat_vsync\"\t\t\"1", "mat_vsync\"\t\t\"0"));
        game("dota").Apply();
        Check(File.ReadAllText(convars).Contains("\"240\""), "a higher FPS limit is left alone");
        game("dota").Undo();

        File.WriteAllText(video, dota);
        game("dota").Apply();
        File.WriteAllText(video, File.ReadAllText(video).Replace("r_low_latency\"\t\t\"1", "r_low_latency\"\t\t\"0"));
        game("dota").Undo();
        Check(File.ReadAllText(video) == dota && !game("dota").CanUndo, "undo keeps what the player changed in the game");

        string self = System.Diagnostics.Process.GetCurrentProcess().ProcessName;
        var running = new GameFile(video, self, new GameOption { Key = "setting.r_ssao", Target = "false" });
        try { running.Apply(); } catch (InvalidOperationException) { }
        Check(File.ReadAllText(video) == dota && !running.HasBackup, "nothing changes while the game runs");

        File.WriteAllText(video, dota);
        File.WriteAllText(convars, engine);
        var amd = Games.Find(144, false).Single(t => t.Id == "dota");
        amd.Apply();
        Check(amd.IsApplied && File.ReadAllText(video).Contains("\"setting.r_low_latency\"\t\t\"0\""),
            "without an NVIDIA card Reflex is left alone and the game still counts as optimized");
        amd.Undo();

        Check(Catalog.Usable(new Setting[] { new Unreadable() }).Length == 0, "a setting that cannot be read is skipped");
        Directory.Delete(root, true);
    }
}

class Unreadable : Setting
{
    protected override string BackupId { get { return "Unreadable"; } }
    public override bool Exists { get { throw new UnauthorizedAccessException(); } }
    public override bool IsApplied { get { return false; } }
    public override void Apply() { }
    public override void Undo() { }
}
