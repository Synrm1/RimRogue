using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        internal static void InstallDisasters(Harmony harmony)
        {
            void Watch(Type type,string method,string postfix)
            {
                try
                {
                    harmony.Patch(AccessTools.Method(type,method),postfix:new HarmonyMethod(typeof(Hooks),postfix));
                }
                catch(Exception ex)
                {
                    Log.Error("[Rim Rogue] Unable to install trial effect on "+type.Name+"."+method+" "+ex);
                }
            }
            Watch(typeof(Plant),"get_GrowthRate",nameof(SunlessGrowth));
            Watch(typeof(CompPowerPlantSolar),"get_DesiredPowerOutput",nameof(SunlessSolar));
            Watch(typeof(PawnCapacityUtility),"CalculatePartEfficiency",nameof(SilentEfficiency));
            Watch(typeof(Hediff),"get_CurStage",nameof(SilentImplant));
            Watch(typeof(Verb),"Available",nameof(SilentWeapon));
        }

        private static bool DisasterActive(Map map,GameConditionDef def) =>
            def!=null && map?.gameConditionManager?.GetActiveCondition(def)?.Expired==false;

        private static void SunlessGrowth(Plant __instance,ref float __result)
        {
            if(__result>0 && __instance.sown && __instance.Spawned &&
                DisasterActive(__instance.Map,DisasterDefs.RimRogue_DeadSun) && !__instance.Position.Roofed(__instance.Map))
                __result=0;
        }

        private static void SunlessSolar(CompPowerPlantSolar __instance,ref float __result)
        {
            if(DisasterActive(__instance.parent?.Map,DisasterDefs.RimRogue_DeadSun))__result=0;
        }

        internal static bool PoweredImplant(Hediff h) =>
            (h is Hediff_AddedPart || h is Hediff_Implant || h.def.countsAsAddedPartOrImplant) &&
            !h.def.organicAddedBodypart && h.def.spawnThingOnRemoved?.techLevel>=TechLevel.Industrial;

        private static bool Silenced(Pawn pawn) =>
            pawn?.Faction?.IsPlayer==true &&
            DisasterActive(pawn.MapHeld,DisasterDefs.RimRogue_MachineSilence);

        private static void SilentEfficiency(HediffSet __0,BodyPartRecord __1,bool __2,ref float __result)
        {
            if(__result<=0 || __2 || __1==null || !Silenced(__0?.pawn))return;
            for(var part=__1;part!=null;part=part.parent)
            {
                var h=__0.GetDirectlyAddedPartFor(part);
                if(h==null || !PoweredImplant(h))continue;
                // Do not make a bionic heart or a modded replacement brain instantly lethal.
                var tags=part.def.tags;
                if(tags.Contains(BodyPartTagDefOf.ManipulationLimbCore) ||
                    tags.Contains(BodyPartTagDefOf.ManipulationLimbSegment) ||
                    tags.Contains(BodyPartTagDefOf.ManipulationLimbDigit) ||
                    tags.Contains(BodyPartTagDefOf.MovingLimbCore) ||
                    tags.Contains(BodyPartTagDefOf.MovingLimbSegment) ||
                    tags.Contains(BodyPartTagDefOf.MovingLimbDigit) ||
                    tags.Contains(BodyPartTagDefOf.SightSource) || tags.Contains(BodyPartTagDefOf.HearingSource))
                    __result=0;
                else __result=Math.Min(__result,1f);
                return;
            }
        }

        // Leave installed parts and shared def data untouched. Only this pawn's effective
        // stage and implant weapons go offline while the local condition is active.
        private static readonly HediffStage OfflineStage=new HediffStage { label="offline" };
        private static void SilentImplant(Hediff __instance,ref HediffStage __result)
        {
            if(__result!=null && PoweredImplant(__instance) && Silenced(__instance.pawn))__result=OfflineStage;
        }
        private static void SilentWeapon(Verb __instance,ref bool __result)
        {
            if(__result && __instance.HediffSource is Hediff h && PoweredImplant(h) && Silenced(h.pawn))__result=false;
        }
    }

    public sealed partial class RogueRun
    {
        // Cache invalidation is also necessary for pawns who leave partway through the trial.
        private readonly HashSet<Pawn> silentImplants=new HashSet<Pawn>();
        private static void RecalculateImplants(Pawn pawn)
        {
            if(pawn?.health==null || pawn.Dead || pawn.Destroyed)return;
            pawn.health.hediffSet.DirtyCache();
            pawn.health.CheckForStateChange(null,null);
        }

        private void UpdateSilentPawns(Map map,bool starting=false)
        {
            foreach(var p in silentImplants.ToArray())
                if(p.MapHeld!=map || p.Faction!=Faction.OfPlayer || p.Dead)
                {
                    silentImplants.Remove(p);
                    RecalculateImplants(p);
                }
            foreach(var p in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).ToArray())
            {
                if(p.IsColonyMech)
                {
                    // Refresh only a short stun. This never removes mech links or control groups.
                    p.stances?.stunner.StunFor(255,null,false,true,false);
                    continue;
                }
                if(!silentImplants.Contains(p) && p.health?.hediffSet.hediffs.Any(Hooks.PoweredImplant)==true)
                {
                    silentImplants.Add(p);
                    RecalculateImplants(p);
                }
            }
        }

        private void RestoreSilentPawns(Map map)
        {
            if(map!=null)
                foreach(var mech in map.mapPawns.SpawnedColonyMechs)
                    if(mech.stances?.stunner is StunHandler stun && stun.StunTicksLeft<=255 && !stun.StunFromEMP)
                        stun.StopStun();
            foreach(var p in silentImplants)RecalculateImplants(p);
            silentImplants.Clear();
        }
    }
}
