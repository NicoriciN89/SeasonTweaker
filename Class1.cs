using HarmonyLib;
using MelonLoader;
using System.Collections.Generic;
using UnityEngine;

[assembly: MelonInfo(typeof(SeasonTweakerMod.SeasonTweaker), "SeasonTweaker", "2.1.0", "NicoriciN89")]
[assembly: MelonGame("Crate Entertainment", "Farthest Frontier")]

namespace SeasonTweakerMod
{
    public class SeasonTweaker : MelonMod
    {
        private const string PREF_CATEGORY = "SeasonTweaker";
        private const int VANILLA_DAYS = 30;
        private const int MAX_DAYS = 360;

        private static MelonPreferences_Entry<int>? _entry;
        private static MelonPreferences_Entry<bool>? _scaleCropDaysEntry;

        // Real ratio applied to secondsPerDay on the current map. It can differ slightly from
        // Days_Per_Month / 30 because the game stores secondsPerDay as an int.
        private static float _appliedRatio = 1f;

        // Scale_Crop_Days = false, read once per map so a live config change can't apply halfway.
        private static bool _keepVanillaCropSpeed;
        private static bool _cropDaysAppliedBeforeSaveLoad;
        private static bool _scheduleExtensionLogged;

        // Unscaled and last-written days per owner and field, for the current map only. A changed
        // value means another mod wrote it, so it isn't mistaken for our own earlier write.
        // Crop records are safe to start over each map: all of the game's unload paths call
        // ObjectDataStore.Clear(), and AgricultureManager is created with the map.
        private static readonly Dictionary<(object owner, string field), (int original, int written)> _scaledDays =
            new Dictionary<(object owner, string field), (int original, int written)>();

        // VC_ConfigurableCropFields (and possibly other crop-config mods) don't apply their
        // settings on scene init — they poll in OnUpdate() and write once GameManager appears.
        // So crop days are applied again a grace period after that, on top of whatever they wrote.
        private bool _mapCropScalePending;
        private int _framesSinceGameManagerSeen;
        private const int CROP_SCALE_DELAY_FRAMES = 30;

