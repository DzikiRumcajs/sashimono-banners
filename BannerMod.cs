using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Linq.Expressions;
using System.Reflection;
using Meitou.Data.World;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using HarmonyLib;
using Meitou.Localisation;
using Meitou.Data;
using Meitou.Data.Characters;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;

[assembly: System.Reflection.AssemblyVersion("1.7.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.7.2.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETCoreApp,Version=v11.0")]

namespace BannerSlot;

/// <summary>Adds the "Banner" inventory slot and gives each banner the look of its quality.</summary>
public sealed class BannerMod : IMod
{
    /// <summary>Not one of Kenshi's own slot numbers (0 to 14), so belt items and cloaks never compete for it.</summary>
    public const int FcsSlot = 47;

    public void Initialize(ModContext context)
    {
        SlotPlace.Add(context);
        BannerSettings.Add(context);
        // A category of their own in the debug menu's Items window: its search stops at 100 entries, and every banner takes six (one per quality).
        foreach (var record in context.Data.OfType(FcsRecordType.Armour))
            if (BannerLooks.IsOurs(record.StringId)) context.AddItemPickerCategory(record.StringId, "Banners");
        // LEAF may be loaded before or after this mod. A game that joins a server while it starts never builds a world, so the first frame tries too.
        LeafHook.Add(context);
        context.AddFrame(_ => LeafHook.Add(context));
        context.AddSystem("banner-looks", ctx =>
        {
            LeafHook.Add(context);
            return new BannerLookSystem(ctx.Data);
        }, SystemAnchor.End);
        BannerHeading.Add(context);
        GroundLook.Add(context);
        BannerBlood.Add(context);
        RainLook.Add(context);
        BannerShops.Add(context);
        context.AddSystem("banner-bearers", ctx => new BannerBearers(ctx.Data, context.RngPurpose, context.Log), SystemAnchor.End);

        s_db = context.Data;

        // A banner's quality can still change after it is made (the debug item window makes it first and grades it afterwards), and the system above
        // does not run while the game is paused. So the look is also set whenever a character's worn items are read to build their body.
        Patch(context, typeof(ItemFactory), nameof(ItemFactory.Create), [typeof(string), typeof(int), typeof(float)], postfix: nameof(Created));
        Patch(context, typeof(SavedKit), nameof(SavedKit.FromInventory), [typeof(Inventory)], prefix: nameof(Reading));
        Patch(context, typeof(ArmourTooltip), nameof(ArmourTooltip.Head), [typeof(ArmourData), typeof(float)], postfix: nameof(Described));

        // The belt and back plate are cut for a human torso. Bodies of another shape get their own cut of the same banner.
        Patch(context, typeof(CharacterAppearance), "ResolveWornPart", null, postfix: nameof(Fitted));

        // Meitou (0.49.1) tells spawn observers only of characters that were alive in the last tick, so none made while the game runs is ever told:
        // neither the world's own squads nor the debug window's. Our bearers are told of those here.
        Patch(context, typeof(PopulationSystem), "NotifyCharacterSpawned",
            [typeof(World), typeof(CharacterId), typeof(Squad), typeof(CharacterSpawnKind), typeof(bool)], postfix: nameof(Spawned));
    }

    static GameDatabase? s_db;

    static void Patch(ModContext context, Type type, string method, Type[]? arguments, string? prefix = null, string? postfix = null)
    {
        try
        {
            context.Harmony.Patch(AccessTools.Method(type, method, arguments),
                prefix is null ? null : new HarmonyMethod(typeof(BannerMod), prefix),
                postfix is null ? null : new HarmonyMethod(typeof(BannerMod), postfix));
        }
        catch (Exception e)
        {
            context.Log($"{type.Name}.{method} not patched: {e.Message}");
        }
    }

    static void Spawned(World world, CharacterId id, Squad squad, CharacterSpawnKind kind, bool isRespawn)
    {
        if (world.Characters.IsAlive(id)) return;   // Meitou has told them itself
        foreach (var system in world.Systems)
            if (system is BannerBearers bearers) bearers.SpawnedInTick(world, id, squad, kind, isRespawn);
    }

    /// <summary>Body files whose torso is not human-shaped, by the start of their name, and the ending of the meshes cut for them.</summary>
    static readonly (string Body, string Cut)[] s_cuts = [("Stick_person", "_Hive"), ("Skeleton_MkII", "_MkII"), ("Robot_Variant", "_Screamer"), ("robot.mesh", "_Skeleton")];

    static void Fitted(CharacterAppearance __instance, ref CharacterPart? __result)
    {
        if (__result is not { } part || !BannerLooks.IsOurs(part.Record.StringId)) return;
        string body = __instance.BodyMesh[(__instance.BodyMesh.LastIndexOfAny(['/', '\\']) + 1)..];
        foreach (var (start, cut) in s_cuts)
        {
            if (!body.StartsWith(start, StringComparison.OrdinalIgnoreCase)) continue;
            const string end = ".mesh";
            if (!part.Mesh.EndsWith(end, StringComparison.OrdinalIgnoreCase)) return;
            string name = part.Mesh[..^end.Length];
            // these bodies use the male skeleton for both sexes, so there is one cut of each banner
            if (name.EndsWith("_F", StringComparison.Ordinal)) name = name[..^2];
            __result = part with { Mesh = name + cut + end };
            return;
        }
    }

    static void Created(ItemFactory __instance, ItemInstance? __result)
    {
        if (__result is not null) BannerLooks.Apply(__instance.Db, __result);
    }

    static void Reading(Inventory inventory)
    {
        if (s_db is not { } db) return;
        foreach (var item in inventory.Items) BannerLooks.Apply(db, item);
    }

    /// <summary>Meitou names the grade only of armour that covers a body part. A banner covers none, so its grade line is added here.</summary>
    static void Described(ArmourData a, float quality, ref IReadOnlyList<ArmourTooltip.Line> __result)
    {
        if (!BannerLooks.IsOurs(a.StringId) || quality is not (> 0 and < 100)) return;
        if (__result.Any(line => line.Kind == ArmourTooltip.LineKind.Grade)) return;

        int grade = ArmourTooltip.GradeOf(quality);
        string text = "[" + Loc.Tr("{1} Grade", Loc.Tr(ArmourTooltip.GradeNames[grade])) + "]";
        __result = [new ArmourTooltip.Line(text, "", ArmourTooltip.LineKind.Grade, grade), .. __result];
    }
}

/// <summary>
/// The mod's rows on the Settings screen's Mods page. They only change what this player sees, never the world, so players in one hosted game may
/// each have their own. Meitou keeps them.
/// </summary>
public sealed class BannerSettings
{
    public static BannerSettings Now { get; } = new();

    [Setting("Cloth hangs on fallen and carried wearers", Hint = "Banners sink and hang while their wearer is knocked out, dead, carried or crawling. Off saves the most on a slow PC: the cloth then keeps its shape. Needs LEAF.")]
    public bool Fallen { get; set; } = true;

    [Setting("Extra fallen banners moved at once", Hint = "On top of the wearers LEAF moves itself. After a big fight the others sink a few at a time. Lower is faster. Needs LEAF.", Min = 0, Max = 100, Step = 1)]
    public int Extra { get; set; } = 6;

    [Setting("Storms lift the banners", Hint = "Strong wind lifts, swings and flaps the cloth. Off: the wind moves banners as gently as LEAF moves cloaks. Needs LEAF.")]
    public bool Storms { get; set; } = true;

    [Setting("Rain on poles and cloth", Hint = "Wet cloth is darker, and water drops stand on the poles, metal and bones. The drops also need Meitou's graphics settings \"Advanced materials\" and \"Water beads\" switched on. Without them only the cloth changes.")]
    public bool Rain { get; set; } = true;

    [Setting("Distance from the left edge", SubGroup = "Banner slot in the inventory", Hint = "Moves the Banner slot sideways in the character window, for when another mod has a slot in the same place. The slot moves at once.", Min = 5, Max = 475, Step = 1)]
    public int SlotLeft { get => SlotPlace.Left; set => SlotPlace.Left = value; }

    [Setting("Distance from the top edge", SubGroup = "Banner slot in the inventory", Hint = "Moves the Banner slot up and down in the character window. The slot moves at once.", Min = 50, Max = 560, Step = 1)]
    public int SlotTop { get => SlotPlace.Top; set => SlotPlace.Top = value; }

    public static void Add(ModContext context)
    {
        try
        {
            context.AddSettings(Now);
        }
        catch (Exception e)
        {
            context.Log("no settings page for the banners: " + e.Message);
        }
    }
}

/// <summary>
/// The Banner slot and its place in the character window, in the window's own units (it is about 530 wide and 616 high, a cell is 25). Meitou reads
/// the place from the slot each time it lays the window out, so a slot that is given a new place moves without a restart. Only this player's
/// window changes: saves and hosted games know the slot by its name.
/// </summary>
static class SlotPlace
{
    // 2 x 2 cells. The usual place is level with the neck slot another mod adds at 366, 236, with one empty cell between them.
    static readonly ModSlot s_slot = new("banner", BannerMod.FcsSlot, 2, 2, 291, 236) { Label = "BANNER" };

    public static int Left { get => s_slot.X; set => Move(nameof(ModSlot.X), value); }
    public static int Top { get => s_slot.Y; set => Move(nameof(ModSlot.Y), value); }

    public static void Add(ModContext context) => context.AddEquipmentSlot(s_slot);

    /// <summary>The slot's numbers are meant to be set only while it is made; reflection may still set them later.</summary>
    static void Move(string side, int value) => typeof(ModSlot).GetProperty(side)!.SetValue(s_slot, value);
}

/// <summary>Everything the banners need from LEAF, set up once, as soon as LEAF is loaded.</summary>
static class LeafHook
{
    static readonly Lock s_lock = new();
    static volatile bool s_done;
    static int s_seen;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        lock (s_lock)
        {
            if (s_done) return;
            var loaded = AppDomain.CurrentDomain.GetAssemblies();
            if (loaded.Length == s_seen) return;   // nothing new since the last look
            s_seen = loaded.Length;
            if (!loaded.Any(a => a.GetType("PZA.LEAF.Meitou.Cloth.CapeChar") is not null)) return;

            LeafRules.Add(context);
            StiffFrame.Add(context);
            LaidBar.Add(context);
            HeldCloth.Add(context);    // last: it moves what the others have placed
            LooseCloth.Add(context);
            DownedCloth.Add(context);
            HostedClock.Add(context);
            s_done = true;
        }
    }
}

