# SeasonTweaker

A [MelonLoader](https://melonwiki.xyz/) mod for **Farthest Frontier** that lets you adjust the number of days per month — and therefore the length of every season. All seasonal windows, crop maturation timers, rot timers, and field maintenance durations scale automatically to match.

## Features

- **Seasonal window scaling** — all planting, harvest, foraging and wildlife season windows scale automatically on map load
- **Crop timer scaling** — `daysToMature`, `daysToRot` and `daysOfPlanting` on all crop types scale proportionally
- **Maintenance duration scaling** — field maintenance length scales so crop field upkeep stays balanced
- **Toggle-able** — set `Scale_Crop_Days = false` to keep crop timers as-is (e.g. if managed by another mod)

## Requirements

- [MelonLoader](https://melonwiki.xyz/) 0.7.0 or newer
- Farthest Frontier v1.1.2 (Mono)

> **v2.0.0 note:** Patch v1.1.x restructured the game internals SeasonTweaker relies on —
> `TimeManager.DaysInMonth` no longer exists (month/year length are compile-time constants),
> `SeasonalComponentBase` season windows are no longer plain fields, and crop day values moved
> off `Cropfield`/`CropPlanting` onto shared `VegetableFieldsRecord` data. v2.0.0 rewrites the
> mod against this new structure — v1.2.0 loads but silently does nothing on v1.1.2+.

## Installation

1. Install [MelonLoader](https://melonwiki.xyz/) for Farthest Frontier
2. Drop `SeasonTweaker.dll` into the `Mods` folder
3. Launch the game once — config is created at `UserData/SeasonTweaker.cfg`
4. Edit the config and reload your map

## Configuration

`UserData/SeasonTweaker.cfg`:

```ini
[SeasonTweaker]
Days_Per_Month = 30       ; Days per month (vanilla = 30). Year = Days_Per_Month × 12.
Scale_Crop_Days = true    ; Scale crop maturation, rot, and maintenance timers proportionally.
```

**Popular values:**

| Days_Per_Month | Season length | Year length |
|:--------------:|:-------------:|:-----------:|
| 30             | 90 days       | 360 days (vanilla) |
| 60             | 180 days      | 720 days    |
| 90             | 270 days      | 1080 days   |

Changes take effect after reloading the map.

## Compatibility

| Mod | Status |
|-----|--------|
| [VC_ConfigurableCropFields](https://www.nexusmods.com/farthestfrontier/mods/67) | ✅ Fully compatible — SeasonTweaker loads after VC (`MelonPriority = -1`) and scales VC's configured values correctly |
| Other mods that do not touch `SeasonalComponentBase.AddSeason`, `VegetableFieldsRecord`, or `AgricultureManager.maintenanceLengthInDays` | ✅ Compatible |

## Building from Source

Requires .NET SDK and the game installed at the path configured in `SeasonTweaker.csproj`.

```
dotnet build -c Release
```

Output: `<GameDir>/Mods/SeasonTweaker.dll`
