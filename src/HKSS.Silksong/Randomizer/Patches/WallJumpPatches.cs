// Based on BatAtVideoGames' Silksong Archipelago Randomizer, src/SilksongRandomizer/Patches/WallJumpPatches.cs (MIT)
#nullable disable
using HarmonyLib;
using SilksongRandomizer;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HutongGames.PlayMaker.Actions;

internal static class HeroControllerWallJumpPatch
{
    [HarmonyPatch(typeof(PlayerDataVariableTest), nameof(PlayerDataVariableTest.OnEnter))]
    private static class DrifterWallSlide
    {
        private static bool Prefix(PlayerDataVariableTest __instance)
        {
            SaveState state = SaveState.Instance;
            if (state == null || !state.IsRandomized(ItemType.Skill) ||
                __instance.VariableName.Value != "hasWalljump" ||
                __instance.Fsm.Name != "Umbrella Float") return true;
            string name = __instance.State.Name;
            if (name != "Start Wall Slide L?" && name != "Start Wall Slide R?") return true;
            HeroController hero = HeroController.instance;
            if (hero == null || !ReferenceEquals(__instance.Fsm, hero.umbrellaFSM?.Fsm)) return true;
            bool owns = state.canWallJump && DirectionalAbilities.Cling(state, name == "Start Wall Slide R?");
            __instance.Fsm.Event(owns.Equals(__instance.ExpectedValue.GetValue()) ?
                __instance.IsExpectedEvent : __instance.IsNotExpectedEvent);
            __instance.Finish();
            return false;
        }
    }

    [HarmonyPatch(typeof(HeroController), "DoWallJump")]
    private static class WallJumpAction
    {
        private static bool Prefix(HeroController __instance)
        {
            SaveState state = SaveState.Instance;
            return state == null || !state.IsRandomized(ItemType.Skill) ||
                (state.canWallJump && DirectionalAbilities.Cling(state, DirectionalAbilities.WallRight(__instance)));
        }
    }

    [HarmonyPatch(typeof(HeroController), "BeginWallSlide", typeof(bool))]
    private static class BeginWallSlidePatch
    {
        private static bool Prefix(ref bool ___touchingWallL, ref bool ___touchingWallR,
            out (bool left, bool right) __state)
        {
            __state = (___touchingWallL, ___touchingWallR);
            SaveState state = SaveState.Instance;
            if (state == null || !state.IsRandomized(ItemType.Skill)) return true;
            if (!state.canWallJump) return false;
            ___touchingWallL &= DirectionalAbilities.Cling(state, false);
            ___touchingWallR &= DirectionalAbilities.Cling(state, true);
            return true;
        }

        private static void Finalizer(ref bool ___touchingWallL, ref bool ___touchingWallR,
            (bool left, bool right) __state)
        {
            ___touchingWallL = __state.left;
            ___touchingWallR = __state.right;
        }
    }

    [HarmonyPatch]
    private static class WallJumpAvailability
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(HeroController), "TryQueueWallJumpInterrupt");
            yield return AccessTools.Method(typeof(HeroController), nameof(HeroController.IsFacingNearSlideableWall));
            yield return AccessTools.Method(typeof(HeroController), "CanWallJump", new[] { typeof(bool) });
            yield return AccessTools.Method(typeof(HeroController), "CanWallScramble");
        }

        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var nativeFlag = AccessTools.Field(typeof(PlayerData), nameof(PlayerData.hasWalljump));
            bool usesFacing = __originalMethod.Name == nameof(HeroController.IsFacingNearSlideableWall);
            var readAbility = AccessTools.Method(typeof(WallJumpAvailability), nameof(HasWallJump));
            int replaced = 0;
            foreach (var instruction in instructions)
            {
                if (!instruction.LoadsField(nativeFlag))
                {
                    yield return instruction;
                    continue;
                }

                // PlayerData is already on the stack. Keep the native field untouched
                // so a movement query cannot affect the vanilla pickup or another patch.
                instruction.opcode = OpCodes.Ldarg_0;
                instruction.operand = null;
                yield return instruction;
                yield return new CodeInstruction(usesFacing ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                yield return new CodeInstruction(OpCodes.Call, readAbility);
                replaced++;
            }

            if (replaced != 1)
                throw new InvalidOperationException(
                    $"Expected one wall jump ability read in {__originalMethod.Name}, found {replaced}.");
        }

        private static bool HasWallJump(PlayerData playerData, HeroController hero, bool usesFacing)
        {
            SaveState state = SaveState.Instance;
            if (state == null || !state.IsRandomized(ItemType.Skill))
                return playerData.hasWalljump;
            if (!state.canWallJump || !state.directionalClingGrip)
                return state.canWallJump;

            bool right = usesFacing ? hero.cState.facingRight : DirectionalAbilities.WallRight(hero);
            return DirectionalAbilities.Cling(state, right);
        }
    }
}