/// <summary>
/// Hands this mod's leaf.json to LEAF. LEAF looks for other mods' leaf.json two folders above its own, which is the Kenshi folder only when LEAF
/// sits in Kenshi\mods; installed from the Workshop it finds none, and keeps the banner still. Does nothing without LEAF, or when LEAF finds the
/// file by itself.
/// </summary>
static class LeafRules
{
    const string RulesType = "PZA.LEAF.Meitou.Cloth.LeafJsonRules";
    static bool s_done;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(RulesType)).FirstOrDefault(t => t is not null) is not { } rules) return;

            const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var hook = rules.GetField("SourcesOverride", any);
            var reset = rules.GetMethod("ResetForCheck", any, Type.EmptyTypes);
            var own = rules.GetMethod("Sources", any, Type.EmptyTypes)?.CreateDelegate<Func<IEnumerable<(string, string)>>>();
            if (hook is null || reset is null || own is null)
            {
                context.Log("this version of LEAF does not take the banner's leaf.json: banners may stay still");
                return;
            }

            var before = hook.GetValue(null) as Func<IEnumerable<(string, string)>> ?? own;
            string file = Path.GetFullPath(Path.Combine(context.Folder, "leaf.json"));
            hook.SetValue(null, (Func<IEnumerable<(string, string)>>)(() => WithOurs(before(), context.Name + "/leaf.json", file)));
            reset.Invoke(null, null);
            context.Log("LEAF reads the banner's leaf.json");
        }
        catch (Exception e)
        {
            context.Log("LEAF did not take the banner's leaf.json: " + e.Message);
        }
    }

    static List<(string, string)> WithOurs(IEnumerable<(string Label, string Path)> sources, string label, string file)
    {
        var all = sources.ToList();
        if (!all.Any(s => string.Equals(Path.GetFullPath(s.Path), file, StringComparison.OrdinalIgnoreCase))) all.Add((label, file));
        return all;
    }
}

/// <summary>
/// The method in which LEAF moves a cape. Up to LEAF 0.6.33 the game's frames went through CapeChar.Step. Since 0.6.34 they go straight to StepExtra, and
/// Step only passes calls on to it, so whatever is hung on Step alone never runs in the game.
/// </summary>
static class LeafStep
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public static MethodInfo? Of(Type cape) => cape.GetMethod("StepExtra", Any) ?? cape.GetMethod("Step", Any);

    /// <summary>Moves a cape once more with the capsules it has already, or nothing when this version of LEAF is built differently.</summary>
    public static Action<object, Matrix4x4[], Matrix4x4[], Matrix4x4>? Again(Type cape, MethodInfo step)
    {
        var parameters = step.GetParameters();
        if (step.Name == "Step")
        {
            if (parameters.Length != 6 || cape.GetField("_extraKey", Any) is not { } used) return null;
            return (wearer, bones, previous, world) => step.Invoke(wearer, [bones, previous, world, 1f, null, used.GetValue(wearer)]);
        }

        // (bones, previous, world, time scale, capsules, their key, an older kind of key, whether that one counts)
        if (parameters.Length != 8 || !parameters[5].ParameterType.IsValueType || parameters[7].ParameterType != typeof(bool)) return null;
        var slot = cape.GetField("_extraSlot", Any);
        var current = slot?.FieldType.GetProperty("Current", Any);
        if (current?.PropertyType.GetField("Key", Any) is not { } key || key.FieldType != parameters[5].ParameterType) return null;
        return (wearer, bones, previous, world) =>
        {
            object? set = current.GetValue(slot!.GetValue(wearer));
            step.Invoke(wearer, [bones, previous, world, 1f, null, set is null ? null : key.GetValue(set), null, false]);
        };
    }
}

/// <summary>
/// Keeps the pole and the crossbar together with the cloth while LEAF moves them. A body's chest size stretches everything on the
/// chest bone front to back, but LEAF pins cloth to that bone without the stretch, so on a thin wearer the bar ended short of what hangs from it.
/// The banner's cloth skeleton has two bones of its own for the pole and the bar; here they get the chest bone's pose without the stretch.
/// If a LEAF update changes the parts used here, they still sit in the right place but may sway a little.
/// </summary>
public static class StiffFrame
{
    const string CapeType = "PZA.LEAF.Meitou.Cloth.CapeChar", Chest = "Bip01 Spine2";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly string[] s_ours = ["LEAF_chain_frame_01", "LEAF_chain_foot_01"];

    sealed record Wearer(int Chest, Vector3 Bind, int[] Bones);

    static readonly ConditionalWeakTable<object, Wearer> s_wearers = new();
    static bool s_done;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(CapeType)).FirstOrDefault(t => t is not null) is not { } cape) return;

            var after = new HarmonyMethod(typeof(StiffFrame), nameof(Posed));
            context.Harmony.Patch(LeafStep.Of(cape), postfix: after);
            context.Harmony.Patch(cape.GetMethod("Hold", Any, [typeof(Matrix4x4[])]), postfix: after);
            context.Log("the banner's bar keeps to the cloth on every body");
        }
        catch (Exception e)
        {
            context.Log("the banner's pole and bar may sway: " + e.Message);
        }
    }

    public static bool IsBanner(object cape) => s_wearers.GetValue(cape, Make).Bones.Length > 0;

    /// <summary>How far the wearer is from upright: 0 while standing, walking or fighting, 1 when the chest lies flat, as on a crawling or fallen body.</summary>
    public static float Lying(object cape, Matrix4x4[] bones, in Matrix4x4 world)
    {
        var skin = bones[s_wearers.GetValue(cape, Make).Chest];
        var up = Vector3.TransformNormal(new Vector3(skin.M21, skin.M22, skin.M23), world);
        float length = up.Length();
        return length > 1e-6f ? Math.Clamp((0.65f - up.Y / length) / 0.35f, 0, 1) : 0;
    }

    static void Posed(object __instance, Matrix4x4[] __0)
    {
        var wearer = s_wearers.GetValue(__instance, Make);
        if (wearer.Bones.Length == 0) return;

        var pose = Unstretched(__0[wearer.Chest], wearer.Bind);
        foreach (int bone in wearer.Bones) __0[bone] = pose;
    }

    /// <summary>The bone's skin matrix with its height scale on all three axes, about the bone.</summary>
    public static Matrix4x4 Unstretched(Matrix4x4 skin, Vector3 bind)
    {
        var x = new Vector3(skin.M11, skin.M12, skin.M13);
        var y = new Vector3(skin.M21, skin.M22, skin.M23);
        var z = new Vector3(skin.M31, skin.M32, skin.M33);
        float scale = y.Length();
        if (!(x.Length() > 1e-4f && scale > 1e-4f && z.Length() > 1e-4f)) return skin;

        (x, z) = (x * (scale / x.Length()), z * (scale / z.Length()));
        var at = Vector3.Transform(bind, skin) - (x * bind.X + y * bind.Y + z * bind.Z);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
    }

    static Wearer Make(object cape)
    {
        try
        {
            object Get(object from, string name) => from.GetType().GetField(name, Any)?.GetValue(from) ?? from.GetType().GetProperty(name, Any)!.GetValue(from)!;
            object segment = Get(cape, "Seg");
            var rig = (SkeletonRig)Get(Get(cape, "Ext"), "Rig");
            int first = (int)Get(segment, "Base");
            string[] names = [.. ((Array)Get(Get(segment, "Spec"), "Bones")).Cast<object>().Select(bone => (string)Get(bone, "Name"))];
            int[] bones = [.. Enumerable.Range(0, names.Length).Where(i => s_ours.Contains(names[i])).Select(i => first + i)];
            return bones.Length > 0 && rig.Handle(Chest) is { } chest ? new Wearer(chest, rig.BindPosition[chest], bones) : new Wearer(0, default, []);
        }
        catch (Exception)
        {
            return new Wearer(0, default, []);
        }
    }
}

/// <summary>
/// Turns the bar of a wearer who has fallen on their back or side round its pole until it lies on the ground, instead of sticking down into it with the
/// cloth. The chest bone is turned for LEAF's own work only and put back before anything else sees it.
/// </summary>
public static class LaidBar
{
    const string CapeType = "PZA.LEAF.Meitou.Cloth.CapeChar";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Height above the feet at which the bar comes to rest, in world units, and how fast it turns, in radians per second.</summary>
    const float Clear = 0.35f, Speed = 5f;

    /// <summary>Height of the pole's foot, as modelled, and how far the pole may come off the back, in radians.</summary>
    const float Foot = 12.5f, Slack = 0.5f;

    sealed class Bar
    {
        public int Chest = -1;
        public Vector3 Bind, Pole, Near, Far;
        public float Angle, Tilt;   // round the pole, and of the pole itself, off its foot
        public double Time;
    }

    static readonly ConditionalWeakTable<object, Bar> s_bars = new();
    static Func<double>? s_clock;
    static bool s_done;

    [ThreadStatic] static bool t_turned;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            Type? Named(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t is not null);
            if (Named(CapeType) is not { } cape) return;
            s_clock = Named("PZA.LEAF.Meitou.Cloth.ClothClock")?.GetProperty("GameSeconds", Any)?.GetMethod?.CreateDelegate<Func<double>>();
            if (s_clock is null) return;

