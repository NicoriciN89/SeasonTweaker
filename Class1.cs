using HarmonyLib;
using MelonLoader;
using System.Linq;
using UnityEngine;

[assembly: MelonInfo(typeof(SeasonTweakerMod.SeasonTweaker), "SeasonTweaker", "1.2.0", "Modder")]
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

        // Maintenance Harmony patch state
        private static float _maintenanceRatio = 1f;
        private bool _maintenancePatchApplied;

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
                description: "Scale crop daysToMature, daysToRot and CropFieldMaintenance.maintenanceLengthInDays " +
                             "proportionally to Days_Per_Month. Runs after VC_ConfigurableCropFields, so it scales " +
                             "VC values correctly. Set false to keep crop days unscaled (absolute, as set by VC). " +
                             "/ Масштабировать дни созревания, гниения и техобслуживания пропорционально Days_Per_Month. " +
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
            bool doScale = _scaleCropDaysEntry?.Value == true && daysPerMonth != VANILLA_DAYS;

            // Update maintenance scaling ratio every map load; apply Harmony patch once.
            // The postfix on CropFieldMaintenance.get_maintenanceLengthInDays runs after
            // VC_ConfigurableCropFields (MelonPriority -1), so it scales the VC value.
            _maintenanceRatio = doScale ? ratio : 1f;
            if (!_maintenancePatchApplied)
                _maintenancePatchApplied = ApplyMaintenancePatch();

            if (daysPerMonth == VANILLA_DAYS) return;

            // Patch TimeManager.DaysInMonth
            var tm = UnitySingleton<TimeManager>.Instance;
            if (tm != null)
            {
                var f = Traverse.Create(tm).Field("DaysInMonth");
                if (f.FieldExists())
                {
                    f.SetValue(daysPerMonth);
                    MelonLogger.Msg($"[SeasonTweaker] TimeManager.DaysInMonth set to {daysPerMonth}");
                }
                else
                    MelonLogger.Warning("[SeasonTweaker] DaysInMonth field not found on TimeManager.");
            }

            // Scale all SeasonalComponentBase season windows
            var allScb = Object.FindObjectsOfType<SeasonalComponentBase>();
            int count = 0;
            foreach (var scb in allScb)
            {
                var t = Traverse.Create(scb);
                ScaleField(t, "startingDayInclusive", ratio);
                ScaleField(t, "endingDayInclusive", ratio);
                ScaleField(t, "legacyStartingDayInclusive", ratio);
                ScaleField(t, "legacyEndingDayInclusive", ratio);
                count++;
            }
            MelonLogger.Msg($"[SeasonTweaker] Scaled {count} SeasonalComponentBase instances x{ratio:F2}");

            // Scale crop maturation/rot days — compatible with VC_ConfigurableCropFields.
            // SeasonTweaker has priority -1, so VC has already applied its values by now.
            if (doScale)
                ScaleCropFieldDays(ratio);
        }

        private static void ScaleCropFieldDays(float ratio)
        {
            var asm = System.AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
            if (asm == null)
            {
                MelonLogger.Warning("[SeasonTweaker] Assembly-CSharp not found — crop day scaling skipped.");
                return;
            }

            int cfCount = 0, cpCount = 0;

            // Scale daysToMature and daysToRot on all Cropfield instances
            var cropfieldType = asm.GetType("Cropfield");
            if (cropfieldType != null)
            {
                foreach (var obj in Object.FindObjectsOfType(cropfieldType))
                {
                    var t = Traverse.Create(obj);
                    ScaleIntProperty(t, "daysToMature", ratio);
                    ScaleIntProperty(t, "daysToRot", ratio);
                    cfCount++;
                }
            }
            else
                MelonLogger.Warning("[SeasonTweaker] Cropfield type not found — daysToMature/daysToRot scaling skipped.");

            // Scale daysOfPlanting on all CropPlanting instances.
            // Guard: FindObjectsOfType throws ArgumentException for non-UnityEngine.Object types.
            var cropPlantingType = asm.GetType("CropPlanting");
            if (cropPlantingType != null && typeof(Object).IsAssignableFrom(cropPlantingType))
            {
                foreach (var obj in Object.FindObjectsOfType(cropPlantingType))
                {
                    var t = Traverse.Create(obj);
                    ScaleIntProperty(t, "daysOfPlanting", ratio);
                    cpCount++;
                }
            }
            else if (cropPlantingType != null)
                MelonLogger.Msg("[SeasonTweaker] CropPlanting is not a UnityEngine.Object — daysOfPlanting scaling skipped (not a MonoBehaviour).");

            MelonLogger.Msg($"[SeasonTweaker] Crop days scaled: {cfCount} Cropfield, {cpCount} CropPlanting (x{ratio:F2}).");
        }

        // Applies a Harmony postfix on CropFieldMaintenance.get_maintenanceLengthInDays once.
        // The postfix multiplies the returned value by _maintenanceRatio (updated each map load).
        private bool ApplyMaintenancePatch()
        {
            var asm = System.AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "Assembly-CSharp");
            if (asm == null)
            {
                MelonLogger.Warning("[SeasonTweaker] Assembly-CSharp not found — maintenance patch skipped.");
                return false;
            }
            var maintType = asm.GetType("CropFieldMaintenance");
            if (maintType == null)
            {
                MelonLogger.Warning("[SeasonTweaker] CropFieldMaintenance type not found — maintenance patch skipped.");
                return false;
            }
            var getter = AccessTools.PropertyGetter(maintType, "maintenanceLengthInDays");
            if (getter == null)
            {
                MelonLogger.Warning("[SeasonTweaker] maintenanceLengthInDays getter not found — maintenance patch skipped.");
                return false;
            }
            HarmonyInstance.Patch(getter,
                postfix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Postfix_MaintenanceLengthInDays)));
            MelonLogger.Msg("[SeasonTweaker] Patched CropFieldMaintenance.maintenanceLengthInDays for scaling.");
            return true;
        }

        // Harmony postfix: scales the returned maintenance length by the active ratio.
        private static void Postfix_MaintenanceLengthInDays(ref int __result)
        {
            if (_maintenanceRatio != 1f)
                __result = Mathf.RoundToInt(__result * _maintenanceRatio);
        }

        private static void ScaleIntProperty(Traverse t, string name, float ratio)
        {
            // Try as property first (C# auto-property), then as raw field
            var prop = t.Property(name);
            if (prop.PropertyExists())
            {
                int v = prop.GetValue<int>();
                if (v > 0) prop.SetValue(Mathf.RoundToInt(v * ratio));
                return;
            }
            var field = t.Field(name);
            if (field.FieldExists())
            {
                int v = field.GetValue<int>();
                if (v > 0) field.SetValue(Mathf.RoundToInt(v * ratio));
            }
        }

        private static void ScaleField(Traverse t, string name, float ratio)
        {
            var f = t.Field(name);
            if (!f.FieldExists()) return;
            int v = f.GetValue<int>();
            if (v == 0) return;
            f.SetValue(Mathf.RoundToInt(v * ratio));
        }
    }
}
