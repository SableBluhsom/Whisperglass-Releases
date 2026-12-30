using FFXIVClientStructs.FFXIV.Client.UI;

[assembly: System.Reflection.AssemblyMetadata("ChatAlerts", "(c) 2021 Ottermandias (ChatAlerts)")]
namespace Whisperglass.SeFunctions
{
    public sealed class PlaySound
    {
        public static unsafe void Play(Sounds id) {
            UIGlobals.PlaySoundEffect((uint)id);
        }
    }
}