            var back = new HarmonyMethod(typeof(LaidBar), nameof(Restore));
            context.Harmony.Patch(LeafStep.Of(cape), prefix: new HarmonyMethod(typeof(LaidBar), nameof(Turn)) { priority = Priority.First }, finalizer: back);
            context.Harmony.Patch(cape.GetMethod("Hold", Any, [typeof(Matrix4x4[])]), prefix: new HarmonyMethod(typeof(LaidBar), nameof(TurnHeld)) { priority = Priority.First }, finalizer: back);
            context.Log("the banner's bar lies on the ground beside a fallen wearer");
        }
        catch (Exception e)
        {
            context.Log("the bar of a fallen wearer may stick in the ground: " + e.Message);
        }
    }

    static void Turn(object __instance, Matrix4x4[] __0, in Matrix4x4 __2, out Matrix4x4? __state) => __state = Turned(__instance, __0, __2);

    static void TurnHeld(object __instance, Matrix4x4[] __0, out Matrix4x4? __state) => __state = Turned(__instance, __0, HeldCloth.World);

    static void Restore(object __instance, Matrix4x4[] __0, Matrix4x4? __state)
    {
        if (__state is not { } chest) return;
        __0[s_bars.GetValue(__instance, Make).Chest] = chest;
        t_turned = false;
    }

    /// <summary>Turns the chest bone and returns what it was, or nothing when it stays.</summary>
    static Matrix4x4? Turned(object cape, Matrix4x4[] bones, Matrix4x4? world)
    {
        if (t_turned) return null;   // a held banner that is moved after all: turned already
        var bar = s_bars.GetValue(cape, Make);
        if (bar.Chest < 0) return null;

        var chest = bones[bar.Chest];
        var pose = StiffFrame.Unstretched(chest, bar.Bind);
        if (world is { } place)
        {
            double now = s_clock!();
            float step = Speed * (float)Math.Clamp(now - bar.Time, 0, 0.1);
            bar.Time = now;
            var (angle, tilt) = !DownedCloth.OnShoulder && StiffFrame.Lying(cape, bones, place) > 0.5f ? Rest(bar, pose * place, place.Translation.Y) : (0, 0);
            bar.Angle += Math.Clamp(angle - bar.Angle, -step, step);
            bar.Tilt += Math.Clamp(tilt - bar.Tilt, -step, step);
        }

        if (MathF.Abs(bar.Angle) + MathF.Abs(bar.Tilt) < 1e-3f || !Matrix4x4.Invert(pose, out var back)) return null;
        bones[bar.Chest] = chest * back * Turning(bar, bar.Angle, bar.Tilt) * pose;
        t_turned = true;
        return chest;
    }

    static Matrix4x4 Turning(Bar bar, float angle, float tilt) =>
        Matrix4x4.CreateRotationY(angle, bar.Pole) * Matrix4x4.CreateRotationX(tilt, bar.Pole with { Y = Foot });

    /// <summary>
    /// The smallest turn that brings both ends of the bar above the ground, or as high as the pole allows. A pole that is under the wearer's own back is
    /// also pushed up at its free end.
    /// </summary>
    static (float Angle, float Tilt) Rest(Bar bar, Matrix4x4 pose, float ground)
    {
        const int Steps = 60;
        float Height(float angle, float tilt)
        {
            var turn = Turning(bar, angle, tilt) * pose;
            return MathF.Min(Vector3.Transform(bar.Near, turn).Y, Vector3.Transform(bar.Far, turn).Y) - ground;
        }

        if (Height(0, 0) >= Clear) return (0, 0);
        float best = float.MinValue;
        for (int i = -Steps; i < Steps; i++) best = MathF.Max(best, Height(i * MathF.PI / Steps, 0));
        float enough = MathF.Min(Clear, best - 0.15f), angle = bar.Angle;
        int side = bar.Angle < 0 ? -1 : 1;   // stay on the side it has begun to fall to
        for (int i = 0; i <= Steps; i++)
        {
            float turn = side * i * MathF.PI / Steps;
            if (Height(turn, 0) < enough && (bar.Angle != 0 || Height(turn = -turn, 0) < enough)) continue;
            angle = turn;
            break;
        }

        if (enough >= Clear) return (angle, 0);
        int up = Height(angle, 0.1f) > Height(angle, -0.1f) ? 1 : -1;
        for (float tilt = 0; tilt < Slack; tilt += 0.02f)
            if (Height(angle, up * tilt) >= Clear) return (angle, up * tilt);
        return (angle, up * Slack);
    }

    static Bar Make(object cape)
    {
        try
        {
            if (!StiffFrame.IsBanner(cape)) return new Bar();
            object Get(object from, string name) => from.GetType().GetField(name, Any)?.GetValue(from) ?? from.GetType().GetProperty(name, Any)!.GetValue(from)!;
            object segment = Get(cape, "Seg");
            var rig = (SkeletonRig)Get(Get(cape, "Ext"), "Rig");
            int first = (int)Get(segment, "Base");
            string[] names = [.. ((Array)Get(Get(segment, "Spec"), "Bones")).Cast<object>().Select(bone => (string)Get(bone, "Name"))];
            int[] pins = [.. Enumerable.Range(0, names.Length).Where(i => names[i].Contains("_r00_")).OrderBy(i => names[i], StringComparer.Ordinal)];
            int frame = Array.IndexOf(names, "LEAF_chain_frame_01");
            if (pins.Length < 2 || frame < 0 || rig.Handle("Bip01 Spine2") is not { } chest) return new Bar();
            return new Bar
            {
                Chest = chest, Bind = rig.BindPosition[chest], Pole = rig.BindPosition[first + frame],
                Near = rig.BindPosition[first + pins[0]], Far = rig.BindPosition[first + pins[^1]],
            };
        }
        catch (Exception)
        {
            return new Bar();
        }
    }
}

/// <summary>
/// Keeps the cloth on the bar while LEAF holds it. LEAF moves only so many wearers at once (its own limit, lowered further when a frame takes too long),
/// and for the rest it writes the last cloth again where it was, although the body moves on. A cape hides that; a banner's cloth was left in the air
/// beside its bar, most of all in big fights. Here every column of the cloth and every hanging piece goes along with its own point on the bar and
/// keeps hanging straight down. A wearer who crawls, falls or lies on the ground needs more than that, because the cloth has to sink and settle: LEAF is
/// asked to move those banners after all, a few at a time, until they lie still.
/// If a LEAF update changes the parts used here, banners behave as before.
/// </summary>
public static class HeldCloth
{
    const string CapeType = "PZA.LEAF.Meitou.Cloth.CapeChar", Chest = "Bip01 Spine2", Grid = "LEAF_cloth_", Chain = "LEAF_chain_";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Height of a pin above the feet, in model units, from which the cloth hangs freely, and at which it lies with the body.</summary>
    const float Hangs = 7, Lies = 2;

    /// <summary>One column of the cloth or one hanging piece: its bones, and where it is fastened, as modelled.</summary>
    sealed record Piece(Vector3 Pin, int[] Bones);

    sealed class Wearer
    {
        public int Chest, Written;
        public Vector3 Bind;
        public Piece[] Pieces = [];
        public Matrix4x4 Pose;      // the chest in the frame LEAF last moved the cloth
        public bool Sunk;           // whether the wearer was down in that frame
        public Vector3 Rest;        // where the bar was when the cloth last had a reason to move
        public double Until;        // when it will have settled
    }

    /// <summary>How long the cloth of a fallen wearer takes to settle, and what counts as a move. BannerSettings.Extra: how many LEAF would hold are moved per frame.</summary>
    const double Settles = 4;
    const float Stirs = 0.15f;

    [ThreadStatic] static Matrix4x4[]? t_previous;
    [ThreadStatic] static Matrix4x4 t_world;
    static Action<object, Matrix4x4[], Matrix4x4[], Matrix4x4>? s_again;
    static Func<double>? s_clock;
    static double s_frame;
    static int s_moved;

