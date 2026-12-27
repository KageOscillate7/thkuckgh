using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTweaker
{
    static class Icons
    {
        // Characters in the icon font that ships with Windows, by tweak, step, page or button.
        static readonly Dictionary<string, string> glyphs = new Dictionary<string, string>
        {
            { "tweaks", "\uE9E9" }, { "games", "\uE7FC" }, { "background", "\uE9F5" }, { "startup", "\uE7E8" }, { "manual", "\uE90F" },
            { "apply", "\uE73E" }, { "undo", "\uE7A7" }, { "reload", "\uE72C" }, { "language", "\uE774" }, { "optimize", "\uE945" },

            { "display", "\uE7F4" }, { "recording", "\uE7C8" }, { "gamemode", "\uE7FC" }, { "hags", "\uE950" }, { "windowed", "\uE78B" },
            { "throttling", "\uE945" }, { "mouse", "\uE962" }, { "sticky", "\uE765" }, { "transparency", "\uEB42" },
            { "animations", "\uE8B2" }, { "menus", "\uE700" }, { "hvci", "\uEA18" },

            { "indexing", "\uE721" }, { "telemetry", "\uE9D9" }, { "appraiser", "\uE9F9" }, { "ai", "\uE99A" }, { "preload", "\uEC50" },
            { "bgapps", "\uE71D" }, { "edge", "\uE909" }, { "websearch", "\uE774" }, { "delivery", "\uE898" }, { "maps", "\uE707" },
            { "location", "\uE81D" }, { "printing", "\uE749" }, { "netpower", "\uE839" }, { "devicepower", "\uE88E" },
            { "storeupdates", "\uE719" }, { "activity", "\uE81C" }, { "nags", "\uEA8F" }, { "faststartup", "\uE7E8" },
            { "drivers", "\uE772" }, { "suggestions", "\uE789" },

            { "upscaling", "\uE740" }, { "raytracing", "\uE706" }, { "dualchannel", "\uE950" }, { "xmp", "\uEC4A" }, { "rebar", "\uE8AB" },
            { "heat", "\uE9CA" }, { "overlays", "\uE81E" }, { "gpuuv", "\uE945" }, { "cable", "\uE839" }, { "disk", "\uEDA2" },
            { "updates", "\uE895" }, { "reflex", "\uE916" }, { "sqm", "\uE704" }, { "secureboot", "\uE72E" }, { "cpuuv", "\uE945" },
            { "indexfolders", "\uE8B7" }, { "widgets", "\uE8A9" }, { "uninstall", "\uE74D" }
        };

        static readonly Dictionary<string, Image> images = new Dictionary<string, Image>();
        static readonly string family = new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }.FirstOrDefault(Installed);
        static readonly Font small = family == null ? null : new Font(family, 11f), large = family == null ? null : new Font(family, 14f);

        static bool Installed(string name)
        {
            using (var font = new Font(name, 9f)) return font.Name == name;
        }

        /// <summary>Empty when Windows has no icon font, so callers leave no gap.</summary>
        public static string Glyph(string id)
        {
            string glyph;
            return family != null && glyphs.TryGetValue(id.Split(':')[0], out glyph) ? glyph : "";
        }

        public static void Draw(Graphics g, string glyph, Rectangle area, Color color, bool big = false)
        {
            if (glyph != "")
                System.Windows.Forms.TextRenderer.DrawText(g, glyph, big ? large : small, area, color,
                    Theme.Center | System.Windows.Forms.TextFormatFlags.NoPadding);
        }

        public static Icon App(int size)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) return new Icon(stream, size, size);
        }

        /// <summary>The icon stored in an installed program, or null. Kept for the life of the app, so do not dispose it.</summary>
        public static Image FromFile(string path, int size)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string key = path + "|" + size;
            Image image;
            if (images.TryGetValue(key, out image)) return image;
            try
            {
                var handles = new IntPtr[1];
                if (File.Exists(path) && PrivateExtractIcons(path, 0, size, size, handles, null, 1, 0) > 0 && handles[0] != IntPtr.Zero)
                    try { using (var icon = Icon.FromHandle(handles[0])) image = icon.ToBitmap(); }
                    finally { DestroyIcon(handles[0]); }
            }
            catch (Exception) { image = null; } // A damaged icon only costs the picture.
            return images[key] = image;
        }

        /// <summary>The program in a startup command such as "C:\App\app.exe" /minimized.</summary>
        public static string Program(string command)
        {
            var match = Regex.Match(Environment.ExpandEnvironmentVariables(command ?? ""), "^\\s*(?:\"([^\"]+)\"|(.+?\\.exe))", RegexOptions.IgnoreCase);
            return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        }

        /// <summary>Taken from the installed game, so its artwork is never shipped with this app.</summary>
        public static Image Game(string id, int size)
        {
            return FromFile(id == "dota" ? DotaProgram() : FortniteProgram(), size);
        }

        static string DotaProgram()
        {
            using (var key = Reg.Machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 570"))
            {
                string folder = key == null ? null : key.GetValue("InstallLocation") as string;
                return folder == null ? null : Path.Combine(folder, @"game\bin\win64\dota2.exe");
            }
        }

        static string FortniteProgram()
        {
            var folders = new List<string>();
            try
            {
                string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    @"Epic\EpicGamesLauncher\Data\Manifests");
                if (Directory.Exists(manifests))
                    folders.AddRange(Directory.GetFiles(manifests, "*.item").Select(File.ReadAllText)
                        .Where(text => text.Contains("\"Fortnite\""))
                        .Select(text => Regex.Unescape(Regex.Match(text, "\"InstallLocation\":\\s*\"([^\"]+)\"").Groups[1].Value)));
            }
            catch (Exception) { } // Unreadable launcher data: try the usual folder.
            folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Epic Games\Fortnite"));
            return folders.Where(f => f != "")
                .Select(f => Path.Combine(f, @"FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe")).FirstOrDefault(File.Exists);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int width, int height, IntPtr[] icons, uint[] ids, uint count, uint flags);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
    }
}
