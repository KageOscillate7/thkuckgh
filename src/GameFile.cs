using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PCTweaker
{
    /// <summary>One option in a game's settings file.</summary>
    public class GameOption
    {
        /// <summary>The [section] of an .ini file, or null for Valve's "key" "value" files.</summary>
        public string Section;
        public string Key, Target;
        public Func<string, bool> Matches;

        public bool IsMet(string value)
        {
            return value != null && (Matches != null ? Matches(value) : Plain(value) == Plain(Target));
        }

        /// <summary>Games write the same switch as true, True or 1 depending on their version.</summary>
        static string Plain(string value)
        {
            double number;
            value = value.Trim().ToLowerInvariant();
            if (value == "true") return "1";
            if (value == "false") return "0";
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                ? number.ToString(CultureInfo.InvariantCulture) : value;
        }

        public string TargetLike(string current)
        {
            return current == "0" || current == "1" ? Plain(Target) : Target;
        }
    }

    /// <summary>
    /// Changes options in a game's own settings file: the same ones its menu changes. Never touches game
    /// programs, and refuses while the game runs because the game would overwrite the file when it closes.
    /// </summary>
    public class GameFile : Setting
    {
        readonly string path, process;
        readonly GameOption[] options;

        public GameFile(string path, string process, params GameOption[] options)
        {
            this.path = path;
            this.process = process;
            this.options = options;
        }

        // Two tweaks may change different options of one file.
        protected override string BackupId { get { return "Game_" + path + "_" + options[0].Key; } }

        public override bool Exists
        {
            get
            {
                if (!File.Exists(path)) return false;
                var file = new Content(path);
                return options.Any(o => o.Section != null || file.Get(o) != null);
            }
        }

        public override bool IsApplied { get { return Pending(new Content(path)).Count == 0; } }

        /// <summary>Unmet options. A Valve file lists everything it supports, so options missing there are skipped.</summary>
        List<GameOption> Pending(Content file)
        {
            return options.Where(o => !o.IsMet(file.Get(o)) && (o.Section != null || file.Get(o) != null)).ToList();
        }

        public override void Apply()
        {
            RefuseIfRunning();
            var file = new Content(path);
            var pending = Pending(file);
            if (pending.Count == 0) return;

            var originals = HasBackup ? LoadOriginals() : new Dictionary<string, string>();
            foreach (var option in pending)
            {
                string current = file.Get(option);
                originals[option.Key] = current;
                file.Set(option, option.TargetLike(current));
            }
            Backup.Save(BackupId, string.Join("\n", originals.Select(o => o.Value == null ? o.Key : o.Key + "=" + o.Value)),
                RegistryValueKind.String);
            file.Save();
        }

        public override void Undo()
        {
            if (!HasBackup) return;
            RefuseIfRunning();
            var file = new Content(path);
            var originals = LoadOriginals();
            // An option changed in the game since then is the player's newer choice, so it stays.
            foreach (var option in options.Where(o => originals.ContainsKey(o.Key) && o.IsMet(file.Get(o))))
                file.Set(option, originals[option.Key]);
            file.Save();
            Backup.Delete(BackupId);
        }

        Dictionary<string, string> LoadOriginals()
        {
            object saved;
            RegistryValueKind kind;
            Backup.Load(BackupId, out saved, out kind);
            return ((string)saved).Split('\n').Select(line => line.Split(new[] { '=' }, 2))
                .ToDictionary(p => p[0], p => p.Length == 2 ? p[1] : null);
        }

        void RefuseIfRunning()
        {
            if (Process.GetProcessesByName(process).Length > 0) throw new InvalidOperationException(Lang.T("error.running"));
        }

        class Content
        {
            readonly string path;
            readonly Encoding encoding;
            readonly List<string> lines;

            public Content(string path)
            {
                this.path = path;
                byte[] bytes = File.ReadAllBytes(path);
                // Latin-1 maps every byte to itself, so text in any other encoding survives unchanged.
                encoding = bytes.Length > 1 && bytes[0] == 0xFF && bytes[1] == 0xFE ? Encoding.Unicode : Encoding.GetEncoding(28591);
                lines = encoding.GetString(bytes).Split('\n').ToList();
            }

            public void Save() { File.WriteAllBytes(path, encoding.GetBytes(string.Join("\n", lines))); }

            static Regex Pattern(GameOption option)
            {
                string key = Regex.Escape(option.Key);
                return new Regex(option.Section == null ? "^(\\s*\"" + key + "\"\\s+\")([^\"]*)(\".*)$" : "^(" + key + "=)([^\\r]*)(\\r?)$",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
            }

            int Header(string section)
            {
                return lines.FindIndex(l => l.TrimStart('\uFEFF').Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            }

            int Find(GameOption option)
            {
                var pattern = Pattern(option);
                if (option.Section == null) return lines.FindIndex(l => pattern.IsMatch(l));
                int header = Header(option.Section);
                if (header < 0) return -1;
                for (int i = header + 1; i < lines.Count && !lines[i].StartsWith("["); i++)
                    if (pattern.IsMatch(lines[i])) return i;
                return -1;
            }

            public string Get(GameOption option)
            {
                int line = Find(option);
                return line < 0 ? null : Pattern(option).Match(lines[line]).Groups[2].Value;
            }

            /// <summary>A null value removes the option.</summary>
            public void Set(GameOption option, string value)
            {
                int line = Find(option);
                if (value == null)
                {
                    if (line >= 0) lines.RemoveAt(line);
                    return;
                }
                if (line >= 0)
                {
                    lines[line] = Pattern(option).Replace(lines[line], m => m.Groups[1].Value + value + m.Groups[3].Value);
                    return;
                }
                string end = lines[0].EndsWith("\r") ? "\r" : "";
                int header = Header(option.Section);
                if (header < 0)
                {
                    // Before the last element, which is what follows the final line break.
                    header = lines.Count - 1;
                    if (lines[header] != "") { lines[header] += end; lines.Add(""); header++; }
                    lines.Insert(header, "[" + option.Section + "]" + end);
                }
                lines.Insert(header + 1, option.Key + "=" + value + end);
            }
        }
    }

    public static class Games
    {
        const string Fortnite = "FortniteClient-Win64-Shipping", Dota = "dota2";
        const string Main = "/Script/FortniteGame.FortGameUserSettings", Scalability = "ScalabilityGroups";

        static GameOption Option(string section, string key, string target, Func<string, bool> matches = null)
        {
            return new GameOption { Section = section, Key = key, Target = target, Matches = matches };
        }

        static GameOption Video(string key, string target, Func<string, bool> matches = null)
        {
            return Option(null, "setting." + key, target, matches);
        }

        static double Number(string value)
        {
            double number;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : -1;
        }

        static string UserValue(string path, string name)
        {
            using (var key = Reg.User.OpenSubKey(path)) return key == null ? null : key.GetValue(name) as string;
        }

        /// <summary>A file in the Dota 2 settings of every Steam account used on this PC.</summary>
        static Setting[] DotaFiles(string name, params GameOption[] options)
        {
            string steam = UserValue(@"Software\Valve\Steam", "SteamPath");
            string accounts = steam == null ? null : Path.Combine(steam.Replace('/', Path.DirectorySeparatorChar), "userdata");
            if (accounts == null || !Directory.Exists(accounts)) return new Setting[0];
            return Directory.GetDirectories(accounts)
                .Select(a => Path.Combine(a, "570", "local", "cfg", name))
                .Select(file => (Setting)new GameFile(file, Dota, options)).ToArray();
        }

        /// <summary>One tweak per game. A tweak with no values means the game's settings were not found.</summary>
        public static List<RegistryTweak> Find(int refreshRate, bool nvidia)
        {
            Func<string, bool> fastEnough = v => Number(v) == 0 || Number(v) >= refreshRate;
            Func<string, bool> reflexOn = v => Number(v) >= 1;

            var fortnite = new List<Setting>();
            string local = UserValue(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders", "Local AppData");
            if (local != null)
            {
                string file = Path.Combine(local, "FortniteGame", "Saved", "Config", "WindowsClient", "GameUserSettings.ini");
                fortnite.Add(new GameFile(file, Fortnite,
                    Option("D3DRHIPreference", "PreferredFeatureLevel", "es31"),
                    Option("PerformanceMode", "MeshQuality", "0")));
                if (nvidia) fortnite.Add(new GameFile(file, Fortnite, Option(Main, "LatencyTweak2", "1", reflexOn)));
                if (refreshRate > 0)
                    fortnite.Add(new GameFile(file, Fortnite,
                        Option(Main, "FrameRateLimit", refreshRate + ".000000", fastEnough),
                        Option(Main, "bUseVSync", "False")));
                fortnite.Add(new GameFile(file, Fortnite,
                    Option(Main, "bShowGrass", "False"),
                    Option(Main, "bMotionBlur", "False"),
                    Option(Main, "bUseNanite", "False"),
                    Option(Scalability, "sg.ShadowQuality", "0"),
                    Option(Scalability, "sg.GlobalIlluminationQuality", "0"),
                    Option(Scalability, "sg.ReflectionQuality", "0"),
                    Option(Scalability, "sg.PostProcessQuality", "0"),
                    Option(Scalability, "sg.EffectsQuality", "0"),
                    Option(Scalability, "sg.FoliageQuality", "0")));
            }

            var dota = new List<Setting>();
            if (refreshRate > 0)
            {
                dota.AddRange(DotaFiles("machine_convars.vcfg", Option(null, "fps_max", refreshRate.ToString(), fastEnough)));
                dota.AddRange(DotaFiles("video.txt", Video("mat_vsync", "0")));
            }
            if (nvidia) dota.AddRange(DotaFiles("video.txt", Video("r_low_latency", "1", reflexOn)));
            dota.AddRange(DotaFiles("video.txt",
                // Without this the game uses its quality slider and ignores the options below.
                Video("useadvanced", "1"),
                Video("r_ssao", "false"),
                Video("dota_cheap_water", "true"),
                Video("r_deferred_height_fog", "false"),
                Video("r_deferred_additive_pass", "false"),
                Video("r_dota_allow_parallax_mapping", "false"),
                Video("r_dota_allow_wind_on_trees", "false"),
                Video("r_grass_quality", "0"),
                Video("r_depth_of_field", "0"),
                Video("dota_ambient_creatures", "false"),
                Video("dota_ambient_cloth", "false"),
                Video("dota_portrait_animate", "false")));

            return new List<RegistryTweak> { Game("fortnite", fortnite), Game("dota", dota) };
        }

        static RegistryTweak Game(string id, IEnumerable<Setting> values)
        {
            return new RegistryTweak
            {
                Id = id, Name = Lang.T(id + ".name"), Details = Lang.T(id + ".text"),
                Values = Catalog.Usable(values)
            };
        }
    }
}
