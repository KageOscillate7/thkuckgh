using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

namespace PCTweaker
{
    /// <summary>To add a language, copy Lang.en.cs, translate it and register it in the static constructor.</summary>
    public static partial class Lang
    {
        const string Settings = @"Software\PCTweaker";

        public static readonly List<KeyValuePair<string, string>> All = new List<KeyValuePair<string, string>>();
        static readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>();

        public static string Code { get; private set; }
        public static string Name { get { return All.Find(l => l.Key == Code).Value; } }

        static Lang()
        {
            Add("en", "English", En);
            Add("de", "Deutsch", De);
            Add("es", "Español", Es);
            Add("fr", "Français", Fr);
            Add("pt", "Português", Pt);
            Add("ru", "Русский", Ru);
            Code = "en";
        }

        static void Add(string code, string name, string text)
        {
            var table = new Dictionary<string, string>();
            foreach (string line in text.Split('\n'))
            {
                int split = line.IndexOf('=');
                if (split > 0) table.Add(line.Substring(0, split).Trim(), line.Substring(split + 1).Trim());
            }
            tables.Add(code, table);
            All.Add(new KeyValuePair<string, string>(code, name));
        }

        public static Dictionary<string, string> Table(string code) { return tables[code]; }

        /// <summary>Uses the saved choice, then the Windows language, then English.</summary>
        public static void Load()
        {
            string saved = null;
            using (var key = Reg.User.OpenSubKey(Settings))
                if (key != null) saved = key.GetValue("Language") as string;
            string system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Code = saved != null && tables.ContainsKey(saved) ? saved : tables.ContainsKey(system) ? system : "en";
        }

        public static void Set(string code)
        {
            Code = code;
            using (var key = Reg.User.CreateSubKey(Settings)) key.SetValue("Language", code, RegistryValueKind.String);
        }

        public static string T(string key, params object[] args)
        {
            string text;
            if (!tables[Code].TryGetValue(key, out text) && !tables["en"].TryGetValue(key, out text)) return key;
            return args.Length == 0 ? text : string.Format(text, args);
        }
    }
}
