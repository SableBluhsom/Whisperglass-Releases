# Whisperglass 1.0.7

Release builds now omit embedded debug symbols and local build paths. Update to replace the previous plugin binary. Settings and archives are unchanged.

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
