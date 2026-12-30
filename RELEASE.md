# Whisperglass 1.0.0

Whisperglass is a Dalamud API 15 plugin for following conversations, recording roleplay scenes and searching your local chat archive. It is an independent GPLv3 derivative of Snooper.

## Installation and upgrades

1. Open `/xlsettings` and go to **Experimental → Custom Plugin Repositories**.
2. Paste the URL below, click **+**, enable the repository, and save.
3. Open `/xlplugins`, search for **Whisperglass**, and install it. Use `/wg` while logged in and out of combat.

```text
https://raw.githubusercontent.com/SableBluhsom/Whisperglass-Releases/main/repo.json
```

If you already have a development copy, pause any active recording, verify a backup with `/wg perf`, and disable the development copy before installing. Keep your archive and settings.

### Manual installation

Download **latest.zip** from this release. Extract it to a dedicated folder and register **Whisperglass.dll** as a Dalamud development plugin. Keep all six files together. Open the main window with `/wg` or `/whisperglass`.

When upgrading, pause any active scene and verify a backup in `/wg perf`. Unload Whisperglass before replacing the plugin files. Keep your configuration and archive. Reload the plugin and resume your scene. You do not need to import Snooper again.

Chat history, notes and backups are stored locally without encryption. Saved searches and favorites are kept in your plugin configuration. Keep those files private.

## What's new

- The refreshed 1.0.0 download includes the simplified Settings footer and revised documentation. If you installed the earlier 1.0.0 build, reinstall to pick up these changes. The version number is unchanged.
- Open **History** or type `/wg history` followed by a partial name. Find messages in a read-only history, open recent players and save favorites.
- In **Message search**, combine channel, dates, character, keyword and bookmarks. Save a search for reuse. **Context** opens nearby messages in the same channel, with the selected line highlighted.
- In **Menu**, save conversation presets, choose a channel for just that window and jump to unread pins. Loading a preset replaces the current speakers and channel. Loading one in the main chat locks the participants.
- **Notes** in the player directory opens the character note editor in Silent Scribe. Starting a scene remains an explicit action.

## Performance and validation

- History and message search skip offscreen rows. Search formats a page once on the archive worker. Conversation text is cached and filter highlights wrap independently in each window.
- Run `/wg profile` with the windows you want to measure. Review the local Dalamud log after 600 frames or open `/wg perf` to see the latest breakdown.
- The core suite passed 196 checks. A synthetic million-message archive passed backup verification during 500 queued writes and a subsequent stress run with zero rejected writes.
- In two paired Windows offscreen runs, median frame cost with the main chat, two pins, a history reader and 50 search results fell from 0.744 and 0.732 ms to 0.399 and 0.418 ms respectively. Each sample used 300 frames after warmup. These are elapsed timings on one machine with simulated game services. They vary with system load. A separate validation run reached 0.781 ms for the same layout.
- The live main window drew 16 rows per frame over frames 301 through 600. Median draw time was 0.168 ms, p95 was 0.201 ms and peak was 0.351 ms. The first draw at reload took 111 ms.
- The offscreen tests exercise both chat commands, partial-name history, pin filters, unread navigation, presets, saved searches, notes, Party and Yell recording, pause, reload and scrolling at 100%, 125% and 150% UI scale.

## Known limitations

The first draw after reload can briefly hitch. `/wg profile` runs silently. Open `/wg perf` after 600 frames to see the results. Some interactions were tested with simulated game services, including multi-window navigation and recording. Live testing covered plugin loading and main-window performance.

## Rollback

Unload Whisperglass before changing plugin files. Preserve the entire archive folder and the current plugin configuration. Restore the previous plugin files together, then reload. Never replace an active database or combine an older database with a newer journal. No database format migration is required for this candidate.
