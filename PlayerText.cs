using TrksCore.Api;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace TrksGuilds;

/// <summary>Texts from assets/trksguilds/lang in the language of each player.</summary>
public static class PlayerText
{
    public static readonly ModTexts Texts = new(TrksGuildsModSystem.LangDomain);

    public static string Translate(this IServerPlayer player, string key, params object[] args) => Texts.For(player, key, args);

    public static void Tell(this IServerPlayer player, string key, params object[] args) => Texts.Tell(player, key, args);

    public static string LanguageOf(Caller caller) => ModTexts.LanguageOf(caller);

    public static string In(string language, string key, params object[] args) => Texts.In(language, key, args);
}