        private static readonly Dictionary<string, (string daysPerMonth, string scaleCropDays)> _descriptions =
            new Dictionary<string, (string, string)>
        {
            ["English"]               = ("Season length: 30 = vanilla, 60 = twice as long. Max 360. Applies after reloading the map.",
                                         "On: crops keep their share of the season. Off: crops keep vanilla speed and finish earlier in longer seasons. Applies after reloading the map."),
            ["Russian"]               = ("Длина сезонов: 30 = ваниль, 60 = вдвое дольше. Максимум 360. Применяется после перезагрузки карты.",
                                         "Вкл.: посевы занимают ту же долю сезона. Выкл.: посевы растут с обычной скоростью и при длинных сезонах созревают раньше. Применяется после перезагрузки карты."),
            ["Ukrainian"]             = ("Тривалість сезонів: 30 = стандарт, 60 = удвічі довше. Максимум 360. Застосовується після перезавантаження карти.",
                                         "Увімк.: посіви займають ту саму частку сезону. Вимк.: посіви ростуть зі звичайною швидкістю і за довгих сезонів дозрівають раніше. Застосовується після перезавантаження карти."),
            ["German"]                = ("Jahreszeitenlänge: 30 = Standard, 60 = doppelt so lang. Max. 360. Gilt nach dem Neuladen der Karte.",
                                         "An: Feldfrüchte behalten ihren Anteil an der Jahreszeit. Aus: Feldfrüchte behalten die normale Geschwindigkeit und reifen in langen Jahreszeiten früher. Gilt nach dem Neuladen der Karte."),
            ["French"]                = ("Durée des saisons : 30 = normal, 60 = deux fois plus long. Max. 360. S'applique après le rechargement de la carte.",
                                         "Activé : les cultures gardent leur part de la saison. Désactivé : elles gardent leur vitesse normale et mûrissent plus tôt si les saisons sont longues. S'applique après le rechargement de la carte."),
            ["Spanish"]               = ("Duración de las estaciones: 30 = normal, 60 = el doble. Máx. 360. Se aplica al recargar el mapa.",
                                         "Activado: los cultivos mantienen su parte de la estación. Desactivado: mantienen la velocidad normal y maduran antes en estaciones largas. Se aplica al recargar el mapa."),
            ["Italian"]               = ("Durata delle stagioni: 30 = normale, 60 = il doppio. Max 360. Si applica dopo aver ricaricato la mappa.",
                                         "Attivo: le colture mantengono la loro parte di stagione. Disattivo: mantengono la velocità normale e maturano prima nelle stagioni lunghe. Si applica dopo aver ricaricato la mappa."),
            ["Portuguese"]            = ("Duração das estações: 30 = normal, 60 = o dobro. Máx. 360. Aplica-se ao recarregar o mapa.",
                                         "Ligado: as plantações mantêm a sua parte da estação. Desligado: mantêm a velocidade normal e amadurecem mais cedo em estações longas. Aplica-se ao recarregar o mapa."),
            ["Polish"]                = ("Długość pór roku: 30 = standard, 60 = dwa razy dłużej. Maks. 360. Działa po ponownym wczytaniu mapy.",
                                         "Wł.: uprawy zajmują tę samą część pory roku. Wył.: uprawy rosną w normalnym tempie i przy długich porach roku dojrzewają wcześniej. Działa po ponownym wczytaniu mapy."),
            ["Czech"]                 = ("Délka ročních období: 30 = standard, 60 = dvakrát déle. Max. 360. Platí po opětovném načtení mapy.",
                                         "Zap.: plodiny zabírají stejnou část období. Vyp.: plodiny rostou normální rychlostí a v dlouhých obdobích dozrají dříve. Platí po opětovném načtení mapy."),
            ["Swedish"]               = ("Årstidernas längd: 30 = standard, 60 = dubbelt så lång. Max 360. Gäller efter att kartan laddats om.",
                                         "På: grödor behåller sin andel av årstiden. Av: grödor behåller normal hastighet och mognar tidigare under långa årstider. Gäller efter att kartan laddats om."),
            ["Chinese (Simplified)"]  = ("季节长度：30 = 原版，60 = 两倍长。最大 360。重新加载地图后生效。",
                                         "开：作物占季节的比例不变。关：作物保持原版速度，季节较长时会更早成熟。重新加载地图后生效。"),
            ["Chinese (Traditional)"] = ("季節長度：30 = 原版，60 = 兩倍長。最大 360。重新載入地圖後生效。",
                                         "開：作物佔季節的比例不變。關：作物保持原版速度，季節較長時會更早成熟。重新載入地圖後生效。"),
            ["Japanese"]              = ("季節の長さ：30 = 標準、60 = 2倍。最大360。マップの再読み込み後に適用されます。",
                                         "オン：作物が季節に占める割合は変わりません。オフ：作物は標準の速度のままで、季節が長いと早く実ります。マップの再読み込み後に適用されます。"),
            ["Korean"]                = ("계절 길이: 30 = 기본, 60 = 2배. 최대 360. 맵을 다시 불러온 후 적용됩니다.",
                                         "켜짐: 작물이 계절에서 차지하는 비율이 유지됩니다. 꺼짐: 작물이 기본 속도를 유지하며 계절이 길면 더 일찍 익습니다. 맵을 다시 불러온 후 적용됩니다."),
        };

        public override void OnInitializeMelon()
        {
            var cat = MelonPreferences.CreateCategory(PREF_CATEGORY);
            cat.SetFilePath("UserData/SeasonTweaker.cfg");
            var descriptions = GetDescriptions();
            _entry = cat.CreateEntry("Days_Per_Month", VANILLA_DAYS,
                display_name: "Days Per Month",
                description: descriptions.daysPerMonth);
            _scaleCropDaysEntry = cat.CreateEntry("Scale_Crop_Days", true,
                display_name: "Scale Crop Days",
                description: descriptions.scaleCropDays);
            // Write defaults only on first launch; no disk I/O on subsequent starts
            if (!System.IO.File.Exists("UserData/SeasonTweaker.cfg"))
                cat.SaveToFile();
            MelonLogger.Msg($"[SeasonTweaker] Days_Per_Month = {_entry.Value}, Scale_Crop_Days = {_scaleCropDaysEntry.Value}");

            // Must be patched before the first map loads, since these all run during map load.
            ApplyDayLengthPatch();
            ApplySaveLoadPatches();
            ApplyLanguagePatch();
        }

        // OnInitializeMelon runs before I2Loc is fully initialized, hence the PlayerPrefs fallback.
        private static (string daysPerMonth, string scaleCropDays) GetDescriptions()
        {
            string lang = I2.Loc.LocalizationManager.CurrentLanguage;
            if (string.IsNullOrEmpty(lang))
                lang = PlayerPrefs.GetString("currentLanguage", "English");
            return _descriptions.TryGetValue(lang, out var text) ? text : _descriptions["English"];
        }

