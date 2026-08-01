using HarmonyLib;
using MelonLoader;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

[assembly: MelonInfo(typeof(SeasonTweakerMod.SeasonTweaker), "SeasonTweaker", "2.0.0", "NicoriciN")]
[assembly: MelonGame("Crate Entertainment", "Farthest Frontier")]
// Load after all default-priority mods (including VC_ConfigurableCropFields),
// so crop day scaling runs after VC has applied its configured values.
[assembly: MelonPriority(-1)]

namespace SeasonTweakerMod
{
    public class SeasonTweaker : MelonMod
    {
        private const string PREF_CATEGORY = "SeasonTweaker";
        private const int VANILLA_DAYS = 30;

        private MelonPreferences_Entry<int> _entry;
        private MelonPreferences_Entry<bool>? _scaleCropDaysEntry;

        // Ratio applied by the AddSeason Harmony patch (updated every map load).
        private static float _seasonRatio = 1f;

        // Ratio applied by the maintenanceLengthInDays Harmony patch (updated every map load).
        private static float _maintenanceRatio = 1f;

        private bool _seasonPatchApplied;
        private bool _maintenancePatchApplied;

        // Original (unscaled) crop day values, cached the first time each record is seen,
        // so re-entering a map always scales from the true base value instead of compounding.
        private static readonly Dictionary<object, (int planting, int mature, int rot)> _originalCropDays = new Dictionary<object, (int, int, int)>();

        // VC_ConfigurableCropFields (and possibly other crop-config mods) don't apply their
        // settings on scene init — they poll in OnUpdate() and write once GameManager appears,
        // which happens *after* our OnSceneWasInitialized has already scaled the records. If we
        // scale first, VC's absolute values overwrite ours with unscaled numbers a few frames
        // later. So crop-day scaling is deferred to OnUpdate too, running a grace period after
        // GameManager first appears so any such mod gets to write its own values first.
        private bool _mapCropScalePending;
        private bool _mapCropScaleDone;
        private int _framesSinceGameManagerSeen;
        private const int CROP_SCALE_DELAY_FRAMES = 30;

        public override void OnInitializeMelon()
        {
            var cat = MelonPreferences.CreateCategory(PREF_CATEGORY);
            cat.SetFilePath("UserData/SeasonTweaker.cfg");
            _entry = cat.CreateEntry("Days_Per_Month", VANILLA_DAYS,
                display_name: "Days Per Month",
                description: "Number of days per month (vanilla = 30). 1 year = Days_Per_Month x 12. " +
                             "All seasonal plant/crop windows scale automatically. Requires map reload. " +
                             "/ Количество дней в месяце (ваниль = 30). 1 год = Days_Per_Month × 12. " +
                             "Сезонные окна масштабируются автоматически. Требует перезагрузки карты.");
            _scaleCropDaysEntry = cat.CreateEntry("Scale_Crop_Days", true,
                display_name: "Scale Crop Days",
                description: "Scale crop daysToMature, daysToRot, daysOfPlanting and maintenanceLengthInDays " +
                             "proportionally to Days_Per_Month. Runs after VC_ConfigurableCropFields, so it scales " +
                             "VC values correctly. Set false to keep crop days unscaled (absolute, as set by VC). " +
                             "/ Масштабировать дни созревания, гниения, посадки и техобслуживания пропорционально Days_Per_Month. " +
                             "Запускается после VC_ConfigurableCropFields. Установите false чтобы " +
                             "оставить дни урожая без масштабирования.");
            // Write defaults only on first launch; no disk I/O on subsequent starts
            if (!System.IO.File.Exists("UserData/SeasonTweaker.cfg"))
                cat.SaveToFile();
            int days = System.Math.Max(1, _entry.Value);
            MelonLogger.Msg($"[SeasonTweaker] Days_Per_Month = {days} (year = {days * 12} days), Scale_Crop_Days = {_scaleCropDaysEntry.Value}");
        }

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            if (sceneName != "Map") return;
            int daysPerMonth = System.Math.Max(1, _entry?.Value ?? VANILLA_DAYS);
            float ratio = (float)daysPerMonth / VANILLA_DAYS;