    static readonly ConditionalWeakTable<object, Wearer> s_wearers = new();
    static FieldInfo? s_written, s_off;
    static bool s_done;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(CapeType)).FirstOrDefault(t => t is not null) is not { } cape) return;

            (s_written, s_off) = (cape.GetField("Written", Any), cape.GetField("Off", Any));
            var (step, hold) = (LeafStep.Of(cape), cape.GetMethod("Hold", Any, [typeof(Matrix4x4[])]));
            if (s_written is null || s_off is null || step is null || hold is null)
            {
                context.Log("this version of LEAF does not let a held banner follow its bar");
                return;
            }

            context.Harmony.Patch(step, postfix: new HarmonyMethod(typeof(HeldCloth), nameof(Stepped)) { priority = Priority.Last });
            context.Harmony.Patch(hold, postfix: new HarmonyMethod(typeof(HeldCloth), nameof(Held)) { priority = Priority.Last });
            context.Log("the banner's cloth stays on its bar while LEAF holds it");

            s_clock = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("PZA.LEAF.Meitou.Cloth.ClothClock")).FirstOrDefault(t => t is not null)
                ?.GetProperty("GameSeconds", Any | BindingFlags.Static)?.GetMethod?.CreateDelegate<Func<double>>();
            s_again = LeafStep.Again(cape, step);
            if (s_clock is null || s_again is null || cape.GetMethod("StepFn", Any | BindingFlags.Static) is not { } frame)
            {
                context.Log("held banners of fallen wearers will not settle on the ground");
                return;
            }

            context.Harmony.Patch(frame, prefix: new HarmonyMethod(typeof(HeldCloth), nameof(Frame)), finalizer: new HarmonyMethod(typeof(HeldCloth), nameof(FrameDone)));
            context.Harmony.Patch(hold, prefix: new HarmonyMethod(typeof(HeldCloth), nameof(Settle)));
            context.Log("the banner's cloth sinks to the ground with a fallen or crawling wearer");
        }
        catch (Exception e)
        {
            context.Log("held banner cloth may leave its bar: " + e.Message);
        }
    }

    /// <summary>Where the wearer that LEAF is working on stands, while it does.</summary>
    public static Matrix4x4? World => t_previous is null ? null : t_world;

    static void Frame(Matrix4x4[] __5, in Matrix4x4 __6) => (t_previous, t_world) = (__5, __6);

    static void FrameDone() => t_previous = null;

    /// <summary>Before LEAF holds a cape: a banner whose wearer is down and that has not settled yet is moved instead.</summary>
    static bool Settle(object __instance, Matrix4x4[] __0)
    {
        if (t_previous is not { } previous) return true;
        var wearer = s_wearers.GetValue(__instance, Make);
        if (wearer.Pieces.Length == 0 || !BannerSettings.Now.Fallen || StiffFrame.Lying(__instance, __0, t_world) < 0.5f || Settled(wearer, __0, t_world)) return true;
        double now = s_clock!();

        if (now != Volatile.Read(ref s_frame))
        {
            Volatile.Write(ref s_frame, now);
            Volatile.Write(ref s_moved, 0);
        }
        if (Interlocked.Increment(ref s_moved) > BannerSettings.Now.Extra) return true;
        s_again!(__instance, __0, previous, t_world);
        return false;
    }

    /// <summary>Whether the cloth of a wearer who is down has come to rest. It starts to move again with its bar.</summary>
    static bool Settled(Wearer wearer, Matrix4x4[] bones, in Matrix4x4 world)
    {
        double now = s_clock!();
        var bar = Vector3.Transform(Vector3.Transform(wearer.Pieces[0].Pin, bones[wearer.Chest]), world);
        if (!wearer.Sunk || now < wearer.Until - Settles || Vector3.Distance(bar, wearer.Rest) > Stirs) (wearer.Rest, wearer.Until) = (bar, now + Settles);
        bool settled = now >= wearer.Until;
        DownedCloth.Rest(settled);
        return settled;
    }

    static void Stepped(object __instance, Matrix4x4[] __0, in Matrix4x4 __2)
    {
        var wearer = s_wearers.GetValue(__instance, Make);
        if (wearer.Pieces.Length == 0) return;
        int written = (int)s_written!.GetValue(__instance)!;
        if (written == wearer.Written) return;
        (wearer.Written, wearer.Pose) = (written, StiffFrame.Unstretched(__0[wearer.Chest], wearer.Bind));
        bool sunk = StiffFrame.Lying(__instance, __0, __2) >= 0.5f;
        if (sunk && s_clock is not null) Settled(wearer, __0, __2);
        else DownedCloth.Rest(false);
        wearer.Sunk = sunk;
    }

    static void Held(object __instance, Matrix4x4[] __0)
    {
        if (!s_wearers.TryGetValue(__instance, out var wearer) || wearer.Pieces.Length == 0 || wearer.Written == 0 || (bool)s_off!.GetValue(__instance)!) return;

        var pose = StiffFrame.Unstretched(__0[wearer.Chest], wearer.Bind);
        if (pose == wearer.Pose || !Matrix4x4.Invert(wearer.Pose, out var back)) return;
        var turned = Quaternion.CreateFromRotationMatrix(back * pose);
        foreach (var piece in wearer.Pieces)
        {
            var (from, to) = (Vector3.Transform(piece.Pin, wearer.Pose), Vector3.Transform(piece.Pin, pose));
            float lies = wearer.Sunk || DownedCloth.OnShoulder ? 0 : Math.Clamp((Hangs - to.Y) / (Hangs - Lies), 0, 1);   // cloth that has sunk already lies as it should
            var move = Matrix4x4.CreateTranslation(-from) * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(Quaternion.Identity, turned, lies)) * Matrix4x4.CreateTranslation(to);
            foreach (int bone in piece.Bones) __0[bone] *= move;
        }
    }

    static Wearer Make(object cape)
    {
        try
        {
            if (!StiffFrame.IsBanner(cape)) return new Wearer();
            object Get(object from, string name) => from.GetType().GetField(name, Any)?.GetValue(from) ?? from.GetType().GetProperty(name, Any)!.GetValue(from)!;
            object segment = Get(cape, "Seg");
            var rig = (SkeletonRig)Get(Get(cape, "Ext"), "Rig");
            int first = (int)Get(segment, "Base");
            string[] names = [.. ((Array)Get(Get(segment, "Spec"), "Bones")).Cast<object>().Select(bone => (string)Get(bone, "Name"))];
            if (rig.Handle(Chest) is not { } chest) return new Wearer();

            // "LEAF_cloth_banner_r00_c03" hangs from the top of its column, "LEAF_chain_tassel0_02" from its first link; the pole and bar have their own way
            static string Column(string name) => name.StartsWith(Grid, StringComparison.Ordinal)
                ? name[..name.LastIndexOf("_r", StringComparison.Ordinal)] + name[name.LastIndexOf('_')..] : name[..name.LastIndexOf('_')];
            var pieces = Enumerable.Range(0, names.Length)
                .Where(i => names[i].StartsWith(Grid, StringComparison.Ordinal) || names[i].StartsWith(Chain, StringComparison.Ordinal))
                .GroupBy(i => Column(names[i])).Where(g => g.Key is not (Chain + "frame" or Chain + "foot"))
                .Select(g => g.OrderBy(i => names[i], StringComparer.Ordinal).Select(i => first + i).ToArray())
                .Select(bones => new Piece(rig.BindPosition[bones[0]], bones));
            return new Wearer { Chest = chest, Bind = rig.BindPosition[chest], Pieces = [.. pieces] };
        }
        catch (Exception)
        {
            return new Wearer();
        }
    }
}

/// <summary>
/// Lets banners hang loose. LEAF pulls all cloth back to its modelled place a little every frame, which suits capes that lie on a back; it gives way
/// only to weather wind, not to walking or running. On a banner, which hangs free, that felt like a spring as soon as the wearer moved, and more
/// so on the tassels, which are pulled three times as hard. This changes those numbers for this mod's banners alone, while LEAF moves
/// them. If a LEAF update changes the parts used here, banners move as LEAF moves any cape.
/// </summary>
public static class LooseCloth
{
    const string Cloth = "PZA.LEAF.Meitou.Cloth.", Native = "PZA.LEAF.Meitou.Native.";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // how far cloth and hanging pieces are pulled back per 1/60 s (LEAF: 0.05 and 0.15), and how fast the pieces' own swing dies (LEAF: 0.08, air 1)
    static float StandingPull = 0.008f, MovingPull = 0.002f, StrandPull = 0f, StrandDamp = 0.15f, StrandAir = 0.5f;

    // the cloth itself (LEAF: 0.02, 0.004, 0.35, 0.35). LEAF turns a cape along with the shoulders and flares it out in a spin, by a frame that expects
    // cloth across the back. A banner hangs along the walking direction, where that frame flips over and kicks the cloth sideways, so both are off.
    static float GlobalDamp = 0.04f, BendComp = 0.01f, AngInertia = 1f, Centrifugal = 0f;

    // on a wearer who crawls or lies down the bar no longer runs level, and the cloth has to fall together under its own weight (LEAF: 0.0018, 0.014)
    static float LimpShear = 0.5f, LimpBend = 0.04f, LimpDamp = 0.08f;

    /// <summary>Speed (units per second) at which the pull is gone, and how fast it fades and comes back (per second).</summary>
    static float LooseSpeed = 8f, Fade = 8f, Return = 0.5f;

    // wind, in metres per second: up to Breeze nothing changes, from Storm on it has its full effect. LEAF softens strong wind for capes, which lie on a
    // back; a banner takes Lift times its force, comes and goes with the gusts (Surge), swings to both sides (Veer, radians) and flaps (LEAF: 0.28, 2.6). A runner
    // meets a wind of their own already, so of the extra force only the share Running is left at full speed (Fast, units per second)
    static float Breeze = 2f, Storm = 7f, Lift = 3f, Surge = 0.35f, Veer = 0.7f, Flap = 0.5f, FlapHz = 3.5f, Running = 0.15f, Fast = 70f;
    const float PushPerSpeed = 4.8f;    // LEAF's push for a wind of 1 m/s at its normal setting

    sealed class Motion
    {
        public Vector3 At;
        public double Time;
        public bool Started;
        public float Loose;
        public int Sunk;            // how limp the cloth was last made, in steps of 1/8
        public float Run;           // how fast the wearer moves, from 0 to 1, smoothed
        public float Wind;          // how stormy it was when LEAF last asked, from 0 to 1
        public int Blown;           // the same as the cloth was last made for, in steps of 1/8
    }

    static readonly ConditionalWeakTable<object, Motion> s_motions = new();
    static Func<double>? s_clock;
    static bool s_done;

    /// <summary>Whether this thread is moving one of our banners, and how loose that one is, from 0 to 1.</summary>
    [ThreadStatic] static bool t_ours;
    [ThreadStatic] static float t_loose, t_limp, t_blown;
    [ThreadStatic] static Motion? t_motion;
    static FieldInfo? s_solver, s_wind;
    static Func<object, Vector3, float, Vector3>? s_blown;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            Type? Named(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t is not null);
            if (Named(Cloth + "CapeChar") is not { } cape) return;

            var (rest, feel) = (Named(Native + "LeafCapeIni"), Named(Native + "LeafCapeParams"));
            s_clock = Named(Cloth + "ClothClock")?.GetProperty("GameSeconds", Any)?.GetMethod?.CreateDelegate<Func<double>>();
            var (step, settings) = (LeafStep.Of(cape), cape.GetMethod("Settings", Any));
            if (rest is null || feel is null || s_clock is null || step is null || settings is null || settings.ReturnType != rest)
            {
                context.Log("this version of LEAF does not let the banners hang loose: they move like capes");
                return;
            }

            int Offset(Type type, string field) => (int)Marshal.OffsetOf(type, field);
            (s_pull, s_ground, s_strandPull, s_strandDamp, s_strandAir) =
                (Offset(rest, "CapeHold"), Offset(rest, "GroundCollision"), Offset(feel, "StrandHoldBody"), Offset(feel, "StrandDamp"), Offset(feel, "StrandAirDrag"));

            var own = typeof(LooseCloth);
            context.Harmony.Patch(settings, postfix: new HarmonyMethod(own.GetMethod(nameof(Loosen), Any)!.MakeGenericMethod(rest, feel)));
            context.Harmony.Patch(step, prefix: new HarmonyMethod(own, nameof(Begin)), finalizer: new HarmonyMethod(own, nameof(End)));
            if (Named(Native + "LeafXpbdParams") is { } fabric && cape.GetField("XpbdForCheck", Any) is { } choose && choose.FieldType == typeof(Func<,>).MakeGenericType(fabric, fabric))
                own.GetMethod(nameof(Weave), Any)!.MakeGenericMethod(fabric).Invoke(null, [choose]);
            s_solver = cape.GetField("_solver", Any) is { } solver && solver.FieldType == typeof(int) ? solver : null;
            s_last = cape.GetField("_tLast", Any) is { } last && last.FieldType == typeof(double) ? last : null;
            context.Log("the banners hang loose while their wearer moves");

