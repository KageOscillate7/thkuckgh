using System;
using System.Linq;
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

    static Tweak Find(string id) { return Catalog.System().Concat(Catalog.Startup()).Single(t => t.Id == id); }

    static void Main()
    {
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            Console.WriteLine("Refusing to run on Windows: this would change your settings.");
            Environment.ExitCode = 1;
            return;
        }

        foreach (var tweak in Catalog.System())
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
    }
}
