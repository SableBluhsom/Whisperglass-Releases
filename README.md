# Whisperglass

Follow several FFXIV conversations at once, record roleplay scenes, and find past messages by character, date, or keyword. Whisperglass runs in Dalamud API 15 and stores your archive locally.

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

Open `/wg resonance` and expand **Mentions and keywords**. Choose a sound for your full name, nickname, or any phrase with **Alert** enabled. Use **Test** to preview it. Under **Notifications and priority characters**, set the default sound or override it for an individual speaker.

Your own messages, including outgoing tells, trigger name and keyword alerts on enabled channels. Clear **Alert when I type a matching name or keyword** to disable this. Your own matches use the selected name or keyword sound, then the default. Your cooldown is separate from other speakers. Mutes and quiet modes still apply.

For target messages, open **Menu > Settings**. For a scene, enable **Alert on posts** in `/wg scenes` and select a sound.

One message plays at most one sound. Whisperglass checks the character first, then the full name, nickname, phrases in list order, scene, target, and global default. **Default** falls through to the next choice. **None** keeps the matching alert silent. Muting a character or scene suppresses all its alerts.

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

ChatAlerts attribution for the original sound code: (c) 2021 Ottermandias (ChatAlerts)
