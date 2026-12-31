using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    [DefOf]
    internal static class BlessingDefs
    {
        public static HediffDef RimRogue_MiracleBloodlust, RimRogue_TranscendentLearning, RimRogue_UnbreakableWill;
        public static HediffDef RimRogue_GardenOfEden, RimRogue_Apotheosis, RimRogue_AngelTrauma;
        static BlessingDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(BlessingDefs));
    }

    // Use the same world deadline as the Miracle tab, even in a caravan or cryptosleep.
    public sealed class Hediff_RogueBlessing : Hediff
    {
        internal int until;
        public override bool ShouldRemove => base.ShouldRemove || !pawn.IsFreeColonist ||
            (until>0 && Find.TickManager.TicksGame>=until);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref until,"miracleUntil");
        }
    }

    public sealed partial class RogueRun
    {
        private int bloodlustUntil, learningUntil, willUntil, edenUntil;
        private bool guardianAngel, apotheosisActive;
        private HashSet<int> guardianSpent = new HashSet<int>();

        private void SaveBlessings()
        {
            Scribe_Values.Look(ref bloodlustUntil,"bloodlustUntil");
            Scribe_Values.Look(ref learningUntil,"transcendentLearningUntil");
            Scribe_Values.Look(ref willUntil,"unbreakableWillUntil");
            Scribe_Values.Look(ref edenUntil,"gardenOfEdenUntil");
            Scribe_Values.Look(ref guardianAngel,"guardianAngel");
            Scribe_Values.Look(ref apotheosisActive,"apotheosisActive");
            Scribe_Collections.Look(ref guardianSpent,"guardianSpent",LookMode.Value);
            if(Scribe.mode!=LoadSaveMode.PostLoadInit)return;
            guardianSpent??=new HashSet<int>();
            if(apotheosisActive)EnsureDiseaseList();
        }

        private string BlessingBlock(Miracle power)
        {
            if(power==Miracle.GuardianAngel && guardianAngel)return "Armed";
            if(power==Miracle.Apotheosis && apotheosisActive)return "Active this life";
            int end=power switch
            {
                Miracle.Bloodlust => bloodlustUntil,
                Miracle.TranscendentLearning => learningUntil,
                Miracle.UnbreakableWill => willUntil,
                Miracle.GardenOfEden => edenUntil,
                _ => 0
            };
            if(end<=0 || end<=Now)return null;
            return end-Now<Day ? ((end-Now+GenDate.TicksPerHour-1)/GenDate.TicksPerHour)+"h remaining" : DaysRemaining(end-Now);
        }

        private bool StartBlessing(Miracle power)
        {
            var group=Colonists();
            if(group.Count==0)return false;
            switch(power)
            {
                case Miracle.Bloodlust:bloodlustUntil=Now+Day;break;
                case Miracle.TranscendentLearning:
                    if(!group.Any(p=>p!=hero && p.skills!=null))return false;
                    learningUntil=Now+30*Day;
                    break;
                case Miracle.UnbreakableWill:willUntil=Now+30*Day;break;
                case Miracle.GardenOfEden:
                    if(!group.Any(p=>p.needs?.food!=null || p.needs?.rest!=null || p.needs?.joy!=null))return false;
                    edenUntil=Now+60*Day;
                    break;
                case Miracle.GuardianAngel:
                    if(!group.Any(p=>p!=hero))return false;
                    guardianAngel=true;
                    return true;
                case Miracle.Apotheosis:
                    EnsureDiseaseList();
                    apotheosisActive=true;
                    break;
                default:return false;
            }
            ApplyBlessings(group);
            return true;
        }

        private void TickBlessings()
        {
            int now=Now;
            if(!apotheosisActive && now>=bloodlustUntil && now>=learningUntil && now>=willUntil && now>=edenUntil)return;
            ApplyBlessings(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers);
        }

        private void ApplyBlessings(List<Pawn> group)
        {
            int now=Now;
            foreach(var p in group)
            {
                if(p.Dead || p.health==null)continue;
                if(bloodlustUntil>now)Bless(p,BlessingDefs.RimRogue_MiracleBloodlust,bloodlustUntil);
                if(learningUntil>now && p!=hero && p.skills!=null)Bless(p,BlessingDefs.RimRogue_TranscendentLearning,learningUntil);
                if(willUntil>now)Bless(p,BlessingDefs.RimRogue_UnbreakableWill,willUntil);
                if(edenUntil>now)Bless(p,BlessingDefs.RimRogue_GardenOfEden,edenUntil);
                if(apotheosisActive && Bless(p,BlessingDefs.RimRogue_Apotheosis,0))
                {
                    foreach(var disease in p.health.hediffSet.hediffs.Where(h=>diseaseDefs.Contains(h.def)).ToList())
                        p.health.RemoveHediff(disease);
                }
            }
        }

        private static bool Bless(Pawn p,HediffDef def,int until)
        {
            if(p.health.hediffSet.GetFirstHediffOfDef(def) is Hediff_RogueBlessing active)
            {
                if(active.until!=until)active.until=until;
                return false;
            }
            var blessing=(Hediff_RogueBlessing)HediffMaker.MakeHediff(def,p);
            blessing.until=until;
            p.health.AddHediff(blessing);
            return true;
        }

        // RimWorld's immunity system handles disease incidents. Direct infections from
        // injuries and mods may bypass it and are covered by the AddHediff hook below.
        private static HashSet<HediffDef> diseaseDefs;
        private static void EnsureDiseaseList()
        {
            if(diseaseDefs!=null)return;
            diseaseDefs=new HashSet<HediffDef>();
            foreach(var d in DefDatabase<HediffDef>.AllDefsListForReading)
                if(d.isBad && (d.isInfection || d.PossibleToDevelopImmunityNaturally()))diseaseDefs.Add(d);
            foreach(var i in DefDatabase<IncidentDef>.AllDefsListForReading)
                if(i.diseaseIncident!=null)diseaseDefs.Add(i.diseaseIncident);
            BlessingDefs.RimRogue_Apotheosis.stages[0].makeImmuneTo=diseaseDefs.ToList();
        }

        internal static void InstallBlessings(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Pawn_AgeTracker),"TickBiologicalAge"),
                prefix:new HarmonyMethod(typeof(RogueRun),nameof(BlessedAging)));
            harmony.Patch(AccessTools.Method(typeof(Pawn_HealthTracker),"AddHediff",
                new[]{typeof(Hediff),typeof(BodyPartRecord),typeof(DamageInfo?),typeof(DamageWorker.DamageResult)}),
                prefix:new HarmonyMethod(typeof(RogueRun),nameof(BlessedHealth)));
        }

        private static bool BlessedAging(Pawn ___pawn) =>
            Live?.apotheosisActive!=true || !___pawn.IsFreeColonist ||
            !___pawn.health.hediffSet.HasHediff(BlessingDefs.RimRogue_Apotheosis);

        private static bool BlessedHealth(Pawn_HealthTracker __instance,Pawn ___pawn,Hediff __0,
            BodyPartRecord __1,DamageWorker.DamageResult __3)
        {
            var run=Live;
            if(run==null || (!run.guardianAngel && !run.apotheosisActive) || __0==null ||
                ___pawn.Dead || !___pawn.IsFreeColonist)return true;
            if(run.apotheosisActive && diseaseDefs?.Contains(__0.def)==true &&
                __instance.hediffSet.HasHediff(BlessingDefs.RimRogue_Apotheosis))return false;
            if(!run.guardianAngel || __0 is not Hediff_Injury || ___pawn==run.hero)return true;

            // One hit may propagate multiple injuries through a body part. Protect
            // that damage result only. A second strike can still kill this pawn.
            if(run.guardianSpent.Contains(___pawn.thingIDNumber))
                return __3?.hediffs?.Any(h=>h.def==BlessingDefs.RimRogue_AngelTrauma)!=true;
            if(!run.Companion(___pawn) || __instance.ShouldBeDead())return true;
            if(__1!=null)__0.Part=__1;
            if(!__instance.WouldDieAfterAddingHediff(__0))return true;

            run.guardianSpent.Add(___pawn.thingIDNumber);
            var trauma=__instance.AddHediff(BlessingDefs.RimRogue_AngelTrauma);
            __3?.AddHediff(trauma);
            Messages.Message("Guardian Angel saved "+___pawn.LabelShortCap+". They need rescue and can be killed by another hit.",
                ___pawn,MessageTypeDefOf.CautionInput,false);
            return false;
        }
    }
}
