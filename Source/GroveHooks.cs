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
        private static void InstallGrove(Harmony h)
        {
            void Count(Type type,string method,string after,string before=null)
            {
                try
                {
                    h.Patch(AccessTools.Method(type,method),
                        prefix:before==null ? null : new HarmonyMethod(typeof(Hooks),before),
                        postfix:new HarmonyMethod(typeof(Hooks),after));
                }
                catch(Exception e){Log.Error("[Rim Rogue] Could not observe "+type.Name+"."+method+". "+e);}
            }
            Count(typeof(CompPlantable),"DoPlant",nameof(PlantedGrove));
            Count(typeof(CompTreeConnection),"SpawnDryad",nameof(GroveBirth));
            Count(typeof(CompSpawner),"TryDoSpawn",nameof(GroveYield));
            Count(typeof(HediffSet),"AddDirect",nameof(GroveModification));
            Count(typeof(CompBiosculpterPod_AgeReversalCycle),"CycleCompleted",nameof(GroveReversal));
            Count(typeof(CompBiosculpterPod_HealingCycle),"CycleCompleted",nameof(GroveHealed),nameof(BeforeGroveHeal));
        }

        private static void PlantedGrove(Pawn __0,IntVec3 __1,Map __2)
        {
            if(__0?.IsFreeColonist==true && __1.GetPlant(__2) is Plant tree && tree.TryGetComp<CompTreeConnection>()!=null)
                RogueRun.Live?.MarkTrial("ig19",tree.ThingID);
        }
        private static void GroveBirth(CompTreeConnection __instance)
        {
            if(__instance.ConnectedPawn?.IsFreeColonist==true && !__instance.ConnectedPawn.IsQuestLodger())
                RogueRun.Live?.TrialCount("ig21",1);
        }
        private static void GroveYield(CompSpawner __instance,bool __result)
        {
            if(!__result || __instance.parent is not Pawn p || p.Faction!=Faction.OfPlayer ||
                __instance.PropsSpawner.thingToSpawn?.category!=ThingCategory.Item || RogueRun.Live?.Running("ig22")==null)return;
            if(p.RaceProps.Dryad || DefDatabase<GauranlenTreeModeDef>.AllDefsListForReading.Any(d=>d.pawnKindDef==p.kindDef))
                RogueRun.Live.TrialCount("ig22",__instance.PropsSpawner.spawnCount);
        }

        private static void GroveModification(HediffSet __instance,Hediff __0)
        {
            if(!ModsConfig.IdeologyActive || __0?.def==null || __instance.pawn is not Pawn pawn ||
                !pawn.Spawned || !pawn.IsFreeColonist || pawn.IsQuestLodger())return;
            var run=RogueRun.Live;
            if(run==null || run.ActiveCount==0)return;
            if(__0.def==HediffDefOf.NeuralSupercharge)
            {
                run.TrialCount("ig28",1);
                if(run.Running("ig34") is TrialState state)state.groveTimes[pawn.thingIDNumber]=Find.TickManager.TicksGame;
                return;
            }
            if((run.Running("ig27")!=null || run.Running("ig32")!=null) && __instance.hediffs.Contains(__0) && RogueRun.InstalledPart(__0))
            {
                string key=pawn.ThingID+"_"+__0.Part.Index;
                run.MarkTrial("ig27",key);
                run.MarkTrial("ig32",key);
            }
        }

        private static void GroveReversal(Pawn __0)
        {
            if(__0.IsFreeColonist && !__0.IsQuestLodger())RogueRun.Live?.TrialCount("ig30",1);
        }
        private static void BeforeGroveHeal(CompBiosculpterPod_HealingCycle __instance,Pawn __0,out List<Hediff> __state)
        {
            __state=null;
            if(!__instance.Regenerate || RogueRun.Live?.Running("ig31")==null || !__0.IsFreeColonist || __0.IsQuestLodger())return;
            __state=__0.health.hediffSet.hediffs.Where(h=>RogueRun.TreatableInjury(h,__instance)).ToList();
        }
        private static void GroveHealed(Pawn __0,List<Hediff> __state)
        {
            if(__state!=null)RogueRun.Live?.TrialCount("ig31",__state.Count(h=>!__0.health.hediffSet.hediffs.Contains(h)));
        }
    }
}
