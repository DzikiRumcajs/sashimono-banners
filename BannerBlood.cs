using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;

namespace BannerSlot;

/// <summary>
/// Blood on worn banners. Meitou lays the wearer's blood over every worn item as if it were wrapped round the body: which piece of the splatter a
/// place shows depends only on the way the surface faces. A banner is flat, so whole strips of it face the same way and the blood came out in upright
/// stripes. Banners are taken out of that, and wet.glsl draws their blood in patches that lie on the cloth itself. How much blood there is stays the
/// game's: the stain it keeps for the wearer's chest, which soaks in, washes out in rain and water, and is saved.
/// </summary>
public static class BannerBlood
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const int DefaultColour = 0x800000;

    /// <summary>The body bones a banner hangs on, the best first: the part of the body that has one of them is the one whose blood shows.</summary>
    static readonly string[] s_back = ["Bip01 Spine2", "Bip01 Spine1", "Bip01 Spine"];

    static readonly Dictionary<GameRecord, (int Part, float Colour)> s_races = [];
    static GameDatabase? s_db;
    static PropertyInfo? s_enabled, s_kept;
    static MemberInfo? s_renderer, s_feed;
    static FieldInfo? s_host, s_stains, s_level;
    static MethodInfo? s_key;
    static MemberInfo? s_gearBlood;
    static IComparer<BodyPartTemplate>? s_order;
    static bool s_on;

    public static void Add(ModContext context)
    {
        try
        {
            if (context.CharacterSurface is null) return;
            s_db = context.Data;
            var game = typeof(ModFrame).Assembly;
            Type Of(string name) => game.GetType(name) ?? throw new MissingMemberException(name);
            T Need<T>(T? member, string name) where T : class => member ?? throw new MissingMemberException(name);

            var blood = Of("Meitou.Game.Rendering.Characters.GearBlood");
            var renderer = Of("Meitou.Game.Rendering.Characters.CharacterRenderer");
            var material = Of("Meitou.Game.Rendering.Characters.PartMaterial");
            s_enabled = Need(blood.GetProperty("Enabled", Any), "GearBlood.Enabled");
            s_kept = Need(blood.GetProperty("KeptStains", Any), "GearBlood.KeptStains");
            s_stains = Need(renderer.GetField("_wornStain", Any), "_wornStain");
            s_level = Need(Need(renderer.GetNestedType("WornStain", Any), "WornStain").GetField("Level", Any), "WornStain.Level");
            s_host = Need(typeof(ModFrame).GetField("_host", Any), "ModFrame._host");
            s_renderer = Need(Member(s_host.FieldType, "ActiveCharacters"), "ActiveCharacters");
            s_feed = Need(Member(s_host.FieldType, "Characters"), "Characters");
            s_key = Need(TypeOf(s_feed).GetMethod("DrawKey", Any, [typeof(CharacterId)]), "DrawKey");
            s_gearBlood = Need(Member(material, "GearBlood"), "PartMaterial.GearBlood");
            s_order = Need((typeof(BodyPartTemplate).GetField("PartOrder", Any) ?? typeof(BodyPartTemplate).GetField("PanelOrder", Any))?.GetValue(null)
                as IComparer<BodyPartTemplate>, "PartOrder");
            var mark = Need(Of("Meitou.Game.Rendering.Characters.CharacterContent").GetMethod("MarkGear", Any), "MarkGear");
            if (mark.ReturnType != material) throw new MissingMemberException("MarkGear");
            context.Harmony.Patch(mark, postfix: new HarmonyMethod(typeof(BannerBlood), nameof(Marked)));
            s_on = true;
            context.Log("blood soaks into the banners in patches of its own");
        }
        catch (Exception e)
        {
            context.Log("the banners keep the game's own blood: this Meitou lacks what they need (" + e.Message + ")");
        }
    }

    // What is a field in one Meitou may be a property in another.
    static MemberInfo? Member(Type type, string name) => (MemberInfo?)type.GetField(name, Any) ?? type.GetProperty(name, Any);

    static Type TypeOf(MemberInfo member) => member is FieldInfo field ? field.FieldType : ((PropertyInfo)member).PropertyType;

    static object? Read(MemberInfo member, object of) => member is FieldInfo field ? field.GetValue(of) : ((PropertyInfo)member).GetValue(of);

    /// <summary>A banner's material without the game's blood. Every other item keeps it.</summary>
    static void Marked(object __result, CharacterPart part)
    {
        if (!BannerLooks.IsOurs(part.Record.StringId)) return;
        if (s_gearBlood is FieldInfo field) field.SetValue(__result, false);
        else ((PropertyInfo)s_gearBlood!).SetValue(__result, false);
    }

    /// <summary>
    /// The blood on the banner of <paramref name="character"/>: how much (0 to 1) and its colour, 8 bits a channel in one whole number. The stains are
    /// null when the game shows no blood on worn items.
    /// </summary>
    public static (float Amount, float Colour) On(CharacterSnapshot character, CharacterAppearance look, in Stains stains)
    {
        if (!stains.Shown) return default;
        var (part, colour) = RaceOf(look.Race);
        if (part < 0) return default;

        float amount;
        if (stains.Kept is not { } kept) amount = (character.BloodAmounts >> (8 * part) & 255) / 255f;
        else if (kept[s_key!.Invoke(stains.Feed, [character.Id])!] is { } stain) amount = ((float[])s_level!.GetValue(stain)!)[part];
        else return default;

        amount = MathF.Round(Math.Clamp(amount, 0, 1) * 64) / 64;   // in steps, so that a drying stain is not a new value every time
        return amount > 0 ? (amount, colour) : default;
    }

    /// <summary>What the game has on worn items now, looked up once for all characters.</summary>
    public readonly record struct Stains(bool Shown, IDictionary? Kept, object? Feed);

    public static Stains Now(ModFrame frame)
    {
        if (!s_on || s_enabled!.GetValue(null) is not true) return default;
        if (s_kept!.GetValue(null) is not true) return new(true, null, null);

        var host = s_host!.GetValue(frame);
        return host is not null && Read(s_renderer!, host) is { } renderer && Read(s_feed!, host) is { } feed
            ? new(true, s_stains!.GetValue(renderer) as IDictionary, feed) : default;
    }

    /// <summary>
    /// Which of the body's first eight parts carries the banner, in the order the game counts them (-1: none, or the race does not bleed), and the
    /// colour of the race's blood.
    /// </summary>
    static (int Part, float Colour) RaceOf(GameRecord race)
    {
        if (s_races.TryGetValue(race, out var known)) return known;

        int part = -1;
        if (race.GetFloat("bleed rate", 1) > 0 && s_db is { } db)
        {
            var parts = race.GetReferences("combat anatomy").Select(r => db.Find(r.TargetStringId)).OfType<GameRecord>()
                .Where(p => p.Type == FcsRecordType.LocationalDamage).OrderBy(BodyPartTemplate.From, s_order).ToList();
            foreach (var bone in s_back)
                if (part < 0) part = parts.FindIndex(p => p.GetString("bone name") == bone || p.GetString("bone name 2") == bone || p.GetString("bone name 3") == bone);
            if (part >= 8) part = -1;
        }

        return s_races[race] = (part, race.GetInt("blood colour", DefaultColour) & 0xFFFFFF);
    }
}
