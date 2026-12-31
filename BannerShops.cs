using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace BannerSlot;

/// <summary>
/// Sells a faction's banners in shops that many factions share, by who owns the town the shop stands in. Until 1.6 the mod's data swapped such a shop
/// for a copy of it in the town's own list, which got in the way of every other mod that changes the same town. Now no town is changed: only when
/// one of these shops is stocked, the banners it draws from are those of the town's owner. Runs where the world runs, so on the server.
/// </summary>
public static class BannerShops
{
    const string Ours = "-Banner.mod";
    const string TechHunterShop = "64655-rebirth.mod", SuperShop = "56184-rebirth.mod", MiniTravel = "50978-rebirth.mod", Armour = "2245-gamedata.base",
        ArmourUc = "1177-gamedata.base", BestArmourUc = "56182-rebirth.mod", TravelUc = "1194-gamedata.base", Clothes = "1192-gamedata.base",
        Boots = "1824-gamedata.base";
    const string Peasants = "51646-Dialogue.mod", Kral = "51357-rebirth.mod", FreeTraders = "1229-gamedata.base", AntiSlavers = "58229-Dialogue.mod",
        Deadcat = "513-gamedata.base", Swampers = "41162-Dialogue.mod", StoneRats = "48753-Dialogue.mod", Mongrel = "18891-rebirth.mod",
        Shek = "11624-Dialogue (10).mod";

    /// <summary>
    /// The shop, the faction that owns the town, and the old copy of the shop. The copies stay in the mod because saves hold them; the banners and
    /// their weights are read from there.
    /// </summary>
    static readonly Dictionary<(string Shop, string Owner), string> s_copies = new()
    {
        [(SuperShop, AntiSlavers)] = "38", [(ArmourUc, FreeTraders)] = "40", [(TravelUc, FreeTraders)] = "42",
        [(ArmourUc, Peasants)] = "950", [(BestArmourUc, Peasants)] = "41", [(Armour, Peasants)] = "43", [(TechHunterShop, Peasants)] = "951",
        [(Armour, Kral)] = "952", [(TechHunterShop, Kral)] = "953",
        [(MiniTravel, StoneRats)] = "1239", [(MiniTravel, Swampers)] = "1359", [(MiniTravel, Deadcat)] = "1389",
        [(Clothes, Mongrel)] = "1349", [(Boots, Mongrel)] = "1390",
    };

    /// <summary>Squin's travel shop sells the Shek banner beside the Tech Hunters' own. No other Shek town's does.</summary>
    const string Squin = "1079-gamedata.base", SquinCopy = "39";

    static readonly ConcurrentDictionary<(GameDatabase Db, string Copy), RecordLink[]> s_banners = new();

    public static void Add(ModContext context)
    {
        foreach (string method in new[] { "RefillSquad", "RefillBuilding" })
        {
            try
            {
                context.Harmony.Patch(AccessTools.Method(typeof(TradeSystem), method, [typeof(World), typeof(Squad), typeof(Shop), typeof(SquadTemplate)]),
                    prefix: new HarmonyMethod(typeof(BannerShops), nameof(Stocking)));
            }
            catch (Exception e)
            {
                context.Log($"some towns' shops won't sell their faction's banners, {method} not patched: {e.Message}");
            }
        }
    }

    static void Stocking(Squad squad, ref SquadTemplate template, PopulationData ____data) => template = For(____data, squad.Town, template);

    /// <summary>The shop's template as it is stocked in this town: the same one, but for the banners when the town's owner has a rule above.</summary>
    public static SquadTemplate For(PopulationData data, int site, SquadTemplate template)
    {
        if (template.Vendors.Count == 0 || (uint)site >= (uint)data.Sites.Count) return template;
        int faction = data.FactionOfSite(site);
        if (faction < 0) return template;

        string owner = data.FactionRecord(faction).Id;
        if (!s_copies.TryGetValue((template.Id, owner), out string? copy))
        {
            if (template.Id != TechHunterShop || owner != Shek || data.Sites[site].Record.Id != Squin) return template;
            copy = SquinCopy;
        }

        var banners = s_banners.GetOrAdd((data.Db, copy), key => key.Db.Find(key.Copy + Ours) is { } record
            ? [.. SquadTemplate.From(record).Vendors.Where(link => link.Id.EndsWith(Ours, StringComparison.Ordinal))] : []);
        return banners.Length == 0 ? template
            : template with { Vendors = [.. template.Vendors.Where(link => !link.Id.EndsWith(Ours, StringComparison.Ordinal)), .. banners] };
    }
}
