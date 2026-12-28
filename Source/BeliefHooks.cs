using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        internal static void InstallBelief(Harmony h)
        {
            void Watch(Type type,string method,string post,string pre=null,Type[] signature=null)
            {
                try
                {
                    h.Patch(AccessTools.Method(type,method,signature),pre==null ? null : new HarmonyMethod(typeof(Hooks),pre),
                        post==null ? null : new HarmonyMethod(typeof(Hooks),post));
                }
                catch(Exception e){Log.Warning("[Rim Rogue] Unable to observe "+method+" for Ideology trials. "+e);}
            }
            Watch(typeof(Precept_Role),"Notify_PawnAssigned",nameof(NewBeliefRole));
            Watch(typeof(LordJob_Ritual),"RitualFinished",nameof(BeliefGathering));
            Watch(typeof(RitualOutcomeEffectWorker_FromQuality),"GetOutcome",nameof(BeliefOutcome));
            Watch(typeof(CompAbilityEffect_Reassure),"Apply",nameof(BeliefReassured),null,new[]{typeof(LocalTargetInfo),typeof(LocalTargetInfo)});
            Watch(typeof(CompAbilityEffect_Counsel),"Apply",nameof(BeliefCounselled),nameof(BeforeCounselling),new[]{typeof(LocalTargetInfo),typeof(LocalTargetInfo)});
            Watch(typeof(Pawn_IdeoTracker),"SetIdeo",null,nameof(BeliefConverted));
            Watch(typeof(Pawn_IdeoTracker),"IdeoConversionAttempt",null,nameof(BeliefAttempt));
            Watch(typeof(Pawn_InteractionsTracker),"StartSocialFight",nameof(BeliefFight));
            Watch(typeof(Pawn_GuestTracker),"SetGuestStatus",null,nameof(BeliefCapture));
            Watch(typeof(TendUtility),"DoTend",nameof(BeliefTending));
            Watch(typeof(Pawn),"ExitMap",null,nameof(BeliefRelease));
        }

        private static void NewBeliefRole(Pawn __0)
        {
            var run=RogueRun.Live;
            if(run?.Running("if01")!=null && __0?.IsFreeColonist==true)run.MarkTrial("if01",__0.thingIDNumber.ToString());
        }

        private static void BeliefGathering(LordJob_Ritual __instance,bool __result)
        {
            if(!__result || __instance.lord?.faction!=Faction.OfPlayer || __instance.Ritual?.ideo==null)return;
            var run=RogueRun.Live;
            if(run==null)return;
            run.OnAscension(__instance);
            var s=run.Running("if02");
            if(s==null || run.TrialTime(s)==0)return;
            var local=__instance.Map.mapPawns.FreeColonistsSpawned;
            if(local.Count>0)s.progress=Math.Max(s.progress,100*local.Count(p=>__instance.IsParticipating(p))/local.Count);
        }

        private static void BeliefOutcome(LordJob_Ritual __1,RitualOutcomePossibility __result)
        {
            if(__result?.Positive!=true || __1?.lord?.faction!=Faction.OfPlayer || __1.Ritual?.ideo==null)return;
            var run=RogueRun.Live;
            if(run==null)return;
            if(__1.Ritual.def.defName=="LeaderSpeech" || RogueRun.LeaderOration(__1.Ritual.def.sourceAbilityDef))
                run.MarkTrial("if05",__1.lord.loadID.ToString());
            if(run.Running("if06")!=null && __result.BestPositiveOutcome(__1))
                run.MarkTrial("if06",__1.lord.loadID.ToString());
        }

        private static void BeliefReassured(CompAbilityEffect_Reassure __instance,LocalTargetInfo __0)
        {
            var pawn=__0.Pawn;
            if(__instance.parent?.pawn?.Faction==Faction.OfPlayer && pawn?.IsFreeColonist==true)
                RogueRun.Live?.MarkTrial("if03",pawn.thingIDNumber.ToString());
        }

        private static bool CounsellingMemory(Thought_Memory memory)=>
            memory.def==ThoughtDefOf.Counselled || memory.def==ThoughtDefOf.Counselled_MoodBoost;
        private static void BeforeCounselling(LocalTargetInfo __0,out Thought_Memory[] __state)
        {
            __state=RogueRun.Live?.Running("if04")!=null ?
                __0.Pawn?.needs?.mood?.thoughts?.memories?.Memories.Where(CounsellingMemory).ToArray() : null;
        }

        private static void BeliefCounselled(CompAbilityEffect_Counsel __instance,LocalTargetInfo __0,Thought_Memory[] __state)
        {
            var p=__0.Pawn;
            if(__state==null || p?.IsFreeColonist!=true || __instance.parent?.pawn?.Faction!=Faction.OfPlayer)return;
            if(p.needs.mood.thoughts.memories.Memories.Any(m=>CounsellingMemory(m) && !__state.Contains(m)))
                RogueRun.Live?.MarkTrial("if04",p.thingIDNumber.ToString());
        }

        private static void BeliefConverted(Pawn ___pawn,Ideo __0)
        {
            var run=RogueRun.Live;
            if(run==null || ___pawn?.Ideo==null || ___pawn.Ideo==__0 || __0==null)return;
            if(___pawn.IsFreeColonist && ___pawn.Spawned)run.DisruptConcord();
            if(___pawn.IsPrisonerOfColony && !run.ResolvingInstantMiracle && run.Running("if08") is TrialState s &&
                __0==s.belief && !s.recruits.Contains(___pawn.thingIDNumber))s.recruits.Add(___pawn.thingIDNumber);
        }

        private static void BeliefAttempt(Pawn ___pawn)
        {
            var run=RogueRun.Live;
            if(run?.Running("if54")!=null && (___pawn?.IsFreeColonist==true || ___pawn?.IsPrisonerOfColony==true))
                run.DisruptConcord();
        }
        private static void BeliefFight(Pawn ___pawn,Pawn __0)
        {
            if(___pawn?.IsFreeColonist==true && __0?.IsFreeColonist==true)RogueRun.Live?.DisruptConcord();
        }

        private static void BeliefCapture(Pawn ___pawn,Faction __0,GuestStatus __1)
        {
            if(RogueRun.Live?.Running("if52") is not TrialState s || __0!=Faction.OfPlayer ||
                __1!=GuestStatus.Prisoner || ___pawn?.RaceProps?.Humanlike!=true ||
                !___pawn.HostileTo(Faction.OfPlayer) || ___pawn.IsPrisonerOfColony)return;
            if(!s.recruits.Contains(___pawn.thingIDNumber))s.recruits.Add(___pawn.thingIDNumber);
        }
        private static void BeliefTending(Pawn __0,Pawn __1)
        {
            if(RogueRun.Live?.Running("if52") is TrialState s && __0?.Faction==Faction.OfPlayer &&
                __1?.IsPrisonerOfColony==true && s.recruits.Contains(__1.thingIDNumber) &&
                !s.rescued.Contains(__1.thingIDNumber) && __1.health.hediffSet.HasTendedAndHealingInjury())
                s.rescued.Add(__1.thingIDNumber);
        }
        private static void BeliefRelease(Pawn __instance)
        {
            if(__instance.guest?.Released==true && !__instance.Dead && RogueRun.Live?.Running("if52") is TrialState s &&
                s.rescued.Contains(__instance.thingIDNumber))
                RogueRun.Live.MarkTrial(s.id,__instance.thingIDNumber.ToString());
        }
    }

    public sealed partial class RogueRun
    {
        internal void DisruptConcord()
        {
            if(Running("if54") is TrialState s)TrackFaithDays(s,false);
        }
        internal static bool LeaderOration(AbilityDef a)=>a!=null && (a.defName=="LeaderSpeech" ||
            a.comps?.OfType<CompProperties_AbilityStartRitual>().Any(c=>c.ritualDef?.sourcePawnRoleDef?.leaderRole==true)==true);
    }
}