            s_wind = cape.GetField("WorldWindFor", Any) is { IsStatic: true } wind && wind.FieldType == typeof(Func<object, Vector3, float, Vector3>) ? wind : null;
            context.Log(s_wind is null ? "this version of LEAF does not let strong wind lift the banners" : "strong wind lifts the banners");
        }
        catch (Exception e)
        {
            context.Log("the banners will move like capes: " + e.Message);
        }
    }

    static int s_pull, s_ground, s_strandPull, s_strandDamp, s_strandAir;

    static void Begin(object __instance, Matrix4x4[] __0, in Matrix4x4 __2)
    {
        if (!StiffFrame.IsBanner(__instance)) return;

        var motion = s_motions.GetOrCreateValue(__instance);
        double time = s_clock!();
        float dt = (float)(time - motion.Time);
        if (!motion.Started || dt < 0 || dt > 0.5f) (motion.Started, motion.At, motion.Time) = (true, __2.Translation, time);
        else if (dt > 0)
        {
            float speed = Vector3.Distance(__2.Translation, motion.At) / dt;
            float target = Math.Clamp(speed / LooseSpeed, 0, 1);
            motion.Loose += Math.Clamp(target - motion.Loose, -Return * dt, Fade * dt);
            motion.Run += Math.Clamp(Math.Min(speed / Fast, 1) - motion.Run, -2 * dt, 2 * dt);
            (motion.At, motion.Time) = (__2.Translation, time);
        }

        Even(__instance, time);

        int sunk = (int)MathF.Round(StiffFrame.Lying(__instance, __0, __2) * 8);
        int blown = (int)MathF.Round(motion.Wind * 8);
        if ((sunk != motion.Sunk || blown != motion.Blown) && s_solver is not null)
        {
            (motion.Sunk, motion.Blown) = (sunk, blown);
            s_solver.SetValue(__instance, -1);   // LEAF then asks for the cloth again (Weave); the cloth itself stays where it is
        }

        Listen();
        (t_ours, t_motion, t_loose, t_limp, t_blown) = (true, motion, motion.Loose, motion.Sunk / 8f, motion.Blown / 8f);
    }

    static void End() => (t_ours, t_motion) = (false, null);

    /// <summary>
    /// LEAF moves cloth in steps of at most 1/120 s, as many as the frame needs. At a steady 60 or 120 frames per second the frames are now a hair
    /// shorter, now a hair longer, so the number of steps, and with it their length, changes all the time, and hanging pieces twitch. A frame that is
    /// barely too long for its steps is counted as fitting them; the little time left over is dropped.
    /// </summary>
    static void Even(object cape, double now)
    {
        if (s_last is null) return;
        double steps = (now - (double)s_last.GetValue(cape)!) * StepsPerSecond, whole = Math.Floor(steps);
        if (whole is >= 1 and <= 4 && steps > whole * Fits && steps <= whole * (1 + Spare)) s_last.SetValue(cape, now - whole * Fits / StepsPerSecond);
    }

    const double StepsPerSecond = 120, Fits = 0.9999, Spare = 0.06;
    static FieldInfo? s_last;

    /// <summary>Puts <see cref="Blow"/> behind LEAF's own wind, which LEAF sets up with its first weather.</summary>
    static void Listen()
    {
        if (s_wind?.GetValue(null) is not Func<object, Vector3, float, Vector3> given || given == s_blown) return;
        lock (s_motions)
        {
            if (s_wind.GetValue(null) is not Func<object, Vector3, float, Vector3> own || own == s_blown) return;
            s_blown = (wearer, at, scale) => Blow(own(wearer, at, scale), at, scale);
            s_wind.SetValue(null, s_blown);
        }
    }

    /// <summary>The wind LEAF gives a cape, made as strong as it is for one of our banners. Cloth that lies on the ground keeps LEAF's wind.</summary>
    static Vector3 Blow(Vector3 wind, Vector3 at, float scale)
    {
        if (!t_ours || t_motion is not { } motion) return wind;
        if (!BannerSettings.Now.Storms)
        {
            motion.Wind = 0;
            return wind;
        }
        float push = wind.Length(), speed = push / (PushPerSpeed * Math.Max(scale, 1e-3f));
        float storm = Math.Clamp((speed - Breeze) / (Storm - Breeze), 0, 1);
        motion.Wind = storm = storm * storm * (3 - 2 * storm);
        storm *= (1 - t_limp) * (1 - (1 - Running) * motion.Run);
        if (!(storm > 0)) return wind;

        // gusts travel with the wind, so banners a few steps apart take them one after the other
        float t = (float)(s_clock!() % 10000) - (at.X + at.Z) / 80;
        float gust = 1 + storm * Surge * (0.6f * MathF.Sin(1.1f * t) + 0.4f * MathF.Sin(2.7f * t + 1.3f));
        float turn = storm * Veer * (0.6f * MathF.Sin(1.7f * t + 2) + 0.4f * MathF.Sin(3.9f * t));
        return Vector3.TransformNormal(wind, Matrix4x4.CreateRotationY(turn)) * (gust * (1 + (Lift - 1) * storm));
    }

    static void Loosen<TRest, TFeel>(ref TRest __result, ref TFeel __0) where TRest : struct where TFeel : struct
    {
        if (!t_ours) return;
        Set(ref __result, s_pull, (StandingPull + (MovingPull - StandingPull) * t_loose) * (1 - t_limp));
        if (DownedCloth.OnShoulder) Set(ref __result, s_ground, 0);
        Set(ref __0, s_strandPull, StrandPull);
        Set(ref __0, s_strandDamp, StrandDamp);
        Set(ref __0, s_strandAir, StrandAir);
    }

    /// <summary>LEAF asks this for the cloth of every cape it sets up; only ours gets another one.</summary>
    static void Weave<TFabric>(FieldInfo choose) where TFabric : struct
    {
        var before = (Func<TFabric, TFabric>?)choose.GetValue(null);
        int Offset(string field) => (int)Marshal.OffsetOf<TFabric>(field);
        var (damp, bend, turn, flare, shear) = (Offset("GlobalDamp"), Offset("BendComp"), Offset("AngInertia"), Offset("Centrifugal"), Offset("ShearComp"));
        var (flap, flapHz) = (Offset("GustAmp"), Offset("GustHz"));
        choose.SetValue(null, (Func<TFabric, TFabric>)(fabric =>
        {
            if (before is not null) fabric = before(fabric);
            if (!t_ours) return fabric;
            Set(ref fabric, damp, GlobalDamp + (LimpDamp - GlobalDamp) * t_limp);
            Set(ref fabric, bend, BendComp + (LimpBend - BendComp) * t_limp);
            if (t_limp > 0)
            {
                float woven = Get(ref fabric, shear);
                Set(ref fabric, shear, woven * MathF.Pow(LimpShear / woven, t_limp));
            }
            if (t_blown > 0 && t_limp == 0)
            {
                Set(ref fabric, flap, Get(ref fabric, flap) + (Flap - Get(ref fabric, flap)) * t_blown);
                Set(ref fabric, flapHz, Get(ref fabric, flapHz) + (FlapHz - Get(ref fabric, flapHz)) * t_blown);
            }
            Set(ref fabric, turn, AngInertia);
            Set(ref fabric, flare, Centrifugal);
            return fabric;
        }));
    }

    static float Get<T>(ref T settings, int offset) where T : struct => Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref Unsafe.As<T, byte>(ref settings), offset));

    static void Set<T>(ref T settings, int offset, int value) where T : struct =>
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref Unsafe.As<T, byte>(ref settings), offset), value);

    static void Set<T>(ref T settings, int offset, float value) where T : struct =>
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref Unsafe.As<T, byte>(ref settings), offset), value);
}

/// <summary>
/// Keeps the cloth of a banner moving on wearers LEAF gives up on. LEAF puts a cape back into its modelled shape while its wearer is knocked out, dead,
/// in bed, carrying someone or working at a machine, and also while a single crippled limb dangles, so for everyone who crawls on a broken leg. A cape
/// lies on the back then; a banner stood out like a board. That goes for a wearer on someone's shoulder too, but the ground LEAF knows is at the shoulder
/// there, so for them the cloth is told that there is none (<see cref="OnShoulder"/>).
/// </summary>
public static class DownedCloth
{
    const string Cloth = "PZA.LEAF.Meitou.Cloth.", Bar = "LEAF_chain_frame_01";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // LEAF's numbers. Actions: 0 move, 2 modelled shape, 3 start again. Rules: 10 to 16 are the wearer's states above, 21 the wait after them, 22 "back"
    const int Move = 0, Hold = 1, Modelled = 2, Again = 3, FirstState = 10, LastState = 16, Waiting = 21, Back = 22;

    sealed class Kept { public bool Moving, Still; }

    static readonly ConditionalWeakTable<object, Kept> s_kept = new();
    static readonly ConditionalWeakTable<object, Kept> s_banners = new();   // LEAF's segments; Moving = one of our banners
    static Func<object, bool>? s_carried;
    static Func<object, int>? s_tier;
    const int Simulated = 2;    // LEAF's ranks: 0 none, 1 held, 2 to 4 moved
    static bool s_done;

    /// <summary>The wearer whose banner LEAF is about to move on this thread.</summary>
    [ThreadStatic] static object? t_wearer;

    /// <summary>Whether that wearer is carried by someone.</summary>
    [ThreadStatic] static bool t_carried;

    public static bool OnShoulder => t_carried;

    /// <summary>Notes whether the cloth of the wearer LEAF is working on has come to rest.</summary>
    public static void Rest(bool still)
    {
        if (t_wearer is { } wearer && s_kept.TryGetValue(wearer, out var kept)) kept.Still = still;
    }

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            Type? Named(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t is not null);
            if (Named(Cloth + "CapeChar") is not { } cape) return;

            var frame = cape.GetMethod("StepFn", Any);
            var gate = Named(Cloth + "States")?.GetMethod("Gate", Any);
            var states = Named(Cloth + "States");
            (s_carried, s_tier) = (Asked<bool>(states, "EvalIn", "Carried"), Asked<int>(states, "Tier"));
            if (frame is null || gate is null || s_carried is null || s_tier is null || !Fits(gate.ReturnType))
            {
                context.Log("this version of LEAF keeps the banner of a crawling or fallen wearer still");
                return;
            }

