using System;
using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void WatchDark(Action<Type,string,string,string> watch)
        {
            watch(typeof(CompStudiable),"Study",nameof(DarkStudy),null);
            watch(typeof(Building_BioferriteHarvester),"TakeOutBioferrite",nameof(DarkFerrite),null);
            watch(typeof(JobDriver_ExtractBioferrite),"MakeNewToils",nameof(WatchExtraction),null);
            watch(typeof(HarbingerTree),"AddNutrition",nameof(DarkFeed),null);
            watch(typeof(Plant),"PlantCollected",null,nameof(DarkHarvest));
            watch(typeof(PsychicRitual),"Start",nameof(DarkInvocation),null);
            watch(typeof(Pawn),"DoSurgicalInspection",nameof(DarkInspection),null);
            watch(typeof(Recipe_GhoulInfusion),"ApplyOnPawn",nameof(Infused),null);
            watch(typeof(MetalhorrorUtility),"SpawnMetalhorror",nameof(DarkEmergence),null);
            watch(typeof(Book),"OnBookReadTick",nameof(DarkReading),null);
            watch(typeof(Building_ProximityDetector),"RunDetection",nameof(DarkDetection),null);
            watch(typeof(CompObelisk_Duplicator),"TriggerInteractionEffect",nameof(DarkDuplicate),nameof(BeforeDarkDuplicate));
            watch(typeof(CompGoldenCube),"OnInteracted",nameof(DarkCube),null);
            watch(typeof(UnnaturalCorpseTracker),"Notify_CorpseDestroyed",null,nameof(DarkDisposal));
            watch(typeof(CompPowerTrader),"get_PowerOutput",nameof(DarkOutput),null);
            watch(typeof(CompPowerTrader),"get_EnergyOutputPerTick",nameof(DarkOutput),null);
            watch(typeof(Building),"GetGizmos",nameof(DarkResearchCommands),null);
            watch(typeof(CompHoldingPlatformTarget),"Escape",null,nameof(DarkEscape));
            var h=new Harmony("rimrogue.rebirth.anomaly");
            h.Patch(AccessTools.Method(typeof(Ability),"Activate",new[]{typeof(LocalTargetInfo),typeof(LocalTargetInfo)}),
                postfix:new HarmonyMethod(typeof(Hooks),nameof(DarkBlessing)));
        }
        private static void DarkStudy(CompStudiable __instance,Pawn __0,float __1)
        {
            if(__0?.Faction==Faction.OfPlayer && __1>0 && __instance.parent is Pawn p && p.TryGetComp<CompHoldingPlatformTarget>()?.CurrentlyHeldOnPlatform==true)
                RogueRun.Live?.MarkTrial("an001",p.thingIDNumber+"/"+__instance.studyInteractions);
        }
        private static void DarkEscape(CompHoldingPlatformTarget __instance)
        {
            if(__instance.parent is Pawn p && RogueRun.Live?.Running("an008") is TrialState s && s.subjects.Contains(p))s.hurt=true;
        }
        private static void Infused(Pawn __0,Pawn __2)
        {
            if(__2?.Faction==Faction.OfPlayer && __0?.IsGhoul==true && !__0.Dead &&
                RogueRun.Live?.Running("an049") is TrialState s)s.progress=1;
        }
        private static void WatchExtraction(JobDriver_ExtractBioferrite __instance,ref IEnumerable<Toil> __result)
        {
            __result=ObserveExtraction(__instance,__result);
        }

        // Read the yield before vanilla applies its eight-day cooldown. Only an actual
        // extraction adds the marker, so cancellation or resuming a saved job gives no extra credit.
        private static IEnumerable<Toil> ObserveExtraction(JobDriver driver,IEnumerable<Toil> steps)
        {
            foreach(var step in steps)
            {
                if(step.defaultCompleteMode==ToilCompleteMode.Instant && step.initAction is Action perform)
                {
                    step.initAction=()=>
                    {
                        var captive=(driver.job.targetA.Thing as Building_HoldingPlatform)?.HeldPawn;
                        int amount=captive?.Dead==false && !captive.health.hediffSet.HasHediff(HediffDefOf.BioferriteExtracted) &&
                            driver.pawn?.Faction==Faction.OfPlayer
                            ? Mathf.FloorToInt(CompProducesBioferrite.BioferritePerDay(captive)*4) : 0;
                        perform();
                        if(amount<=0 || captive?.health?.hediffSet.HasHediff(HediffDefOf.BioferriteExtracted)!=true)return;
                        var run=RogueRun.Live;
                        run?.TrialCount("an002",amount);
                        run?.TrialCount("an015",amount);
                    };
                }
                yield return step;
            }
        }

        private static void DarkFerrite(Thing __result)
        {
            if(__result==null)return;
            RogueRun.Live?.TrialCount("an015",__result.stackCount);
            RogueRun.Live?.TrialCount("an019",__result.stackCount);
        }
        private static void DarkHarvest(Plant __instance,Pawn __0,PlantDestructionMode __1)
        {
            if(__instance is HarbingerTree && __0?.Faction==Faction.OfPlayer && __instance.HarvestableNow)
                RogueRun.Live?.GroveHarvest(__instance);
        }
        private static void DarkFeed(HarbingerTree __instance)=>RogueRun.Live?.FeedGrove(__instance);
        private static void DarkInvocation(PsychicRitual __instance)=>RogueRun.Live?.OpenCircle(__instance);
        private static void DarkInspection(Pawn __instance,Pawn __0)=>RogueRun.Live?.Examined(__instance,__0);
        private static void DarkEmergence(Hediff_MetalhorrorImplant __1,Pawn __result)
        {
            if(__1==null || __result==null || RogueRun.Live is not RogueRun r)return;
            var s=r.Running("an101")??r.Running("an095");
            if(s==null || !s.steps.Contains("strain/"+__1.Biosignature))return;
            s.raiders.Add(__result);s.milestones.Add("emerged/"+__result.thingIDNumber);
        }
        private static void DarkReading(Book __instance,Pawn __0,int __1)
        {
            if(__0?.IsFreeColonist==true && RogueRun.Live?.Running("an087") is TrialState s && s.evidence.Contains(__instance))
            {s.bioStage+=__1;s.progress=s.bioStage/(float)GenDate.TicksPerHour;}
        }
        private static void DarkDetection(Building_ProximityDetector __instance,bool ___triggered)
        {
            if(___triggered && __instance.PowerTraderComp?.PowerOn==true && RogueRun.Live?.Running("an059") is TrialState s &&
                s.raiders.Any(p=>p?.Spawned==true && p.Map==__instance.Map && p.Position.InHorDistOf(__instance.Position,19.9f)))s.fought=true;
        }
        private static void BeforeDarkDuplicate(CompObelisk_Duplicator __instance,Pawn __0,out List<Pawn> __state)
        {
            __state=RogueRun.Live?.Running("an092") is TrialState s && s.evidence.Contains(__instance.parent) && s.subjects.Contains(__0)
                ? __instance.parent.Map.mapPawns.AllPawnsSpawned.ToList():null;
        }
        private static void DarkDuplicate(CompObelisk_Duplicator __instance,Pawn __0,List<Pawn> __state)
        {
            if(__state==null || RogueRun.Live?.Running("an092") is not TrialState s)return;
            foreach(var p in __instance.parent.Map.mapPawns.AllPawnsSpawned.Where(p=>!__state.Contains(p) && p.RaceProps.Humanlike))
            {
                s.fought=true;s.holdSince=Find.TickManager.TicksGame;
                if(p.Faction==Faction.OfPlayer)s.bioGuests.Add(p);
                else s.raiders.Add(p);
            }
        }
        private static void DarkCube(CompGoldenCube __instance)
        {
            if(RogueRun.Live?.Running("an094") is TrialState s && s.evidence.Contains(__instance.parent))s.fought=true;
        }
        private static void DarkDisposal(UnnaturalCorpseTracker __instance,bool ___removing,ref int ___awakenTick)
        {
            if(RogueRun.Live?.Running("an105") is not TrialState s || __instance.Haunted is not Pawn victim || !s.subjects.Contains(victim))return;
            // Permanent disposal can occur between the final study tick and the next board update.
            if(__instance.CanDestroyViaResearch && !s.milestones.Contains("researched/"+victim.thingIDNumber))
                s.milestones.Add("researched/"+victim.thingIDNumber);
            if(___removing)return;
            if(___awakenTick>0)___awakenTick=Math.Max(Find.TickManager.TicksGame+GenDate.TicksPerHour,___awakenTick-GenDate.TicksPerDay*2);
            s.bioStage++;
        }
        private static void DarkOutput(CompPowerTrader __instance,ref float __result)
        {
            if(__result<=0 || RogueRun.Live?.PowerRestriction is not TrialState s)return;
            if(__instance.parent is Building b && b.Spawned && b.Faction==Faction.OfPlayer &&
                b.Map.uniqueID==s.mapId && !RogueRun.DarkGenerator(b))__result=0;
        }
        private static void DarkBlessing(Ability __instance,LocalTargetInfo __0,bool __result)
        {
            if(__result && __instance.pawn?.Faction==Faction.OfPlayer && __0.Pawn is Pawn p && p!=__instance.pawn &&
                p.IsFreeColonist && RogueRun.Live?.Running("an051") is TrialState s && RogueRun.VisitorPower(__instance.def) &&
                RogueRun.CreepPowers.Contains(__instance.def))s.progress=1;
        }
        private static void DarkResearchCommands(Building __instance,ref IEnumerable<Gizmo> __result)
        {
            if(__instance is Building_ResearchBench bench && bench.Faction==Faction.OfPlayer &&
                RogueRun.Live is RogueRun r && r.HollowResearch(bench)!=null)__result=__result.Append(r.HollowResearch(bench));
        }
    }
}
