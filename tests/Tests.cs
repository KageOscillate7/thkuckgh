using System;
using System.Linq;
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
    }
}
