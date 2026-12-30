# Building and testing Whisperglass

Build on Windows with a .NET 10 compatible SDK and the Dalamud API 15 dev assemblies in the XIVLauncher Hooks/dev directory.

```powershell
dotnet build Whisperglass -c Release
dotnet run --project Tests -c Release
dotnet run --project Tests/Gui -c Release
dotnet run --project Tests -c Release -- --benchmark
dotnet run --project Tests -c Release -- --scale
```

Add `-- --silent-device` to the GUI command to exercise silent WASAPI playback and interruptions on a Windows machine with an audio device. The 19 embedded effects in `Whisperglass/Audio` are headerless 44.1 kHz mono signed 16-bit little-endian PCM. Filenames are persistent sound indices. Keep existing indices stable.

The plugin maps compiler source paths to a virtual directory and omits debug symbols. Run `./Stage-Candidate.ps1` in PowerShell 7.0 or later after a clean release build from a committed checkout. Staging checks the plugin for symbol records and local paths before verifying package contents.

Tests use temporary synthetic files only. The Windows UI harness requires the local Dalamud development files including cimgui.dll. It draws offscreen with simulated game services, tests reloads and prints timing samples for increasingly busy layouts. The scale run seeds 500,000 and then one million rows, takes a backup during a burst of 500 writes and checks another 100,000 group reads plus 1,000 writes. Allow several GB of free temporary storage. For development testing load the DLL from `Whisperglass/bin/Release` through Dalamud's dev plugin settings with its adjacent dependencies. Keep it separate from installed plugins. No automatic deployment or migration occurs.
