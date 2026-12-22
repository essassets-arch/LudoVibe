using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace LudoVibe
{
    public enum LanguageRegion
    {
        All = 0,
        India = 1,
        Asia = 2,
        Europe = 3,
        Americas = 4,
        MiddleEast = 5
    }

    public enum ScriptKind
    {
        Latin = 0,
        Cyrillic = 1,
        Indic = 2,
        RtlArabic = 3,
        Cjk = 4,
        Thai = 5
    }

    public sealed class CountryLanguageEntry
    {
        public string Code;        // Unique persisted code, e.g. "en", "hi", "gu", "es-MX", "ar-AE"
        public string BaseLang;    // Translation table key, e.g. "en", "hi", "es", "ar"
        public string CountryIso;  // 2-letter ISO code for flag art, e.g. "US", "IN", "BR"
        public string CountryName; // Readable country/region name
        public string NativeName;  // Native language label (raw Unicode)
        public string EnglishName; // English language label
        public LanguageRegion Region;
        public ScriptKind Script;

        public CountryLanguageEntry(
            string code,
            string baseLang,
            string countryIso,
            string countryName,
            string nativeName,
            string englishName,
            LanguageRegion region,
            ScriptKind script)
        {
            Code = code;
            BaseLang = baseLang;
            CountryIso = countryIso;
            CountryName = countryName;
            NativeName = nativeName;
            EnglishName = englishName;
            Region = region;
            Script = script;
        }
    }

    /// <summary>
    /// Country-wise localization registry &amp; runtime text shaper for LUDORA.
    /// Default code "en" returns exact English UI copy with zero mutations so all UI and automated tests stay deterministic.
    /// Non-Latin scripts (Arabic/Urdu RTL contextual joining, Indic pre-base matra ordering) are shaped automatically
    /// for crisp TextMeshPro rendering across Windows, Android, and iOS.
    /// </summary>
    public static class LocalizationManager
    {
        public const string DefaultLanguageCode = "en";
        private const string PrefsLanguageKey = "ludora_language_code_v1";

        private static string _currentCode = DefaultLanguageCode;
        private static CountryLanguageEntry _currentEntry;

        public static event Action<string> OnLanguageChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _currentCode = DefaultLanguageCode;
            _currentEntry = null;
            OnLanguageChanged = null;
        }

        public static readonly CountryLanguageEntry[] Countries =
        {
            // Global & English variants
            new CountryLanguageEntry("en",    "en",  "US", "United States",  "English",          "English (Global)",  LanguageRegion.Americas,   ScriptKind.Latin),
            new CountryLanguageEntry("en-GB", "en",  "GB", "United Kingdom", "English (UK)",     "English (UK)",      LanguageRegion.Europe,     ScriptKind.Latin),
            new CountryLanguageEntry("en-IN", "en",  "IN", "India",          "English (India)",  "English (India)",   LanguageRegion.India,      ScriptKind.Latin),

            // India regional languages
            new CountryLanguageEntry("hi",    "hi",  "IN", "India",          "हिन्दी",             "Hindi",             LanguageRegion.India,      ScriptKind.Indic),
            new CountryLanguageEntry("gu",    "gu",  "IN", "India",          "ગુજરાતી",            "Gujarati",          LanguageRegion.India,      ScriptKind.Indic),
            new CountryLanguageEntry("mr",    "mr",  "IN", "India",          "मराठी",              "Marathi",           LanguageRegion.India,      ScriptKind.Indic),
            new CountryLanguageEntry("ta",    "ta",  "IN", "India",          "தமிழ்",              "Tamil",             LanguageRegion.India,      ScriptKind.Indic),
            new CountryLanguageEntry("te",    "te",  "IN", "India",          "తెలుగు",             "Telugu",            LanguageRegion.India,      ScriptKind.Indic),
            new CountryLanguageEntry("bn-IN", "bn",  "IN", "India",          "বাংলা",              "Bengali (India)",   LanguageRegion.India,      ScriptKind.Indic),

            // South Asia & Middle East
            new CountryLanguageEntry("bn",    "bn",  "BD", "Bangladesh",     "বাংলা",              "Bengali",           LanguageRegion.Asia,       ScriptKind.Indic),
            new CountryLanguageEntry("ur",    "ur",  "PK", "Pakistan",       "اردو",              "Urdu",              LanguageRegion.Asia,       ScriptKind.RtlArabic),
            new CountryLanguageEntry("ar-AE", "ar",  "AE", "UAE",            "العربية",            "Arabic (UAE)",      LanguageRegion.MiddleEast, ScriptKind.RtlArabic),
            new CountryLanguageEntry("ar-SA", "ar",  "SA", "Saudi Arabia",   "العربية",            "Arabic (Saudi)",    LanguageRegion.MiddleEast, ScriptKind.RtlArabic),
            new CountryLanguageEntry("ar-EG", "ar",  "EG", "Egypt",          "العربية",            "Arabic (Egypt)",    LanguageRegion.MiddleEast, ScriptKind.RtlArabic),
            new CountryLanguageEntry("tr",    "tr",  "TR", "Turkey",         "Türkçe",           "Turkish",           LanguageRegion.MiddleEast, ScriptKind.Latin),

            // Europe
            new CountryLanguageEntry("es",    "es",  "ES", "Spain",          "Español",          "Spanish",           LanguageRegion.Europe,     ScriptKind.Latin),
            new CountryLanguageEntry("fr",    "fr",  "FR", "France",         "Français",         "French",            LanguageRegion.Europe,     ScriptKind.Latin),
            new CountryLanguageEntry("de",    "de",  "DE", "Germany",        "Deutsch",          "German",            LanguageRegion.Europe,     ScriptKind.Latin),
            new CountryLanguageEntry("it",    "it",  "IT", "Italy",          "Italiano",         "Italian",           LanguageRegion.Europe,     ScriptKind.Latin),
            new CountryLanguageEntry("ru",    "ru",  "RU", "Russia",         "Русский",          "Russian",           LanguageRegion.Europe,     ScriptKind.Cyrillic),

            // Americas
            new CountryLanguageEntry("es-MX", "es",  "MX", "Mexico",         "Español (MX)",     "Spanish (Mexico)",  LanguageRegion.Americas,   ScriptKind.Latin),
            new CountryLanguageEntry("pt-BR", "pt",  "BR", "Brazil",         "Português",        "Portuguese",        LanguageRegion.Americas,   ScriptKind.Latin),

            // East & Southeast Asia
            new CountryLanguageEntry("id",    "id",  "ID", "Indonesia",      "Bahasa Indonesia", "Indonesian",        LanguageRegion.Asia,       ScriptKind.Latin),
            new CountryLanguageEntry("ms",    "ms",  "MY", "Malaysia",       "Bahasa Melayu",    "Malay",             LanguageRegion.Asia,       ScriptKind.Latin),
            new CountryLanguageEntry("fil",   "fil", "PH", "Philippines",    "Filipino",         "Filipino",          LanguageRegion.Asia,       ScriptKind.Latin),
            new CountryLanguageEntry("vi",    "vi",  "VN", "Vietnam",        "Tiếng Việt",       "Vietnamese",        LanguageRegion.Asia,       ScriptKind.Latin),
            new CountryLanguageEntry("th",    "th",  "TH", "Thailand",       "ไทย",               "Thai",              LanguageRegion.Asia,       ScriptKind.Thai),
            new CountryLanguageEntry("ja",    "ja",  "JP", "Japan",          "日本語",             "Japanese",          LanguageRegion.Asia,       ScriptKind.Cjk),
            new CountryLanguageEntry("ko",    "ko",  "KR", "South Korea",    "한국어",             "Korean",            LanguageRegion.Asia,       ScriptKind.Cjk),
            new CountryLanguageEntry("zh",    "zh",  "CN", "China",          "简体中文",            "Chinese",           LanguageRegion.Asia,       ScriptKind.Cjk)
        };

        public static string CurrentCode => _currentCode;

        public static CountryLanguageEntry Current =>
            _currentEntry ?? (_currentEntry = FindByCode(_currentCode));

        public static CountryLanguageEntry FindByCode(string code)
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                for (int i = 0; i < Countries.Length; i++)
                {
                    if (string.Equals(Countries[i].Code, code, StringComparison.OrdinalIgnoreCase))
                        return Countries[i];
                }
                for (int i = 0; i < Countries.Length; i++)
                {
                    if (string.Equals(Countries[i].BaseLang, code, StringComparison.OrdinalIgnoreCase))
                        return Countries[i];
                }
            }
            return Countries[0];
        }

        public static List<CountryLanguageEntry> GetByRegion(LanguageRegion region)
        {
            var list = new List<CountryLanguageEntry>(Countries.Length);
            for (int i = 0; i < Countries.Length; i++)
            {
                if (region == LanguageRegion.All || Countries[i].Region == region)
                    list.Add(Countries[i]);
            }
            return list;
        }

        public static void LoadSavedOrDefault(string saveDataCode = null)
        {
            string code = !string.IsNullOrWhiteSpace(saveDataCode)
                ? saveDataCode
                : PlayerPrefs.GetString(PrefsLanguageKey, DefaultLanguageCode);
            SetLanguage(code, persistPrefs: false, notify: false);
        }

        public static void SetLanguage(string code, bool persistPrefs = true, bool notify = true)
        {
            var entry = FindByCode(code);
            bool changed = !string.Equals(_currentCode, entry.Code, StringComparison.OrdinalIgnoreCase);
            _currentCode = entry.Code;
            _currentEntry = entry;

            if (persistPrefs)
            {
                try
                {
                    PlayerPrefs.SetString(PrefsLanguageKey, _currentCode);
                    PlayerPrefs.Save();
                }
                catch { }
            }

            if (changed && notify)
                OnLanguageChanged?.Invoke(_currentCode);
        }

        /// <summary>
        /// Returns the localized, TMP-display-shaped string for the active language, falling back safely to English.
        /// For English ("en" / "en-GB" / "en-IN"), returns the exact English value untouched.
        /// </summary>
        public static string T(string key, string englishFallback = null)
        {
            var cur = Current;
            if (cur.BaseLang == "en")
                return LookupEnglish(key, englishFallback);

            string raw = LookupRaw(cur.BaseLang, key) ?? LookupEnglish(key, englishFallback);
            return ShapeForScript(raw, cur.Script);
        }

        /// <summary>
        /// Formats a localized template (e.g. "Watch ({0}/{1})") and shapes the resulting string cleanly.
        /// </summary>
        public static string TF(string key, string englishFormatFallback, params object[] args)
        {
            var cur = Current;
            string template = cur.BaseLang == "en"
                ? LookupEnglish(key, englishFormatFallback)
                : (LookupRaw(cur.BaseLang, key) ?? LookupEnglish(key, englishFormatFallback));

            string formatted;
            try { formatted = string.Format(template, args); }
            catch { formatted = template; }

            return cur.BaseLang == "en" ? formatted : ShapeForScript(formatted, cur.Script);
        }

        /// <summary>
        /// Shapes a CountryLanguageEntry's own native name according to that entry's script (for the Language Picker cards).
        /// </summary>
        public static string FormatNativeName(CountryLanguageEntry entry)
        {
            if (entry == null) return "English";
            return ShapeForScript(entry.NativeName, entry.Script);
        }

        public static string GetMusicStyleName(MusicStyle style)
        {
            return style switch
            {
                MusicStyle.FestiveRhythm => T("music.festive_rhythm", "Festive Rhythm"),
                MusicStyle.VelvetLounge  => T("music.velvet_lounge", "Velvet Lounge"),
                _                        => T("music.royal_fiesta", "Royal Fiesta")
            };
        }

        private static string LookupEnglish(string key, string fallback)
        {
            if (Tables.TryGetValue("en", out var enMap) && enMap.TryGetValue(key, out var val))
                return val;
            return fallback ?? key;
        }

        private static string LookupRaw(string baseLang, string key)
        {
            if (Tables.TryGetValue(baseLang, out var map) && map.TryGetValue(key, out var val))
                return val;
            return null;
        }

        // ==================== TMP SCRIPT SHAPER (RTL ARABIC/URDU + INDIC MATRAS) ====================

        public static string ShapeForScript(string text, ScriptKind script)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (script == ScriptKind.RtlArabic) return ShapeArabicRtl(text);
            if (script == ScriptKind.Indic) return ReorderIndicPreBaseMatras(text);
            return text;
        }

        /// <summary>
        /// Moves left-side Indic pre-base vowel signs (Devanagari ि, Gujarati િ, Bengali ি/ে/ৈ, Tamil ெ/ே/ை)
        /// visually before their base consonant cluster so TextMeshPro displays them in natural reading order.
        /// </summary>
        public static string ReorderIndicPreBaseMatras(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var chars = new List<char>(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (IsIndicPreBaseMatra(c) && chars.Count > 0)
                {
                    int insertAt = chars.Count - 1;
                    // Walk back across consonant + halant/virama conjunct pairs
                    while (insertAt >= 2 && IsIndicVirama(chars[insertAt - 1]))
                        insertAt -= 2;
                    chars.Insert(insertAt, c);
                }
                else
                {
                    chars.Add(c);
                }
            }
            return new string(chars.ToArray());
        }

        private static bool IsIndicPreBaseMatra(char c) =>
            c == '\u093F' || // Devanagari ि
            c == '\u0ABF' || // Gujarati િ
            c == '\u09BF' || c == '\u09C7' || c == '\u09C8' || // Bengali ি ে ৈ
            c == '\u0BC6' || c == '\u0BC7' || c == '\u0BC8';   // Tamil ெ ே ை

        private static bool IsIndicVirama(char c) =>
            c == '\u094D' || c == '\u0ACD' || c == '\u09CD' || c == '\u0BCD' || c == '\u0C4D';

        private static bool IsArabicLetter(char c) =>
            (c >= '\u0621' && c <= '\u064A') ||
            c == '\u0679' || c == '\u067E' || c == '\u0686' || c == '\u0688' ||
            c == '\u0691' || c == '\u0698' || c == '\u06A9' || c == '\u06AF' ||
            c == '\u06BA' || c == '\u06BE' || c == '\u06C1' || c == '\u06CC' || c == '\u06D2';

        // Maps base Arabic/Urdu code points -> { Isolated, Final, Initial, Medial }
        private static readonly Dictionary<char, char[]> ArabicForms = new Dictionary<char, char[]>
        {
            ['\u0621'] = new[] { '\uFE80', '\uFE80', '\uFE80', '\uFE80' }, // Hamza
            ['\u0622'] = new[] { '\uFE81', '\uFE82', '\uFE81', '\uFE82' }, // Alef Madda
            ['\u0623'] = new[] { '\uFE83', '\uFE84', '\uFE83', '\uFE84' }, // Alef Hamza Above
            ['\u0624'] = new[] { '\uFE85', '\uFE86', '\uFE85', '\uFE86' }, // Waw Hamza
            ['\u0625'] = new[] { '\uFE87', '\uFE88', '\uFE87', '\uFE88' }, // Alef Hamza Below
            ['\u0626'] = new[] { '\uFE89', '\uFE8A', '\uFE8B', '\uFE8C' }, // Yeh Hamza
            ['\u0627'] = new[] { '\uFE8D', '\uFE8E', '\uFE8D', '\uFE8E' }, // Alef
            ['\u0628'] = new[] { '\uFE8F', '\uFE90', '\uFE91', '\uFE92' }, // Beh
            ['\u0629'] = new[] { '\uFE93', '\uFE94', '\uFE93', '\uFE94' }, // Teh Marbuta
            ['\u062A'] = new[] { '\uFE95', '\uFE96', '\uFE97', '\uFE98' }, // Teh
            ['\u062B'] = new[] { '\uFE99', '\uFE9A', '\uFE9B', '\uFE9C' }, // Theh
            ['\u062C'] = new[] { '\uFE9D', '\uFE9E', '\uFE9F', '\uFEA0' }, // Jeem
            ['\u062D'] = new[] { '\uFEA1', '\uFEA2', '\uFEA3', '\uFEA4' }, // Hah
            ['\u062E'] = new[] { '\uFEA5', '\uFEA6', '\uFEA7', '\uFEA8' }, // Khah
            ['\u062F'] = new[] { '\uFEA9', '\uFEAA', '\uFEA9', '\uFEAA' }, // Dal
            ['\u0630'] = new[] { '\uFEAB', '\uFEAC', '\uFEAB', '\uFEAC' }, // Thal
            ['\u0631'] = new[] { '\uFEAD', '\uFEAE', '\uFEAD', '\uFEAE' }, // Reh
            ['\u0632'] = new[] { '\uFEAF', '\uFEB0', '\uFEAF', '\uFEB0' }, // Zain
            ['\u0633'] = new[] { '\uFEB1', '\uFEB2', '\uFEB3', '\uFEB4' }, // Seen
            ['\u0634'] = new[] { '\uFEB5', '\uFEB6', '\uFEB7', '\uFEB8' }, // Sheen
            ['\u0635'] = new[] { '\uFEB9', '\uFEBA', '\uFEBB', '\uFEBC' }, // Sad
            ['\u0636'] = new[] { '\uFEBD', '\uFEBE', '\uFEBF', '\uFEC0' }, // Dad
            ['\u0637'] = new[] { '\uFEC1', '\uFEC2', '\uFEC3', '\uFEC4' }, // Tah
            ['\u0638'] = new[] { '\uFEC5', '\uFEC6', '\uFEC7', '\uFEC8' }, // Zah
            ['\u0639'] = new[] { '\uFEC9', '\uFECA', '\uFECB', '\uFECC' }, // Ain
            ['\u063A'] = new[] { '\uFECD', '\uFECE', '\uFECF', '\uFED0' }, // Ghain
            ['\u0641'] = new[] { '\uFED1', '\uFED2', '\uFED3', '\uFED4' }, // Feh
            ['\u0642'] = new[] { '\uFED5', '\uFED6', '\uFED7', '\uFED8' }, // Qaf
            ['\u0643'] = new[] { '\uFED9', '\uFEDA', '\uFEDB', '\uFEDC' }, // Kaf
            ['\u0644'] = new[] { '\uFEDD', '\uFEDE', '\uFEDF', '\uFEE0' }, // Lam
            ['\u0645'] = new[] { '\uFEE1', '\uFEE2', '\uFEE3', '\uFEE4' }, // Meem
            ['\u0646'] = new[] { '\uFEE5', '\uFEE6', '\uFEE7', '\uFEE8' }, // Noon
            ['\u0647'] = new[] { '\uFEE9', '\uFEEA', '\uFEEB', '\uFEEC' }, // Heh
            ['\u0648'] = new[] { '\uFEED', '\uFEEE', '\uFEED', '\uFEEE' }, // Waw
            ['\u0649'] = new[] { '\uFEEF', '\uFEF0', '\uFEEF', '\uFEF0' }, // Alef Maksura
            ['\u064A'] = new[] { '\uFEF1', '\uFEF2', '\uFEF3', '\uFEF4' }, // Yeh
            // Urdu extensions
            ['\u0679'] = new[] { '\uFB66', '\uFB67', '\uFB68', '\uFB69' }, // Tteh
            ['\u067E'] = new[] { '\uFB56', '\uFB57', '\uFB58', '\uFB59' }, // Peh
            ['\u0686'] = new[] { '\uFB7A', '\uFB7B', '\uFB7C', '\uFB7D' }, // Tcheh
            ['\u0688'] = new[] { '\uFB88', '\uFB89', '\uFB88', '\uFB89' }, // Ddal
            ['\u0691'] = new[] { '\uFB8C', '\uFB8D', '\uFB8C', '\uFB8D' }, // Rreh
            ['\u0698'] = new[] { '\uFB8A', '\uFB8B', '\uFB8A', '\uFB8B' }, // Jeh
            ['\u06A9'] = new[] { '\uFB8E', '\uFB8F', '\uFB90', '\uFB91' }, // Keheh
            ['\u06AF'] = new[] { '\uFB92', '\uFB93', '\uFB94', '\uFB95' }, // Gaf
            ['\u06BA'] = new[] { '\uFB9E', '\uFB9F', '\uFB9E', '\uFB9F' }, // Noon Ghunna
            ['\u06BE'] = new[] { '\uFBAA', '\uFBAB', '\uFBAC', '\uFBAD' }, // Heh Doachashmee
            ['\u06C1'] = new[] { '\uFBA6', '\uFBA7', '\uFBA8', '\uFBA9' }, // Heh Goal
            ['\u06CC'] = new[] { '\uFBFC', '\uFBFD', '\uFBFE', '\uFBFF' }, // Farsi Yeh
            ['\u06D2'] = new[] { '\uFBAE', '\uFBAF', '\uFBAE', '\uFBAF' }  // Yeh Barree
        };

        private static bool ConnectsAfter(char c)
        {
            if (!ArabicForms.TryGetValue(c, out var forms)) return false;
            return forms[2] != forms[0]; // Has a distinct initial form => connects to following letter
        }

        private static bool ConnectsBefore(char c) => ArabicForms.ContainsKey(c);

        /// <summary>
        /// Shapes Arabic/Urdu letters into contextual presentation forms (including Lam-Alef ligatures)
        /// and converts each line to visual left-to-right display order while keeping numbers and rich-text tags intact.
        /// </summary>
        public static string ShapeArabicRtl(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            bool hasArabic = false;
            for (int i = 0; i < input.Length; i++)
            {
                if (IsArabicLetter(input[i])) { hasArabic = true; break; }
            }
            if (!hasArabic) return input;

            string[] lines = input.Split('\n');
            for (int l = 0; l < lines.Length; l++)
                lines[l] = ShapeArabicSingleLine(lines[l]);
            return string.Join("\n", lines);
        }

        private static string ShapeArabicSingleLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            var shaped = new StringBuilder(line.Length);
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                // Preserve TMP rich-text tags untouched
                if (c == '<')
                {
                    int close = line.IndexOf('>', i);
                    if (close > i)
                    {
                        shaped.Append(line, i, close - i + 1);
                        i = close;
                        continue;
                    }
                }

                if (!ArabicForms.TryGetValue(c, out var forms))
                {
                    shaped.Append(c);
                    continue;
                }

                bool prevConn = i > 0 && ConnectsAfter(line[i - 1]);

                // Lam + Alef ligatures
                if (c == '\u0644' && i + 1 < line.Length)
                {
                    char nxt = line[i + 1];
                    char lig = '\0';
                    if (nxt == '\u0627') lig = prevConn ? '\uFEFC' : '\uFEFB';
                    else if (nxt == '\u0623') lig = prevConn ? '\uFEF8' : '\uFEF7';
                    else if (nxt == '\u0625') lig = prevConn ? '\uFEFA' : '\uFEF9';
                    else if (nxt == '\u0622') lig = prevConn ? '\uFEF6' : '\uFEF5';
                    if (lig != '\0')
                    {
                        shaped.Append(lig);
                        i++;
                        continue;
                    }
                }

                bool nextConn = i + 1 < line.Length && ConnectsBefore(line[i + 1]) && ConnectsAfter(c);
                int idx = (prevConn ? 1 : 0) + (nextConn ? 2 : 0);
                shaped.Append(forms[idx]);
            }

            // Reorder line visually RTL while preserving LTR tokens (digits, Latin runs, TMP rich tags)
            string s = shaped.ToString();
            var tokens = new List<string>();
            int pos = 0;
            while (pos < s.Length)
            {
                if (s[pos] == '<')
                {
                    int close = s.IndexOf('>', pos);
                    if (close > pos)
                    {
                        tokens.Add(s.Substring(pos, close - pos + 1));
                        pos = close + 1;
                        continue;
                    }
                }

                if (IsLtrRunChar(s[pos]))
                {
                    int start = pos;
                    while (pos < s.Length && (IsLtrRunChar(s[pos]) || ((s[pos] == '/' || s[pos] == ':' || s[pos] == ',' || s[pos] == '.' || s[pos] == '+' || s[pos] == '-') && pos + 1 < s.Length && IsLtrRunChar(s[pos + 1]))))
                        pos++;
                    tokens.Add(s.Substring(start, pos - start));
                    continue;
                }

                char ch = s[pos];
                if (ch == '(') ch = ')';
                else if (ch == ')') ch = '(';
                tokens.Add(ch.ToString());
                pos++;
            }

            tokens.Reverse();
            return string.Concat(tokens);
        }

        private static bool IsLtrRunChar(char c) =>
            (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        // ==================== TRANSLATION TABLES (23 LANGUAGES / 30 COUNTRIES) ====================

        private static readonly Dictionary<string, Dictionary<string, string>> Tables = BuildTables();

        private static Dictionary<string, Dictionary<string, string>> BuildTables()
        {
            var t = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            // 1. ENGLISH (US / GB / IN — exact default copy, 100% test-compatible!)
            t["en"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "REWARDS",
                ["nav.inventory"] = "INVENTORY",
                ["nav.home"] = "HOME",
                ["nav.shop"] = "SHOP",
                ["nav.events"] = "EVENTS",
                ["lobby.daily_spin"] = "DAILY SPIN",
                ["lobby.fb_group"] = "FB GROUP",
                ["lobby.get_coin"] = "GET COIN",
                ["lobby.no_ads_offer"] = "NO ADS OFFER",
                ["lobby.mode_ai"] = "Vs Computer",
                ["lobby.mode_local"] = "Local Multiplayer",
                ["lobby.mode_snake"] = "Snake Ladder",
                ["lobby.mode_online"] = "Online",
                ["settings.title"] = "SETTINGS",
                ["settings.paused_title"] = "PAUSED & SETTINGS",
                ["settings.sound"] = "Sound Effects",
                ["settings.on"] = "ON",
                ["settings.off"] = "OFF",
                ["settings.music_vol"] = "Music Volume",
                ["settings.sfx_vol"] = "SFX Volume",
                ["settings.music_style"] = "Music Theme",
                ["settings.language"] = "Language",
                ["settings.change"] = "CHANGE",
                ["settings.arena_theme"] = "LUDO ARENA THEME",
                ["settings.theme_blue"] = "Royal Blue",
                ["settings.theme_red"] = "Crimson",
                ["settings.theme_green"] = "Emerald",
                ["settings.daily_rewards"] = "Daily Rewards",
                ["settings.christmas_sale"] = "Christmas Sale",
                ["settings.privacy_terms"] = "PRIVACY & TERMS",
                ["settings.done"] = "DONE",
                ["settings.resume"] = "RESUME MATCH",
                ["settings.restart"] = "RESTART MATCH",
                ["settings.leave"] = "LEAVE MATCH TO LOBBY",
                ["settings.leave_online"] = "LEAVE ONLINE MATCH",
                ["music.royal_fiesta"] = "Royal Fiesta",
                ["music.festive_rhythm"] = "Festive Rhythm",
                ["music.velvet_lounge"] = "Velvet Lounge",
                ["lang.select_title"] = "SELECT LANGUAGE",
                ["lang.region_all"] = "ALL",
                ["lang.region_india"] = "INDIA",
                ["lang.region_asia"] = "ASIA",
                ["lang.region_europe"] = "EUROPE",
                ["lang.region_americas"] = "AMERICAS",
                ["lang.region_mena"] = "MENA",
                ["lang.back"] = "BACK TO SETTINGS",
                ["lang.applied_toast"] = "Language: {0}",
                ["setup.classic"] = "CLASSIC MATCH",
                ["setup.local"] = "LOCAL MULTIPLAYER",
                ["setup.snake"] = "SNAKE & LADDER",
                ["setup.practice"] = "PRACTICE MATCH",
                ["setup.local_practice"] = "LOCAL PRACTICE",
                ["setup.snake_practice"] = "SNAKE PRACTICE",
                ["setup.select_player"] = "SELECT PLAYER",
                ["setup.select_token"] = "SELECT TOKEN / COLOR",
                ["setup.entry_fee"] = "Entry Fee",
                ["setup.start_match"] = "START MATCH",
                ["setup.practice_label"] = "PRACTICE",
                ["setup.practice_note"] = "Practice: no coins won or lost",
                ["setup.winner_pot"] = "Winner Pot: {0} Coins",
                ["setup.low_coins"] = "Not Enough Coins! Try Free Practice",
                ["shop.remove_ads"] = "REMOVE ADS",
                ["shop.remove_ads_sub"] = "Remove Annoying Forced Ads",
                ["shop.free_coins"] = "FREE COINS",
                ["shop.free_coins_sub"] = "Watch Quick Rewards for Bonus Coins",
                ["shop.coin_packs"] = "COIN PACKS",
                ["shop.special_offers"] = "SPECIAL OFFERS",
                ["shop.claim"] = "CLAIM",
                ["shop.get"] = "GET",
                ["shop.watch_fmt"] = "Watch ({0}/{1})",
                ["shop.free_play_title"] = "FREE PLAY EDITION",
                ["shop.play_match"] = "PLAY A MATCH",
                ["inv.equipped"] = "EQUIPPED",
                ["inv.equip"] = "EQUIP",
                ["inv.equip_now"] = "EQUIP NOW",
                ["inv.coming_soon"] = "COMING SOON",
                ["inv.ads_fmt"] = "{0}/{1} ADS",
                ["modal.daily_rewards"] = "DAILY REWARDS",
                ["modal.daily_spin"] = "DAILY SPIN",
                ["modal.spin_now"] = "SPIN NOW!",
                ["modal.reward_rush"] = "REWARD RUSH",
                ["modal.watch"] = "WATCH",
                ["modal.profile"] = "PLAYER PROFILE",
                ["modal.save_profile"] = "SAVE PROFILE",
                ["modal.congrats"] = "CONGRATULATIONS!",
                ["modal.collect"] = "COLLECT",
                ["modal.privacy_title"] = "PRIVACY & TERMS",
                ["modal.back_settings"] = "BACK TO SETTINGS",
                ["vic.victory"] = "VICTORY!",
                ["vic.match_complete"] = "MATCH COMPLETE",
                ["vic.practice_win"] = "PRACTICE WIN!",
                ["vic.practice_complete"] = "PRACTICE COMPLETE",
                ["vic.play_again"] = "PLAY AGAIN",
                ["vic.double_reward"] = "2X REWARD",
                ["vic.back_lobby"] = "BACK TO LOBBY",
                ["game.tap_dice"] = "{0}: Tap Dice!",
                ["game.rolling"] = "{0} rolling...",
                ["game.rolled_tap_token"] = "Rolled {0} — Tap a Token!",
                ["game.rolled_other"] = "{0} rolled {1}",
                ["game.snake_tap"] = "{0}: Tap Dice! (Tile {1})",
                ["game.start"] = "START",
                ["game.finish"] = "FINISH",
                ["online.title"] = "ONLINE LUDO",
                ["online.quick_match"] = "PUBLIC QUICK MATCH",
                ["update.title"] = "UPDATE REQUIRED",
                ["update.new_ver"] = "NEW VERSION AVAILABLE",
                ["update.now"] = "UPDATE NOW",
                ["update.exit"] = "CANCEL / EXIT"
            };

            // 2. HINDI (India)
            t["hi"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "इनाम",
                ["nav.inventory"] = "संग्रह",
                ["nav.home"] = "होम",
                ["nav.shop"] = "दुकान",
                ["nav.events"] = "इवेंट्स",
                ["lobby.daily_spin"] = "डेली स्पिन",
                ["lobby.fb_group"] = "FB ग्रुप",
                ["lobby.get_coin"] = "सिक्के पाएं",
                ["lobby.no_ads_offer"] = "नो एड्स",
                ["lobby.mode_ai"] = "कंप्यूटर से खेलें",
                ["lobby.mode_local"] = "पास और प्ले",
                ["lobby.mode_snake"] = "सांप सीढ़ी",
                ["lobby.mode_online"] = "ऑनलाइन",
                ["settings.title"] = "सेटिंग्स",
                ["settings.paused_title"] = "पॉज़ और सेटिंग्स",
                ["settings.sound"] = "साउंड",
                ["settings.on"] = "चालू",
                ["settings.off"] = "बंद",
                ["settings.music_vol"] = "संगीत आवाज़",
                ["settings.sfx_vol"] = "ध्वनि प्रभाव",
                ["settings.music_style"] = "संगीत थीम",
                ["settings.language"] = "भाषा",
                ["settings.change"] = "बदलें",
                ["settings.arena_theme"] = "लूडो बोर्ड थीम",
                ["settings.theme_blue"] = "रॉयल ब्लू",
                ["settings.theme_red"] = "लाल शाही",
                ["settings.theme_green"] = "हरा पन्ना",
                ["settings.daily_rewards"] = "डेली इनाम",
                ["settings.christmas_sale"] = "क्रिसमस सेल",
                ["settings.privacy_terms"] = "गोपनीयता और शर्तें",
                ["settings.done"] = "ठीक है",
                ["settings.resume"] = "खेल जारी रखें",
                ["settings.restart"] = "फिर से शुरू करें",
                ["settings.leave"] = "लॉबी में जाएं",
                ["settings.leave_online"] = "ऑनलाइन मैच छोड़ें",
                ["music.royal_fiesta"] = "रॉयल फिएस्टा",
                ["music.festive_rhythm"] = "उत्सव धुन",
                ["music.velvet_lounge"] = "सुकून धुन",
                ["lang.select_title"] = "भाषा चुनें",
                ["lang.region_all"] = "सभी",
                ["lang.region_india"] = "भारत",
                ["lang.region_asia"] = "एशिया",
                ["lang.region_europe"] = "यूरोप",
                ["lang.region_americas"] = "अमेरिका",
                ["lang.region_mena"] = "मध्य पूर्व",
                ["lang.back"] = "सेटिंग्स पर लौटें",
                ["lang.applied_toast"] = "भाषा: {0}",
                ["setup.classic"] = "क्लासिक मैच",
                ["setup.local"] = "लोकल मल्टीप्लेयर",
                ["setup.snake"] = "सांप और सीढ़ी",
                ["setup.practice"] = "अभ्यास मैच",
                ["setup.local_practice"] = "लोकल अभ्यास",
                ["setup.snake_practice"] = "सांप सीढ़ी अभ्यास",
                ["setup.select_player"] = "खिलाड़ी चुनें",
                ["setup.select_token"] = "गोटी / रंग चुनें",
                ["setup.entry_fee"] = "एंट्री फीस",
                ["setup.start_match"] = "मैच शुरू करें",
                ["setup.practice_label"] = "अभ्यास",
                ["setup.practice_note"] = "अभ्यास: कोई सिक्के नहीं लगेंगे",
                ["setup.winner_pot"] = "जीत का इनाम: {0} सिक्के",
                ["setup.low_coins"] = "सिक्के कम हैं! अभ्यास खेलें",
                ["shop.remove_ads"] = "विज्ञापन हटाएं",
                ["shop.remove_ads_sub"] = "बिना रुकावट खेलें",
                ["shop.free_coins"] = "मुफ्त सिक्के",
                ["shop.free_coins_sub"] = "वीडियो देखें और सिक्के पाएं",
                ["shop.coin_packs"] = "सिक्कों के पैक",
                ["shop.special_offers"] = "खास ऑफर",
                ["shop.claim"] = "पाएं",
                ["shop.get"] = "लें",
                ["shop.watch_fmt"] = "देखें ({0}/{1})",
                ["shop.free_play_title"] = "फ्री प्ले एडिशन",
                ["shop.play_match"] = "मैच खेलें",
                ["inv.equipped"] = "लगा हुआ",
                ["inv.equip"] = "लगाएं",
                ["inv.equip_now"] = "अभी लगाएं",
                ["inv.coming_soon"] = "जल्द आ रहा",
                ["inv.ads_fmt"] = "{0}/{1} वीडियो",
                ["modal.daily_rewards"] = "रोज़ाना इनाम",
                ["modal.daily_spin"] = "डेली स्पिन",
                ["modal.spin_now"] = "अभी घुमाएं!",
                ["modal.reward_rush"] = "इनाम रेस",
                ["modal.watch"] = "देखें",
                ["modal.profile"] = "प्रोफ़ाइल",
                ["modal.save_profile"] = "सेव करें",
                ["modal.congrats"] = "बधाई हो!",
                ["modal.collect"] = "प्राप्त करें",
                ["modal.privacy_title"] = "गोपनीयता और शर्तें",
                ["modal.back_settings"] = "सेटिंग्स पर लौटें",
                ["vic.victory"] = "शानदार जीत!",
                ["vic.match_complete"] = "मैच पूरा हुआ",
                ["vic.practice_win"] = "अभ्यास जीत!",
                ["vic.practice_complete"] = "अभ्यास पूरा",
                ["vic.play_again"] = "फिर खेलें",
                ["vic.double_reward"] = "2X इनाम",
                ["vic.back_lobby"] = "लॉबी में जाएं",
                ["game.tap_dice"] = "{0}: पासा चलाएं!",
                ["game.rolling"] = "{0} पासा चल रहा है...",
                ["game.rolled_tap_token"] = "{0} आया — गोटी चुनें!",
                ["game.rolled_other"] = "{0} का {1} आया",
                ["game.snake_tap"] = "{0}: पासा चलाएं! ({1})",
                ["game.start"] = "शुरू",
                ["game.finish"] = "जीत",
                ["online.title"] = "ऑनलाइन लूडो",
                ["online.quick_match"] = "क्विक मैच",
                ["update.title"] = "अपडेट ज़रूरी है",
                ["update.new_ver"] = "नया वर्ज़न उपलब्ध है",
                ["update.now"] = "अभी अपडेट करें",
                ["update.exit"] = "बंद करें"
            };

            // 3. GUJARATI (India)
            t["gu"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "ઇનામ",
                ["nav.inventory"] = "સંગ્રહ",
                ["nav.home"] = "હોમ",
                ["nav.shop"] = "દુકાન",
                ["nav.events"] = "ઇવેન્ટ્સ",
                ["lobby.daily_spin"] = "ડેલી સ્પિન",
                ["lobby.fb_group"] = "FB ગ્રુપ",
                ["lobby.get_coin"] = "સિક્કા લો",
                ["lobby.no_ads_offer"] = "નો એડ્સ",
                ["lobby.mode_ai"] = "કમ્પ્યુટર સામે",
                ["lobby.mode_local"] = "પાસ અને પ્લે",
                ["lobby.mode_snake"] = "સાપ સીડી",
                ["lobby.mode_online"] = "ઓનલાઇન",
                ["settings.title"] = "સેટિંગ્સ",
                ["settings.paused_title"] = "પોઝ અને સેટિંગ્સ",
                ["settings.sound"] = "સાઉન્ડ",
                ["settings.on"] = "ચાલુ",
                ["settings.off"] = "બંધ",
                ["settings.music_vol"] = "સંગીત અવાજ",
                ["settings.sfx_vol"] = "સાઉન્ડ ઇફેક્ટ",
                ["settings.music_style"] = "સંગીત થીમ",
                ["settings.language"] = "ભાષા",
                ["settings.change"] = "બદલો",
                ["settings.arena_theme"] = "લુડો બોર્ડ થીમ",
                ["settings.theme_blue"] = "રોયલ બ્લુ",
                ["settings.theme_red"] = "લાલ શાહી",
                ["settings.theme_green"] = "લીલો રંગ",
                ["settings.daily_rewards"] = "દૈનિક ઇનામ",
                ["settings.christmas_sale"] = "ક્રિસમસ સેલ",
                ["settings.privacy_terms"] = "ગોપનીયતા અને શરતો",
                ["settings.done"] = "પૂર્ણ",
                ["settings.resume"] = "રમત ચાલુ રાખો",
                ["settings.restart"] = "ફરીથી શરૂ કરો",
                ["settings.leave"] = "લોબીમાં જાઓ",
                ["settings.leave_online"] = "ઓનલાઇન મેચ છોડો",
                ["music.royal_fiesta"] = "રોયલ ફિએસ્ટા",
                ["music.festive_rhythm"] = "ઉત્સવ સંગીત",
                ["music.velvet_lounge"] = "શાંત સંગીત",
                ["lang.select_title"] = "ભાષા પસંદ કરો",
                ["lang.region_all"] = "બધા",
                ["lang.region_india"] = "ભારત",
                ["lang.region_asia"] = "એશિયા",
                ["lang.region_europe"] = "યુરોપ",
                ["lang.region_americas"] = "અમેરિકા",
                ["lang.region_mena"] = "મધ્ય પૂર્વ",
                ["lang.back"] = "સેટિંગ્સમાં પાછા",
                ["lang.applied_toast"] = "ભાષા: {0}",
                ["setup.classic"] = "ક્લાસિક મેચ",
                ["setup.local"] = "લોકલ મલ્ટીપ્લેયર",
                ["setup.snake"] = "સાપ અને સીડી",
                ["setup.practice"] = "પ્રેક્ટિસ મેચ",
                ["setup.local_practice"] = "લોકલ પ્રેક્ટિસ",
                ["setup.snake_practice"] = "સાપ સીડી પ્રેક્ટિસ",
                ["setup.select_player"] = "ખેલાડી પસંદ કરો",
                ["setup.select_token"] = "કૂકરી / રંગ પસંદ કરો",
                ["setup.entry_fee"] = "એન્ટ્રી ફી",
                ["setup.start_match"] = "મેચ શરૂ કરો",
                ["setup.practice_label"] = "પ્રેક્ટિસ",
                ["setup.practice_note"] = "પ્રેક્ટિસ: સિક્કા નહીં કપાય",
                ["setup.winner_pot"] = "જીતનું ઇનામ: {0} સિક્કા",
                ["setup.low_coins"] = "સિક્કા ઓછા છે! પ્રેક્ટિસ રમો",
                ["shop.remove_ads"] = "જાહેરાત હટાવો",
                ["shop.remove_ads_sub"] = "અડચણ વગર રમો",
                ["shop.free_coins"] = "મફત સિક્કા",
                ["shop.free_coins_sub"] = "વીડિયો જુઓ અને સિક્કા મેળવો",
                ["shop.coin_packs"] = "સિક્કાના પેક",
                ["shop.special_offers"] = "ખાસ ઓફર",
                ["shop.claim"] = "મેળવો",
                ["shop.get"] = "લો",
                ["shop.watch_fmt"] = "જુઓ ({0}/{1})",
                ["shop.free_play_title"] = "ફ્રી પ્લે એડિશન",
                ["shop.play_match"] = "મેચ રમો",
                ["inv.equipped"] = "પસંદ કરેલ",
                ["inv.equip"] = "પસંદ કરો",
                ["inv.equip_now"] = "હમણાં લગાવો",
                ["inv.coming_soon"] = "ટૂંક સમયમાં",
                ["inv.ads_fmt"] = "{0}/{1} વીડિયો",
                ["modal.daily_rewards"] = "દૈનિક ઇનામ",
                ["modal.daily_spin"] = "ડેલી સ્પિન",
                ["modal.spin_now"] = "હમણાં ફેરવો!",
                ["modal.reward_rush"] = "ઇનામ રેસ",
                ["modal.watch"] = "જુઓ",
                ["modal.profile"] = "ખેલાડી પ્રોફાઇલ",
                ["modal.save_profile"] = "સેવ કરો",
                ["modal.congrats"] = "અભિનંદન!",
                ["modal.collect"] = "મેળવો",
                ["modal.privacy_title"] = "ગોપનીયતા અને શરતો",
                ["modal.back_settings"] = "સેટિંગ્સમાં પાછા",
                ["vic.victory"] = "ભવ્ય જીત!",
                ["vic.match_complete"] = "મેચ પૂર્ણ",
                ["vic.practice_win"] = "પ્રેક્ટિસ જીત!",
                ["vic.practice_complete"] = "પ્રેક્ટિસ પૂર્ણ",
                ["vic.play_again"] = "ફરી રમો",
                ["vic.double_reward"] = "2X ઇનામ",
                ["vic.back_lobby"] = "લોબીમાં જાઓ",
                ["game.tap_dice"] = "{0}: પાસો ફેંકો!",
                ["game.rolling"] = "{0} પાસો ફેંકે છે...",
                ["game.rolled_tap_token"] = "{0} આવ્યા — કૂકરી પસંદ કરો!",
                ["game.rolled_other"] = "{0} ના {1} આવ્યા",
                ["game.snake_tap"] = "{0}: પાસો ફેંકો! ({1})",
                ["game.start"] = "શરૂ",
                ["game.finish"] = "જીત",
                ["online.title"] = "ઓનલાઇન લુડો",
                ["online.quick_match"] = "ક્વિક મેચ",
                ["update.title"] = "અપડેટ જરૂરી છે",
                ["update.new_ver"] = "નવું વર્ઝન ઉપલબ્ધ છે",
                ["update.now"] = "હમણાં અપડેટ કરો",
                ["update.exit"] = "બહાર નીકળો"
            };

            // 4. MARATHI (India)
            t["mr"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "बक्षिसे",
                ["nav.inventory"] = "संग्रह",
                ["nav.home"] = "मुख्यपृष्ठ",
                ["nav.shop"] = "दुकान",
                ["nav.events"] = "इव्हेंट्स",
                ["lobby.daily_spin"] = "डेली स्पिन",
                ["lobby.fb_group"] = "FB ग्रुप",
                ["lobby.get_coin"] = "नाणी घ्या",
                ["lobby.no_ads_offer"] = "नो अ‍ॅड्स",
                ["lobby.mode_ai"] = "संगणक विरुद्ध",
                ["lobby.mode_local"] = "पास अँड प्ले",
                ["lobby.mode_snake"] = "साप शिडी",
                ["lobby.mode_online"] = "ऑनलाइन",
                ["settings.title"] = "सेटिंग्ज",
                ["settings.paused_title"] = "थांबले आणि सेटिंग्ज",
                ["settings.sound"] = "आवाज",
                ["settings.on"] = "चालू",
                ["settings.off"] = "बंद",
                ["settings.music_vol"] = "संगीत आवाज",
                ["settings.sfx_vol"] = "ध्वनी प्रभाव",
                ["settings.music_style"] = "संगीत थीम",
                ["settings.language"] = "भाषा",
                ["settings.change"] = "बदला",
                ["settings.arena_theme"] = "लुडो बोर्ड थीम",
                ["settings.daily_rewards"] = "दैनिक बक्षिसे",
                ["settings.christmas_sale"] = "ख्रिसमस सेल",
                ["settings.privacy_terms"] = "गोपनीयता आणि अटी",
                ["settings.done"] = "पूर्ण",
                ["settings.resume"] = "खेळ सुरू ठेवा",
                ["settings.restart"] = "पुन्हा सुरू करा",
                ["settings.leave"] = "लॉबीमध्ये जा",
                ["lang.select_title"] = "भाषा निवडा",
                ["lang.back"] = "सेटिंग्जवर परत",
                ["lang.applied_toast"] = "भाषा: {0}",
                ["setup.start_match"] = "सामना सुरू करा",
                ["setup.select_player"] = "खेळाडू निवडा",
                ["setup.select_token"] = "सोंगटी / रंग निवडा",
                ["setup.entry_fee"] = "प्रवेश शुल्क",
                ["shop.claim"] = "घ्या",
                ["shop.get"] = "मिळवा",
                ["inv.equipped"] = "निवडलेले",
                ["inv.equip"] = "निवडा",
                ["modal.daily_rewards"] = "दैनिक बक्षिसे",
                ["modal.daily_spin"] = "डेली स्पिन",
                ["modal.spin_now"] = "आता फिरवा!",
                ["modal.profile"] = "प्रोफाइल",
                ["modal.save_profile"] = "जतन करा",
                ["modal.congrats"] = "अभिनंदन!",
                ["modal.collect"] = "घ्या",
                ["vic.victory"] = "विजय!",
                ["vic.play_again"] = "पुन्हा खेळा",
                ["vic.back_lobby"] = "लॉबीमध्ये जा",
                ["game.tap_dice"] = "{0}: फासा टाका!",
                ["game.rolling"] = "{0} खेळत आहे...",
                ["update.now"] = "आता अपडेट करा",
                ["update.exit"] = "बाहेर पडा"
            };

            // 5. BENGALI (India / Bangladesh)
            t["bn"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "পুরস্কার",
                ["nav.inventory"] = "সংগ্রহ",
                ["nav.home"] = "হোম",
                ["nav.shop"] = "দোকান",
                ["nav.events"] = "ইভেন্ট",
                ["lobby.daily_spin"] = "ডেইলি স্পিন",
                ["lobby.fb_group"] = "FB গ্রুপ",
                ["lobby.get_coin"] = "কয়েন নিন",
                ["lobby.no_ads_offer"] = "নো অ্যাডস",
                ["lobby.mode_ai"] = "কম্পিউটার",
                ["lobby.mode_local"] = "পাস ও প্লে",
                ["lobby.mode_snake"] = "সাপ লুডো",
                ["lobby.mode_online"] = "অনলাইন",
                ["settings.title"] = "সেটিংস",
                ["settings.paused_title"] = "বিরতি ও সেটিংস",
                ["settings.sound"] = "সাউন্ড",
                ["settings.on"] = "চালু",
                ["settings.off"] = "বন্ধ",
                ["settings.music_vol"] = "মিউজিক",
                ["settings.sfx_vol"] = "সাউন্ড এফেক্ট",
                ["settings.music_style"] = "মিউজিক থিম",
                ["settings.language"] = "ভাষা",
                ["settings.change"] = "পরিবর্তন",
                ["settings.arena_theme"] = "বোর্ড থিম",
                ["settings.daily_rewards"] = "দৈনিক পুরস্কার",
                ["settings.christmas_sale"] = "ক্রিসমাস সেল",
                ["settings.privacy_terms"] = "গোপনীয়তা ও শর্ত",
                ["settings.done"] = "সম্পন্ন",
                ["settings.resume"] = "খেলা চালু করুন",
                ["settings.restart"] = "পুনরায় শুরু",
                ["settings.leave"] = "লবিতে ফিরুন",
                ["lang.select_title"] = "ভাষা নির্বাচন করুন",
                ["lang.back"] = "সেটিংসে ফিরুন",
                ["lang.applied_toast"] = "ভাষা: {0}",
                ["setup.start_match"] = "ম্যাচ শুরু করুন",
                ["setup.select_player"] = "খেলোয়াড় বাছুন",
                ["setup.entry_fee"] = "এন্ট্রি ফি",
                ["shop.claim"] = "নিন",
                ["shop.get"] = "নিন",
                ["inv.equipped"] = "নির্বাচিত",
                ["inv.equip"] = "নির্বাচন",
                ["modal.daily_rewards"] = "দৈনিক পুরস্কার",
                ["modal.daily_spin"] = "ডেইলি স্পিন",
                ["modal.spin_now"] = "ঘোরান!",
                ["modal.profile"] = "প্রোফাইল",
                ["modal.save_profile"] = "সংরক্ষণ করুন",
                ["modal.congrats"] = "অভিনন্দন!",
                ["modal.collect"] = "সংগ্রহ করুন",
                ["vic.victory"] = "বিজয়!",
                ["vic.play_again"] = "আবার খেলুন",
                ["vic.back_lobby"] = "লবিতে ফিরুন",
                ["game.tap_dice"] = "{0}: ছক্কা চালুন!",
                ["update.now"] = "আপডেট করুন",
                ["update.exit"] = "বন্ধ করুন"
            };

            // 6. TAMIL (India)
            t["ta"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "பரிசு",
                ["nav.inventory"] = "தொகுப்பு",
                ["nav.home"] = "முகப்பு",
                ["nav.shop"] = "கடை",
                ["nav.events"] = "நிகழ்வு",
                ["lobby.daily_spin"] = "தினசரி சுழல்",
                ["lobby.fb_group"] = "FB குழு",
                ["lobby.get_coin"] = "நாணயம்",
                ["lobby.no_ads_offer"] = "விளம்பரம் இன்றி",
                ["lobby.mode_ai"] = "கணினி",
                ["lobby.mode_local"] = "பாஸ் & பிளே",
                ["lobby.mode_snake"] = "பாம்பு ஏணி",
                ["lobby.mode_online"] = "ஆன்லைன்",
                ["settings.title"] = "அமைப்புகள்",
                ["settings.paused_title"] = "இடைநிறுத்தம்",
                ["settings.sound"] = "ஒலி",
                ["settings.on"] = "இயக்கு",
                ["settings.off"] = "நிறுத்து",
                ["settings.music_vol"] = "இசை அளவு",
                ["settings.sfx_vol"] = "ஒலி அளவு",
                ["settings.music_style"] = "இசை வகை",
                ["settings.language"] = "மொழி",
                ["settings.change"] = "மாற்று",
                ["settings.arena_theme"] = "பலகை தீம்",
                ["settings.daily_rewards"] = "தினசரி பரிசு",
                ["settings.privacy_terms"] = "தனியுரிமை",
                ["settings.done"] = "முடிந்தது",
                ["settings.resume"] = "தொடரவும்",
                ["settings.restart"] = "மீண்டும் தொடங்கு",
                ["settings.leave"] = "முகப்புக்கு செல்",
                ["lang.select_title"] = "மொழி தேர்வு",
                ["lang.back"] = "அமைப்புகளுக்கு செல்",
                ["lang.applied_toast"] = "மொழி: {0}",
                ["setup.start_match"] = "தொடங்கு",
                ["shop.claim"] = "பெறுக",
                ["shop.get"] = "பெறுக",
                ["inv.equipped"] = "தேர்ந்தெடுத்தது",
                ["inv.equip"] = "தேர்வு",
                ["modal.congrats"] = "வாழ்த்துகள்!",
                ["modal.collect"] = "பெறுக",
                ["vic.victory"] = "வெற்றி!",
                ["vic.play_again"] = "மீண்டும் விளையாடு",
                ["vic.back_lobby"] = "முகப்புக்கு செல்",
                ["update.now"] = "புதுப்பிக்கவும்",
                ["update.exit"] = "வெளியேறு"
            };

            // 7. TELUGU (India)
            t["te"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "బహుమతి",
                ["nav.inventory"] = "సేకరణ",
                ["nav.home"] = "హోమ్",
                ["nav.shop"] = "షాప్",
                ["nav.events"] = "ఈవెంట్స్",
                ["lobby.daily_spin"] = "డైలీ స్పిన్",
                ["lobby.fb_group"] = "FB గ్రూప్",
                ["lobby.get_coin"] = "నాణేలు",
                ["lobby.no_ads_offer"] = "నో యాడ్స్",
                ["lobby.mode_ai"] = "కంప్యూటర్",
                ["lobby.mode_local"] = "పాస్ & ప్లే",
                ["lobby.mode_snake"] = "పాము నిచ్చెన",
                ["lobby.mode_online"] = "ఆన్‌లైన్",
                ["settings.title"] = "సెట్టింగ్స్",
                ["settings.paused_title"] = "పాజ్ & సెట్టింగ్స్",
                ["settings.sound"] = "సౌండ్",
                ["settings.on"] = "ఆన్",
                ["settings.off"] = "ఆఫ్",
                ["settings.music_vol"] = "సంగీతం",
                ["settings.sfx_vol"] = "సౌండ్ ఎఫెక్ట్",
                ["settings.music_style"] = "సంగీత థీమ్",
                ["settings.language"] = "భాష",
                ["settings.change"] = "మార్చండి",
                ["settings.arena_theme"] = "లూడో థీమ్",
                ["settings.daily_rewards"] = "రోజువారీ బహుమతి",
                ["settings.privacy_terms"] = "గోప్యత",
                ["settings.done"] = "పూర్తయింది",
                ["settings.resume"] = "కొనసాగించు",
                ["settings.restart"] = "మళ్ళీ ప్రారంభించు",
                ["settings.leave"] = "లాబీకి వెళ్ళు",
                ["lang.select_title"] = "భాష ఎంచుకోండి",
                ["lang.back"] = "సెట్టింగ్స్‌కు వెళ్ళు",
                ["lang.applied_toast"] = "భాష: {0}",
                ["setup.start_match"] = "ప్రారంభించు",
                ["shop.claim"] = "పొందండి",
                ["shop.get"] = "పొందండి",
                ["inv.equipped"] = "ఎంచుకున్నారు",
                ["inv.equip"] = "ఎంచుకోండి",
                ["modal.congrats"] = "అభినందనలు!",
                ["modal.collect"] = "పొందండి",
                ["vic.victory"] = "విజయం!",
                ["vic.play_again"] = "మళ్ళీ ఆడు",
                ["vic.back_lobby"] = "లాబీకి వెళ్ళు",
                ["update.now"] = "అప్‌డేట్ చేయండి",
                ["update.exit"] = "నిష్క్రమించు"
            };

            // 8. ARABIC (UAE / Saudi Arabia / Egypt)
            t["ar"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "المكافآت",
                ["nav.inventory"] = "المقتنيات",
                ["nav.home"] = "الرئيسية",
                ["nav.shop"] = "المتجر",
                ["nav.events"] = "الفعاليات",
                ["lobby.daily_spin"] = "العجلة",
                ["lobby.fb_group"] = "فيسبوك",
                ["lobby.get_coin"] = "عملات",
                ["lobby.no_ads_offer"] = "بلا إعلانات",
                ["lobby.mode_ai"] = "ضد الكمبيوتر",
                ["lobby.mode_local"] = "لعب محلي",
                ["lobby.mode_snake"] = "الحية والسلم",
                ["lobby.mode_online"] = "أونلاين",
                ["settings.title"] = "الإعدادات",
                ["settings.paused_title"] = "إيقاف والإعدادات",
                ["settings.sound"] = "المؤثرات الصوتية",
                ["settings.on"] = "تشغيل",
                ["settings.off"] = "إيقاف",
                ["settings.music_vol"] = "صوت الموسيقى",
                ["settings.sfx_vol"] = "صوت المؤثرات",
                ["settings.music_style"] = "نمط الموسيقى",
                ["settings.language"] = "اللغة",
                ["settings.change"] = "تغيير",
                ["settings.arena_theme"] = "لون اللوحة",
                ["settings.theme_blue"] = "أزرق ملكي",
                ["settings.theme_red"] = "أحمر قرمزي",
                ["settings.theme_green"] = "أخضر زمردي",
                ["settings.daily_rewards"] = "مكافآت يومية",
                ["settings.christmas_sale"] = "عرض الكريسماس",
                ["settings.privacy_terms"] = "الخصوصية والشروط",
                ["settings.done"] = "تم",
                ["settings.resume"] = "متابعة اللعب",
                ["settings.restart"] = "إعادة المباراة",
                ["settings.leave"] = "العودة للرئيسية",
                ["settings.leave_online"] = "مغادرة المباراة",
                ["music.royal_fiesta"] = "فيستا ملكية",
                ["music.festive_rhythm"] = "إيقاع احتفالي",
                ["music.velvet_lounge"] = "موسيقى هادئة",
                ["lang.select_title"] = "اختر اللغة",
                ["lang.region_all"] = "الكل",
                ["lang.region_india"] = "الهند",
                ["lang.region_asia"] = "آسيا",
                ["lang.region_europe"] = "أوروبا",
                ["lang.region_americas"] = "أمريكا",
                ["lang.region_mena"] = "الشرق الأوسط",
                ["lang.back"] = "العودة للإعدادات",
                ["lang.applied_toast"] = "اللغة: {0}",
                ["setup.classic"] = "مباراة كلاسيكية",
                ["setup.local"] = "لعب محلي",
                ["setup.snake"] = "الحية والسلم",
                ["setup.practice"] = "تدريب مجاني",
                ["setup.select_player"] = "اختر اللاعبين",
                ["setup.select_token"] = "اختر اللون",
                ["setup.entry_fee"] = "رسوم الدخول",
                ["setup.start_match"] = "ابدأ اللعب",
                ["shop.remove_ads"] = "إزالة الإعلانات",
                ["shop.free_coins"] = "عملات مجانية",
                ["shop.coin_packs"] = "حزم العملات",
                ["shop.special_offers"] = "عروض خاصة",
                ["shop.claim"] = "احصل",
                ["shop.get"] = "احصل",
                ["shop.watch_fmt"] = "شاهد ({0}/{1})",
                ["inv.equipped"] = "مفعل",
                ["inv.equip"] = "تفعيل",
                ["inv.equip_now"] = "تفعيل الآن",
                ["modal.daily_rewards"] = "مكافآت يومية",
                ["modal.daily_spin"] = "عجلة الحظ",
                ["modal.spin_now"] = "أدر الآن!",
                ["modal.reward_rush"] = "سباق المكافآت",
                ["modal.profile"] = "ملف اللاعب",
                ["modal.save_profile"] = "حفظ الملف",
                ["modal.congrats"] = "تهانينا!",
                ["modal.collect"] = "استلام",
                ["vic.victory"] = "فوز رائع!",
                ["vic.match_complete"] = "انتهت المباراة",
                ["vic.play_again"] = "العب مجددا",
                ["vic.double_reward"] = "مضاعفة الجائزة",
                ["vic.back_lobby"] = "العودة للرئيسية",
                ["game.tap_dice"] = "{0}: ارم النرد!",
                ["game.rolling"] = "{0} يرمي النرد...",
                ["online.title"] = "لودو أونلاين",
                ["update.title"] = "تحديث مطلوب",
                ["update.now"] = "تحديث الآن",
                ["update.exit"] = "خروج"
            };

            // 9. URDU (Pakistan)
            t["ur"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "انعامات",
                ["nav.inventory"] = "ذخیرہ",
                ["nav.home"] = "ہوم",
                ["nav.shop"] = "دکان",
                ["nav.events"] = "ایونٹس",
                ["lobby.daily_spin"] = "روزانہ اسپن",
                ["lobby.fb_group"] = "فیس بک",
                ["lobby.get_coin"] = "سکے لیں",
                ["lobby.no_ads_offer"] = "بغیر اشتہار",
                ["lobby.mode_ai"] = "کمپیوٹر سے",
                ["lobby.mode_local"] = "مقامی کھیل",
                ["lobby.mode_snake"] = "سانپ سیڑھی",
                ["lobby.mode_online"] = "آن لائن",
                ["settings.title"] = "سیٹنگز",
                ["settings.paused_title"] = "توقف اور سیٹنگز",
                ["settings.sound"] = "آواز",
                ["settings.on"] = "آن",
                ["settings.off"] = "آف",
                ["settings.music_vol"] = "میوزک آواز",
                ["settings.sfx_vol"] = "ساؤنڈ ایفیکٹ",
                ["settings.music_style"] = "میوزک تھیم",
                ["settings.language"] = "زبان",
                ["settings.change"] = "تبدیل کریں",
                ["settings.arena_theme"] = "لوڈو تھیم",
                ["settings.daily_rewards"] = "روزانہ انعام",
                ["settings.privacy_terms"] = "رازداری اور شرائط",
                ["settings.done"] = "مکمل",
                ["settings.resume"] = "کھیل جاری رکھیں",
                ["settings.restart"] = "دوبارہ شروع",
                ["settings.leave"] = "ہوم پر جائیں",
                ["lang.select_title"] = "زبان منتخب کریں",
                ["lang.back"] = "سیٹنگز پر واپس",
                ["lang.applied_toast"] = "زبان: {0}",
                ["setup.start_match"] = "میچ شروع کریں",
                ["shop.claim"] = "حاصل کریں",
                ["shop.get"] = "حاصل کریں",
                ["inv.equipped"] = "منتخب",
                ["inv.equip"] = "لگائیں",
                ["modal.congrats"] = "مبارک ہو!",
                ["modal.collect"] = "وصول کریں",
                ["vic.victory"] = "جیت!",
                ["vic.play_again"] = "دوبارہ کھیلیں",
                ["vic.back_lobby"] = "ہوم پر جائیں",
                ["update.now"] = "ابھی اپڈیٹ کریں",
                ["update.exit"] = "بند کریں"
            };

            // 10. SPANISH (Spain / Mexico)
            t["es"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "PREMIOS",
                ["nav.inventory"] = "INVENTARIO",
                ["nav.home"] = "INICIO",
                ["nav.shop"] = "TIENDA",
                ["nav.events"] = "EVENTOS",
                ["lobby.daily_spin"] = "RULETA",
                ["lobby.fb_group"] = "GRUPO FB",
                ["lobby.get_coin"] = "MONEDAS",
                ["lobby.no_ads_offer"] = "SIN ANUNCIOS",
                ["lobby.mode_ai"] = "vs Ordenador",
                ["lobby.mode_local"] = "Multijugador Local",
                ["lobby.mode_snake"] = "Serpientes",
                ["lobby.mode_online"] = "En Línea",
                ["settings.title"] = "AJUSTES",
                ["settings.paused_title"] = "PAUSA Y AJUSTES",
                ["settings.sound"] = "Efectos de Sonido",
                ["settings.on"] = "SÍ",
                ["settings.off"] = "NO",
                ["settings.music_vol"] = "Volumen Música",
                ["settings.sfx_vol"] = "Volumen SFX",
                ["settings.music_style"] = "Estilo Musical",
                ["settings.language"] = "Idioma",
                ["settings.change"] = "CAMBIAR",
                ["settings.arena_theme"] = "TEMA DEL TABLERO",
                ["settings.theme_blue"] = "Azul Real",
                ["settings.theme_red"] = "Carmesí",
                ["settings.theme_green"] = "Esmeralda",
                ["settings.daily_rewards"] = "Premios Diarios",
                ["settings.christmas_sale"] = "Oferta Navidad",
                ["settings.privacy_terms"] = "PRIVACIDAD Y TÉRMINOS",
                ["settings.done"] = "LISTO",
                ["settings.resume"] = "REANUDAR PARTIDA",
                ["settings.restart"] = "REINICIAR PARTIDA",
                ["settings.leave"] = "SALIR AL INICIO",
                ["settings.leave_online"] = "SALIR DE PARTIDA",
                ["music.royal_fiesta"] = "Fiesta Real",
                ["music.festive_rhythm"] = "Ritmo Festivo",
                ["music.velvet_lounge"] = "Lounge Suave",
                ["lang.select_title"] = "ELEGIR IDIOMA",
                ["lang.region_all"] = "TODOS",
                ["lang.region_india"] = "INDIA",
                ["lang.region_asia"] = "ASIA",
                ["lang.region_europe"] = "EUROPA",
                ["lang.region_americas"] = "AMÉRICA",
                ["lang.region_mena"] = "ORIENTE",
                ["lang.back"] = "VOLVER A AJUSTES",
                ["lang.applied_toast"] = "Idioma: {0}",
                ["setup.classic"] = "PARTIDA CLÁSICA",
                ["setup.local"] = "MULTIJUGADOR LOCAL",
                ["setup.snake"] = "SERPIENTES Y ESCALERAS",
                ["setup.practice"] = "PARTIDA PRÁCTICA",
                ["setup.local_practice"] = "PRÁCTICA LOCAL",
                ["setup.snake_practice"] = "PRÁCTICA SERPIENTES",
                ["setup.select_player"] = "ELEGIR JUGADORES",
                ["setup.select_token"] = "ELEGIR FICHA / COLOR",
                ["setup.entry_fee"] = "Entrada",
                ["setup.start_match"] = "INICIAR PARTIDA",
                ["setup.practice_label"] = "PRÁCTICA",
                ["setup.practice_note"] = "Práctica: sin ganar ni perder monedas",
                ["setup.winner_pot"] = "Premio Ganador: {0} Monedas",
                ["setup.low_coins"] = "¡Faltan monedas! Prueba Práctica",
                ["shop.remove_ads"] = "QUITAR ANUNCIOS",
                ["shop.remove_ads_sub"] = "Juega sin anuncios forzados",
                ["shop.free_coins"] = "MONEDAS GRATIS",
                ["shop.free_coins_sub"] = "Mira recompensas para ganar monedas",
                ["shop.coin_packs"] = "PAQUETES DE MONEDAS",
                ["shop.special_offers"] = "OFERTAS ESPECIALES",
                ["shop.claim"] = "COBRAR",
                ["shop.get"] = "OBTENER",
                ["shop.watch_fmt"] = "Ver ({0}/{1})",
                ["shop.free_play_title"] = "EDICIÓN GRATUITA",
                ["shop.play_match"] = "JUGAR PARTIDA",
                ["inv.equipped"] = "EQUIPADO",
                ["inv.equip"] = "EQUIPAR",
                ["inv.equip_now"] = "EQUIPAR AHORA",
                ["inv.coming_soon"] = "PRÓXIMAMENTE",
                ["inv.ads_fmt"] = "{0}/{1} VIDEOS",
                ["modal.daily_rewards"] = "PREMIOS DIARIOS",
                ["modal.daily_spin"] = "RULETA DIARIA",
                ["modal.spin_now"] = "¡GIRAR AHORA!",
                ["modal.reward_rush"] = "RÁFAGA DE PREMIOS",
                ["modal.watch"] = "VER",
                ["modal.profile"] = "PERFIL DE JUGADOR",
                ["modal.save_profile"] = "GUARDAR PERFIL",
                ["modal.congrats"] = "¡FELICIDADES!",
                ["modal.collect"] = "RECOGER",
                ["modal.privacy_title"] = "PRIVACIDAD Y TÉRMINOS",
                ["modal.back_settings"] = "VOLVER A AJUSTES",
                ["vic.victory"] = "¡VICTORIA!",
                ["vic.match_complete"] = "PARTIDA TERMINADA",
                ["vic.practice_win"] = "¡VICTORIA PRÁCTICA!",
                ["vic.practice_complete"] = "PRÁCTICA COMPLETADA",
                ["vic.play_again"] = "JUGAR DE NUEVO",
                ["vic.double_reward"] = "PREMIO 2X",
                ["vic.back_lobby"] = "VOLVER AL INICIO",
                ["game.tap_dice"] = "{0}: ¡Toca el dado!",
                ["game.rolling"] = "{0} lanzando...",
                ["game.rolled_tap_token"] = "Salió {0} — ¡Toca una ficha!",
                ["game.rolled_other"] = "{0} sacó {1}",
                ["game.snake_tap"] = "{0}: ¡Toca el dado! (Casilla {1})",
                ["game.start"] = "INICIO",
                ["game.finish"] = "META",
                ["online.title"] = "LUDO EN LÍNEA",
                ["online.quick_match"] = "PARTIDA RÁPIDA",
                ["update.title"] = "ACTUALIZACIÓN",
                ["update.new_ver"] = "NUEVA VERSIÓN DISPONIBLE",
                ["update.now"] = "ACTUALIZAR",
                ["update.exit"] = "SALIR"
            };

            // 11. PORTUGUESE (Brazil)
            t["pt"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "PRÊMIOS",
                ["nav.inventory"] = "INVENTÁRIO",
                ["nav.home"] = "INÍCIO",
                ["nav.shop"] = "LOJA",
                ["nav.events"] = "EVENTOS",
                ["lobby.daily_spin"] = "ROLETA",
                ["lobby.fb_group"] = "GRUPO FB",
                ["lobby.get_coin"] = "MOEDAS",
                ["lobby.no_ads_offer"] = "SEM ANÚNCIOS",
                ["lobby.mode_ai"] = "vs Computador",
                ["lobby.mode_local"] = "Multiplayer Local",
                ["lobby.mode_snake"] = "Cobras e Escadas",
                ["lobby.mode_online"] = "Online",
                ["settings.title"] = "CONFIGURAÇÕES",
                ["settings.paused_title"] = "PAUSA E AJUSTES",
                ["settings.sound"] = "Efeitos Sonoros",
                ["settings.on"] = "LIG",
                ["settings.off"] = "DESL",
                ["settings.music_vol"] = "Volume Música",
                ["settings.sfx_vol"] = "Volume Efeitos",
                ["settings.music_style"] = "Estilo Musical",
                ["settings.language"] = "Idioma",
                ["settings.change"] = "MUDAR",
                ["settings.arena_theme"] = "TEMA DO TABULEIRO",
                ["settings.theme_blue"] = "Azul Real",
                ["settings.theme_red"] = "Carmesim",
                ["settings.theme_green"] = "Esmeralda",
                ["settings.daily_rewards"] = "Prêmios Diários",
                ["settings.christmas_sale"] = "Oferta Natal",
                ["settings.privacy_terms"] = "PRIVACIDADE E TERMOS",
                ["settings.done"] = "PRONTO",
                ["settings.resume"] = "CONTINUAR JOGO",
                ["settings.restart"] = "REINICIAR JOGO",
                ["settings.leave"] = "SAIR PARA O INÍCIO",
                ["settings.leave_online"] = "SAIR DA PARTIDA",
                ["music.royal_fiesta"] = "Festa Real",
                ["music.festive_rhythm"] = "Ritmo Festivo",
                ["music.velvet_lounge"] = "Lounge Suave",
                ["lang.select_title"] = "SELECIONAR IDIOMA",
                ["lang.region_all"] = "TODOS",
                ["lang.region_india"] = "ÍNDIA",
                ["lang.region_asia"] = "ÁSIA",
                ["lang.region_europe"] = "EUROPA",
                ["lang.region_americas"] = "AMÉRICAS",
                ["lang.region_mena"] = "ORIENTE",
                ["lang.back"] = "VOLTAR AOS AJUSTES",
                ["lang.applied_toast"] = "Idioma: {0}",
                ["setup.classic"] = "PARTIDA CLÁSSICA",
                ["setup.local"] = "MULTIPLAYER LOCAL",
                ["setup.snake"] = "COBRAS E ESCADAS",
                ["setup.practice"] = "TREINO LIVRE",
                ["setup.select_player"] = "ESCOLHER JOGADORES",
                ["setup.select_token"] = "ESCOLHER PEÇA / COR",
                ["setup.entry_fee"] = "Taxa de Entrada",
                ["setup.start_match"] = "INICIAR PARTIDA",
                ["setup.practice_label"] = "TREINO",
                ["shop.remove_ads"] = "REMOVER ANÚNCIOS",
                ["shop.free_coins"] = "MOEDAS GRÁTIS",
                ["shop.coin_packs"] = "PACOTES DE MOEDAS",
                ["shop.special_offers"] = "OFERTAS ESPECIAIS",
                ["shop.claim"] = "RESGATAR",
                ["shop.get"] = "OBTER",
                ["shop.watch_fmt"] = "Ver ({0}/{1})",
                ["inv.equipped"] = "EQUIPADO",
                ["inv.equip"] = "EQUIPAR",
                ["inv.equip_now"] = "EQUIPAR AGORA",
                ["modal.daily_rewards"] = "PRÊMIOS DIÁRIOS",
                ["modal.daily_spin"] = "ROLETA DIÁRIA",
                ["modal.spin_now"] = "GIRAR AGORA!",
                ["modal.profile"] = "PERFIL",
                ["modal.save_profile"] = "SALVAR PERFIL",
                ["modal.congrats"] = "PARABÉNS!",
                ["modal.collect"] = "COLETAR",
                ["vic.victory"] = "VITÓRIA!",
                ["vic.match_complete"] = "FIM DE JOGO",
                ["vic.play_again"] = "JOGAR NOVAMENTE",
                ["vic.double_reward"] = "PRÊMIO 2X",
                ["vic.back_lobby"] = "VOLTAR AO INÍCIO",
                ["game.tap_dice"] = "{0}: Toque no dado!",
                ["game.rolling"] = "{0} jogando...",
                ["game.rolled_tap_token"] = "Tirou {0} — Toque numa peça!",
                ["game.start"] = "INÍCIO",
                ["game.finish"] = "FIM",
                ["online.title"] = "LUDO ONLINE",
                ["update.title"] = "ATUALIZAÇÃO",
                ["update.now"] = "ATUALIZAR",
                ["update.exit"] = "SAIR"
            };

            // 12. FRENCH (France)
            t["fr"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "CADEAUX",
                ["nav.inventory"] = "INVENTAIRE",
                ["nav.home"] = "ACCUEIL",
                ["nav.shop"] = "BOUTIQUE",
                ["nav.events"] = "ÉVÉNEMENTS",
                ["lobby.daily_spin"] = "ROUE",
                ["lobby.fb_group"] = "GROUPE FB",
                ["lobby.get_coin"] = "PIÈCES",
                ["lobby.no_ads_offer"] = "SANS PUB",
                ["lobby.mode_ai"] = "vs Ordinateur",
                ["lobby.mode_local"] = "Multijoueur Local",
                ["lobby.mode_snake"] = "Serpents Échelles",
                ["lobby.mode_online"] = "En Ligne",
                ["settings.title"] = "PARAMÈTRES",
                ["settings.paused_title"] = "PAUSE & PARAMÈTRES",
                ["settings.sound"] = "Effets Sonores",
                ["settings.on"] = "OUI",
                ["settings.off"] = "NON",
                ["settings.music_vol"] = "Volume Musique",
                ["settings.sfx_vol"] = "Volume Effets",
                ["settings.music_style"] = "Style Musical",
                ["settings.language"] = "Langue",
                ["settings.change"] = "CHANGER",
                ["settings.arena_theme"] = "THÈME DU PLATEAU",
                ["settings.theme_blue"] = "Bleu Royal",
                ["settings.theme_red"] = "Cramoisi",
                ["settings.theme_green"] = "Émeraude",
                ["settings.daily_rewards"] = "Cadeaux du Jour",
                ["settings.christmas_sale"] = "Offre Noël",
                ["settings.privacy_terms"] = "CONFIDENTIALITÉ",
                ["settings.done"] = "TERMINÉ",
                ["settings.resume"] = "REPRENDRE",
                ["settings.restart"] = "RECOMMENCER",
                ["settings.leave"] = "QUITTER LA PARTIE",
                ["lang.select_title"] = "CHOISIR LA LANGUE",
                ["lang.region_all"] = "TOUS",
                ["lang.region_india"] = "INDE",
                ["lang.region_asia"] = "ASIE",
                ["lang.region_europe"] = "EUROPE",
                ["lang.region_americas"] = "AMÉRIQUES",
                ["lang.region_mena"] = "ORIENT",
                ["lang.back"] = "RETOUR",
                ["lang.applied_toast"] = "Langue : {0}",
                ["setup.classic"] = "PARTIE CLASSIQUE",
                ["setup.local"] = "MULTIJOUEUR LOCAL",
                ["setup.snake"] = "SERPENTS & ÉCHELLES",
                ["setup.practice"] = "ENTRAÎNEMENT",
                ["setup.select_player"] = "CHOISIR JOUEURS",
                ["setup.select_token"] = "PION / COULEUR",
                ["setup.entry_fee"] = "Mise d'entrée",
                ["setup.start_match"] = "LANCER LA PARTIE",
                ["shop.remove_ads"] = "SANS PUBLICITÉ",
                ["shop.free_coins"] = "PIÈCES GRATUITES",
                ["shop.coin_packs"] = "PACKS DE PIÈCES",
                ["shop.special_offers"] = "OFFRES SPÉCIALES",
                ["shop.claim"] = "PRENDRE",
                ["shop.get"] = "OBTENIR",
                ["shop.watch_fmt"] = "Voir ({0}/{1})",
                ["inv.equipped"] = "ÉQUIPÉ",
                ["inv.equip"] = "ÉQUIPER",
                ["inv.equip_now"] = "ÉQUIPER",
                ["modal.daily_rewards"] = "CADEAUX DU JOUR",
                ["modal.daily_spin"] = "ROUE DU JOUR",
                ["modal.spin_now"] = "TOURNER !",
                ["modal.profile"] = "PROFIL",
                ["modal.save_profile"] = "ENREGISTRER",
                ["modal.congrats"] = "FÉLICITATIONS !",
                ["modal.collect"] = "RÉCUPÉRER",
                ["vic.victory"] = "VICTOIRE !",
                ["vic.match_complete"] = "PARTIE TERMINÉE",
                ["vic.play_again"] = "REJOUER",
                ["vic.double_reward"] = "BONUS 2X",
                ["vic.back_lobby"] = "ACCUEIL",
                ["game.tap_dice"] = "{0} : Lancez le dé !",
                ["game.rolling"] = "{0} joue...",
                ["game.start"] = "DÉPART",
                ["game.finish"] = "ARRIVÉE",
                ["update.now"] = "METTRE À JOUR",
                ["update.exit"] = "QUITTER"
            };

            // 13. GERMAN (Germany)
            t["de"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "BELOHNUNG",
                ["nav.inventory"] = "INVENTAR",
                ["nav.home"] = "START",
                ["nav.shop"] = "SHOP",
                ["nav.events"] = "EVENTS",
                ["lobby.daily_spin"] = "GLÜCKSRAD",
                ["lobby.fb_group"] = "FB GRUPPE",
                ["lobby.get_coin"] = "MÜNZEN",
                ["lobby.no_ads_offer"] = "KEINE WERBUNG",
                ["lobby.mode_ai"] = "Vs Computer",
                ["lobby.mode_local"] = "Lokal Spielen",
                ["lobby.mode_snake"] = "Leiterspiel",
                ["lobby.mode_online"] = "Online",
                ["settings.title"] = "EINSTELLUNGEN",
                ["settings.paused_title"] = "PAUSE & OPTIONEN",
                ["settings.sound"] = "Soundeffekte",
                ["settings.on"] = "AN",
                ["settings.off"] = "AUS",
                ["settings.music_vol"] = "Musiklautstärke",
                ["settings.sfx_vol"] = "SFX-Lautstärke",
                ["settings.music_style"] = "Musikstil",
                ["settings.language"] = "Sprache",
                ["settings.change"] = "ÄNDERN",
                ["settings.arena_theme"] = "BRETT-DESIGN",
                ["settings.theme_blue"] = "Königsblau",
                ["settings.theme_red"] = "Karminrot",
                ["settings.theme_green"] = "Smaragd",
                ["settings.daily_rewards"] = "Tagesbelohnung",
                ["settings.christmas_sale"] = "Weihnachts-Sale",
                ["settings.privacy_terms"] = "DATENSCHUTZ",
                ["settings.done"] = "FERTIG",
                ["settings.resume"] = "WEITERSPIELEN",
                ["settings.restart"] = "NEUSTART",
                ["settings.leave"] = "ZUR LOBBY",
                ["lang.select_title"] = "SPRACHE WÄHLEN",
                ["lang.region_all"] = "ALLE",
                ["lang.region_india"] = "INDIEN",
                ["lang.region_asia"] = "ASIEN",
                ["lang.region_europe"] = "EUROPA",
                ["lang.region_americas"] = "AMERIKA",
                ["lang.region_mena"] = "NAHOST",
                ["lang.back"] = "ZURÜCK",
                ["lang.applied_toast"] = "Sprache: {0}",
                ["setup.start_match"] = "SPIEL STARTEN",
                ["setup.select_player"] = "SPIELER WÄHLEN",
                ["setup.select_token"] = "FIGUR / FARBE",
                ["setup.entry_fee"] = "Einsatz",
                ["shop.remove_ads"] = "WERBUNG ENTFERNEN",
                ["shop.free_coins"] = "GRATIS MÜNZEN",
                ["shop.coin_packs"] = "MÜNZPAKETE",
                ["shop.claim"] = "HOLEN",
                ["shop.get"] = "HOLEN",
                ["inv.equipped"] = "AKTIV",
                ["inv.equip"] = "WÄHLEN",
                ["modal.congrats"] = "GLÜCKWUNSCH!",
                ["modal.collect"] = "EINSAMMELN",
                ["vic.victory"] = "SIEG!",
                ["vic.play_again"] = "NOCHMAL",
                ["vic.back_lobby"] = "ZUR LOBBY",
                ["game.tap_dice"] = "{0}: Würfeln!",
                ["game.start"] = "START",
                ["game.finish"] = "ZIEL",
                ["update.now"] = "AKTUALISIEREN",
                ["update.exit"] = "BEENDEN"
            };

            // 14. ITALIAN (Italy)
            t["it"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "PREMI",
                ["nav.inventory"] = "INVENTARIO",
                ["nav.home"] = "HOME",
                ["nav.shop"] = "NEGOZIO",
                ["nav.events"] = "EVENTI",
                ["lobby.daily_spin"] = "RUOTA",
                ["lobby.fb_group"] = "GRUPPO FB",
                ["lobby.get_coin"] = "MONETE",
                ["lobby.no_ads_offer"] = "NO PUBBLICITÀ",
                ["lobby.mode_ai"] = "Vs Computer",
                ["lobby.mode_local"] = "Locale",
                ["lobby.mode_snake"] = "Scale e Serpi",
                ["lobby.mode_online"] = "Online",
                ["settings.title"] = "IMPOSTAZIONI",
                ["settings.paused_title"] = "PAUSA E OPZIONI",
                ["settings.sound"] = "Effetti Sonori",
                ["settings.on"] = "ON",
                ["settings.off"] = "OFF",
                ["settings.music_vol"] = "Volume Musica",
                ["settings.sfx_vol"] = "Volume SFX",
                ["settings.music_style"] = "Tema Musicale",
                ["settings.language"] = "Lingua",
                ["settings.change"] = "CAMBIA",
                ["settings.arena_theme"] = "TEMA TAVOLO",
                ["settings.daily_rewards"] = "Premi Giornalieri",
                ["settings.christmas_sale"] = "Offerta Natale",
                ["settings.privacy_terms"] = "PRIVACY E TERMINI",
                ["settings.done"] = "FATTO",
                ["settings.resume"] = "RIPRENDI",
                ["settings.restart"] = "RICOMINCIA",
                ["settings.leave"] = "TORNA ALLA HOME",
                ["lang.select_title"] = "SCEGLI LINGUA",
                ["lang.back"] = "INDIETRO",
                ["lang.applied_toast"] = "Lingua: {0}",
                ["setup.start_match"] = "INIZIA PARTITA",
                ["shop.claim"] = "RISCUOTI",
                ["shop.get"] = "OTTIENI",
                ["inv.equipped"] = "ATTIVO",
                ["inv.equip"] = "USA",
                ["modal.congrats"] = "COMPLIMENTI!",
                ["modal.collect"] = "RITIRA",
                ["vic.victory"] = "VITTORIA!",
                ["vic.play_again"] = "RIGIOCA",
                ["vic.back_lobby"] = "TORNA ALLA HOME",
                ["game.tap_dice"] = "{0}: Tira il dado!",
                ["update.now"] = "AGGIORNA",
                ["update.exit"] = "ESCI"
            };

            // 15. RUSSIAN (Russia)
            t["ru"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "НАГРАДЫ",
                ["nav.inventory"] = "ИНВЕНТАРЬ",
                ["nav.home"] = "ГЛАВНАЯ",
                ["nav.shop"] = "МАГАЗИН",
                ["nav.events"] = "СОБЫТИЯ",
                ["lobby.daily_spin"] = "КОЛЕСО",
                ["lobby.fb_group"] = "ГРУППА FB",
                ["lobby.get_coin"] = "МОНЕТЫ",
                ["lobby.no_ads_offer"] = "БЕЗ РЕКЛАМЫ",
                ["lobby.mode_ai"] = "vs Компьютер",
                ["lobby.mode_local"] = "На одном экране",
                ["lobby.mode_snake"] = "Змеи и лестницы",
                ["lobby.mode_online"] = "Онлайн",
                ["settings.title"] = "НАСТРОЙКИ",
                ["settings.paused_title"] = "ПАУЗА И НАСТРОЙКИ",
                ["settings.sound"] = "Звуковые эффекты",
                ["settings.on"] = "ВКЛ",
                ["settings.off"] = "ВЫКЛ",
                ["settings.music_vol"] = "Музыка",
                ["settings.sfx_vol"] = "Звуки",
                ["settings.music_style"] = "Стиль музыки",
                ["settings.language"] = "Язык",
                ["settings.change"] = "СМЕНИТЬ",
                ["settings.arena_theme"] = "ТЕМА ДОСКИ",
                ["settings.theme_blue"] = "Синяя",
                ["settings.theme_red"] = "Красная",
                ["settings.theme_green"] = "Зелёная",
                ["settings.daily_rewards"] = "Награды дня",
                ["settings.christmas_sale"] = "Рождество",
                ["settings.privacy_terms"] = "КОНФИДЕНЦИАЛЬНОСТЬ",
                ["settings.done"] = "ГОТОВО",
                ["settings.resume"] = "ПРОДОЛЖИТЬ",
                ["settings.restart"] = "ЗАНОВО",
                ["settings.leave"] = "В МЕНЮ",
                ["lang.select_title"] = "ВЫБЕРИТЕ ЯЗЫК",
                ["lang.region_all"] = "ВСЕ",
                ["lang.region_india"] = "ИНДИЯ",
                ["lang.region_asia"] = "АЗИЯ",
                ["lang.region_europe"] = "ЕВРОПА",
                ["lang.region_americas"] = "АМЕРИКА",
                ["lang.region_mena"] = "ВОСТОК",
                ["lang.back"] = "НАЗАД",
                ["lang.applied_toast"] = "Язык: {0}",
                ["setup.start_match"] = "НАЧАТЬ ИГРУ",
                ["setup.select_player"] = "ИГРОКИ",
                ["setup.select_token"] = "ФИШКА И ЦВЕТ",
                ["setup.entry_fee"] = "Ставка",
                ["shop.remove_ads"] = "УБРАТЬ РЕКЛАМУ",
                ["shop.free_coins"] = "БЕСПЛАТНЫЕ МОНЕТЫ",
                ["shop.coin_packs"] = "НАБОРЫ МОНЕТ",
                ["shop.claim"] = "ЗАБРАТЬ",
                ["shop.get"] = "ПОЛУЧИТЬ",
                ["inv.equipped"] = "ВЫБРАНО",
                ["inv.equip"] = "ВЫБРАТЬ",
                ["modal.congrats"] = "ПОЗДРАВЛЯЕМ!",
                ["modal.collect"] = "ЗАБРАТЬ",
                ["vic.victory"] = "ПОБЕДА!",
                ["vic.play_again"] = "ЕЩЁ РАЗ",
                ["vic.back_lobby"] = "В МЕНЮ",
                ["game.tap_dice"] = "{0}: Бросьте кубик!",
                ["game.start"] = "СТАРТ",
                ["game.finish"] = "ФИНИШ",
                ["update.now"] = "ОБНОВИТЬ",
                ["update.exit"] = "ВЫХОД"
            };

            // 16. TURKISH (Turkey)
            t["tr"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "ÖDÜLLER",
                ["nav.inventory"] = "ENVANTER",
                ["nav.home"] = "ANA SAYFA",
                ["nav.shop"] = "MAĞAZA",
                ["nav.events"] = "ETKİNLİK",
                ["lobby.daily_spin"] = "ÇARK",
                ["lobby.fb_group"] = "FB GRUP",
                ["lobby.get_coin"] = "ALTIN AL",
                ["lobby.no_ads_offer"] = "REKLAMSIZ",
                ["lobby.mode_ai"] = "Bilgisayara Karşı",
                ["lobby.mode_local"] = "Yerel Oyun",
                ["lobby.mode_snake"] = "Yılan Merdiven",
                ["lobby.mode_online"] = "Çevrimiçi",
                ["settings.title"] = "AYARLAR",
                ["settings.paused_title"] = "DURAKLAT VE AYARLAR",
                ["settings.sound"] = "Ses Efektleri",
                ["settings.on"] = "AÇIK",
                ["settings.off"] = "KAPALI",
                ["settings.music_vol"] = "Müzik Sesi",
                ["settings.sfx_vol"] = "Efekt Sesi",
                ["settings.music_style"] = "Müzik Teması",
                ["settings.language"] = "Dil",
                ["settings.change"] = "DEĞİŞTİR",
                ["settings.arena_theme"] = "TAHTA TEMASI",
                ["settings.daily_rewards"] = "Günlük Ödül",
                ["settings.privacy_terms"] = "GİZLİLİK VE ŞARTLAR",
                ["settings.done"] = "TAMAM",
                ["settings.resume"] = "DEVAM ET",
                ["settings.restart"] = "YENİDEN BAŞLA",
                ["settings.leave"] = "ANA MENÜYE DÖN",
                ["lang.select_title"] = "DİL SEÇİN",
                ["lang.back"] = "AYARLARA DÖN",
                ["lang.applied_toast"] = "Dil: {0}",
                ["setup.start_match"] = "OYUNU BAŞLAT",
                ["shop.claim"] = "AL",
                ["shop.get"] = "AL",
                ["inv.equipped"] = "SEÇİLİ",
                ["inv.equip"] = "SEÇ",
                ["modal.congrats"] = "TEBRİKLER!",
                ["modal.collect"] = "TOPLA",
                ["vic.victory"] = "ZAFER!",
                ["vic.play_again"] = "TEKRAR OYNA",
                ["vic.back_lobby"] = "ANA MENÜ",
                ["game.tap_dice"] = "{0}: Zar at!",
                ["update.now"] = "GÜNCELLE",
                ["update.exit"] = "ÇIKIŞ"
            };

            // 17. INDONESIAN (Indonesia)
            t["id"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "HADIAH",
                ["nav.inventory"] = "KOLEKSI",
                ["nav.home"] = "BERANDA",
                ["nav.shop"] = "TOKO",
                ["nav.events"] = "EVENT",
                ["lobby.daily_spin"] = "PUTAR HARIAN",
                ["lobby.fb_group"] = "GRUP FB",
                ["lobby.get_coin"] = "KOIN GRATIS",
                ["lobby.no_ads_offer"] = "BEBAS IKLAN",
                ["lobby.mode_ai"] = "vs Komputer",
                ["lobby.mode_local"] = "Main Bersama",
                ["lobby.mode_snake"] = "Ular Tangga",
                ["lobby.mode_online"] = "Online",
                ["settings.title"] = "PENGATURAN",
                ["settings.paused_title"] = "JEDA & PENGATURAN",
                ["settings.sound"] = "Efek Suara",
                ["settings.on"] = "NYALA",
                ["settings.off"] = "MATI",
                ["settings.music_vol"] = "Volume Musik",
                ["settings.sfx_vol"] = "Volume Efek",
                ["settings.music_style"] = "Tema Musik",
                ["settings.language"] = "Bahasa",
                ["settings.change"] = "UBAH",
                ["settings.arena_theme"] = "TEMA PAPAN",
                ["settings.daily_rewards"] = "Hadiah Harian",
                ["settings.privacy_terms"] = "PRIVASI & KETENTUAN",
                ["settings.done"] = "SELESAI",
                ["settings.resume"] = "LANJUTKAN",
                ["settings.restart"] = "ULANGI",
                ["settings.leave"] = "KEMBALI KE LOBI",
                ["lang.select_title"] = "PILIH BAHASA",
                ["lang.back"] = "KEMBALI",
                ["lang.applied_toast"] = "Bahasa: {0}",
                ["setup.start_match"] = "MULAI MAIN",
                ["shop.claim"] = "KLAIM",
                ["shop.get"] = "AMBIL",
                ["inv.equipped"] = "DIPAKAI",
                ["inv.equip"] = "PAKAI",
                ["modal.congrats"] = "SELAMAT!",
                ["modal.collect"] = "AMBIL",
                ["vic.victory"] = "MENANG!",
                ["vic.play_again"] = "MAIN LAGI",
                ["vic.back_lobby"] = "KE LOBI",
                ["game.tap_dice"] = "{0}: Kocok dadu!",
                ["update.now"] = "PERBARUI",
                ["update.exit"] = "KELUAR"
            };

            // 18. MALAY (Malaysia)
            t["ms"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "GANJARAN",
                ["nav.inventory"] = "KOLEKSI",
                ["nav.home"] = "UTAMA",
                ["nav.shop"] = "KEDAI",
                ["nav.events"] = "ACARA",
                ["lobby.mode_ai"] = "vs Komputer",
                ["lobby.mode_local"] = "Main Bersama",
                ["lobby.mode_snake"] = "Ular Tangga",
                ["lobby.mode_online"] = "Dalam Talian",
                ["settings.title"] = "TETAPAN",
                ["settings.paused_title"] = "JEDA & TETAPAN",
                ["settings.sound"] = "Kesan Bunyi",
                ["settings.on"] = "HIDUP",
                ["settings.off"] = "MATI",
                ["settings.music_vol"] = "Kelantangan Muzik",
                ["settings.sfx_vol"] = "Kelantangan SFX",
                ["settings.music_style"] = "Tema Muzik",
                ["settings.language"] = "Bahasa",
                ["settings.change"] = "TUKAR",
                ["settings.arena_theme"] = "TEMA PAPAN",
                ["settings.done"] = "SELESAI",
                ["settings.resume"] = "SAMBUNG",
                ["settings.leave"] = "KE LOBI",
                ["lang.select_title"] = "PILIH BAHASA",
                ["lang.back"] = "KEMBALI",
                ["lang.applied_toast"] = "Bahasa: {0}",
                ["setup.start_match"] = "MULA MAIN",
                ["shop.claim"] = "TEBUS",
                ["shop.get"] = "DAPAT",
                ["inv.equipped"] = "DIPAKAI",
                ["inv.equip"] = "PAKAI",
                ["modal.congrats"] = "TAHNIAH!",
                ["vic.victory"] = "MENANG!",
                ["update.now"] = "KEMAS KINI",
                ["update.exit"] = "KELUAR"
            };

            // 19. FILIPINO (Philippines)
            t["fil"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "PREMYO",
                ["nav.inventory"] = "KOLEKSYON",
                ["nav.home"] = "HOME",
                ["nav.shop"] = "TINDAHAN",
                ["nav.events"] = "EVENTS",
                ["lobby.mode_ai"] = "vs Kompyuter",
                ["lobby.mode_local"] = "Lokal na Laro",
                ["lobby.mode_snake"] = "Ahas at Hagdan",
                ["lobby.mode_online"] = "Online",
                ["settings.title"] = "MGA SETTING",
                ["settings.sound"] = "Tunog",
                ["settings.on"] = "ON",
                ["settings.off"] = "OFF",
                ["settings.music_vol"] = "Lakas ng Musika",
                ["settings.sfx_vol"] = "Lakas ng Tunog",
                ["settings.music_style"] = "Tema ng Musika",
                ["settings.language"] = "Wika",
                ["settings.change"] = "PALITAN",
                ["settings.arena_theme"] = "TEMA NG BOARD",
                ["settings.done"] = "TAPOS",
                ["settings.resume"] = "ITULOY",
                ["settings.leave"] = "BALIK SA LOBBY",
                ["lang.select_title"] = "PUMILI NG WIKA",
                ["lang.back"] = "BUMALIK",
                ["lang.applied_toast"] = "Wika: {0}",
                ["setup.start_match"] = "SIMULAN ANG LARO",
                ["shop.claim"] = "KUNIN",
                ["shop.get"] = "KUNIN",
                ["inv.equipped"] = "GAMIT NA",
                ["inv.equip"] = "GAMITIN",
                ["modal.congrats"] = "BINABATI KA!",
                ["vic.victory"] = "PANALO!",
                ["update.now"] = "I-UPDATE",
                ["update.exit"] = "ISARA"
            };

            // 20. VIETNAMESE (Vietnam)
            t["vi"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "QUÀ TẶNG",
                ["nav.inventory"] = "KHO ĐỒ",
                ["nav.home"] = "TRANG CHỦ",
                ["nav.shop"] = "CỬA HÀNG",
                ["nav.events"] = "SỰ KIỆN",
                ["lobby.daily_spin"] = "VÒNG QUAY",
                ["lobby.mode_ai"] = "Đấu Với Máy",
                ["lobby.mode_local"] = "Chơi Chung",
                ["lobby.mode_snake"] = "Rắn Leo Thang",
                ["lobby.mode_online"] = "Trực Tuyến",
                ["settings.title"] = "CÀI ĐẶT",
                ["settings.paused_title"] = "TẠM DỪNG",
                ["settings.sound"] = "Âm Thanh",
                ["settings.on"] = "BẬT",
                ["settings.off"] = "TẮT",
                ["settings.music_vol"] = "Âm Lượng Nhạc",
                ["settings.sfx_vol"] = "Hiệu Ứng Âm",
                ["settings.music_style"] = "Chủ Đề Nhạc",
                ["settings.language"] = "Ngôn Ngữ",
                ["settings.change"] = "ĐỔI",
                ["settings.arena_theme"] = "GIAO DIỆN BÀN",
                ["settings.done"] = "XONG",
                ["settings.resume"] = "TIẾP TỤC",
                ["settings.restart"] = "CHƠI LẠI",
                ["settings.leave"] = "VỀ TRANG CHỦ",
                ["lang.select_title"] = "CHỌN NGÔN NGỮ",
                ["lang.back"] = "QUAY LẠI",
                ["lang.applied_toast"] = "Ngôn ngữ: {0}",
                ["setup.start_match"] = "BẮT ĐẦU",
                ["shop.claim"] = "NHẬN",
                ["shop.get"] = "NHẬN",
                ["inv.equipped"] = "ĐANG DÙNG",
                ["inv.equip"] = "DÙNG",
                ["modal.congrats"] = "CHÚC MỪNG!",
                ["modal.collect"] = "NHẬN NGAY",
                ["vic.victory"] = "CHIẾN THẮNG!",
                ["vic.play_again"] = "CHƠI LẠI",
                ["vic.back_lobby"] = "VỀ TRANG CHỦ",
                ["update.now"] = "CẬP NHẬT",
                ["update.exit"] = "THOÁT"
            };

            // 21. THAI (Thailand)
            t["th"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "รางวัล",
                ["nav.inventory"] = "คลัง",
                ["nav.home"] = "หน้าหลัก",
                ["nav.shop"] = "ร้านค้า",
                ["nav.events"] = "กิจกรรม",
                ["lobby.mode_ai"] = "เล่นกับบอท",
                ["lobby.mode_local"] = "เล่นด้วยกัน",
                ["lobby.mode_snake"] = "บันไดงู",
                ["lobby.mode_online"] = "ออนไลน์",
                ["settings.title"] = "ตั้งค่า",
                ["settings.sound"] = "เสียง",
                ["settings.on"] = "เปิด",
                ["settings.off"] = "ปิด",
                ["settings.music_vol"] = "เสียงเพลง",
                ["settings.sfx_vol"] = "เสียงเอฟเฟกต์",
                ["settings.music_style"] = "สไตล์เพลง",
                ["settings.language"] = "ภาษา",
                ["settings.change"] = "เปลี่ยน",
                ["settings.arena_theme"] = "ธีมกระดาน",
                ["settings.done"] = "เสร็จสิ้น",
                ["settings.resume"] = "เล่นต่อ",
                ["settings.leave"] = "กลับหน้าหลัก",
                ["lang.select_title"] = "เลือกภาษา",
                ["lang.back"] = "ย้อนกลับ",
                ["lang.applied_toast"] = "ภาษา: {0}",
                ["setup.start_match"] = "เริ่มเกม",
                ["shop.claim"] = "รับ",
                ["shop.get"] = "รับ",
                ["inv.equipped"] = "ใช้งานอยู่",
                ["inv.equip"] = "ใช้",
                ["modal.congrats"] = "ยินดีด้วย!",
                ["vic.victory"] = "ชนะแล้ว!",
                ["update.now"] = "อัปเดต",
                ["update.exit"] = "ออก"
            };

            // 22. JAPANESE (Japan)
            t["ja"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "報酬",
                ["nav.inventory"] = "持ち物",
                ["nav.home"] = "ホーム",
                ["nav.shop"] = "ショップ",
                ["nav.events"] = "イベント",
                ["lobby.daily_spin"] = "ルーレット",
                ["lobby.fb_group"] = "FBグループ",
                ["lobby.get_coin"] = "コイン獲得",
                ["lobby.no_ads_offer"] = "広告なし",
                ["lobby.mode_ai"] = "CPU対戦",
                ["lobby.mode_local"] = "みんなで対戦",
                ["lobby.mode_snake"] = "ヘビとはしご",
                ["lobby.mode_online"] = "オンライン",
                ["settings.title"] = "設定",
                ["settings.paused_title"] = "一時停止と設定",
                ["settings.sound"] = "サウンド",
                ["settings.on"] = "オン",
                ["settings.off"] = "オフ",
                ["settings.music_vol"] = "BGM音量",
                ["settings.sfx_vol"] = "効果音音量",
                ["settings.music_style"] = "BGMスタイル",
                ["settings.language"] = "言語",
                ["settings.change"] = "変更",
                ["settings.arena_theme"] = "ボードテーマ",
                ["settings.theme_blue"] = "ロイヤルブルー",
                ["settings.theme_red"] = "クリムゾン",
                ["settings.theme_green"] = "エメラルド",
                ["settings.daily_rewards"] = "デイリー報酬",
                ["settings.christmas_sale"] = "クリスマスセール",
                ["settings.privacy_terms"] = "プライバシーと規約",
                ["settings.done"] = "完了",
                ["settings.resume"] = "ゲームを再開",
                ["settings.restart"] = "やり直す",
                ["settings.leave"] = "ロビーへ戻る",
                ["lang.select_title"] = "言語を選択",
                ["lang.region_all"] = "すべて",
                ["lang.region_india"] = "インド",
                ["lang.region_asia"] = "アジア",
                ["lang.region_europe"] = "欧州",
                ["lang.region_americas"] = "米州",
                ["lang.region_mena"] = "中東",
                ["lang.back"] = "設定に戻る",
                ["lang.applied_toast"] = "言語: {0}",
                ["setup.start_match"] = "マッチ開始",
                ["setup.select_player"] = "人数を選択",
                ["setup.select_token"] = "コマ / 色を選択",
                ["setup.entry_fee"] = "参加費",
                ["shop.remove_ads"] = "広告を非表示",
                ["shop.free_coins"] = "無料コイン",
                ["shop.coin_packs"] = "コインパック",
                ["shop.claim"] = "受け取る",
                ["shop.get"] = "獲得",
                ["inv.equipped"] = "装備中",
                ["inv.equip"] = "装備",
                ["modal.congrats"] = "おめでとう!",
                ["modal.collect"] = "受け取る",
                ["vic.victory"] = "勝利!",
                ["vic.play_again"] = "もう一度",
                ["vic.back_lobby"] = "ロビーへ戻る",
                ["game.tap_dice"] = "{0}: サイコロを振る!",
                ["update.now"] = "今すぐ更新",
                ["update.exit"] = "終了"
            };

            // 23. KOREAN (South Korea)
            t["ko"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "보상",
                ["nav.inventory"] = "보관함",
                ["nav.home"] = "홈",
                ["nav.shop"] = "상점",
                ["nav.events"] = "이벤트",
                ["lobby.daily_spin"] = "일일 룰렛",
                ["lobby.fb_group"] = "FB 그룹",
                ["lobby.get_coin"] = "코인 받기",
                ["lobby.no_ads_offer"] = "광고 제거",
                ["lobby.mode_ai"] = "컴퓨터 대전",
                ["lobby.mode_local"] = "함께 플레이",
                ["lobby.mode_snake"] = "뱀 사다리",
                ["lobby.mode_online"] = "온라인",
                ["settings.title"] = "설정",
                ["settings.paused_title"] = "일시정지 및 설정",
                ["settings.sound"] = "사운드",
                ["settings.on"] = "켜기",
                ["settings.off"] = "끄기",
                ["settings.music_vol"] = "배경음악",
                ["settings.sfx_vol"] = "효과음",
                ["settings.music_style"] = "음악 테마",
                ["settings.language"] = "언어",
                ["settings.change"] = "변경",
                ["settings.arena_theme"] = "보드 테마",
                ["settings.theme_blue"] = "로열 블루",
                ["settings.theme_red"] = "크림슨",
                ["settings.theme_green"] = "에메랄드",
                ["settings.daily_rewards"] = "일일 보상",
                ["settings.privacy_terms"] = "개인정보 및 약관",
                ["settings.done"] = "완료",
                ["settings.resume"] = "계속하기",
                ["settings.restart"] = "다시 시작",
                ["settings.leave"] = "로비로 이동",
                ["lang.select_title"] = "언어 선택",
                ["lang.region_all"] = "전체",
                ["lang.region_india"] = "인도",
                ["lang.region_asia"] = "아시아",
                ["lang.region_europe"] = "유럽",
                ["lang.region_americas"] = "미주",
                ["lang.region_mena"] = "중동",
                ["lang.back"] = "설정으로 돌아가기",
                ["lang.applied_toast"] = "언어: {0}",
                ["setup.start_match"] = "게임 시작",
                ["setup.select_player"] = "플레이어 선택",
                ["setup.entry_fee"] = "참가비",
                ["shop.claim"] = "받기",
                ["shop.get"] = "획득",
                ["inv.equipped"] = "장착됨",
                ["inv.equip"] = "장착",
                ["modal.congrats"] = "축하합니다!",
                ["modal.collect"] = "받기",
                ["vic.victory"] = "승리!",
                ["vic.play_again"] = "다시 하기",
                ["vic.back_lobby"] = "로비로 이동",
                ["game.tap_dice"] = "{0}: 주사위 굴리기!",
                ["update.now"] = "업데이트",
                ["update.exit"] = "종료"
            };

            // 24. SIMPLIFIED CHINESE (China)
            t["zh"] = new Dictionary<string, string>
            {
                ["nav.rewards"] = "奖励",
                ["nav.inventory"] = "收藏",
                ["nav.home"] = "主页",
                ["nav.shop"] = "商店",
                ["nav.events"] = "活动",
                ["lobby.daily_spin"] = "每日转盘",
                ["lobby.fb_group"] = "社区群",
                ["lobby.get_coin"] = "领金币",
                ["lobby.no_ads_offer"] = "免广告",
                ["lobby.mode_ai"] = "人机对战",
                ["lobby.mode_local"] = "同屏多人",
                ["lobby.mode_snake"] = "蛇梯棋",
                ["lobby.mode_online"] = "在线对战",
                ["settings.title"] = "设置",
                ["settings.paused_title"] = "暂停与设置",
                ["settings.sound"] = "音效开关",
                ["settings.on"] = "开启",
                ["settings.off"] = "关闭",
                ["settings.music_vol"] = "音乐音量",
                ["settings.sfx_vol"] = "音效音量",
                ["settings.music_style"] = "音乐风格",
                ["settings.language"] = "语言",
                ["settings.change"] = "切换",
                ["settings.arena_theme"] = "棋盘主题",
                ["settings.theme_blue"] = "皇家蓝",
                ["settings.theme_red"] = "绯红色",
                ["settings.theme_green"] = "翡翠绿",
                ["settings.daily_rewards"] = "每日奖励",
                ["settings.christmas_sale"] = "圣诞特惠",
                ["settings.privacy_terms"] = "隐私与条款",
                ["settings.done"] = "完成",
                ["settings.resume"] = "继续游戏",
                ["settings.restart"] = "重新开始",
                ["settings.leave"] = "返回主页",
                ["lang.select_title"] = "选择语言",
                ["lang.region_all"] = "全部",
                ["lang.region_india"] = "印度",
                ["lang.region_asia"] = "亚洲",
                ["lang.region_europe"] = "欧洲",
                ["lang.region_americas"] = "美洲",
                ["lang.region_mena"] = "中东",
                ["lang.back"] = "返回设置",
                ["lang.applied_toast"] = "语言: {0}",
                ["setup.start_match"] = "开始比赛",
                ["setup.select_player"] = "选择人数",
                ["setup.select_token"] = "选择棋子 / 颜色",
                ["setup.entry_fee"] = "入场费",
                ["shop.remove_ads"] = "移除广告",
                ["shop.free_coins"] = "免费金币",
                ["shop.coin_packs"] = "金币礼包",
                ["shop.claim"] = "领取",
                ["shop.get"] = "获取",
                ["inv.equipped"] = "已装备",
                ["inv.equip"] = "装备",
                ["modal.congrats"] = "恭喜!",
                ["modal.collect"] = "领取",
                ["vic.victory"] = "胜利!",
                ["vic.play_again"] = "再来一局",
                ["vic.back_lobby"] = "返回主页",
                ["game.tap_dice"] = "{0}: 点击掷骰!",
                ["update.now"] = "立即更新",
                ["update.exit"] = "退出"
            };

            return t;
        }
    }
}
