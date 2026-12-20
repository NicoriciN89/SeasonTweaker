# SeasonTweaker

A [MelonLoader](https://melonwiki.xyz/) mod for **Farthest Frontier** that changes how long every season lasts by making each in-game day longer or shorter. The calendar, season windows, crop timers and monthly food and fuel use all stay in step.

## Features

- **Longer or shorter seasons** — `Days_Per_Month = 60` makes the whole year take twice as long in real time
- **Crops stay in proportion** — crops and field maintenance take the same share of the season as in vanilla
- **Optional faster crops** — set `Scale_Crop_Days = false` to keep vanilla real-time crop speed, so crops finish earlier in a longer season

## How it works

Since game patch v1.1.x, month and year length and the season boundaries are compile-time constants, so the calendar always shows 30-day months and 360-day years. SeasonTweaker changes `TimeManager.secondsPerDay` instead (vanilla: 8 seconds). `Days_Per_Month` is kept as the setting name and means "the season length you would get from this many vanilla-speed days per month".

With longer seasons, villagers get more real time to work per season, while food, water and fuel are still used per month. The game therefore gets easier as seasons get longer, and harder as they get shorter.

## Requirements

- [MelonLoader](https://melonwiki.xyz/) 0.7.0 or newer
- Farthest Frontier v1.1.2a (Mono)

## Installation

1. Install [MelonLoader](https://melonwiki.xyz/) for Farthest Frontier
2. Drop `SeasonTweaker.dll` into the `Mods` folder
3. Launch the game once — config is created at `UserData/SeasonTweaker.cfg`
4. Edit the config and reload your map

## Configuration

`UserData/SeasonTweaker.cfg`:

```ini
[SeasonTweaker]
Days_Per_Month = 30       ; Vanilla = 30, maximum 360. Day length is a whole number of seconds, so the result is rounded (multiples of 15 are exact).
Scale_Crop_Days = true    ; true = crops keep their share of the season. false = crops keep vanilla real-time speed.
```

| Days_Per_Month | Seconds per day at 1x speed | Real time per year at 1x speed |
|:--------------:|:---------------------------:|:------------------------------:|
| 15             | 4 s                         | 24 min                         |
| 30             | 8 s (vanilla)               | 48 min                         |
| 60             | 16 s                        | 96 min                         |
| 90             | 24 s                        | 144 min                        |

Changes take effect after reloading the map.

## Existing saves

You can change the settings on an existing save. The game normally clears a field's schedule and destroys its growing crops when a saved schedule item is shorter than the current crop days, so SeasonTweaker extends such items while the save loads. On a tightly planned field, the next item may then start late or fail for that year. Check your field schedules after changing settings.

### Saves from 2.0.0 and 2.0.1

Those versions did not lengthen seasons. With `Days_Per_Month` other than 30, they changed saved games in two ways, which this version cannot fully undo:

- **Foraging seasons:** season windows were shifted, and windows on foraging sources were written to the save and shifted again on each load. If foraging seasons look wrong in such a save, start a new game.
- **Field schedules:** with a value above 30, saved schedule items stay longer than they need to be until you plan the field again.

Saves played with `Days_Per_Month = 30` are not affected.

## Compatibility

### VC_ConfigurableCropFields

VC writes absolute `daysToMature` / `daysToRot` / `daysOfPlanting` / maintenance values. They are in days, so with `Scale_Crop_Days = true` they stretch along with the day and nothing else is needed. With `Scale_Crop_Days = false`, SeasonTweaker adjusts them before a save's field schedules load, then again a short grace period after `GameManager` appears, so it works from the values VC wrote last.

| Mod | Status |
|-----|--------|
| [VC_ConfigurableCropFields](https://www.nexusmods.com/farthestfrontier/mods/67) | Designed to be compatible — see above |
| Other mods that do not change `TimeManager.secondsPerDay` | Compatible by design |

## Building from Source

Requires the .NET SDK. Keep the sources in `<GameDir>/Source/SeasonTweaker`, or set `GameDir` in `SeasonTweaker.csproj`.

```
dotnet build -c Release
```

Output: `<GameDir>/Mods/SeasonTweaker.dll`
