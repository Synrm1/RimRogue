using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void ObserveMilestones(Action<Type,string,string,string> watch)
        {
            watch(typeof(Recipe_Surgery),"CheckSurgeryFail",nameof(TrialOperation),null);
            if(ModsConfig.BiotechActive)
            {
                ObserveBiotech(watch);
                watch(typeof(Building_GeneExtractor),"Finish",nameof(TrialGenepacks),nameof(BeforeTrialGenepacks));
                watch(typeof(Building_GeneAssembler),"Finish",nameof(TrialXenogerms),nameof(BeforeTrialXenogerms));
                watch(typeof(GeneUtility),"ImplantXenogermItem",nameof(TrialImplant),nameof(BeforeBioImplant));
            }
            if(ModsConfig.AnomalyActive)
            {
                WatchDark(watch);
                watch(typeof(LordToil_PsychicRitual),"RitualCompleted",nameof(TrialPsychicRitual),null);
            }
        }

        private static void TrialOperation(Pawn __0,Pawn __1,bool __result)
        {
            if(__0?.Faction!=Faction.OfPlayer || __1==null)return;
            if(__result)RogueRun.Live?.TrialViolation("surgeon","a surgery failed");
            else RogueRun.Live?.TrialCount("surgeon",1);
        }
        private static HashSet<Thing> GeneOutputBefore<T>(Building source,string id) where T:Thing
        {
            var run=RogueRun.Live;
            if(source.Faction!=Faction.OfPlayer || !source.Spawned || run==null ||
                run.Running(id)==null && !(id=="extract" ? run.Running("bt27")!=null : run.MakingBioGerm))return null;
            return new HashSet<Thing>(RogueRun.LooseGeneItems<T>(source.Map));
        }
        private static void BeforeTrialGenepacks(Building_GeneExtractor __instance,out (HashSet<Thing> packs,Pawn donor) __state)=>
            __state=(GeneOutputBefore<Genepack>(__instance,"extract"),__instance.innerContainer.OfType<Pawn>().FirstOrDefault());
        private static void TrialGenepacks(Building_GeneExtractor __instance,(HashSet<Thing> packs,Pawn donor) __state)
        {
            if(__state.packs==null || !__instance.Spawned)return;
            foreach(var pack in RogueRun.LooseGeneItems<Genepack>(__instance.Map))
                if(!__state.packs.Contains(pack) && pack.GeneSet!=null)
                {
                    var run=RogueRun.Live;
                    if(run==null)return;
                    if(__state.donor?.genes!=null && run.Running("bt27") is TrialState donors)
                    {
                        string type=RogueRun.Genotype(__state.donor);
                        if(donors.milestones.Contains(type))run.Rejected(donors,__state.donor.LabelShort,"This xenotype already counted.");
                        else run.MarkTrial(donors.id,type);
                    }
                    if(run.Running("extract") is TrialState extracts)
                    {
                        int before=extracts.milestones.Count;
                        foreach(var gene in pack.GeneSet.GenesListForReading)run.MarkTrial(extracts.id,gene.defName);
                        if(before==extracts.milestones.Count)run.Rejected(extracts,"Genepack","No new genes. Extract a different gene.");
                    }
                }
        }

        private static void BeforeTrialXenogerms(Building_GeneAssembler __instance,out HashSet<Thing> __state)=>
            __state=GeneOutputBefore<Xenogerm>(__instance,"designer");
        private static void TrialXenogerms(Building_GeneAssembler __instance,HashSet<Thing> __state)
        {
            if(__state==null || !__instance.Spawned)return;
            foreach(var germ in RogueRun.LooseGeneItems<Xenogerm>(__instance.Map))
                if(!__state.Contains(germ))
                {
                    RogueRun.Live?.BioAssembly(__instance,germ);
                    if(RogueRun.Live?.Running("designer") is TrialState state)
                    {
                        int count=germ.GeneSet?.GenesListForReading.Count??0;
                        if(count>=state.goal)
                        {
                            state.recruits.Add(germ.thingIDNumber);
                            state.lastRejected=null;
                        }
                        else RogueRun.Live.Rejected(state,"Xenogerm",$"Contains {count} genes. Requires {state.goal} or more.");
                    }
                }
        }
        private static void BeforeBioImplant(Pawn __0,out HashSet<GeneDef> __state)=>__state=RogueRun.Live?.Running("bt31")!=null ?
            __0.genes?.GenesListForReading.Where(g=>g.Active).Select(g=>g.def).ToHashSet() : null;
        private static void TrialImplant(Pawn __0,Xenogerm __1,HashSet<GeneDef> __state)
        {
            if(__0!=null)RogueRun.Live?.BioImplanted(__0,__1,__state);
            if(__0?.genes==null || __1==null || !(RogueRun.Live?.Running("designer") is TrialState state))return;
            if(!state.recruits.Contains(__1.thingIDNumber))
            {
                RogueRun.Live.Rejected(state,"Implant",$"Use a xenogerm assembled during this trial with at least {state.goal} genes.");
                return;
            }
            if(__1.GeneSet.GenesListForReading.Count(g=>__0.genes.Xenogenes.Any(x=>x.def==g))>=state.goal)
                RogueRun.Live.TrialCount("designer",state.goal);
            else RogueRun.Live.Rejected(state,"Implant",$"At least {state.goal} genes must transfer to the recipient.");
        }

        private static void TrialPsychicRitual(LordToil_PsychicRitual __instance)
        {
            var data=__instance.RitualData;
            if(data?.playerRitual==true && data.psychicRitual!=null && !data.psychicRitual.canceled)
            {
                RogueRun.Live?.MarkDistinct("darkscience",data.psychicRitual.def,"Perform a different psychic ritual.");
                RogueRun.Live?.DarkRitual(data.psychicRitual);
            }
        }
    }

    public sealed partial class RogueRun
    {
        private static IEnumerable<Faction> PotentialPartners(string id)=>Find.FactionManager.AllFactionsVisible.Where(f=>
            !f.IsPlayer && f.HasGoodwill && !f.defeated && !f.def.PermanentlyHostileTo(Faction.OfPlayer.def) &&
            !Faction.OfPlayer.def.PermanentlyHostileTo(f.def) && f.def.humanlikeFaction &&
            f.PlayerRelationKind==(id=="ally" ? FactionRelationKind.Neutral : FactionRelationKind.Hostile));

        private static bool BeneficialPart(HediffDef def)=>def!=null && !def.isBad &&
            (def.addedPartProps?.betterThanNatural==true ||
             def.addedPartProps==null && def.countsAsAddedPartOrImplant && def.spawnThingOnRemoved!=null);
        private static IEnumerable<Hediff> UpgradedParts(Pawn pawn)=>pawn.health.hediffSet.hediffs.Where(h=>BeneficialPart(h.def));
        private static void RememberParts(TrialState state,Pawn pawn)
        {
            string key=pawn.GetUniqueLoadID();
            if(state.milestones.Contains(key))return;
            state.milestones.Add(key);
            state.recruits.AddRange(UpgradedParts(pawn).Select(h=>h.loadID));
        }
        private static bool UsableDevice(Building b)=>b.Spawned && !b.IsForbidden(Faction.OfPlayer) &&
            b.TryGetComp<CompPowerTrader>()?.PowerOn!=false && b.def.IsResearchFinished;

        // Work with whole packs from powered linked banks. A count of loose genes
        // alone can promise an order no combination fits. Bound the search on
        // large modded libraries and withhold the offer unless a valid set exists.
        private static bool CanAssemble(Building_GeneAssembler assembler,int goal)
        {
            if(!UsableDevice(assembler))return false;
            var packs=assembler.GetGenepacks(true,false).Where(g=>g.GeneSet!=null)
                .Select(g=>g.GeneSet.GenesListForReading).Where(g=>g.Count>0)
                .OrderBy(g=>g.Sum(x=>x.biostatCpx)/(double)g.Count).ToList();
            var genes=packs.SelectMany(g=>g).Distinct().OrderBy(g=>g.biostatCpx).Take(goal).ToList();
            int limit=assembler.MaxComplexity();
            if(genes.Count<goal || genes.Sum(g=>g.biostatCpx)>limit)return false;
            int capsules=AvailableCapsules(assembler.Map);
            int budget=2000;
            bool Fits(int start,List<GeneDef> selected)
            {
                if(selected.Count>=goal && selected.Sum(g=>g.biostatMet)>=-5 &&
                    selected.All(g=>g.prerequisite==null || selected.Contains(g.prerequisite)))return true;
                for(int i=start;i<packs.Count && --budget>0;i++)
                {
                    var next=selected.Union(packs[i]).ToList();
                    if(next.Count==selected.Count || next.Sum(g=>g.biostatCpx)>limit || next.Sum(g=>g.biostatArc)>capsules ||
                        next.Any(a=>next.Any(b=>a!=b && a.ConflictsWith(b))))continue;
                    if(Fits(i+1,next))return true;
                }
                return false;
            }
            return Fits(0,new List<GeneDef>());
        }

        internal bool TrialResident(Pawn p)=>p!=null && (p==hero || Companion(p)) &&
            !board.active.Any(s=>s.bioGuests.Contains(p) || s.Guests?.Contains(p)==true);

        private string MilestoneRequirement(Trial t,Map map)
        {
            string id=t.id;
            var colonists=map.mapPawns.FreeColonistsSpawned;
            if(t.group==TrialGroup.Biotech && !ModsConfig.BiotechActive)return "Requires Biotech";
            switch(id)
            {
                case "surgeon":
                    return WorkshopWorkers(map).Any(p=>!p.skills.GetSkill(SkillDefOf.Medicine).TotallyDisabled &&
                        map.mapPawns.AllPawnsSpawned.Any(a=>a!=p && (a.Faction==Faction.OfPlayer || a.IsPrisonerOfColony) &&
                            a.def.AllRecipes.Any(r=>r.IsSurgery && r.Worker is Recipe_Surgery && r.AvailableNow && r.PawnSatisfiesSkillRequirements(p)))) ?
                        null : "Requires a capable surgeon and a patient";
                case "augment":return colonists.Any(p=>p!=hero && p.def.AllRecipes.Any(r=>r.IsSurgery && BeneficialPart(r.addsHediff) && r.AvailableNow)) ?
                    null : "Requires a companion compatible with beneficial implants";
                case "ally":case "peace":return PotentialPartners(id).Any() ? null : "No eligible faction";
                case "brotherhood":
                    if(!ModsConfig.RoyaltyActive)return "Requires Royalty";
                    if(People.Count(p=>p!=hero && TrialResident(p) && p.GetPsylinkLevel()>=3)>=3)return "Already achieved";
                    return People.Count(p=>p!=hero && TrialResident(p) && p.RaceProps.Humanlike && p.health.hediffSet.GetBrain()!=null)>=3 ?
                        null : "Requires three companions";
                case "heavymech":
                    return map.listerBuildings.AllBuildingsColonistOfClass<Building_MechGestator>().Any(b=>UsableDevice(b) &&
                        b.def.AllRecipes.Any(r=>r.gestationCycles>0 && !r.mechResurrection &&
                            StarterMech.TierFor(r) is MechTier.High or MechTier.Ultra && r.AvailableNow &&
                            WorkshopWorkers(map).Any(p=>MechanitorUtility.IsMechanitor(p) && r.PawnSatisfiesSkillRequirements(p)))) ?
                        null : "Requires a mechanitor, gestator and unlocked High or Ultra recipe";
                case "extract":
                    return map.listerBuildings.AllBuildingsColonistOfClass<Building_GeneExtractor>().Any(UsableDevice) &&
                        map.mapPawns.FreeColonistsAndPrisonersSpawned.Where(p=>p.genes!=null)
                        .SelectMany(p=>p.genes.GenesListForReading).Select(g=>g.def).Where(g=>g.biostatArc==0 &&
                            g.canGenerateInGeneSet).Distinct().Take(TrialTarget(t)).Count()>=TrialTarget(t) ?
                        null : "Requires a powered extractor and enough distinct genes on local donors";
                case "designer":
                    return colonists.Any(p=>p.genes!=null) && WorkshopWorkers(map).Any(p=>!p.skills.GetSkill(SkillDefOf.Medicine).TotallyDisabled) &&
                        map.listerBuildings.AllBuildingsColonistOfClass<Building_GeneAssembler>().Any(b=>CanAssemble(b,TrialTarget(t))) ?
                        null : "Requires a viable design, powered assembler, gene packs and any required archite research and capsules";
                case "darkscience":
                    if(!ModsConfig.AnomalyActive)return "Requires Anomaly";
                    return map.listerThings.ThingsOfDef(ThingDefOf.PsychicRitualSpot).Any() &&
                        DefDatabase<PsychicRitualDef>.AllDefsListForReading.Count(d=>d.playerCastable &&
                            d.researchPrerequisite?.IsFinished!=false && d.Roles.Sum(role=>role.MinCount)<=colonists.Count)>=3 ?
                        null : "Requires a ritual spot and three unlocked psychic rituals";
                default:return null;
            }
        }

        private void StartMilestone(Trial t,TrialState state)
        {
            if(t.id is "ally" or "peace")
                state.recruits=PotentialPartners(t.id).Select(f=>f.loadID).ToList();
            if(t.id=="augment")
                foreach(var p in People)RememberParts(state,p);
        }

        private void UpdateMilestone(Trial t,TrialState state)
        {
            switch(t.id)
            {
                case "ally":case "peace":
                    if(Find.FactionManager.AllFactionsVisible.Any(f=>!f.defeated && state.recruits.Contains(f.loadID) &&
                        (t.id=="ally" ? f.PlayerRelationKind==FactionRelationKind.Ally : f.PlayerRelationKind!=FactionRelationKind.Hostile)))
                        state.progress=1;
                    break;
                case "brotherhood":
                    state.progress=People.Count(p=>p!=hero && TrialResident(p) && p.GetPsylinkLevel()>=3);
                    break;
                case "augment":
                    // Don't award credit for bionics a new recruit already had.
                    foreach(var p in People)RememberParts(state,p);
                    state.progress=People.Where(p=>p!=hero).Select(p=>UpgradedParts(p).Count(h=>!state.recruits.Contains(h.loadID)))
                        .DefaultIfEmpty().Max();
                    break;
            }
        }
    }
}
