using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Saves;

namespace Viridis.Selection;

/// <summary>
/// The portrait represents a real character model at all times. The lobby, starting deck,
/// preferred character and save file all get their IDs through the game's normal path.
/// </summary>
public static class SingleplayerSelector
{
    private static readonly ConditionalWeakTable<NCharacterSelectScreen, DeckSwitch> Switches = new();
    private static Type _mainType = null!;
    private static Type _bType = null!;
    private static Type _cType = null!;

    public static void Install(Type mainCharacter, Type bCharacter, Type cCharacter)
    {
        if (_mainType != null)
            return;
        Type[] types = [mainCharacter, bCharacter, cCharacter];
        if (types.Distinct().Count() != types.Length || types.Any(t => !typeof(CharacterModel).IsAssignableFrom(t)))
            throw new ArgumentException("Viridis requires three distinct character types.");

        _mainType = mainCharacter;
        _bType = bCharacter;
        _cType = cCharacter;
        var harmony = new Harmony("Viridis.SingleplayerSelector");
        var screen = typeof(NCharacterSelectScreen);
        HarmonyMethod Hook(string name) => new(typeof(SingleplayerSelector), name);
        harmony.Patch(AccessTools.DeclaredMethod(screen, nameof(NCharacterSelectScreen.OnSubmenuOpened)),
            prefix: Hook(nameof(BeforeOpen)));
        harmony.Patch(AccessTools.DeclaredMethod(screen, nameof(NCharacterSelectScreen.SelectCharacter)),
            postfix: Hook(nameof(AfterSelect)));
        harmony.Patch(AccessTools.DeclaredMethod(screen, nameof(NCharacterSelectScreen.BeginRun)),
            prefix: Hook(nameof(BeforeRun)));
        harmony.Patch(AccessTools.DeclaredMethod(screen, nameof(NCharacterSelectScreen.OnSubmenuClosed)),
            prefix: Hook(nameof(BeforeClose)));

        // Special modes bypass RitsuLib's standard character-select policy. Change only their
        // direct roster reads, including the separate pick for Dread's rotating portrait.
        foreach (var (typeName, methodName) in new[]
        {
            ("Nodes.Screens.CustomRun.NCustomRunScreen", "InitCharacterButtons"),
            ("Nodes.Screens.Blitz.NBlitzScreen", "InitCharacterButtons"),
            ("Nodes.Screens.Dread.NDreadScreen", "InitCharacterButtons"),
            ("Helpers.AscensionHelper", "GetRotatingCharacterIdForStreak"),
            ("Nodes.Screens.DailyRun.NDailyRunScreen", "SetupLobbyParams")
        })
        {
            var type = screen.Assembly.GetType($"MegaCrit.Sts2.Core.{typeName}");
            if (type != null && AccessTools.DeclaredMethod(type, methodName) is { } method)
                harmony.Patch(method, transpiler: Hook(nameof(FilterMenuRoster)));
        }
        Log.Info("[Viridis] Singleplayer character selector installed.");
    }

    private static IEnumerable<CodeInstruction> FilterMenuRoster(IEnumerable<CodeInstruction> instructions)
        => instructions.MethodReplacer(AccessTools.PropertyGetter(typeof(ModelDb), nameof(ModelDb.AllCharacters)),
            AccessTools.DeclaredMethod(typeof(SingleplayerSelector), nameof(NonStandardCharacters)));

    private static bool IsHiddenVariant(Type? type) => type == _bType || type == _cType;

    private static IEnumerable<CharacterModel> NonStandardCharacters()
        => ModelDb.AllCharacters.Where(character => !IsHiddenVariant(character.GetType()));

    private static void BeforeOpen(NCharacterSelectScreen __instance)
    {
        try
        {
            Detach(__instance);
            // RitsuLib may have reparented the button strip into a scroller after _Ready.
            var strip = __instance.GetNodeOrNull<Godot.Control>("CharSelectButtons") ?? __instance;
            var slot = strip.FindChildren("*", owned: false).OfType<NCharacterSelectButton>()
                .FirstOrDefault(button => button.Character?.GetType() == _mainType || IsHiddenVariant(button.Character?.GetType()));
            if (slot == null)
                return;

            var main = ModelDb.GetByIdOrNull<CharacterModel>(ModelDb.GetId(_mainType));
            if (main?.GetType() != _mainType)
                return;
            // Menus can be reused by multiplayer even if the previous lobby disappeared mid-transition.
            if (IsHiddenVariant(slot.Character.GetType()))
                Bind(__instance, slot, main);
            if (__instance.Lobby?.NetService.Type != NetGameType.Singleplayer)
                return;

            var alternate = ModelDb.GetByIdOrNull<CharacterModel>(ModelDb.GetId(_bType));
            var fusion = ModelDb.GetByIdOrNull<CharacterModel>(ModelDb.GetId(_cType));
            if (alternate?.GetType() != _bType || fusion?.GetType() != _cType
                || alternate.Id == main.Id || fusion.Id == main.Id || fusion.Id == alternate.Id)
            {
                Log.Warn("[Viridis] Missing or conflicting variant character ID. Keeping the main portrait.");
                return;
            }

            var selector = new DeckSwitch(__instance, slot, main, alternate, fusion);
            Switches.Add(__instance, selector);
            // Restore before GetPreferredCharacterButton runs, otherwise a hidden variant has no match.
            var preferred = SaveManager.Instance.Progress.PreferredStandardCharacter;
            if (preferred == alternate.Id)
                Bind(__instance, slot, alternate);
            else if (preferred == fusion.Id)
                Bind(__instance, slot, fusion);
        }
        catch (Exception ex)
        {
            Log.Error($"[Viridis] Could not initialize the deck switch: {ex}");
            Detach(__instance);
        }
    }

    internal static void Bind(NCharacterSelectScreen screen, NCharacterSelectButton slot, CharacterModel character)
    {
        bool wasLocked = slot.IsLocked;
        slot.Init(character, screen);
        // RitsuLib 0.6.16 filters random-ineligible characters during Init. Re-check the real
        // unlock state outside that temporary scope, including the native lock icon and focus.
        if (slot.IsLocked || wasLocked)
            slot.UnlockIfPossible();
        if (slot.IsLocked)
            throw new InvalidOperationException($"Character {character.Id} is locked.");
    }

    private static void AfterSelect(NCharacterSelectScreen __instance, NCharacterSelectButton __0)
    {
        if (Switches.TryGetValue(__instance, out var selector))
            selector.Refresh(__0);
    }

    // Do not restore the A portrait here. BeginRun still reads the selected ID for preferences.
    private static void BeforeRun(NCharacterSelectScreen __instance)
    {
        if (Switches.TryGetValue(__instance, out var selector))
            selector.Hide();
    }

    private static void BeforeClose(NCharacterSelectScreen __instance) => Detach(__instance);

    private static void Detach(NCharacterSelectScreen screen)
    {
        if (!Switches.TryGetValue(screen, out var selector))
            return;
        Switches.Remove(screen);
        try
        {
            selector.Detach();
        }
        catch (Exception ex)
        {
            Log.Warn($"[Viridis] Could not reset the character portrait: {ex.Message}");
        }
    }
}
