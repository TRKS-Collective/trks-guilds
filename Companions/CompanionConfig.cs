using TrksCore.Api;

namespace TrksGuilds.Companions;

/// <summary>The rules for companions. A section of the settings file, so the settings are called "Companions.MaxPerPlayer" and so on.</summary>
public class CompanionConfig
{
    /// <summary>Off: nobody can tame new animals, and the ones that are tame stay peaceful and wait.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How many companions a player can have at the same time.</summary>
    [SettingRange(0, 20)]
    public int MaxPerPlayer { get; set; } = 2;

    /// <summary>2 means that an animal needs half as many meals until it is tame.</summary>
    [SettingRange(0.1, 10)]
    public double TamingSpeed { get; set; } = 1;

    /// <summary>How fast companions get hungry, thirsty and tired. 0 switches it off.</summary>
    [SettingRange(0, 10)]
    public double NeedsSpeed { get; set; } = 1;

    /// <summary>Off: a companion that would die is badly hurt instead and has to recover.</summary>
    public bool CanDie { get; set; } = false;

    /// <summary>Hours in the game until a badly hurt companion is back on its feet.</summary>
    [SettingRange(0, 1000)]
    public double RecoveryHours { get; set; } = 24;

    /// <summary>Companions die when they reach the highest age of their kind in nature.</summary>
    public bool DieOfOldAge { get; set; } = false;

    /// <summary>Whether players can hurt companions.</summary>
    public bool PlayersCanHurt { get; set; } = false;

    /// <summary>Hungry companions sometimes hunt small wild animals on their own.</summary>
    public bool HuntAlone { get; set; } = true;

    /// <summary>Companions that follow come along when their owner teleports, for example with /home.</summary>
    public bool TravelAlong { get; set; } = true;

    /// <summary>How near they have to be for that, in blocks.</summary>
    [SettingRange(1, 100)]
    public int TravelDistance { get; set; } = 15;
}
