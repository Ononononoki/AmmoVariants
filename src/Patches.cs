using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AmmoVariants
{
    [HarmonyPatch(typeof(Attack), "UseAmmo")]
    internal static class YonduAmmoUsePatch
    {
        // only where the transpiler found other code: a Yondu arrow is never used up, it does not shoot then
        private static bool Prefix(Humanoid ___m_character, ItemDrop.ItemData ___m_weapon, ref ItemDrop.ItemData ___m_ammoItem,
            ref ItemDrop.ItemData __0, ref bool __result)
        {
            if (!YonduFlight.AmmoGuardMissing) return true;
            var type = ___m_weapon.m_shared.m_ammoType;
            if (string.IsNullOrWhiteSpace(type)) return true;
            var inventory = ___m_character.GetInventory();
            var ammo = ___m_character.GetAmmoItem();
            if (ammo == null || ammo.m_shared.m_ammoType != type || !inventory.ContainsItem(ammo))
                ammo = inventory.GetAmmoItem(type, null);
            if (!YonduFlight.IsReusableAmmo(ammo)) return true;
            ___m_ammoItem = __0 = null;
            __result = false;
            return false;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, System.Reflection.Emit.ILGenerator generator)
        {
            return YonduFlight.GuardAmmo(instructions, generator);
        }
    }

    [HarmonyPatch(typeof(Attack), "ProjectileAttackTriggered")]
    internal static class AttackProjectileTriggerPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            return Shots.TranspileRelease(instructions);
        }
    }

    [HarmonyPatch(typeof(Attack), "FireProjectileBurst")]
    internal static class AttackFireBurstPatch
    {
        private static void Prefix(Attack __instance)
        {
            Shots.BeginBurst(__instance);
        }

        private static void Postfix()
        {
            Shots.EndBurst();
        }

        private static void Finalizer()
        {
            Shots.EndBurst();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            return Shots.TranspileBurst(instructions);
        }
    }

    // runs after every other aim patch so energy shots keep the plain crosshair direction.
    [HarmonyPatch(typeof(Attack), "GetProjectileSpawnPoint")]
    [HarmonyAfter(AmmoCompatibility.BetterArcheryGuid)]
    [HarmonyPriority(Priority.Last)]
    internal static class AttackSpawnPointPatch
    {
        private static void Postfix(Attack __instance, Vector3 __0, ref Vector3 __1)
        {
            Shots.AimEnergy(__instance, __0, ref __1);
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
    [HarmonyAfter(Shots.BsmGuid)]
    [HarmonyPriority(Priority.Last)]
    internal static class ProjectileSetupPatch
    {
        private static void Postfix(Projectile __instance, ItemDrop.ItemData ammo, ItemDrop.ItemData item)
        {
            Shots.OnSetup(__instance, ammo, item);
            AmmoBallistaTrail.Attach(__instance,ammo);
        }
    }

    [HarmonyPatch(typeof(Projectile), "OnHit", new[] { typeof(Collider), typeof(Vector3), typeof(bool), typeof(Vector3) })]
    internal static class ProjectileHitPatch
    {
        private static bool Prefix(Projectile __instance, Collider collider, Vector3 hitPoint, bool water, out bool __state)
        {
            __state = Shots.BeforeHit(__instance, collider, hitPoint, water);
            return __state;
        }

        private static void Postfix(Projectile __instance, Collider collider, bool __state)
        {
            if (__state) Shots.AfterHit(__instance, collider);
        }
    }

    // with UnlockAllRecipes on, the mod's recipes are marked known. off, the game's own discovery decides.
    [HarmonyPatch(typeof(Player), "UpdateKnownRecipesList")]
    internal static class PlayerKnownRecipesPatch
    {
        private static readonly System.Reflection.MethodInfo AddKnown = AccessTools.Method(typeof(Player), "AddKnownRecipe");

        private static void Postfix(Player __instance)
        {
            if (!Plugin.UnlockAllRecipes.Value) return;
            var db = ObjectDB.instance;
            if (db == null) return;
            foreach (var recipe in db.m_recipes)
            {
                if (recipe == null || recipe.m_item == null) continue;
                if (!Items.Recipes.Contains(recipe.name)) continue;
                var name = recipe.m_item.m_itemData.m_shared.m_name;
                if (!__instance.IsRecipeKnown(name)) AddKnown.Invoke(__instance, new object[] { recipe });
            }
        }
    }

    // every player hears the fuse once an explosive shot sticks.
    [HarmonyPatch(typeof(Projectile), "RPC_OnHit")]
    internal static class ProjectileHitHeardPatch
    {
        private static void Postfix(Projectile __instance)
        {
            Explosive.Heard(__instance);
        }
    }

    // our ammo's item text shows one projectile's damage with the equipped weapon instead of the ammo's own.
    [HarmonyPatch(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
        new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) })]
    internal static class ItemTooltipPatch
    {
        private static void Postfix(ItemDrop.ItemData item, int qualityLevel, float worldLevel, ref string __result)
        {
            __result = Shots.Tooltip(item, qualityLevel, worldLevel, __result);
        }
    }

    // explosive blasts leave props alone inside a workbench's range.
    [HarmonyPatch(typeof(Aoe), "OnHit")]
    internal static class AoeHitPatch
    {
        private static bool Prefix(Aoe __instance, Collider collider, ref bool __result)
        {
            if (Explosive.AllowHit(__instance, collider)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Projectile), "FixedUpdate")]
    internal static class ProjectileUpdatePatch
    {
        private static bool Prefix(Projectile __instance)
        {
            if (YonduFlight.Instances.TryGetValue(__instance, out var yondu) && yondu)
            {
                yondu.Tick();
                return false;
            }
            Shots.BeforeUpdate(__instance);
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            return Shots.TranspileUpdate(instructions);
        }
    }
}
