using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static bool OpposesAugments(Pawn p)=>p.Ideo?.PreceptsListForReading.Any(a=>
            a.def.defName is "BodyMod_Abhorrent" or "BodyMod_Disapproved")==true;
        private static bool IsArtificial(RecipeDef recipe)=>recipe.addsHediff!=null &&
            (typeof(Recipe_InstallArtificialBodyPart).IsAssignableFrom(recipe.workerClass) ||
             typeof(Recipe_InstallImplant).IsAssignableFrom(recipe.workerClass));
        internal static bool InstalledPart(Hediff h)=>h.Part!=null && (h is Hediff_AddedPart ||
            h.def.countsAsAddedPartOrImplant && h.pawn.def.AllRecipes.Any(r=>r.addsHediff==h.def && IsArtificial(r)));
        private static int CurrentParts(Pawn p)=>p.health.hediffSet.hediffs.Count(InstalledPart);
        private static IEnumerable<Pawn> AdultResidents()=>People.Where(p=>!p.IsQuestLodger() && p.ageTracker.Adult);
        private static bool HasSurgery(Pawn p,RecipeDef recipe,List<Pawn> crew)=>crew.Any(surgeon=>surgeon!=p &&
            !surgeon.WorkTypeIsDisabled(WorkTypeDefOf.Doctor) && recipe.PawnSatisfiesSkillRequirements(surgeon));
        private IEnumerable<BodyPartRecord> InstallationSites(Pawn p,List<Pawn> crew)
        {
            if(OpposesAugments(p))yield break;
            foreach(var recipe in p.def.AllRecipes.Where(r=>IsArtificial(r) && r.AvailableNow))
            {
                if(!HasSurgery(p,recipe,crew))
                {
                    // A solo colonist can use the shop's paid instant installation service.
                    var item=recipe.addsHediff.spawnThingOnRemoved;
                    if(p!=hero || TrialShopLocked || item==null || !ShopCart.Listed(item) ||
                        InstallTarget.Price((decimal)item.BaseMarketValue)>MP)continue;
                }
                foreach(var part in recipe.Worker.GetPartsToApplyOn(p,recipe))
                    if(part!=null && recipe.AvailableOnNow(p,part) && !p.health.hediffSet.HasHediff(recipe.addsHediff,part))
                        yield return part;
            }
        }
        private static bool AcceleratedBed(Building_Bed bed)
        {
            var links=bed?.TryGetComp<CompAffectedByFacilities>();
            return links!=null && links.LinkedFacilitiesListForReading.Any(f=>f is Building facility && UsableDevice(facility) &&
                links.IsFacilityActive(f) && (f.def.defName=="SleepAccelerator" ||
                f.TryGetComp<CompFacilityInUse>()!=null && f.def.GetCompProperties<CompProperties_Facility>()?.statOffsets?
                    .Any(mod=>mod.stat==StatDefOf.BedRestEffectiveness && mod.value>0)==true));
        }
        private static bool ChargeReady(Map map,List<Pawn> crew,int min)=>map.listerBuildings.allBuildingsColonist
            .Count(b=>b.TryGetComp<CompNeuralSupercharger>()!=null && UsableDevice(b) &&
                crew.Any(p=>p.health.hediffSet.GetBrain()!=null && p.CanReach(b,PathEndMode.InteractionCell,Danger.Some)))>=min;

        // Use the actual cycle's body-part list so custom pods and small missing parts count.
        internal static bool TreatableInjury(Hediff h,CompBiosculpterPod_HealingCycle cycle)=>
            h.def.everCurableByItem && !h.def.countsAsAddedPartOrImplant &&
            (h is Hediff_Injury && h.IsPermanent() ||
            h is Hediff_MissingPart && h.Part!=null && cycle.Props.bodyPartsToRestore?.Contains(h.Part.def)==true);

        private static bool CanCycle(Map map,List<Pawn> crew,bool reverse,int target)
        {
            var candidates=crew.Where(p=>p.Ideo?.PreceptsListForReading.Any(a=>a.def.defName=="BioSculpter_Despised")!=true).ToList();
            var injuries=new HashSet<Hediff>();
            foreach(var b in map.listerBuildings.allBuildingsColonist)
            {
                var pod=b.TryGetComp<CompBiosculpterPod>();
                if(pod==null || !UsableDevice(b) || pod.Occupant!=null)continue;
                foreach(var cycle in pod.AvailableCycles)
                {
                    if(reverse ? cycle is not CompBiosculpterPod_AgeReversalCycle :
                        cycle is not CompBiosculpterPod_HealingCycle {Regenerate:true})continue;
                    if(cycle.Props.requiredResearch?.Any(research=>!research.IsFinished)==true)continue;
                    foreach(var p in candidates)
                    {
                        if(!pod.CannotUseNowPawnReason(p).NullOrEmpty() || !pod.CannotUseNowPawnCycleReason(p,cycle,true).NullOrEmpty())continue;
                        if(reverse)
                        {
                            // Multiple cycles can run on the same pawn until reaching adulthood.
                            int years=(int)Math.Floor(p.ageTracker.AgeBiologicalYearsFloat-p.ageTracker.AdultMinAge)+1;
                            if(years>=target)return true;
                            continue;
                        }
                        foreach(var h in p.health.hediffSet.hediffs)
                            if(TreatableInjury(h,(CompBiosculpterPod_HealingCycle)cycle))injuries.Add(h);
                        if(injuries.Count>=target)return true;
                    }
                }
            }
            return false;
        }

        private string AugmentRequirement(Trial t,Map map,List<Pawn> crew,int goal)
        {
            switch(t.id)
            {
                case "ig27":case "ig32":
                    return crew.Sum(p=>InstallationSites(p,crew).Distinct().Take(goal).Count())>=goal ?
                        null : "Requires enough compatible installation sites and a surgeon or instant installation";
                case "ig28":return ChargeReady(map,crew,1) ? null : "Requires an operational neural supercharger";
                case "ig29":
                    return crew.Any(p=>p.needs?.rest!=null) && map.listerBuildings.AllBuildingsColonistOfClass<Building_Bed>()
                        .Any(b=>!b.ForPrisoners && AcceleratedBed(b) && crew.Any(p=>p.CanReach(b,PathEndMode.OnCell,Danger.Some))) ?
                        null : "Requires a bed linked to a powered sleep accelerator";
                case "ig30":return CanCycle(map,crew,true,goal) ? null : "Requires a powered biosculpter and eligible adult";
                case "ig31":return CanCycle(map,crew,false,goal) ? null :
                    "Requires bioregeneration, a usable biosculpter and "+goal+" treatable permanent injuries";
                default:
                    var adults=AdultResidents().ToList();
                    if(adults.Count==0 || adults.Any(OpposesAugments))return "Requires adults compatible with body modification";
                    int required=t.id=="ig34" ? 5 : goal;
                    if(t.id=="ig34" && (!ChargeReady(map,crew,(adults.Count+1)/2) || adults.Any(p=>p.health.hediffSet.GetBrain()==null)))
                        return "Requires one usable neural supercharger per two adults and a brain in every adult";
                    if(t.id=="ig33" && adults.All(p=>CurrentParts(p)>=required))return "Already achieved";
                    foreach(var p in adults)
                    {
                        int need=required-CurrentParts(p);
                        if(need>0 && (!crew.Contains(p) || InstallationSites(p,crew).Distinct().Take(need).Count()<need))
                            return "Requires compatible installation sites for every adult";
                    }
                    return null;
            }
        }

        private void TrackSleep(TrialState s)
        {
            int elapsed=Now-s.start,day=elapsed/Day;
            if(s.sleepDay!=day)
            {
                s.groveTimes.Clear();
                s.sleepDay=day;
            }
            foreach(var pawn in People)
            {
                if(!pawn.Spawned || pawn.IsQuestLodger() || pawn.jobs?.curDriver?.asleep!=true || !AcceleratedBed(pawn.CurrentBed()))continue;
                int id=pawn.thingIDNumber;
                s.groveTimes.TryGetValue(id,out int ticks);
                if(ticks>=4*GenDate.TicksPerHour)continue;
                ticks+=Math.Min(elapsed,250);
                s.groveTimes[id]=ticks;
                if(ticks>=4*GenDate.TicksPerHour)s.progress++;
            }
        }

        private bool ResidentReady(TrialState s,Pawn p,int goal)=>CurrentParts(p)>=goal &&
            (s.id!="ig34" || s.groveTimes.TryGetValue(p.thingIDNumber,out int tick) && Now-tick<=3*Day);
        private void CheckAdultImplants(TrialState s)
        {
            var adults=AdultResidents().ToList();
            if(s.id=="ig33")
            {
                s.progress=adults.Count==0 ? 0 : Math.Min(s.goal,adults.Min(CurrentParts));
                return;
            }
            if(adults.Count==0 || !adults.All(p=>ResidentReady(s,p,5)))s.holdSince=-1;
            else if(s.holdSince<0)s.holdSince=Now;
            s.progress=s.holdSince<0 ? 0 : (Now-s.holdSince)/(float)Day;
        }
    }
}