            var own = typeof(DownedCloth);
            context.Harmony.Patch(gate, postfix: new HarmonyMethod(own.GetMethod(nameof(Decided), Any)!.MakeGenericMethod(gate.ReturnType)));
            context.Harmony.Patch(frame, prefix: new HarmonyMethod(own, nameof(Begin)), finalizer: new HarmonyMethod(own, nameof(End)));
            context.Log("the banner's cloth keeps moving on crippled, fallen, carried and working wearers");
        }
        catch (Exception e)
        {
            context.Log("the banner of a crawling or fallen wearer may stay still: " + e.Message);
        }
    }

    /// <summary>Whether LEAF's decision begins with its action and its rule, as two whole numbers.</summary>
    static bool Fits(Type gate) =>
        gate.IsValueType && gate.GetProperty("Action") is { PropertyType.IsEnum: true } action && gate.GetProperty("Rule")?.PropertyType == typeof(int)
        && Marshal.OffsetOf(gate, "<Action>k__BackingField") == 0 && Marshal.OffsetOf(gate, "<Rule>k__BackingField") == 4
        && action.PropertyType.GetEnumUnderlyingType() == typeof(int)
        && Convert.ToInt32(Enum.Parse(action.PropertyType, "Simulate")) == Move && Convert.ToInt32(Enum.Parse(action.PropertyType, "Freeze")) == Hold
        && Convert.ToInt32(Enum.Parse(action.PropertyType, "Hide")) == Modelled
        && Convert.ToInt32(Enum.Parse(action.PropertyType, "Reset")) == Again;

    /// <summary>Reads one of LEAF's notes about a wearer (none: 0 or false).</summary>
    static Func<object, T>? Asked<T>(Type? states, params string[] path)
    {
        if (states?.GetField("s_slots", Any)?.GetValue(null) is not { } slots) return null;
        var slot = slots.GetType().GetGenericArguments()[1];
        var (wearer, found) = (Expression.Parameter(typeof(object)), Expression.Variable(slot));
        Expression note = found;
        foreach (string name in path)
        {
            if (note.Type.GetField(name, Any) is not { } field) return null;
            note = Expression.Field(note, field);
        }
        if (note.Type != typeof(T)) return null;

        return Expression.Lambda<Func<object, T>>(Expression.Block([found], Expression.Condition(
            Expression.Call(Expression.Constant(slots), slots.GetType().GetMethod("TryGetValue")!, wearer, found), note, Expression.Default(typeof(T)))), wearer).Compile();
    }

    static void Begin(object __0, object __3) => (t_wearer, t_carried) = (s_banners.GetValue(__3, IsBanner).Moving ? __0 : null, false);

    static void End() => (t_wearer, t_carried) = (null, false);

    static Kept IsBanner(object segment)
    {
        try
        {
            object Get(object from, string name) => from.GetType().GetField(name, Any)?.GetValue(from) ?? from.GetType().GetProperty(name, Any)!.GetValue(from)!;
            return new Kept { Moving = ((Array)Get(Get(segment, "Spec"), "Bones")).Cast<object>().Any(bone => (string)Get(bone, "Name") == Bar) };
        }
        catch (Exception)
        {
            return new Kept();
        }
    }

    static void Decided<TGate>(ref TGate __result) where TGate : struct
    {
        if (t_wearer is not { } wearer) return;
        ref int action = ref Unsafe.As<TGate, int>(ref __result);
        int rule = Unsafe.Add(ref action, 1);
        t_carried = s_carried!(wearer);
        var kept = s_kept.GetValue(wearer, static _ => new Kept());
        if (action == Modelled) kept.Moving = BannerSettings.Now.Fallen && (rule is >= FirstState and <= LastState or Waiting);
        else if (action != Again || rule != Back) kept.Moving = false;

        // The cloth never stopped, so there is nothing to start again either. Beyond the number of wearers LEAF moves at once, and when the cloth has come
        // to rest, it is only held; HeldCloth then moves a few of those that still have to sink.
        if (kept.Moving) action = kept.Still || s_tier!(wearer) < Simulated ? Hold : Move;
    }
}

/// <summary>
/// Gives LEAF the right time in a hosted game. The server sends its world only every second tick, and the picture is drawn between two of these; LEAF
/// counts each such step as a single tick and jumps over the other one. Its cloth then saw everyone run at double speed and stop dead, some 15 times
/// a second, and crumpled like paper. The clock is LEAF's own, so cloaks profit too. In single player nothing changes.
/// </summary>
public static class HostedClock
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const double TicksPerSecond = 30;

    static FieldInfo? s_seconds, s_session, s_alone, s_alpha;
    static Type? s_type;
    static Func<object, WorldSnapshot>? s_before, s_now;
    static bool s_done;

    public static void Add(ModContext context)
    {
        if (s_done) return;
        s_done = true;
        try
        {
            var clock = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("PZA.LEAF.Meitou.Cloth.ClothClock")).FirstOrDefault(t => t is not null);
            if (clock is null) return;

            var update = clock.GetMethod("Update", Any);
            var view = update?.GetParameters() is [var only] ? only.ParameterType.GetElementType() : null;
            s_seconds = clock.GetField("s_gameSeconds", Any);
            (s_session, s_alone, s_alpha) = (view?.GetField("Raw", Any), view?.GetField("World", Any), view?.GetField("SimulationAlpha", Any));
            if (s_seconds?.FieldType != typeof(double) || s_session is null || s_alone?.FieldType != typeof(bool) || s_alpha?.FieldType != typeof(float))
            {
                context.Log("this version of LEAF keeps its own time in hosted games: cloth may flutter there");
                return;
            }

            context.Harmony.Patch(update, postfix: new HarmonyMethod(typeof(HostedClock).GetMethod(nameof(Updated), Any)!.MakeGenericMethod(view!)));
            context.Log("cloth keeps the server's time in hosted games");
        }
        catch (Exception e)
        {
            context.Log("cloth may flutter in hosted games: " + e.Message);
        }
    }

    static void Updated<TView>(in TView __0) where TView : struct
    {
        object view = __0;
        if ((bool)s_alone!.GetValue(view)! || s_session!.GetValue(view) is not { } session) return;
        if (session.GetType() != s_type)
        {
            Func<object, WorldSnapshot>? Reader(string name) => session.GetType().GetProperty(name, Any) is { } property && property.PropertyType == typeof(WorldSnapshot)
                ? from => (WorldSnapshot)property.GetValue(from)! : null;
            (s_before, s_now, s_type) = (Reader("PreviousSnapshot"), Reader("CurrentSnapshot"), session.GetType());
        }

        if (s_before?.Invoke(session) is not { } before || s_now?.Invoke(session) is not { } now) return;
        long ticks = now.Tick - before.Tick;
        if (ticks is < 1 or > 60) return;   // paused, or another world
        s_seconds!.SetValue(null, (before.Tick + ticks * (double)Math.Clamp((float)s_alpha!.GetValue(view)!, 0f, 1f)) / TicksPerSecond);
    }
}

/// <summary>
/// Gives a banner on the ground the look of its quality. Meitou passes a loose item's own material on only for weapons; everything else gets the first
/// of its record's materials, which for a banner is the worst cloth, and without the holes cut out.
/// </summary>
public static class GroundLook
{
    static GameDatabase? s_db;
    [ThreadStatic] static string? t_material;   // zones are laid out on several threads

    public static void Add(ModContext context)
    {
        s_db = context.Data;
        try
        {
            var lay = AccessTools.Method("Meitou.Game.Rendering.Objects.WorldObjects:LayLooseItem") ?? throw new MissingMethodException("LayLooseItem");
            var item = AccessTools.Method(typeof(WorldObjectLayout), nameof(WorldObjectLayout.Item)) ?? throw new MissingMethodException("Item");
            context.Harmony.Patch(item, new HarmonyMethod(typeof(GroundLook), nameof(Dress)));
            context.Harmony.Patch(lay, new HarmonyMethod(typeof(GroundLook), nameof(Begin)), finalizer: new HarmonyMethod(typeof(GroundLook), nameof(End)));
            context.Log("a banner on the ground shows its own quality");
        }
        catch (Exception e)
        {
            context.Log("banners on the ground all show the worst cloth: " + e.Message);
        }
    }

    static void Begin(BuildingPlacement b) => t_material = b.ItemMaterial;

    static void End() => t_material = null;

    static void Dress(GameRecord item, ref GameRecord? material)
    {
        if (material is null && t_material is { Length: > 0 } id && BannerLooks.IsOurs(item.StringId) && BannerLooks.IsOurs(id)) material = s_db?.Find(id);
    }
}

/// <summary>
/// Rain on worn banners. Meitou wets everything a character wears, but takes a whole banner for cloth, on which hardly any drops stand. Our character
/// surface hook (wet.glsl, named in meitou.json) lets the pole, the metal, the bone and the leather hold them. It needs to know how wet the wearer is
/// and which picture layout the banner's model uses; both are looked up twice a second and handed over for every wearer in sight. The same hook draws
/// the blood (see <see cref="BannerBlood"/>), whose amount and colour go along.
/// </summary>
public static class RainLook
{
    const double Every = 0.5;

    /// <summary>The models with a picture layout of their own, by their names' start; every other banner has layout 1.</summary>
    static readonly (string Model, int Layout)[] s_layouts =
        [("Banner_HolyNation", 2), ("Banner_UnitedCities", 3), ("Banner_ShekKingdom", 4), ("Banner_Fogmen", 5), ("Banner_Beep", 6), ("Banner_Lon", 7),
         ("Banner_Moon", 8), ("Banner_Blade", 9), ("Banner_Tape", 10),
         ("Banner_Beak", 11), ("Banner_Bonedog", 12), ("Banner_Triquetra", 13),
         ("Banner_Cleavers", 14), ("Banner_Hand", 15), ("Banner_Bowl", 16), ("Banner_Thorns", 17),
         ("Banner_Hounds", 18), ("Banner_TradersGuild", 19), ("Banner_TechHunters", 20),
         ("Banner_SlaveTraders", 21), ("Banner_AntiSlavers", 22), ("Banner_WesternHive", 23),
         ("Banner_CrabRaiders", 24), ("Banner_Cannibals", 25), ("Banner_SecondEmpire", 26),
         ("Banner_Fishmen", 27),
         ("Banner_Flotsam", 28), ("Banner_Reavers", 29), ("Banner_SkinBandits", 30),
         ("Banner_DustBandits", 31), ("Banner_Nomads", 32), ("Banner_Mercs", 33),
         ("Banner_Manhunters", 34), ("Banner_RebelFarmers", 35), ("Banner_SandNinjas", 36),
         ("Banner_StoneRats", 37), ("Banner_SwampNinjas", 38), ("Banner_BlackDragon", 39),
         ("Banner_RedSabres", 40), ("Banner_BandOfBones", 41), ("Banner_Berserkers", 42),
         ("Banner_BlackDog", 43), ("Banner_SkeletonBandits", 44), ("Banner_CannibalHunters", 45),
         ("Banner_Kral", 46), ("Banner_Grayflayers", 47), ("Banner_ThrallMasters", 48)];

