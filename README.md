# Whisperglass

An elegant roleplay companion for chat tracking, scene recording, searchable history, and personalized alerts.

Whisperglass brings your roleplay conversations together in one beautifully customizable interface. Follow multiple characters, pin conversations, record scenes, and rediscover past encounters through a searchable local archive.

Featuring personalized keyword alerts, custom sounds, character styling, bookmarks, private notes, IC/OOC filtering, and seamless Snooper history imports.

Your conversations remain stored locally, with built-in backup and recovery tools.

*Every whisper preserved. Every story remembered.*

[Download the latest release](https://github.com/SableBluhsom/Whisperglass-Releases/releases/latest) · [Changelog](CHANGELOG.md) · [Build and test](DEVELOPMENT.md)

## Install through Dalamud

1. Open `/xlsettings` and go to **Experimental → Custom Plugin Repositories**.
2. Paste the URL below, click **+**, enable the repository, and save.
3. Open `/xlplugins`, search for **Whisperglass**, and install it. Use `/wg` while logged in and out of combat.

```text
https://raw.githubusercontent.com/SableBluhsom/Whisperglass-Releases/main/repo.json
```

If you already have a development copy, pause any active recording, verify a backup with `/wg perf`, and disable the development copy before installing. Keep your archive and settings. [Upgrade and rollback instructions](RELEASE.md#installation-and-upgrades)

## Commands

| Command | What it does |
| --- | --- |
| `/wg` | Toggle the main conversation. |
| `/wg history [name]` | Find a player by partial name or nickname. A unique match opens a separate read-only window. |
| `/wg archive` | Search messages and notes, manage bookmarks, or import logs. |
| `/wg scenes` | Create, record, pause, or review a scene in Silent Scribe. |
| `/wg resonance` | Set up keyword highlights, priority speakers, and alerts. |
| `/wg perf` | View draw times, check archive status, and manage backups. |
| `/wg profile` | Silently measure 600 frames. Open `/wg perf` afterward to see the results. |

## Alert sounds

Open **/wg resonance > Mentions and keywords**. Leave **Play sounds only for keywords** checked. Add a phrase, enable **Alert**, choose its sound and use **Test** to preview it. Add a name as a phrase if you want it to make a sound. Your own matches count by default.

Whisperglass checks live messages in channels enabled under **Menu > Settings > Chat channels**. Window filters and scene recording selections do not narrow keyword scanning. Mutes, the IC/OOC view, quiet modes and speaker cooldowns still apply.

A message plays at most one sound. The first matching alert phrase with an explicit choice wins. **None** silences the match. **Default** uses the next matching choice or the default keyword sound. Visual notifications remain available. Clear **Play sounds only for keywords** to restore the saved name, character, target and scene sound settings.

The 16 original slots now play new tones. The 19 custom clips follow them in the list. Alerts and previews use the Windows default output and follow FFXIV’s Master and Sound Effects sliders and mute switches through software volume control. The System Sounds slider has no effect.

## Conversations and scenes

- **Include yourself** with **+ Me**. The **+** button opens a separate pinned conversation.
- **Add an offline player** from **Menu > Participants > Browse archive**. Choose **Add to chat** or **View history**. Viewing history leaves your group unchanged.
- **Keep the group fixed** with **Menu > Lock participants**. Save speakers and a channel under **Conversation presets** to reopen the group later.
- **Record a scene** by choosing participants and channels, then selecting **Start recording**. Party and Yell are available when enabled globally. Tells stay out of scenes. Closing the window keeps recording active. Use **Pause recording** to continue later.

## Import Snooper history

Open `/wg archive` and choose **Manage**. Select **Import all Snooper history** once to copy individual character logs from the adjacent **Snooper Logs** folder. The import leaves the originals untouched and skips group and daily copies. Use selective import to limit characters, dates, or message counts.

## Privacy and backups

**Chat logs and backups are unencrypted.** Whisperglass saves enabled channels, including tells by default, in `Documents/Whisperglass Logs`. You can disable logging in Settings. Characters with the same name on different worlds can share a history.

Messages are kept indefinitely by default. Shortening retention can remove older messages from scene transcripts. Backups may still contain pruned messages.

Open `/wg perf` and expand **Backups and recovery** to verify a backup or recover a separate copy. Whisperglass keeps the three newest automatic backups. Manual backups remain until you remove them.

## Credits and license

Independent derivative of [Snooper 1.6.0.0](https://codeberg.org/Linneris/dalamud-snooper) by Vielle Janlenoux and contributors, revision 406aa70. Modified by SableBluhsom on 2026-12-30 under [GNU GPL v3](LICENSE), without warranty. [LiteDB](LiteDB-LICENSE.txt), [NAudio](NAudio-LICENSE.txt) and [System.Numerics.Tensors](Tensors-LICENSE.txt) are distributed under MIT.

Sounds.cs includes work from ChatAlerts. (c) 2021 Ottermandias (ChatAlerts)
