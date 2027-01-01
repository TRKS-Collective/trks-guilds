using System;
using System.Collections.Generic;
using System.Linq;
using TrksCore.Internal.Ui;
using Vintagestory.API.Client;

namespace TrksGuilds.Guild;

/// <summary>Name and health of the other online members at the edge of the screen.</summary>
public class GuildHud(ICoreClientAPI capi) : UiHud(capi, "trksguilds-hud")
{
    private GuildOverview overview = new();

    /// <summary>The server can switch the display off for everybody.</summary>
    public bool IsAllowed => overview.ShowHealth;

    // The name comes from TRKS Essentials 0.5, so players keep their choice.
    protected override string HiddenSetting => "trksessentials-hideguildhud";

    protected override int DefaultTop => 90;

    protected override string Hint => GuildClient.Text("guild-hud-drag");

    protected override List<UiHudLine> Lines
    {
        get
        {
            List<GuildPerson> members = overview.ShowHealth ? overview.Members : [];
            var lines = members.Take(GuildOverview.MaxShown)
                .Select(member => LineOf(member.Name, member.Health <= 0 ? GuildClient.Text("guild-dead") : $"{member.Health}/{member.MaxHealth}", member.MaxHealth <= 0 ? 0 : member.Health / (double)member.MaxHealth))
                .ToList();
            if (members.Count > lines.Count) lines.Add(new($"+ {members.Count - lines.Count}"));
            return lines;
        }
    }

    protected override List<UiHudLine> SampleLines => [LineOf("Alva", "15/15", 1), LineOf("Bero", "9/15", 0.6), LineOf("Cara", "3/15", 0.2)];

    public void Update(GuildOverview newOverview)
    {
        overview = newOverview;
        Refresh();
    }

    // On the bar of the compact form the colour of the guild would be hard to read.
    private UiHudLine LineOf(string name, string value, double share) => new(name, value, Math.Clamp(share, 0, 1), Compact ? null : GuildColors.Rgba(overview.Color));
}
