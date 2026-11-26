using Verse.AI;
using HarmonyLib;
using Verse;
using RimWorld;
using System;
using System.Collections.Generic;

namespace BotsChargeWhenIdle
{
    [StaticConstructorOnStartup]
    public static class Main
    {
        static Main()
        {
            Harmony instance = new Harmony("doug.BotsChargeWhenIdle");
            instance.PatchAll();
        }
    }

    [HarmonyPatch(typeof(JobGiver_Wander), "TryGiveJob", null)]
    public static class JobMaker_Patch
    {
        public static void Postfix(Pawn pawn, ref Job __result)
        {
            if (pawn.IsColonyMech && pawn.GetMechWorkMode() == MechWorkModeDefOf.Work && pawn.kindDef.defName != "Mech_Militor")
            {
                Building_MechCharger charger = JobGiver_GetEnergy_Charger.GetClosestCharger(pawn, pawn, false);
                if (charger != null && pawn.needs.energy.CurLevelPercentage < pawn.GetMechControlGroup().mechRechargeThresholds.max)
                {
                    __result = JobMaker.MakeJob(JobDefOf.MechCharge, charger);
                }
                else
                {
	                Area_Home home = pawn.Map.areaManager.Home;
	                bool useHome = home != null && home.TrueCount > 0;

                    if (!RCellFinder.TryFindNearbyMechSelfShutdownSpot(pawn.Position, pawn, pawn.Map, out var result, allowForbidden: true)
                        || (useHome && !home[result]))
                    {
                        // the nearby spot is outside the Home area, so walk back into it before shutting down
                        if (useHome && TryFindHomeShutdownSpot(pawn, home, out var homeSpot))
                            result = homeSpot;
                    }

                    if (!result.IsValid)
                        return;

                    __result = JobMaker.MakeJob(JobDefOf.SelfShutdown, result);
                    __result.expiryInterval = 625;
                }
            }
        }
		
        private static bool TryFindHomeShutdownSpot(Pawn pawn, Area_Home home, out IntVec3 result)
        {
            Map map = pawn.Map;
            IntVec3 origin = pawn.Position;
            var candidates = new List<IntVec3>();
            foreach (IntVec3 c in home.ActiveCells)
            {
                if (c.Standable(map) && !c.GetTerrain(map).dangerous && c.GetFirstBuilding(map) == null)
                    candidates.Add(c);
            }
            candidates.Sort((a, b) => a.DistanceToSquared(origin).CompareTo(b.DistanceToSquared(origin)));

            foreach (IntVec3 c in candidates)
            {
                if (pawn.CanReserve(c) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Some))
                {
                    result = c;
                    return true;
                }
            }

            result = IntVec3.Invalid;
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_MechCharger), "Tick", null)]
    public static class Building_MechCharger_Patch
    {
        public static void Postfix(Building_MechCharger __instance, ref Pawn ___currentlyChargingMech)
        {
            // every 625 ticks (15 in game minutes), kick the bot off the charger so it will do work if available
            // if none is available, it will just start charging again

            if (Find.TickManager.TicksGame % 625 == 0 
                && ___currentlyChargingMech != null
                // don't interrupt militors who are charging, they will just go back to patrolling which isnt a REAL job
                && ___currentlyChargingMech.kindDef.defName != "Mech_Militor"
                // don't interrupt tunnelers who are charging, they move so slowly its counter-productive
                && ___currentlyChargingMech.kindDef.defName != "Mech_Tunneler"
                // don't interrupt a bot if it doesnt have at least 10% more than minimum charge OR 90%, whichever is lower (to account for someone choosing to set a minimum charge >90% for some reason).
                && ___currentlyChargingMech.needs.energy.CurLevelPercentage > Math.Min(.90f, (___currentlyChargingMech.GetMechControlGroup().mechRechargeThresholds.min + .10f)))
            {
                ___currentlyChargingMech.jobs.curDriver.ReadyForNextToil();
            }
        }
    }
}