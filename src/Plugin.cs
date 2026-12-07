using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OfficeLifeEN
{
#pragma warning disable CS0649
    internal sealed class LocalizationJsonEntry
    {
        public string id;
        public string Chinese;
        public string ChineseTraditional;
        public string English;
        public string Japanese;
    }

    internal sealed class RegexRuleSpec
    {
        public string pattern;
        public string replacement;
    }
#pragma warning restore CS0649

    internal sealed class UiFallbackPack
    {
        public Dictionary<string, string> exact = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<RegexRuleSpec> regex = new List<RegexRuleSpec>();
    }

    internal sealed class CompiledRegexRule
    {
        public Regex Pattern;
        public string Replacement;
    }

    internal static class TranslationStore
    {
        private static readonly Regex CjkRegex = new Regex(@"[\u4e00-\u9fff]", RegexOptions.Compiled);
        private static readonly Regex LeadingIndentRegex = new Regex(@"^(?:<color=#[0-9A-Fa-f]{6}00>[^<]*</color>|[\s\u3000]+|二二)+", RegexOptions.Compiled);
        private static readonly object LogLock = new object();

        public static string PluginDir;
        public static string DataDir;
        public static string ImageDir;
        public static string UntranslatedLogPath;

        public static readonly Dictionary<string, string> LocalizationById = new Dictionary<string, string>(StringComparer.Ordinal);
        public static readonly Dictionary<string, Dictionary<string, string>> XmlLocal = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<string, string> ExactFallback = new Dictionary<string, string>(StringComparer.Ordinal);
        public static readonly List<CompiledRegexRule> RegexRules = new List<CompiledRegexRule>();
        private static readonly HashSet<string> LoggedUntranslated = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        public static bool LogUntranslated;

        public static void Load(string pluginDir, ManualLogSource log, bool logUntranslated)
        {
            PluginDir = pluginDir;
            DataDir = Path.Combine(pluginDir, "data");
            ImageDir = Path.Combine(DataDir, "ImageLocalization");
            UntranslatedLogPath = Path.Combine(pluginDir, "untranslated_log.txt");
            LogUntranslated = logUntranslated;

            LoadLocalizationJson(log);
            LoadXmlLocalJson(log);
            LoadUiFallbackJson(log);
        }

        private static void LoadLocalizationJson(ManualLogSource log)
        {
            string path = Path.Combine(DataDir, "localization.json");
            if (!File.Exists(path))
            {
                log.LogWarning("Missing localization.json at " + path);
                return;
            }
            var entries = JsonConvert.DeserializeObject<List<LocalizationJsonEntry>>(File.ReadAllText(path, Encoding.UTF8));
            if (entries == null) return;
            foreach (var e in entries)
            {
                if (string.IsNullOrEmpty(e?.id)) continue;
                if (!string.IsNullOrEmpty(e.English))
                    LocalizationById[e.id] = e.English;
                if (!string.IsNullOrEmpty(e.Chinese) && !string.IsNullOrEmpty(e.English) && !ExactFallback.ContainsKey(e.Chinese))
                    ExactFallback[e.Chinese] = e.English;
            }
            log.LogInfo($"Loaded {LocalizationById.Count} entries from localization.json");
        }

        private static void LoadXmlLocalJson(ManualLogSource log)
        {
            string path = Path.Combine(DataDir, "xml_local.json");
            if (!File.Exists(path))
            {
                log.LogWarning("Missing xml_local.json at " + path);
                return;
            }
            var raw = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path, Encoding.UTF8));
            if (raw == null) return;
            int total = 0;
            foreach (var kv in raw)
            {
                var tbl = new Dictionary<string, string>(kv.Value, StringComparer.Ordinal);
                XmlLocal[kv.Key] = tbl;
                if (kv.Key.EndsWith("_local", StringComparison.OrdinalIgnoreCase))
                {
                    string shortName = kv.Key.Substring(0, kv.Key.Length - 6);
                    if (!XmlLocal.ContainsKey(shortName))
                        XmlLocal[shortName] = tbl;
                }
                total += tbl.Count;
            }
            log.LogInfo($"Loaded {raw.Count} XML tables ({total} IDs) from xml_local.json");
        }

        private static void LoadUiFallbackJson(ManualLogSource log)
        {
            string path = Path.Combine(DataDir, "ui_fallback.json");
            if (!File.Exists(path))
            {
                log.LogWarning("Missing ui_fallback.json at " + path);
                return;
            }
            var pack = JsonConvert.DeserializeObject<UiFallbackPack>(File.ReadAllText(path, Encoding.UTF8));
            if (pack == null) return;
            if (pack.exact != null)
            {
                foreach (var kv in pack.exact)
                {
                    if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                        ExactFallback[kv.Key] = kv.Value;
                }
            }
            if (pack.regex != null)
            {
                foreach (var r in pack.regex)
                {
                    if (string.IsNullOrEmpty(r?.pattern) || r.replacement == null) continue;
                    RegexRules.Add(new CompiledRegexRule
                    {
                        Pattern = new Regex(r.pattern, RegexOptions.Compiled),
                        Replacement = r.replacement
                    });
                }
            }
            log.LogInfo($"Loaded {ExactFallback.Count} exact UI fallbacks and {RegexRules.Count} regex rules");
        }

        public static bool ContainsCjk(string s)
        {
            return !string.IsNullOrEmpty(s) && CjkRegex.IsMatch(s);
        }

        public static string StripCjkIndent(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            string stripped = LeadingIndentRegex.Replace(s, "");
            return stripped;
        }

        public static bool TryTranslateUi(string input, out string translated)
        {
            translated = input;
            if (!ContainsCjk(input)) return false;

            if (ExactFallback.TryGetValue(input, out string hit))
            {
                translated = hit;
                return true;
            }

            string noIndent = StripCjkIndent(input);
            if (noIndent.Length != input.Length && ExactFallback.TryGetValue(noIndent, out string noIndentHit))
            {
                translated = StripCjkIndent(noIndentHit);
                return true;
            }

            string trimmed = input.Trim();
            if (trimmed.Length != input.Length && ExactFallback.TryGetValue(trimmed, out string trimHit))
            {
                translated = input.Replace(trimmed, trimHit);
                return true;
            }

            string current = noIndent;
            bool changed = !string.Equals(current, input, StringComparison.Ordinal) && !ContainsCjk(current);
            foreach (var rule in RegexRules)
            {
                string next = rule.Pattern.Replace(current, m => m.Result(rule.Replacement));
                if (!ReferenceEquals(next, current) && next != current)
                {
                    current = next;
                    changed = true;
                }
            }
            if (changed && !ContainsCjk(current))
            {
                translated = current;
                return true;
            }

            if (current.IndexOf('\n') >= 0)
            {
                string[] lines = current.Split('\n');
                bool lineChanged = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i].TrimEnd('\r');
                    if (!ContainsCjk(ln)) continue;
                    string lnClean = StripCjkIndent(ln);
                    if (ExactFallback.TryGetValue(ln, out string lh))
                    {
                        lines[i] = lh;
                        lineChanged = true;
                    }
                    else if (ExactFallback.TryGetValue(lnClean, out string lch))
                    {
                        lines[i] = StripCjkIndent(lch);
                        lineChanged = true;
                    }
                    else if (ExactFallback.TryGetValue(ln.Trim(), out string lht))
                    {
                        lines[i] = ln.Replace(ln.Trim(), lht);
                        lineChanged = true;
                    }
                }
                if (lineChanged)
                {
                    translated = string.Join("\n", lines);
                    return true;
                }
            }

            if (changed)
            {
                translated = current;
                return true;
            }

            RecordUntranslated(input);
            return false;
        }

        private static void RecordUntranslated(string text)
        {
            if (!LogUntranslated) return;
            lock (LogLock)
            {
                if (!LoggedUntranslated.Add(text)) return;
                try
                {
                    File.AppendAllText(UntranslatedLogPath, text.Replace("\r", "\\r").Replace("\n", "\\n") + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }

        public static Sprite TryLoadSpriteOverride(string key)
        {
            if (string.IsNullOrEmpty(key) || !Directory.Exists(ImageDir)) return null;
            if (SpriteCache.TryGetValue(key, out Sprite cached)) return cached;

            string[] candidates =
            {
                Path.Combine(ImageDir, key + "_en.png"),
                Path.Combine(ImageDir, key + "_eng.png"),
                Path.Combine(ImageDir, key + ".png")
            };
            foreach (string p in candidates)
            {
                if (!File.Exists(p)) continue;
                try
                {
                    byte[] bytes = File.ReadAllBytes(p);
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (ImageConversion.LoadImage(tex, bytes, false))
                    {
                        var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                        SpriteCache[key] = sp;
                        return sp;
                    }
                }
                catch
                {
                }
            }
            SpriteCache[key] = null;
            return null;
        }
    }

    [BepInPlugin("com.officelife.en", "OfficeLife English Localization", "1.1.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> ForceEnglishOnStartup;
        internal static ConfigEntry<bool> AutoFitTranslatedUiText;
        internal static ConfigEntry<bool> LogUntranslatedStrings;

        [ThreadStatic]
        private static bool _inTextHook;

        private static readonly FieldInfo LocMgrTableField = AccessTools.Field(typeof(LocalizationManager), "m_LanguageCfgTabel");
        private static readonly FieldInfo LocMgrLangField = AccessTools.Field(typeof(LocalizationManager), "m_Language");
        private static readonly FieldInfo UiLocKeyField = AccessTools.Field(typeof(UILocalization<Image>), "m_Key");
        private static readonly FieldInfo UiLocTargetField = AccessTools.Field(typeof(UILocalization<Image>), "m_Target");
        private static readonly FieldInfo StageNormalViewField = AccessTools.Field(typeof(StageNormalPanel), "view");
        private static readonly FieldInfo SettingPanelViewField = AccessTools.Field(typeof(SettingPanel), "view");
        private static readonly FieldInfo MenuSettingViewField = AccessTools.Field(typeof(MenuSettingSysPanel), "view");

        private static readonly Regex AsciiWordRegex = new Regex(@"^[A-Za-z0-9_\-\.']+$", RegexOptions.Compiled);

        private void Awake()
        {
            Log = Logger;
            ForceEnglishOnStartup = Config.Bind("General", "ForceEnglishOnStartup", true, "Default game language to English on startup.");
            AutoFitTranslatedUiText = Config.Bind("Layout", "AutoFitTranslatedUiText", true, "Enable safe word-wrap and best-fit scaling on translated UnityEngine.UI.Text.");
            LogUntranslatedStrings = Config.Bind("Diagnostics", "LogUntranslatedStrings", true, "Append unseen runtime CJK UI strings to untranslated_log.txt.");

            string pluginDir = Path.GetDirectoryName(Info.Location) ?? Paths.PluginPath;
            TranslationStore.Load(pluginDir, Log, LogUntranslatedStrings.Value);

            var harmony = new Harmony("com.officelife.en");
            harmony.PatchAll(typeof(Plugin));
            int count = 0;
            foreach (var _ in harmony.GetPatchedMethods()) count++;
            Log.LogInfo($"OfficeLifeEN Harmony patches active ({count} methods patched).");
        }

        private static bool IsEnglishActive()
        {
            if (LocalizationManager.Instance != null && LocalizationManager.Instance.Language == Language.English)
                return true;
            return ForceEnglishOnStartup != null && ForceEnglishOnStartup.Value;
        }

        private static string FormatPlayerFullName(string surname, string given)
        {
            if (string.IsNullOrEmpty(surname)) return given ?? "";
            if (string.IsNullOrEmpty(given)) return surname;
            if (AsciiWordRegex.IsMatch(surname) && AsciiWordRegex.IsMatch(given))
                return surname + " " + given;
            return surname + given;
        }

        private static string FixGluedPlayerName(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var pd = DataSys.PlayerData;
            var bi = pd?.baseInfo;
            if (bi == null) return text;
            string s = bi.surname;
            string g = bi.name;
            if (!string.IsNullOrEmpty(s) && !string.IsNullOrEmpty(g) && AsciiWordRegex.IsMatch(s) && AsciiWordRegex.IsMatch(g))
            {
                string glued = s + g;
                string spaced = s + " " + g;
                if (text.Contains(glued) && !text.Contains(spaced))
                    text = text.Replace(glued, spaced);
            }
            return text;
        }

        private static IEnumerator EmptyCoroutine()
        {
            yield break;
        }

        // 1. Force Language.English BEFORE DataSys.LoadConfig selects /Play/*.json
        [HarmonyPostfix, HarmonyPatch(typeof(LocalizationManager), MethodType.Constructor)]
        private static void Postfix_LocMgrCtor(LocalizationManager __instance)
        {
            if (ForceEnglishOnStartup.Value && LocMgrLangField != null)
            {
                LocMgrLangField.SetValue(__instance, Language.English);
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(DataSys), nameof(DataSys.LoadConfig))]
        private static void Prefix_DataSysLoadConfig()
        {
            if (ForceEnglishOnStartup.Value && LocalizationManager.Instance != null && LocMgrLangField != null)
            {
                LocMgrLangField.SetValue(LocalizationManager.Instance, Language.English);
                Log.LogInfo("Forced Language.English before DataSys.LoadConfig (/Play/eng.json).");
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(DataSys), nameof(DataSys.LoadConfigCoroutine))]
        private static void Prefix_DataSysLoadConfigCoroutine()
        {
            if (ForceEnglishOnStartup.Value && LocalizationManager.Instance != null && LocMgrLangField != null)
            {
                LocMgrLangField.SetValue(LocalizationManager.Instance, Language.English);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SettingManager), "GetDefaultLanguage")]
        private static void Postfix_GetDefaultLanguage(ref Language __result)
        {
            if (ForceEnglishOnStartup.Value)
                __result = Language.English;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SettingManager), nameof(SettingManager.InitSetting))]
        private static void Postfix_InitSetting(SettingManager __instance)
        {
            if (!ForceEnglishOnStartup.Value) return;
            if (__instance.Language != Language.English)
                __instance.SetLanguage(Language.English);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameSetting), nameof(GameSetting.LoadLocalSetting))]
        private static void Prefix_GameSettingLoad()
        {
            if (ForceEnglishOnStartup.Value && LocalizationManager.Instance != null)
                LocalizationManager.Instance.SetLanguage(Language.English);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SettingPanel), "OnInit")]
        private static void Postfix_SettingPanelOnInit(SettingPanel __instance)
        {
            var view = SettingPanelViewField?.GetValue(__instance) as SettingView;
            EnsureEnglishDropdownOption(view?.DropLanguage);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MenuSettingSysPanel), "OnInit")]
        private static void Postfix_MenuSettingSysPanelOnInit(MenuSettingSysPanel __instance)
        {
            var view = MenuSettingViewField?.GetValue(__instance) as MenuSettingSysView;
            EnsureEnglishDropdownOption(view?.DropLanguage);
        }

        private static void EnsureEnglishDropdownOption(Dropdown drop)
        {
            if (drop == null || drop.options == null) return;
            if (drop.options.Count == 2)
                drop.options.Add(new Dropdown.OptionData("English"));
            else if (drop.options.Count > 2)
                drop.options[2].text = "English";
        }

        // 2. Core UI localization.json override (LocalizationManager)
        [HarmonyPostfix, HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.LoadConfig))]
        private static void Postfix_LocMgrLoadConfig(LocalizationManager __instance)
        {
            if (LocMgrLangField == null || LocMgrTableField == null) return;
            var lang = (Language)LocMgrLangField.GetValue(__instance);
            if (lang != Language.English && !ForceEnglishOnStartup.Value) return;

            var table = LocMgrTableField.GetValue(__instance) as Dictionary<string, string>;
            if (table == null) return;
            foreach (var kv in TranslationStore.LocalizationById)
            {
                table[kv.Key] = kv.Value;
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetLocalizationData))]
        private static void Postfix_GetLocalizationData(string __0, ref string __result)
        {
            if (string.IsNullOrEmpty(__0)) return;
            if (TranslationStore.LocalizationById.TryGetValue(__0, out string en))
            {
                if (string.IsNullOrEmpty(__result) || TranslationStore.ContainsCjk(__result) || IsEnglishActive())
                    __result = en;
            }
        }

        // 3. XML local tables override (LanguageImpl) - bypasses stale xml.unity3d AssetBundle
        [HarmonyPrefix, HarmonyPatch(typeof(LanguageImpl), nameof(LanguageImpl.GetValue))]
        private static bool Prefix_LanguageImplGetValue(string __0, string __1, ref string __result)
        {
            if (string.IsNullOrEmpty(__0) || string.IsNullOrEmpty(__1) || !IsEnglishActive()) return true;

            if (TranslationStore.XmlLocal.TryGetValue(__0, out var tbl) && tbl.TryGetValue(__1, out string en) && !string.IsNullOrEmpty(en))
            {
                __result = en;
                return false;
            }
            return true;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(LanguageImpl), nameof(LanguageImpl.GetValueWithLanguae))]
        private static bool Prefix_LanguageImplGetValueWithLanguage(string __0, string __1, Language __2, ref string __result)
        {
            if (__2 != Language.English || string.IsNullOrEmpty(__0) || string.IsNullOrEmpty(__1)) return true;

            if (TranslationStore.XmlLocal.TryGetValue(__0, out var tbl) && tbl.TryGetValue(__1, out string en) && !string.IsNullOrEmpty(en))
            {
                __result = en;
                return false;
            }
            return true;
        }

        // 4. Bypass CJK Kinsoku space-stripping & indent hacks in English mode
        [HarmonyPrefix, HarmonyPatch(typeof(GenericMethods), nameof(GenericMethods.SetKinsokuText))]
        private static bool Prefix_SetKinsokuText(Text __0, string __1, ref IEnumerator __result)
        {
            if (!IsEnglishActive()) return true;
            ApplyCleanEnglishToText(__0, __1);
            __result = EmptyCoroutine();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GenericMethods), nameof(GenericMethods.SetKinsokuText2))]
        private static bool Prefix_SetKinsokuText2(Text __0, string __1, ref IEnumerator __result)
        {
            if (!IsEnglishActive()) return true;
            ApplyCleanEnglishToText(__0, __1);
            __result = EmptyCoroutine();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GenericMethods), nameof(GenericMethods.SetKinsokuTextEmptyTwo))]
        private static bool Prefix_SetKinsokuTextEmptyTwo(Text __0, string __1, ref IEnumerator __result)
        {
            if (!IsEnglishActive()) return true;
            ApplyCleanEnglishToText(__0, __1);
            __result = EmptyCoroutine();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(StageBase), "Typewriter")]
        private static void Prefix_StageBaseTypewriter(Text __0, ref string __1)
        {
            if (!IsEnglishActive() || string.IsNullOrEmpty(__1)) return;
            __1 = TranslationStore.StripCjkIndent(__1);
            if (TranslationStore.TryTranslateUi(__1, out string en))
                __1 = TranslationStore.StripCjkIndent(en);
            __1 = FixGluedPlayerName(__1);
        }

        private static void ApplyCleanEnglishToText(Text target, string raw)
        {
            if (target == null) return;
            string s = raw ?? "";
            s = TranslationStore.StripCjkIndent(s);
            if (TranslationStore.TryTranslateUi(s, out string en))
                s = TranslationStore.StripCjkIndent(en);
            s = FixGluedPlayerName(s);
            _inTextHook = true;
            try
            {
                target.text = s;
                ApplyUiTextLayout(target);
            }
            finally
            {
                _inTextHook = false;
            }
        }

        // 5. English currency formatting (replaces 10k/100M Chinese units with K/M/B)
        [HarmonyPrefix, HarmonyPatch(typeof(GenericMethods), nameof(GenericMethods.MoneyFormat))]
        private static bool Prefix_MoneyFormat(double __0, bool __1, ref string __result)
        {
            if (!IsEnglishActive()) return true;
            double v = __0;
            double abs = Math.Abs(v);
            if (abs >= 1_000_000_000.0)
            {
                double b = v / 1_000_000_000.0;
                __result = __1 ? $"{(int)b}B" : $"{b:0.##}B";
            }
            else if (abs >= 1_000_000.0)
            {
                double m = v / 1_000_000.0;
                __result = __1 ? $"{(int)m}M" : $"{m:0.##}M";
            }
            else if (abs >= 10_000.0)
            {
                double k = v / 1_000.0;
                __result = __1 ? $"{(int)k}K" : $"{k:0.##}K";
            }
            else
            {
                __result = Math.Floor(v).ToString("N0");
            }
            return false;
        }

        // 6. Player name spacing (<<>> / fullName) & Dialogue Company/Dept nameplate cleanup
        [HarmonyPrefix, HarmonyPatch(typeof(BaseImpl), nameof(BaseImpl.ReplaceName))]
        private static void Prefix_BaseImplReplaceName(ref string __0)
        {
            if (string.IsNullOrEmpty(__0)) return;
            if (TranslationStore.ContainsCjk(__0) && TranslationStore.TryTranslateUi(__0, out string en))
                __0 = en;

            var bi = DataSys.PlayerData?.baseInfo;
            if (bi != null && !string.IsNullOrEmpty(bi.surname) && !string.IsNullOrEmpty(bi.name)
                && AsciiWordRegex.IsMatch(bi.surname) && AsciiWordRegex.IsMatch(bi.name))
            {
                string fullSpaced = bi.surname + " " + bi.name;
                __0 = __0.Replace("<<>>", fullSpaced);
                __0 = __0.Replace("小<<", bi.surname);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(StageBase), "GetActorNameOrPath")]
        private static void Postfix_GetActorNameOrPath(bool __1, ref string __result)
        {
            if (__1 && IsEnglishActive())
                __result = FixGluedPlayerName(__result);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(StageNormalPanel), "ShowPotion")]
        private static void Prefix_ShowPotion(ref string[] __0)
        {
            if (!IsEnglishActive() || __0 == null || __0.Length < 2) return;
            if (!string.IsNullOrEmpty(__0[0]) && !string.IsNullOrEmpty(__0[1]) && !__0[1].StartsWith(" · "))
            {
                __0[1] = " · " + __0[1];
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(StageNormalPanel), "ShowPotion")]
        private static void Postfix_ShowPotion(StageNormalPanel __instance)
        {
            if (!IsEnglishActive() || StageNormalViewField == null) return;
            var view = StageNormalViewField.GetValue(__instance) as StageNormalView;
            if (view == null) return;
            CleanCompanyText(view.Player_TxtCompany);
            CleanCompanyText(view.Npc_TxtCompany);
        }

        private static void CleanCompanyText(Text t)
        {
            if (t == null || string.IsNullOrEmpty(t.text)) return;
            string s = t.text;
            s = s.Replace("DeptDepartment", "Dept")
                 .Replace("Dept Department", "Dept")
                 .Replace("DepartmentDepartment", "Department");
            if (s != t.text)
            {
                _inTextHook = true;
                try { t.text = s; }
                finally { _inTextHook = false; }
            }
        }

        // 7. Runtime fallback & layout guard for UnityEngine.UI.Text and TMPro.TMP_Text
        [HarmonyPrefix, HarmonyPatch(typeof(Text), nameof(Text.text), MethodType.Setter)]
        private static void Prefix_UiTextSet(Text __instance, ref string __0)
        {
            if (_inTextHook || string.IsNullOrEmpty(__0)) return;
            if (TranslationStore.TryTranslateUi(__0, out string en))
            {
                __0 = en;
                ApplyUiTextLayout(__instance);
            }
            if (IsEnglishActive())
                __0 = FixGluedPlayerName(__0);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Text), "OnEnable")]
        private static void Postfix_UiTextOnEnable(Text __instance)
        {
            if (_inTextHook || __instance == null) return;
            string current = __instance.text;
            bool changed = false;
            if (TranslationStore.TryTranslateUi(current, out string en))
            {
                current = en;
                changed = true;
            }
            if (IsEnglishActive())
            {
                string spaced = FixGluedPlayerName(current);
                if (spaced != current)
                {
                    current = spaced;
                    changed = true;
                }
            }
            if (changed)
            {
                _inTextHook = true;
                try
                {
                    __instance.text = current;
                    ApplyUiTextLayout(__instance);
                }
                finally
                {
                    _inTextHook = false;
                }
            }
        }

        private static void ApplyUiTextLayout(Text txt)
        {
            if (!AutoFitTranslatedUiText.Value || txt == null) return;
            var rt = txt.rectTransform;
            if (txt.horizontalOverflow == HorizontalWrapMode.Overflow && rt != null && rt.rect.width > 40f)
            {
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            if (!txt.resizeTextForBestFit && txt.fontSize > 11)
            {
                txt.resizeTextForBestFit = true;
                txt.resizeTextMaxSize = txt.fontSize;
                txt.resizeTextMinSize = Math.Max(8, txt.fontSize - 8);
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(TMP_Text), nameof(TMP_Text.text), MethodType.Setter)]
        private static void Prefix_TmpTextSet(TMP_Text __instance, ref string __0)
        {
            if (_inTextHook || string.IsNullOrEmpty(__0)) return;
            if (TranslationStore.TryTranslateUi(__0, out string en))
                __0 = en;
            if (IsEnglishActive())
                __0 = FixGluedPlayerName(__0);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TextMeshProUGUI), "OnEnable")]
        private static void Postfix_TmpUguiOnEnable(TextMeshProUGUI __instance)
        {
            TranslateTmpComponent(__instance);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(TextMeshPro), "OnEnable")]
        private static void Postfix_TmpOnEnable(TextMeshPro __instance)
        {
            TranslateTmpComponent(__instance);
        }

        private static void TranslateTmpComponent(TMP_Text tmp)
        {
            if (_inTextHook || tmp == null) return;
            string current = tmp.text;
            bool changed = false;
            if (TranslationStore.TryTranslateUi(current, out string en))
            {
                current = en;
                changed = true;
            }
            if (IsEnglishActive())
            {
                string spaced = FixGluedPlayerName(current);
                if (spaced != current)
                {
                    current = spaced;
                    changed = true;
                }
            }
            if (changed)
            {
                _inTextHook = true;
                try { tmp.text = current; }
                finally { _inTextHook = false; }
            }
        }

        // 8. Optional ImageLocalization sprite override
        [HarmonyPostfix, HarmonyPatch(typeof(ImageLocalization), "RefreshShow")]
        private static void Postfix_ImageLocalizationRefresh(ImageLocalization __instance)
        {
            if (UiLocKeyField == null || UiLocTargetField == null) return;
            string key = UiLocKeyField.GetValue(__instance) as string;
            var target = UiLocTargetField.GetValue(__instance) as Image;
            if (string.IsNullOrEmpty(key) || target == null) return;

            Sprite sp = TranslationStore.TryLoadSpriteOverride(key);
            if (sp != null)
                target.sprite = sp;
        }
    }
}