    static readonly Dictionary<CharacterId, (AttachSlot Slot, Vector4 Value)> s_given = [];
    static readonly HashSet<CharacterId> s_seen = [];
    static double s_wait;
    static int s_world = -1;

    public static void Add(ModContext context)
    {
        try
        {
            Hook(context);
        }
        catch (Exception e) when (e is MissingMethodException or TypeLoadException or MissingFieldException)
        {
            context.Log("no drops on the banners' poles: this Meitou lacks what they need (" + e.Message + ")");
        }
    }

    static void Hook(ModContext context)
    {
        if (context.CharacterSurface is not { } surface) return;
        surface.Mark(ask => ask.Part.Slot is not null && BannerLooks.IsOurs(ask.Part.Record.StringId));
        context.AddFrame(frame => Show(surface, frame));
        context.Log("rain leaves drops on the banners' poles");
    }

    static void Show(CharacterSurface surface, ModFrame frame)
    {
        if (s_world != frame.WorldNumber)   // the game forgets the values with the old world
        {
            s_world = frame.WorldNumber;
            s_given.Clear();
            s_wait = 0;
        }

        if ((s_wait -= frame.Seconds) > 0) return;
        s_wait = Every;

        // Drops stand on a surface as soon as it rains; the wetness builds up over minutes and dries as slowly.
        float wet = !BannerSettings.Now.Rain ? 0 : Math.Clamp(Math.Max(frame.SurfaceWetness, frame.Weather.Rain / 50f), 0, 1);
        var stains = BannerBlood.Now(frame);
        if (!(wet > 0) && !stains.Shown && s_given.Count == 0) return;

        s_seen.Clear();
        if (wet > 0 || stains.Shown)
        {
            foreach (var character in frame.Snapshot.Characters)
            {
                if (character.DrawnLook() is not { } look) continue;
                foreach (var part in look.Parts)
                {
                    if (part.Slot is not { } slot || !BannerLooks.IsOurs(part.Record.StringId)) continue;
                    float water = wet > 0 && !frame.IsInteriorAt(character.Position) ? wet : 0;
                    var (blood, colour) = BannerBlood.On(character, look, stains);
                    if (!(water > 0 || blood > 0)) break;

                    // The first number holds the layout and, so that no two banners are stained alike, one of 32 patterns.
                    var value = new Vector4(LayoutOf(part.Mesh) + 128 * ((uint)character.Id.GetHashCode() * 2654435769u >> 27), water, blood, colour);
                    s_seen.Add(character.Id);
                    if (s_given.TryGetValue(character.Id, out var given))
                    {
                        if (given.Slot == slot && given.Value == value) break;
                        if (given.Slot != slot) surface.SetValue(character.Id, given.Slot, default);
                    }

                    surface.SetValue(character.Id, slot, value);
                    s_given[character.Id] = (slot, value);
                    break;
                }
            }
        }

        foreach (var (id, given) in s_given)
        {
            if (s_seen.Contains(id)) continue;
            surface.SetValue(id, given.Slot, default);
            s_given.Remove(id);
        }
    }

    public static int LayoutOf(string mesh)
    {
        var name = mesh.AsSpan(mesh.LastIndexOfAny(['/', '\\']) + 1);
        foreach (var (model, layout) in s_layouts)
            if (name.StartsWith(model, StringComparison.OrdinalIgnoreCase)) return layout;
        return 1;
    }
}

/// <summary>
/// Which cloth a banner shows. A banner lists one cloth per quality in its FCS "material" list; the second value of each entry is the lowest item
/// quality (0 to 100) that shows it.
/// </summary>
public static class BannerLooks
{
    const string OurRecords = "-Banner.mod";

    public static bool IsOurs(string record) => record.EndsWith(OurRecords, StringComparison.Ordinal);

    /// <summary>The cloth record for the item's quality; null for anything that is not a banner with several looks.</summary>
    public static string? For(GameDatabase db, ItemInstance item)
    {
        if (item.Type != FcsRecordType.Armour || !IsOurs(item.Record)) return null;
        if (db.Find(item.Record) is not { } record || record.GetReferences("material") is not { Count: > 1 } looks) return null;

        string? best = null;
        int from = -1;
        foreach (var look in looks)
        {
            int lowest = look.Values.Value1;
            if (lowest > item.Level || lowest <= from) continue;
            (best, from) = (look.TargetStringId, lowest);
        }

        return best;
    }

    /// <summary>Gives the item its look; false when it already had it.</summary>
    public static bool Apply(GameDatabase db, ItemInstance item)
    {
        if (For(db, item) is not { } look || item.MaterialId == look) return false;
        item.MaterialId = look;
        return true;
    }
}

/// <summary>
/// Looks through every character's items, a share of the characters each tick (all of them in about two seconds), and corrects banners whose look
/// does not match their quality, such as banners from saves made before version 0.16.
/// </summary>
sealed class BannerLookSystem(PopulationData data) : ITickSystem
{
    const int Share = 64;

    public void SlowWorld(World world)
    {
        var characters = world.Characters;
        for (int slot = (int)(world.Tick % Share); slot < characters.HighWater; slot += Share)
        {
            if (characters.Cold(slot) is not { Inventory: { } inventory } cold) continue;

            bool worn = false;
            foreach (var item in inventory.All())
            {
                if (BannerLooks.For(data.Db, item) is not { } look) continue;
                bool changed = BannerLooks.Apply(data.Db, item);
                if (item.Section == "banner") worn |= changed || ShowsOther(cold, item, look);
            }

            if (worn) CharacterRefresh.Refresh(data, cold, CharacterRefreshKind.Equipment);
        }
    }

    /// <summary>True when the character's body was built with another cloth on this banner.</summary>
    static bool ShowsOther(CharacterCold cold, ItemInstance item, string look)
    {
        if (cold.Appearance is not { } body) return false;
        foreach (var part in body.Parts)
            if (part.Record.StringId == item.Record && part.Material?.StringId != look) return true;
        return false;
    }
}

/// <summary>
/// Gives one member of every new roaming squad and caravan the banner of its faction, worn in the Banner slot on top of the usual gear, so it can be
/// looted. Town guards, residents, shop staff and slaves never get one. Squads from saves made before this version keep what they had.
/// </summary>
public sealed class BannerBearers : ICharacterSpawnObserver
{
    /// <summary>FACTION record and the banner its squads carry.</summary>
    static readonly Dictionary<string, string> s_banners = new(StringComparer.Ordinal)
    {
        ["1083-gamedata.base"] = "13-Banner.mod",            // The Holy Nation
        ["defaultEmpireFactionSID"] = "15-Banner.mod",       // United Cities
        ["11624-Dialogue (10).mod"] = "17-Banner.mod",       // Shek Kingdom
        ["48814-Dialogue.mod"] = "19-Banner.mod",            // Hounds
        ["1088-gamedata.base"] = "21-Banner.mod",            // Traders Guild
        ["1233-gamedata.base"] = "23-Banner.mod",            // Tech Hunters
        ["58229-Dialogue.mod"] = "25-Banner.mod",            // Anti-Slavers
        ["18000-gamedata.base"] = "27-Banner.mod",           // Western Hive
        ["51646-Dialogue.mod"] = "930-Banner.mod",           // Empire Peasants
        ["51357-rebirth.mod"] = "940-Banner.mod",            // Kral's Chosen
        ["56777-Dialogue.mod"] = "960-Banner.mod",           // Southern Hive
        ["62806-rebirth.mod"] = "970-Banner.mod",            // Crab Raiders
        ["49356-rebirth.mod"] = "980-Banner.mod",            // Second Empire, three factions in the data
        ["1533874-rebirth.mod"] = "980-Banner.mod",          // Second Empire Exile
        ["57737-rebirth.mod"] = "980-Banner.mod",            // Skeleton Legion
        ["63028-Dialogue.mod"] = "990-Banner.mod",           // Skin Bandits
        ["16855-gamedata.base"] = "1000-Banner.mod",         // Cannibal Hunters
        ["62792-rebirth.mod"] = "1070-Banner.mod",         // Skeleton Bandits
        ["62805-rebirth.mod"] = "1080-Banner.mod",         // Reavers
        ["1084-gamedata.base"] = "1090-Banner.mod",          // Slave Traders
        ["49377-rebirth.mod"] = "1100-Banner.mod",         // Flotsam Ninjas
        ["42022-rebirth.mod"] = "1110-Banner.mod",         // Holy Nation Outlaws
        ["42097-rebirth.mod"] = "1130-Banner.mod",         // Nomads
        ["1214-gamedata.base"] = "1140-Banner.mod",         // Mercenary Guild
        ["200-gamedata.base"] = "1150-Banner.mod",         // Dust Bandits
        ["518-gamedata.base"] = "1160-Banner.mod",         // Cannibals
        ["54587-rebirth.mod"] = "1170-Banner.mod",         // Manhunters
        ["54297-rebirth.mod"] = "1180-Banner.mod",         // Rebel Farmers
        ["1532900-__world reactions NE.mod"] = "1180-Banner.mod",         // Rebel Swordsmen, who lead the heavier farmer squads
        ["1085-gamedata.base"] = "1190-Banner.mod",         // Sand Ninjas
        ["56595-Dialogue.mod"] = "1200-Banner.mod",         // Band of Bones
        ["42257-rebirth.mod"] = "1210-Banner.mod",         // Berserkers
        ["56644-Dialogue.mod"] = "1220-Banner.mod",         // Black Dog
        ["48753-Dialogue.mod"] = "1230-Banner.mod",         // Stone Rats
        ["1532482-__May 18 2.mod"] = "1240-Banner.mod",         // Yabuta Outlaws
        ["51638-rebirth.mod"] = "1250-Banner.mod",         // Swamp Ninjas
        ["51652-rebirth.mod"] = "1260-Banner.mod",         // Red Sabres, "water clan" in the data
        ["18007-rebirth.mod"] = "1270-Banner.mod",         // Black Dragon Ninjas
        ["42264-gamedata.base"] = "1280-Banner.mod",         // United Heroes League
        ["95512-rebirth.mod"] = "1290-Banner.mod",         // Scavengers
        ["96156-rebirth.mod"] = "1300-Banner.mod",         // Vagrants
        ["97613-rebirth.mod"] = "1310-Banner.mod",         // Thrall Masters
        ["48791-Dialogue.mod"] = "1320-Banner.mod",         // Grayflayers
        ["96261-rebirth.mod"] = "1330-Banner.mod",         // Gorrillo Bandits
        ["42088-rebirth.mod"] = "1360-Banner.mod",         // Skeletons, whose rebels in the Holy Nation go in groups
        ["18893-rebirth.mod"] = "1400-Banner.mod",         // Fogmen
        ["96359-rebirth.mod"] = "1460-Banner.mod",         // Fishmen
    };

