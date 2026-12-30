# Whisperglass changelog

[Installation and commands](README.md) · [GitHub releases](https://github.com/SableBluhsom/Whisperglass-Releases/releases)

## 1.0.8

- Updated the Dalamud listing to highlight scene recording, searchable chat history, and personalized alerts.

## 1.0.7

- Release builds now omit embedded debug symbols and local build paths. Update to replace the previous plugin binary. Settings and archives are unchanged.

## 1.0.6

- Only keywords with Alert enabled play sounds by default. Ordinary target messages, mentions, priority speakers and scene posts stay silent unless a keyword matches.

## 1.0.5

- Your own messages now trigger matching name and keyword alerts by default. Turn this off in /wg resonance. Added Gold in slot 35. Renamed Warcraft 338 to Fairy Laugh and Warcraft 339 to Sexy Fairy. Existing alerts keep their sounds.

## 1.0.4

- Fixed an audio library conflict that could prevent previews and alerts from playing when multiple plugins used Windows audio. All 34 sound slots and saved choices are unchanged.

## 1.0.3

- Added Tnk Tnk Psh in slot 34. Existing sound assignments stay the same.

## 1.0.2

- Added Finish Her, Additional Pylons, Additional Supply Depots, and Boy in slots 30 through 33. Existing sound assignments stay the same.

## 1.0.1

- Choose and preview separate sounds for mentions, nicknames, phrases, speakers, target messages, and scenes.
- Added 13 custom clips and replaced the 16 system sounds with original tones in the same numbered slots.
- Alerts follow FFXIV’s Master and Sound Effects volume and mute settings. Playback runs off the game thread.

## 1.0.0

- Added a Dalamud repository for installation and updates. Simplified the Settings footer and reorganized the documentation.
- Reduced offscreen drawing in history and search, wrapped filtered messages, and added per-window performance measurements.

## Earlier development builds

| Version | Changes |
| --- | --- |
| 0.7.2 | Added conversation presets, per-window channel filters, and shortcuts to unread messages. |
| 0.7.1 | Added saved searches, message context, session breaks, favorites, recent readers, and character note shortcuts. |
| 0.7.0.3 | Added partial-name lookup and `/wg history`. Separated player history, message search, and archive management. |
| 0.7.0.2 | Opened player history in separate read-only windows and clarified how to pause a scene. |
| 0.7.0.1 | Added tooltips for imports, retention, backups, recovery, scene controls, and opacity. |
| 0.7.0 | Added verified backups, recovery to a separate folder, and interrupted scene reminders. Improved archive performance and duplicate detection. |
| 0.6.5 | Added participant locking, main window opacity controls, and bulk Snooper import. |
| 0.6.4 | Allowed offline players to join a conversation from the archive. |
| 0.6.3 | Added participant removal without targeting, undo for pinned conversations, and temporary target dismissal. |
| 0.6.2 | Kept self toggles in the current window, separated close actions, and added per-speaker styling in groups. |
| 0.6.1 | Restored the **+** button and added self shortcuts, color brightness, and per-character opacity. |
| 0.6.0 | Introduced the Vesperglass theme, compact controls, and independent reading settings for pins. |
| 0.5.0 | Introduced Resonance alerts, in-character and out-of-character filters, and session activity tracking. |
| 0.4.2 | Moved archive work off the game thread, cached group conversations, and added performance diagnostics. |
| 0.4.1 | Added channel selection for each scene. |
| 0.4.0 | Introduced Silent Scribe with named scenes, participants, character notes, and joined multi-post replies. |
| 0.3.2 | Added character and date filters, import previews, and message limits. |
| 0.3.1 | Added a folder browser and separate archive storage under Documents. |
| 0.3.0 | Introduced the searchable local archive, read-only import, linked names, bookmarks, notes, and retention. |
| 0.2.0 | Added character styling and unread indicators to group and target windows. |
| 0.1.0 | Established separate Whisperglass commands, settings, and window identities. |