        // The options menu sets I2Loc's CurrentLanguage directly, and the game also sets it during startup.
        private void ApplyLanguagePatch()
        {
            var setter = AccessTools.PropertySetter(typeof(I2.Loc.LocalizationManager), "CurrentLanguage");
            if (setter == null)
            {
                MelonLogger.Warning("[SeasonTweaker] CurrentLanguage setter not found — descriptions won't follow the game language.");
                return;
            }
            HarmonyInstance.Patch(setter,
                postfix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Postfix_LanguageChanged)));
        }

        private static void Postfix_LanguageChanged()
        {
            if (_entry == null || _scaleCropDaysEntry == null) return;

            var descriptions = GetDescriptions();
            _entry.Description = descriptions.daysPerMonth;
            _scaleCropDaysEntry.Description = descriptions.scaleCropDays;
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            if (sceneName != "Map") return;

            _scaledDays.Clear();
            _keepVanillaCropSpeed = _scaleCropDaysEntry?.Value == false;
            _cropDaysAppliedBeforeSaveLoad = false;
            _scheduleExtensionLogged = false;
            _mapCropScalePending = _keepVanillaCropSpeed && _entry?.Value != VANILLA_DAYS;
            _framesSinceGameManagerSeen = 0;
        }

        public override void OnUpdate()
        {
            if (!_mapCropScalePending) return;

            var gameManager = UnitySingleton<GameManager>.Instance;
            if (gameManager == null || gameManager.timeManager == null || gameManager.agricultureManager == null) return;

            _framesSinceGameManagerSeen++;
            if (_framesSinceGameManagerSeen < CROP_SCALE_DELAY_FRAMES) return;
            _mapCropScalePending = false;

            ApplyCropDays();
        }

        // Day-based timers already stretch along with the day, which is what
        // Scale_Crop_Days = true asks for. Keeping vanilla speed means dividing them back.
        private static void ApplyCropDays()
        {
            if (!_keepVanillaCropSpeed || _appliedRatio == 1f) return;

            float factor = 1f / _appliedRatio;
            ScaleCropFieldDays(factor);
            ScaleMaintenanceDays(factor);
        }

        // Scales daysOfPlanting/daysToMature/daysToRot on every loaded VegetableFieldsRecord.
        // These records live in ObjectDataStore and are shared (not per-instance).
        private static void ScaleCropFieldDays(float factor)
        {
            int count = 0;
            foreach (var record in ObjectDataStore.GetAllDataRecords<VegetableFieldsRecord>())
            {
                var t = Traverse.Create(record);
                ScaleOwnedDays(record, t.Property("daysOfPlanting"), "daysOfPlanting", factor);
                ScaleOwnedDays(record, t.Property("daysToMature"), "daysToMature", factor);
                ScaleOwnedDays(record, t.Property("daysToRot"), "daysToRot", factor);
                count++;
            }
            MelonLogger.Msg($"[SeasonTweaker] Crop days set to x{factor:F2} on {count} VegetableFieldsRecord entries.");
        }

        private static void ScaleMaintenanceDays(float factor)
        {
            var agriculture = UnitySingleton<GameManager>.Instance?.agricultureManager;
            if (agriculture == null) return;

            var field = Traverse.Create(agriculture).Field("_maintenanceLengthInDays");
            if (!field.FieldExists())
            {
                MelonLogger.Warning("[SeasonTweaker] _maintenanceLengthInDays not found — maintenance scaling skipped.");
                return;
            }
            ScaleOwnedDays(agriculture, field, "_maintenanceLengthInDays", factor);
        }

        private static void ScaleOwnedDays(object owner, Traverse member, string fieldName, float factor)
        {
            int current = member.GetValue<int>();
            var key = (owner, fieldName);
            if (!_scaledDays.TryGetValue(key, out var days) || days.written != current)
                days.original = current;
            if (days.original <= 0) return;

            days.written = System.Math.Max(1, Mathf.RoundToInt(days.original * factor));
            member.SetValue(days.written);
            _scaledDays[key] = days;
        }

        // As of Farthest Frontier v1.1.x, DAYS_PER_MONTH/DAYS_PER_YEAR/season-boundary days are
        // compile-time constants inlined all over the game, so the calendar itself can't change.
        // Seasons can only get longer by making each day last longer: TimeManager.secondsPerDay
        // drives the date, and day/month-based timers and rates are derived from it.
        private void ApplyDayLengthPatch()
        {
            var awake = AccessTools.Method(typeof(TimeManager), "Awake");
            if (awake == null || AccessTools.Field(typeof(TimeManager), "secondsPerDay") == null)
            {
                MelonLogger.Warning("[SeasonTweaker] TimeManager.Awake/secondsPerDay not found — mod is inactive.");
                return;
            }
            HarmonyInstance.Patch(awake,
                prefix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Prefix_TimeManagerAwake)));
            MelonLogger.Msg("[SeasonTweaker] Patched TimeManager.Awake for day length.");
        }

        // The field is written directly because a Harmony patch on the tiny SECONDS_PER_DAY getter
        // can be bypassed by JIT inlining. It's a fresh serialized value on each new TimeManager,
        // isn't stored in saves, and this runs before anything can read it from this instance.
        private static void Prefix_TimeManagerAwake(TimeManager __instance)
        {
            var field = Traverse.Create(__instance).Field("secondsPerDay");
            int baseSeconds = field.GetValue<int>();
            int daysPerMonth = Mathf.Clamp(_entry?.Value ?? VANILLA_DAYS, 1, MAX_DAYS);
            int seconds = System.Math.Max(1, Mathf.RoundToInt((float)baseSeconds * daysPerMonth / VANILLA_DAYS));

            _appliedRatio = (float)seconds / baseSeconds;
            if (seconds == baseSeconds) return;

            field.SetValue(seconds);
            MelonLogger.Msg($"[SeasonTweaker] Day length {baseSeconds}s -> {seconds}s: seasons x{_appliedRatio:F2} " +
                            $"(equivalent to Days_Per_Month = {Mathf.RoundToInt(VANILLA_DAYS * _appliedRatio)}).");
        }

        // When a save loads, CropYearSchedule.Load clears a field's whole schedule and destroys its
        // growing crops if any saved item is shorter than the current crop days. That would happen
        // on a config change, on saves from 2.0.x, or if crop days were still unscaled at that point.
        private void ApplySaveLoadPatches()
        {
            var loadArgs = new[] { typeof(ES2Reader), typeof(Cropfield) };
            var scheduleLoad = AccessTools.Method(typeof(CropYearSchedule), "Load", loadArgs);
            var plantingLoad = AccessTools.Method(typeof(CropfieldPlantingScheduledItem), "Load", loadArgs);
            var workLoad = AccessTools.Method(typeof(CropfieldWorkScheduledItem), "Load", loadArgs);
            if (scheduleLoad == null || plantingLoad == null || workLoad == null)
            {
                MelonLogger.Warning("[SeasonTweaker] Crop schedule Load methods not found — schedule protection skipped.");
                return;
            }
            HarmonyInstance.Patch(scheduleLoad,
                prefix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Prefix_CropYearScheduleLoad)));
            HarmonyInstance.Patch(plantingLoad,
                postfix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Postfix_PlantingItemLoad)));
            HarmonyInstance.Patch(workLoad,
                postfix: new HarmonyMethod(typeof(SeasonTweaker), nameof(Postfix_WorkItemLoad)));
            MelonLogger.Msg("[SeasonTweaker] Patched crop schedule loading.");
        }

        // Loaded items read crop days right away, so they must already be scaled by now.
        private static void Prefix_CropYearScheduleLoad()
        {
            if (_cropDaysAppliedBeforeSaveLoad) return;
            _cropDaysAppliedBeforeSaveLoad = true;
            ApplyCropDays();
        }

        private static void Postfix_PlantingItemLoad(CropfieldPlantingScheduledItem __instance)
        {
            var record = ObjectDataStore.GetDataRecord<VegetableFieldsRecord>(__instance.recordName);
            if (record != null)
                ExtendScheduledDays(__instance, record.daysOfPlanting + record.daysToMature + record.daysToRot);
        }

        private static void Postfix_WorkItemLoad(CropfieldWorkScheduledItem __instance)
        {
            var agriculture = UnitySingleton<GameManager>.Instance?.agricultureManager;
            if (agriculture != null)
                ExtendScheduledDays(__instance, agriculture.maintenanceLengthInDays);
        }

        // Extending is safe because a field runs one item at a time: if this one now overlaps the
        // next, the next simply starts late, or is marked as failed for the year if it's too late.
        private static void ExtendScheduledDays(object item, int requiredDays)
        {
            var scheduledDays = Traverse.Create(item).Property("scheduledDays");
            int savedDays = scheduledDays.GetValue<int>();
            if (savedDays >= requiredDays) return;

            scheduledDays.SetValue(requiredDays);
            if (_scheduleExtensionLogged) return;
            _scheduleExtensionLogged = true;
            MelonLogger.Msg($"[SeasonTweaker] Saved crop schedule is shorter than current crop days (e.g. {savedDays} < {requiredDays}): " +
                            "extending it to keep the fields' schedules and crops.");
        }
    }
}
