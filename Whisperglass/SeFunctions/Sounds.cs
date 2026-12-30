[assembly: System.Reflection.AssemblyMetadata("ChatAlerts", "(c) 2021 Ottermandias (ChatAlerts)")]
namespace Whisperglass.SeFunctions
{
    public enum Sounds : byte
    {
        None    = 0x00,
        Unknown = 0x01,
        Sound01 = 0x25,
        Sound02 = 0x26,
        Sound03 = 0x27,
        Sound04 = 0x28,
        Sound05 = 0x29,
        Sound06 = 0x2A,
        Sound07 = 0x2B,
        Sound08 = 0x2C,
        Sound09 = 0x2D,
        Sound10 = 0x2E,
        Sound11 = 0x2F,
        Sound12 = 0x30,
        Sound13 = 0x31,
        Sound14 = 0x32,
        Sound15 = 0x33,
        Sound16 = 0x34,
        Gem, GruntAngry, LevelUp, PeasantAngry, WorkWork, PeonAttack, Potion, Ring,
        Warcraft338, Warcraft339, GrubFree1, GrubFree2, TrapCard,
        FinishHer, AdditionalPylons, AdditionalSupplyDepots, Boy, TnkTnkPsh, Gold
    }

    public static class SoundsExtensions
    {
        public const int Last = (int)Sounds.Gold - (int)Sounds.Sound01 + 1;
        private static readonly string[] Names =
        [
            "None",
            "01  Crystal",
            "02  Velvet Bell",
            "03  Dewdrop",
            "04  Silver Tap",
            "05  Ember",
            "06  Ripple",
            "07  Chirp",
            "08  Glass Chime",
            "09  Hollow Knock",
            "10  Stardust",
            "11  Pulse",
            "12  Bubble",
            "13  Lantern",
            "14  Echo",
            "15  Nightfall",
            "16  Soft Ping",
            "Gem",
            "Grunt Angry",
            "Level Up",
            "Peasant Angry",
            "Work Work",
            "Peon Attack",
            "Potion",
            "Ring",
            "Fairy Laugh",
            "Sexy Fairy",
            "Grub Free 1",
            "Grub Free 2",
            "Trap Card",
            "Finish Her",
            "Additional Pylons",
            "Additional Supply Depots",
            "Boy",
            "Tnk Tnk Psh",
            "Gold"
        ];

        public static string ToName(this Sounds value)
        {
            int i = value.ToIdx();
            return i >= 0 ? Names[i] : "Unknown";
        }
        public static int ToIdx(this Sounds value) => value switch
        {
            Sounds.None => 0,
            >= Sounds.Sound01 and <= Sounds.Gold => (int)value - (int)Sounds.Sound01 + 1,
            _ => -1
        };

        public static Sounds FromIdx(int idx) => idx switch
        {
            0 => Sounds.None,
            >= 1 and <= Last => (Sounds)((int)Sounds.Sound01 + idx - 1),
            _ => Sounds.Unknown
        };
    }
}
