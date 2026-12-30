# Whisperglass 1.0.5

Your own messages now trigger matching name and keyword alerts by default. Turn this off in /wg resonance. Added Gold in slot 35. Renamed Warcraft 338 to Fairy Laugh and Warcraft 339 to Sexy Fairy. Existing alerts keep their sounds.

Choose individual alert sounds in **/wg resonance**. Assign a tone to your full name, nickname, each keyword, or a specific character. Preview it with **Test**. Target alerts are in **Menu > Settings**. Select **Alert on posts** in **/wg scenes** for a scene-specific choice.

- Previews and alerts follow FFXIV’s Master and Sound Effects volume and mute controls. Playback uses shared Windows audio on the default output device. It does not use the game’s internal mixer.
- Character overrides take priority over name and phrase matches. Only one sound plays per message. A newer alert can interrupt a longer clip.

## Installation and upgrades

Already using the repository? Pause active recordings and update Whisperglass from `/xlplugins`. Your settings and archive are retained. No new import is needed.

1. Open `/xlsettings` and go to **Experimental → Custom Plugin Repositories**.
2. Paste the URL below, click **+**, enable the repository, and save.
3. Open `/xlplugins`, search for **Whisperglass**, and install it. Use `/wg` while logged in and out of combat.

```text
https://raw.githubusercontent.com/SableBluhsom/Whisperglass-Releases/main/repo.json
```

If you already have a development copy, pause any active recording, verify a backup with `/wg perf`, and disable the development copy before installing. Keep your archive and settings.

### Manual installation

Download **latest.zip** from this release. Extract it to a dedicated folder and register **Whisperglass.dll** as a Dalamud development plugin. Keep all files together. Open the main window with `/wg` or `/whisperglass`.

When upgrading, pause any active scene and verify a backup in `/wg perf`. Unload Whisperglass before replacing the plugin files. Keep your configuration and archive. Reload the plugin and resume your scene. You do not need to import Snooper again.

Chat history, notes and backups are stored locally without encryption. Saved searches and favorites are kept in your plugin configuration. Keep those files private.

## Rollback

Unload Whisperglass before changing plugin files. Preserve the entire archive folder and the current plugin configuration. Restore the previous plugin files together, then reload. Never replace an active database or combine an older database with a newer journal. No database format migration is required for this release.