    /// <summary>Squads that only share a faction's name in the data, or that have lost it, and would not carry its banner.</summary>
    static readonly HashSet<string> s_never = new(StringComparer.Ordinal)
    {
        "3950-gamedata.base", "2206-gamedata.base", "42064-rebirth.mod",   // drifters, filed under the Tech Hunters
        "54294-rebirth.mod",                                                // escaped slaves, filed under the Empire Peasants
        "1531882-rebirth.mod", "1531973-__May 18.mod",                      // hivers lost after their queen's death
        "66518-Dialogue.mod",                                               // Hounds in their own house
        "42223-Dialogue.mod",                                               // recruits for hire, filed under the Tech Hunters
        "9477-Dialogue.mod", "96343-Dialogue.mod", "1532241-rebirth.mod",   // gate guards and hive workers that no town uses
    };

    /// <summary>Where the data lists the squads that travel the world: regions, towns' roaming squads, factions' armies, raids and visits.</summary>
    static readonly string[] s_roamingLists = ["homeless spawns", "roaming squads", "squads to use"];

    /// <summary>Where the data lists the squads that stay in a town or a house.</summary>
    static readonly string[] s_townLists = ["residents", "bar squads", "housemates", "squads", "default resident", "slaves", "prisoners"];

    /// <summary>Patrols that the data keeps in a base. They count as patrols when the debug menu puts them in the open.</summary>
    static readonly HashSet<string> s_patrols = new(StringComparer.Ordinal)
    {
        "1406-gamedata.base",                      // Holy Army Patrol
        "18877-rebirth.mod",                       // Inquisitor homestation patrol
        "54542-rebirth.mod",                       // slaver town guard patrol
        "1532858-__world reactions NE.mod",        // reaver patrol brink town patrol
        "1532934-__world reactions NE.mod",        // yabuta town patrol
        "1535072-__November6.mod",                 // anti-slaver town patrol
    };

    readonly PopulationData _data;
    readonly RngPurpose _purpose;
    readonly Action<string>? _log;
    readonly HashSet<string> _roaming, _stationed;
    bool _failed;

    public BannerBearers(PopulationData data, RngPurpose purpose, Action<string>? log = null)
    {
        (_data, _purpose, _log) = (data, purpose, log);
        (_roaming, _stationed) = (Listed(data, s_roamingLists), Listed(data, s_townLists));
        log?.Invoke($"one member of every new roaming squad and caravan of {s_banners.Values.Distinct().Count()} factions wears its banner");
    }

    static HashSet<string> Listed(PopulationData data, string[] lists)
    {
        var squads = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in data.Db.Records.Values)
            foreach (string list in lists)
                foreach (var squad in record.GetReferences(list)) squads.Add(squad.TargetStringId);
        return squads;
    }

    /// <summary>The banner a squad template's travelling squads carry in the hands of a faction; null for none.</summary>
    public string? BannerOf(string template, int faction) =>
        !s_never.Contains(template) && _data.Db.Find(template) is { Type: FcsRecordType.SquadTemplate or FcsRecordType.UniqueSquadTemplate }
            && (uint)faction < (uint)_data.Factions.Count && s_banners.TryGetValue(_data.Factions[faction].Id, out string? banner)
            ? banner : null;

    /// <summary>
    /// Whether a squad made this way travels. Platoons and wild squads always do, also those another mod sends out by its own code, which no list
    /// names. Towns fill their gaps with the same kind as platoons, and the debug menu can make any squad, so there the data decides.
    /// </summary>
    public bool Travels(string template, CharacterSpawnKind kind, int site) => kind switch
    {
        CharacterSpawnKind.Platoon or CharacterSpawnKind.Wild => true,
        CharacterSpawnKind.PlatoonRegenerate => _roaming.Contains(template),
        CharacterSpawnKind.BossRespawn => site < 0 && _roaming.Contains(template),
        CharacterSpawnKind.Debug => _roaming.Contains(template) || !_stationed.Contains(template) || s_patrols.Contains(template),
        _ => false,
    };

    /// <summary>
    /// <see cref="CharacterSpawned"/> for a character made during a tick, which Meitou does not pass on. A second call for the same squad changes
    /// nothing, so a Meitou that does pass them on is no trouble. An error stops this for the world, as Meitou does with a failing observer.
    /// </summary>
    internal void SpawnedInTick(World world, CharacterId id, Squad squad, CharacterSpawnKind kind, bool isRespawn)
    {
        if (_failed) return;
        try
        {
            if (!world.Characters.TryResolveNext(id, out int slot) || world.Characters.Cold(slot) is not { } cold) return;

            // A unique character brought back by the server's boss respawn counts as one, whatever made its squad.
            bool unique = UniqueCharacters.IsUnique(_data.Db.Find(cold.RecordId));
            int respawns = unique ? world.Uniques.RespawnCount(cold.RecordId) : 0;
            if (respawns > 0) (kind, isRespawn) = (CharacterSpawnKind.BossRespawn, true);
            CharacterSpawned(world, new CharacterSpawned(id, cold.RecordId, squad.TemplateId, squad.Id, cold.Faction, squad.Town, kind, unique,
                isRespawn, respawns));
        }
        catch (Exception e)
        {
            _failed = true;
            _log?.Invoke($"squads get no more banners in this world: {e.GetType().Name}: {e.Message}");
        }
    }

    public void CharacterSpawned(World world, in CharacterSpawned spawn)
    {
        if (!Travels(spawn.TemplateId, spawn.Kind, spawn.Site) || BannerOf(spawn.TemplateId, spawn.Faction) is not { } banner) return;
        if (world.Squads.Find(spawn.SquadId) is not { SlaveCreated: false } squad || squad.Members.Count < 2) return;
        if (_data.Items.Create(banner, 1, 0) is not { } sample) return;

        // Anyone may be the bearer, the leader too: a draw among those who can wear one. All members are there before the first of them is
        // announced, so every call of the same squad draws the same member.
        var able = new List<CharacterId>();
        foreach (var id in squad.Members)
        {
            if (Person(world, id) is not { } member) continue;
            if (member.Inventory!.Items.Any(i => i.Section == Section)) return;   // the squad has its banner
            if (member.SlaveState == 0 && sample.WearableBy(member.Race?.StringId)) able.Add(id);
        }
        if (able.Count == 0) return;

        // A Fog Prince or an Alpha Gurgler lets nobody else carry it.
        if (able.Any(id => IsChief(Person(world, id)))) able.RemoveAll(id => !IsChief(Person(world, id)));

        ulong roll = Rng.Hash(world.Seed, Rng.Key(squad.Members[0]), _purpose, Rng.StableHash(spawn.TemplateId));

        // Members who join later are announced alone: the first of them takes the banner over when it was lost.
        if (able[Rng.Int(roll, able.Count)] != spawn.Character && !(spawn.IsRespawn && able.Contains(spawn.Character))) return;
        if (Person(world, spawn.Character) is not { } cold) return;
        if (_data.Items.Create(banner, 1, IsChief(cold) ? ChiefQuality(world, spawn.Character) : QualityFor(cold)) is not { } item) return;

        item.Section = Section;
        cold.Inventory!.Items.Add(item);
        CharacterRefresh.Refresh(_data, cold, CharacterRefreshKind.Equipment);
    }

    const string Section = "banner";

    CharacterCold? Person(World world, CharacterId id) =>
        world.Characters.TryResolveNext(id, out int slot) && world.Characters.Cold(slot) is { IsPlayer: false, Inventory: not null } cold
            && _data.Db.Find(cold.RecordId) is { Type: FcsRecordType.Character } ? cold : null;

    const string FogPrince = "42028-rebirth.mod", AlphaGurgler = "97659-rebirth.mod";

    static bool IsChief(CharacterCold? cold) => cold?.RecordId is FogPrince or AlphaGurgler;

    /// <summary>
    /// Fogmen and Fishmen fight too badly for anything above Standard, so the banner of a Fog Prince or an Alpha Gurgler does not follow skill: three
    /// in six are High, two are Specialist and one is Masterwork.
    /// </summary>
    int ChiefQuality(World world, CharacterId id)
    {
        int draw = Rng.Int(Rng.Hash(world.Seed, Rng.Key(id), _purpose, Rng.StableHash("prince")), 6);
        return CharacterGenerator.QualityOfGrade(draw < 3 ? 3 : draw < 5 ? 4 : 5);
    }

    /// <summary>The banner's quality in the wearer's hands: the grade that the average of their melee attack and melee defence reaches.</summary>
    static int QualityFor(CharacterCold cold)
    {
        float skill = cold.Stats is { } stats ? (stats[StatsEnumerated.MeleeAttack] + stats[StatsEnumerated.MeleeDefence]) / 2 : 0;
        int grade = 0;
        while (grade < s_skillOfGrade.Length && skill >= s_skillOfGrade[grade]) grade++;
        return CharacterGenerator.QualityOfGrade(grade);
    }

    /// <summary>
    /// The average skill from which a banner is Shoddy, Standard, High, Specialist and Masterwork. Even steps below the item levels themselves (20 to
    /// 95), which no fighter of the twelve factions' roaming squads reaches: the best have about 90, most of them 40 to 55.
    /// </summary>
    static readonly float[] s_skillOfGrade = [15, 30, 45, 60, 75];
}
