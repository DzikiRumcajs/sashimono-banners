using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Meitou.Data.Gameplay.Construction;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace BannerSlot;

/// <summary>
/// Groups our banners at the end of a bench's list of items, under a "Banners" heading that opens and closes the group when clicked.
/// Only what the player's own screen shows is changed: the bench's recipes, the crafting orders and other players see nothing of it.
/// </summary>
public static class BannerHeading
{
    /// <summary>The heading's place in the list; no recipe has this key, and no order with it ever leaves this class.</summary>
    public const string Key = "banner-heading";

    /// <summary>Whether the group is closed. Kept until the game is closed.</summary>
    public static bool Closed;

    static MethodInfo? s_say;
    static IReadOnlyList<CraftOptionView>? s_from, s_to;
    static bool s_closed, s_searching;

    public static void Add(ModContext context)
    {
        try
        {
            var player = Client("Meitou.Game.PlayerInterface");
            var tab = AccessTools.Method(Client("Meitou.Game.Ui.Hud.OverviewCraftTab"), "DrawItemsColumn");
            var windows = Client("Meitou.Game.Ui.ProductionWindows");
            var list = AccessTools.Method(windows, "AddCraftItems");
            var action = AccessTools.Method(windows, "CraftAction");
            s_say = AccessTools.Method(player, "Say", [typeof(SimCommand)]);
            if (tab is null || list is null || action is null || s_say is null) throw new MissingMethodException("the Craft tab has changed");

            // Meitou 0.53 draws each row in a method of its own and keeps the search in a field; older versions pass it along.
            var row = AccessTools.DeclaredMethod(tab.DeclaringType, "DrawRecipeRow");
            bool passed = tab.GetParameters().Any(p => p.Name == "search");
            if (!passed && AccessTools.DeclaredField(tab.DeclaringType, "_search")?.FieldType != typeof(string))
                throw new MissingMemberException("the Craft tab's search has changed");

            // The clicks first: without them the heading must not be shown.
            var clicks = new HarmonyMethod(typeof(BannerHeading), nameof(Clicks));
            context.Harmony.Patch(row ?? tab, transpiler: clicks);
            context.Harmony.Patch(action, transpiler: clicks);
            context.Harmony.Patch(tab, prefix: new HarmonyMethod(typeof(BannerHeading), passed ? nameof(Column) : nameof(SearchedColumn)));
            context.Harmony.Patch(list, prefix: new HarmonyMethod(typeof(BannerHeading), nameof(Rows)));
            context.Log("banners have their own heading in the crafting list");
        }
        catch (Exception e)
        {
            context.Log($"no Banners heading in the crafting list: {e.Message}");
        }
    }

    /// <summary>A type of the game's own interface. It is internal, so it is found by name.</summary>
    static Type Client(string name) =>
        AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "MeitouClient").GetType(name, throwOnError: true)!;

    static void Column(ref IReadOnlyList<CraftOptionView> options, string search) => options = Grouped(options, search.Length > 0);

    static void SearchedColumn(ref IReadOnlyList<CraftOptionView> options, string ____search) => Column(ref options, ____search ?? "");

    static void Rows(ref IReadOnlyList<CraftOptionView> options) => options = Grouped(options, false);

    /// <summary>The list with our banners last, under their heading. A search shows the banners it finds even when the group is closed.</summary>
    public static IReadOnlyList<CraftOptionView> Grouped(IReadOnlyList<CraftOptionView> options, bool searching)
    {
        // Asked for on every frame, while the list itself seldom changes.
        if (ReferenceEquals(options, s_from) && s_closed == Closed && s_searching == searching && s_to is not null) return s_to;

        var banners = options.Where(o => o.Listed && IsBanner(o)).ToList();
        IReadOnlyList<CraftOptionView> result = options;
        if (banners.Count > 0)
        {
            var list = options.Where(o => !IsBanner(o)).ToList();
            if (!searching)
                list.Add(new CraftOptionView(Key, $"{(Closed ? "+" : "-")}  BANNERS ({banners.Count})", CraftKind.Armour, 0, 0, [], true) { Listed = true });
            if (searching || !Closed) list.AddRange(banners);
            result = list;
        }

        (s_from, s_to, s_closed, s_searching) = (options, result, Closed, searching);
        return result;
    }

    static bool IsBanner(CraftOptionView option) => option.Kind == CraftKind.Armour && BannerLooks.IsOurs(option.Key);

    /// <summary>
    /// Sends the orders of the Craft tab through <see cref="Order"/>. The call itself is replaced, not the method it calls, because that one is short
    /// enough for the compiler to copy into its callers, where a patch would miss it.
    /// </summary>
    static IEnumerable<CodeInstruction> Clicks(IEnumerable<CodeInstruction> code)
    {
        int found = 0;
        foreach (var line in code)
        {
            if (line.Calls(s_say))
            {
                line.opcode = OpCodes.Call;
                line.operand = AccessTools.Method(typeof(BannerHeading), nameof(Order));
                found++;
            }

            yield return line;
        }

        if (found == 0) throw new MissingMethodException("no crafting order found in the Craft tab");
    }

    /// <summary>A click on the heading opens or closes the group; every other order goes to the game as before.</summary>
    static void Order(object player, SimCommand command)
    {
        if (command is QueueCraft { Option: Key }) Closed = !Closed;
        else s_say!.Invoke(player, [command]);
    }
}
