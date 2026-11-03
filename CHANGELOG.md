# Changelog

## 2.1.0

- **Fixed: seasons did not actually get longer.** The calendar is hardcoded in the game, so 2.0.x only moved season windows around it and slowed crops down. The mod now changes the length of a day (`TimeManager.secondsPerDay`), which lengthens the seasons themselves.
- **Fixed: scrambled season windows.** The mod no longer changes foraging, wildlife and crop season windows. With `Days_Per_Month = 60`, 2.0.x moved autumn foraging into spring and summer.
- **Fixed: crops could run out of season.** 2.0.x doubled crop timers at `Days_Per_Month = 60` while the season stayed the same length.
- **Fixed: field schedules and growing crops could be wiped when loading a save** after changing settings or updating from 2.0.x. Saved schedule items that are too short are now extended during loading. The next item on that field may start late or fail for that year.
- `Days_Per_Month` now has a maximum of 360. Day length is a whole number of seconds, so the result is rounded (multiples of 15 are exact), and the log shows the value applied.
- `Scale_Crop_Days = false` now means crops keep their vanilla real-time speed. Crop days are now applied before a save's field schedules load.
- Saves played on 2.0.x with `Days_Per_Month` other than 30 may keep wrong foraging windows and over-long field schedules. See the README.
- Setting descriptions are now short and shown in the game's current language.
- Author name changed to NicoriciN89.