            // As of Farthest Frontier v1.1.x, TimeManager has no DaysInMonth field and
            // DAYS_PER_MONTH/DAYS_PER_YEAR/season-boundary days are compile-time constants.
            // The only real lever for season length is SeasonalComponentBase.AddSeason(start, end),
            // which every seasonal window (crop fields, foraging, wildlife, etc.) funnels through.
            _seasonRatio = (daysPerMonth == VANILLA_DAYS) ? 1f : ratio;
            if (!_seasonPatchApplied)
                _seasonPatchApplied = ApplySeasonPatch();

            // maintenanceLengthInDays now lives on AgricultureManager, not on the (now gone)
            // CropFieldMaintenance type. Postfix its getter to scale the returned value. This is
            // a postfix on the getter (not a field overwrite), so it's safe regardless of when
            // VC_ConfigurableCropFields writes its own value to the backing field.
            bool doScale = _scaleCropDaysEntry?.Value == true && daysPerMonth != VANILLA_DAYS;
            _maintenanceRatio = doScale ? ratio : 1f;
            if (!_maintenancePatchApplied)
                _maintenancePatchApplied = ApplyMaintenancePatch();

            // daysOfPlanting/daysToMature/daysToRot ARE a direct field overwrite, so they race
            // against VC_ConfigurableCropFields (which writes them in OnUpdate, after scene init).
            // Defer to OnUpdate and wait a grace period so we always scale whatever VC left behind.
            _originalCropDays.Clear();
            _mapCropScalePending = doScale;
            _mapCropScaleDone = false;
            _framesSinceGameManagerSeen = 0;

            if (daysPerMonth == VANILLA_DAYS) return;
            MelonLogger.Msg($"[SeasonTweaker] Season windows x{ratio:F2}" + (doScale ? $"; crop/maintenance days x{ratio:F2} (crop days apply shortly, after other crop-config mods run)" : "; crop/maintenance days unscaled"));
        }

        public override void OnUpdate()
        {
            if (!_mapCropScalePending || _mapCropScaleDone) return;

            // Match VC_ConfigurableCropFields's own readiness check (GameObject.Find("GameManager"))
            // so we key off the exact same signal it uses to decide the game is ready.
            if (GameObject.Find("GameManager") == null) return;

            _framesSinceGameManagerSeen++;
            if (_framesSinceGameManagerSeen < CROP_SCALE_DELAY_FRAMES) return;

            int daysPerMonth = System.Math.Max(1, _entry?.Value ?? VANILLA_DAYS);
            float ratio = (float)daysPerMonth / VANILLA_DAYS;
            ScaleCropFieldDays(ratio);
            _mapCropScaleDone = true;
        }

        // Scales daysOfPlanting/daysToMature/daysToRot on every loaded VegetableFieldsRecord.
        // These records live in ObjectDataStore and are shared (not per-instance), reloaded fresh
        // from disk whenever the game returns to the main menu, so we cache true originals here
        // to stay correct even if a reload doesn't fully clear ObjectDataStore.
        private static void ScaleCropFieldDays(float ratio)
        {
            var asm = System.AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
            if (asm == null)
            {
                MelonLogger.Warning("[SeasonTweaker] Assembly-CSharp not found — crop day scaling skipped.");
                return;
            }

            var storeType = asm.GetType("ObjectDataStore");
            var recordType = asm.GetType("VegetableFieldsRecord");
            if (storeType == null || recordType == null)
            {
                MelonLogger.Warning("[SeasonTweaker] ObjectDataStore/VegetableFieldsRecord not found — crop day scaling skipped.");
                return;
            }

            var getAll = storeType.GetMethod("GetAllDataRecords", BindingFlags.Public | BindingFlags.Static)
                ?.MakeGenericMethod(recordType);
            if (getAll == null)
            {
                MelonLogger.Warning("[SeasonTweaker] ObjectDataStore.GetAllDataRecords not found — crop day scaling skipped.");
                return;
            }

            var records = getAll.Invoke(null, null) as System.Collections.IEnumerable;
            if (records == null) return;

            int count = 0;
            foreach (var record in records)
            {
                if (!_originalCropDays.TryGetValue(record, out var original))
                {
                    var t0 = Traverse.Create(record);
                    original = (
                        t0.Property("daysOfPlanting").GetValue<int>(),
                        t0.Property("daysToMature").GetValue<int>(),
                        t0.Property("daysToRot").GetValue<int>()
                    );
                    _originalCropDays[record] = original;
                }

                var t = Traverse.Create(record);
                SetIfPositive(t, "daysOfPlanting", original.planting, ratio);
                SetIfPositive(t, "daysToMature", original.mature, ratio);
                SetIfPositive(t, "daysToRot", original.rot, ratio);
                count++;
            }
            MelonLogger.Msg($"[SeasonTweaker] Crop days scaled on {count} VegetableFieldsRecord entries (x{ratio:F2}).");
        }

        private static void SetIfPositive(Traverse t, string propertyName, int originalValue, float ratio)
        {
            if (originalValue <= 0) return;
            t.Property(propertyName).SetValue(Mathf.RoundToInt(originalValue * ratio));
        }

        // Patches SeasonalComponentBase.AddSeason so every seasonal window — crop planting,
        // foraging sources, wildlife, etc. — gets scaled at the single choke point they all share.
        private bool ApplySeasonPatch()
        {
            var asm = System.AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
            if (asm == null)
            {
                MelonLogger.Warning("[SeasonTweaker] Assembly-CSharp not found — season patch skipped.");
                return false;
            }
            var scbType = asm.GetType("SeasonalComponentBase");
            if (scbType == null)
            {
                MelonLogger.Warning("[SeasonTweaker] SeasonalComponentBase type not found — season patch skipped.");
                return false;
            }
            var method = AccessTools.Method(scbType, "AddSeason", new[] { typeof(int), typeof(int) });
            if (method == null)
            {
                MelonLogger.Warning("[SeasonTweaker] AddSeason method not found — season patch skipped.");
                return false;
            }
            HarmonyInstance.Patch(method,
                prefix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Prefix_AddSeason)));
            MelonLogger.Msg("[SeasonTweaker] Patched SeasonalComponentBase.AddSeason for scaling.");
            return true;
        }

        // Harmony prefix: rescales (seasonStart, seasonEnd) around the day-360 year before the
        // original method runs, so vanilla's hardcoded 78/171/265/355 boundaries stretch or
        // shrink with Days_Per_Month while keeping spring/summer/autumn/winter proportions intact.
        private static bool Prefix_AddSeason(ref int seasonStart, ref int seasonEnd)
        {
            if (_seasonRatio == 1f) return true;

            const int yearStart = 78; // TimeManager.FIRST_DAY_OF_YEAR + 1 (first day of spring)
            const int yearLen = 360;  // TimeManager.DAYS_PER_YEAR

            seasonStart = ScaleDayOfYear(seasonStart, yearStart, yearLen, _seasonRatio);
            seasonEnd = ScaleDayOfYear(seasonEnd, yearStart, yearLen, _seasonRatio);
            return true;
        }

        private static int ScaleDayOfYear(int day, int yearStart, int yearLen, float ratio)
        {
            int offset = day - yearStart;
            if (offset < 0) offset += yearLen;
            int scaled = Mathf.RoundToInt(offset * ratio) % yearLen;
            int result = yearStart + scaled;
            if (result > yearLen) result -= yearLen;
            return result;
        }

        private bool ApplyMaintenancePatch()
        {
            var asm = System.AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
            if (asm == null)
            {
                MelonLogger.Warning("[SeasonTweaker] Assembly-CSharp not found — maintenance patch skipped.");
                return false;
            }
            var agriType = asm.GetType("AgricultureManager");
            if (agriType == null)
            {
                MelonLogger.Warning("[SeasonTweaker] AgricultureManager type not found — maintenance patch skipped.");
                return false;
            }
            var getter = AccessTools.PropertyGetter(agriType, "maintenanceLengthInDays");
            if (getter == null)
            {
                MelonLogger.Warning("[SeasonTweaker] maintenanceLengthInDays getter not found — maintenance patch skipped.");
                return false;
            }
            HarmonyInstance.Patch(getter,
                postfix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Postfix_MaintenanceLengthInDays)));
            MelonLogger.Msg("[SeasonTweaker] Patched AgricultureManager.maintenanceLengthInDays for scaling.");
            return true;
        }

        private static void Postfix_MaintenanceLengthInDays(ref int __result)
        {
            if (_maintenanceRatio != 1f)
                __result = Mathf.RoundToInt(__result * _maintenanceRatio);
        }
    }
}
