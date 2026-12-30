using System;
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
    public sealed partial class RogueRun
    {
        private static bool DarkAilment(Pawn p,string key)=>p?.health?.hediffSet?.hediffs.Any(h=>h.def.defName==key)==true;
        private static bool CanHost(Pawn p)=>DarkAlive(p) && !p.IsGhoul && !p.IsMutant && p.ageTracker.Adult && p.RaceProps.Humanlike && p.health!=null;
        private static bool DarkDoctor(Map map)=>map.mapPawns.FreeColonistsSpawned.Any(Doctor);
        internal static bool VisitorPower(AbilityDef d)=>d!=null && (d.defName=="UnnaturalHealing" ||
            !d.hostile && d.verbProperties?.targetParams?.canTargetPawns==true);
        private string DarkSpecialCheck(int n,Map map,int goal)
        {
            if(DarkWeather(n)!=null && (NightDef(n)==null || DarkWeatherOn(map,n)))return "Wait for the conflicting map condition to end";
            if(n is 88 or 90 or 92 or 93 or 94 or 96 or 97 or 105 && !DarkStudy(map))return "Requires entity study and a researcher";
            if(n is 90 or 96 or 105 && !map.mapPawns.FreeColonistsSpawned.Any(p=>CanHost(p) && !Find.Anomaly.PawnHasUnnaturalCorpse(p)))return "Requires an unmarked colonist";
            if(n is 95 or 101 && map.mapPawns.AllPawns.Any(p=>MetalhorrorUtility.IsInfected(p)))return "Resolve the existing infection first";
            if(n is 45 or 53 or 56 or 95 or 101 && DefDatabase<RecipeDef>.GetNamedSilentFail("SurgicalInspection")?.AvailableNow!=true)
                return "Requires surgical inspection";
            if(n is 49 or 50 or 54 && (!Tech("GhoulInfusion") || n!=49 && !Tech("GhoulEnhancements")))return "Requires ghoul research";
            if(n is 46 or 50 or 54 && !Ghouls(map).Any())return "Requires a living colony ghoul";
            if(n is 50 or 54 && (!DarkDoctor(map) || !Ghouls(map).Any(p=>PossibleUpgrades(p,map,n)>=goal)))return "Requires a doctor and compatible, available ghoul enhancements";
            if(n==49 && !PrisonerBed(map))return "Requires an available prison bed for the volunteer";
            if(n==51 && !CreepPowers.Any(VisitorPower))return "Requires a beneficial, targeted creepjoiner ability";
            if(n==59 && !BioBuildings(map).OfType<Building_ProximityDetector>().Any(b=>b.PowerTraderComp?.PowerOn==true))return "Requires a powered proximity detector";
            if(n==67 && (map.listerThings.ThingsOfDef(DarkDef("PitGate")).Any() || !DarkIncidentReady(map,"PitGate",DarkBudget(map,TrialScale))))return "A pit gate cannot open here";
            if(n==69 && !Tech("DeadlifeDust"))return "Requires deadlife dust research";
            if(n==77 && !BioBuildings(map).Any(b=>b.TryGetComp<CompGlower>()?.Glows==true))return "Requires working indoor lighting";
            if(n==87 && !map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed && !p.IsGhoul && p.ageTracker.Adult && !p.skills.GetSkill(SkillDefOf.Intellectual).TotallyDisabled))return "Requires a reader";
            if(n==94 && map.mapPawns.FreeColonistsSpawned.Count(p=>DarkAilment(p,"CubeInterest"))>=CubeLimit(map))
                return "Too many local colonists are already obsessed";
            if(n==94 && map.listerThings.ThingsOfDef(DarkDef("GoldenCube")).Any())return "A golden cube is already present";
            if(n==108 && DarkSoil(map,8).Count()<8)return "Requires fertile, accessible land";
            if(n==113 && (!BioBuildings(map).OfType<Building_ResearchBench>().Any() ||
                !WorkshopWorkers(map).Any(p=>!p.skills.GetSkill(SkillDefOf.Construction).TotallyDisabled)))return "Requires a research bench and builder";
            return null;
        }
        private static IEnumerable<Pawn> Ghouls(Map map)=>map.mapPawns.AllPawnsSpawned.Where(p=>p.IsGhoul && p.Faction==Faction.OfPlayer && !p.Dead && p.needs?.food!=null);
        private static bool GhoulPart(HediffDef h)=>DarkNamed(h,"Ghoul") && !h.isBad && h.defName!="Ghoul" ||
            h.defName is "GhoulPlating" or "GhoulBarbs" or "ToughskinGland" or "MetalbloodHeart" or "AdrenalHeart";
        private static bool GhoulUpgrade(Hediff h)=>GhoulPart(h.def) || h is Hediff_AddedPart || h is Hediff_Implant && !h.def.isBad;
        private static int PossibleUpgrades(Pawn p,Map map,int n)
        {
            var owned=p.health.hediffSet.hediffs.Where(GhoulUpgrade).Select(h=>h.def).Distinct().ToList();
            var available=p.def.AllRecipes.Where(r=>r.AvailableNow && r.addsHediff!=null &&
                (GhoulPart(r.addsHediff) || r.addsHediff.addedPartProps!=null || typeof(Hediff_Implant).IsAssignableFrom(r.addsHediff.hediffClass) && !r.addsHediff.isBad) &&
                r.Worker.GetPartsToApplyOn(p,r).Any(part=>part!=null && r.AvailableOnNow(p,part) && !p.health.hediffSet.HasHediff(r.addsHediff,part)) &&
                (r.fixedIngredientFilter.AllowedThingDefs.Any(d=>!d.IsMedicine && r.IsIngredient(d) && map.listerThings.ThingsOfDef(d).Any()) ||
                CraftableProducts(map,d=>!d.IsMedicine && r.IsIngredient(d),SkillDefOf.Crafting).Any())).Select(r=>r.addsHediff).Distinct().ToList();
            if(n==50)return available.Count;
            var all=available.Union(owned).ToList();
            return available.Count>0 && all.Any(GhoulPart) && all.Any(h=>h.addedPartProps!=null) ? all.Count : 0;
        }
        private static Pawn DarkGuest(TrialState s,Map map,SkillDef specialty=null,bool stranger=false,bool healer=false)
        {
            Pawn p;
            if(stranger)
            {
                CreepJoinerFormKindDef form=null;CreepJoinerBenefitDef benefit=null;
                CreepJoinerDownsideDef drawback=null;CreepJoinerAggressiveDef aggressive=null;CreepJoinerRejectionDef rejection=null;
                CreepJoinerUtility.GetCreepjoinerSpecifics(map,ref form,ref benefit,ref drawback,ref aggressive,ref rejection);
                if(healer)benefit=DefDatabase<CreepJoinerBenefitDef>.AllDefs.First(b=>b.defName=="UnnaturalHealing" || b.abilities?.Any(VisitorPower)==true);
                p=CreepJoinerUtility.GenerateAndSpawn(form,benefit,DefDatabase<CreepJoinerDownsideDef>.GetNamed("Nothing"),aggressive,rejection,map);
                if(p==null)throw new InvalidOperationException("No visitor");
                p.GetLord()?.Notify_PawnLost(p,PawnLostCondition.LeftVoluntarily);
                p.creepjoiner.joinedTick=Find.TickManager.TicksGame;
            }
            else p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee,Faction.OfAncients,tile:map.Tile,
                forceGenerateNewPawn:true,canGeneratePawnRelations:false,allowAddictions:false,dontGiveWeapon:true,
                developmentalStages:DevelopmentalStage.Adult,validatorPreGear:x=>specialty==null || x.skills?.GetSkill(specialty).TotallyDisabled==false));
            s.bioGuests.Add(p);
            p.SetFaction(Faction.OfPlayer);
            if(!p.Spawned)TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(DarkCenter(map),map,6),map,skip:stranger);
            else TrialArrivals.Skip(p);
            if(specialty!=null)Train(p,specialty,14);
            if(specialty==SkillDefOf.Medicine)p.workSettings?.SetPriority(WorkTypeDefOf.Doctor,1);
            return p;
        }
        private bool StartVisitors(int n,TrialState s,Map map)
        {
            if(n is 45 or 49 or 53 or 56 or 95 or 101 && (!DarkDoctor(map) || n==101 || map.mapPawns.FreeColonistsSpawned.Count<2))
                DarkGuest(s,map,SkillDefOf.Medicine);
            if(n is 45 or 53 or 56 or 95 or 101)
            {
                int total=n switch {56=>DarkCount(s.scale,2,4),95=>DarkCount(s.scale,3,6),101=>DarkCount(s.scale,6,10),_=>1};
                int infected=n==95?1:DarkCount(s.scale,2,4);
                for(int i=0;i<total;i++)
                {
                    var p=DarkGuest(s,map,stranger:n is 45 or 53 or 56);
                    s.subjects.Add(p);
                    if(n is 53 or 56)p.health.AddHediff(DefDatabase<HediffDef>.GetNamed(i%2==0?"RimRogue_VoidFever":"RimRogue_NightTremor"));
                }
                s.bioBaseline=total;
                if(n is 95 or 101)
                {
                    foreach(var p in s.subjects.InRandomOrder().Take(infected))
                    {
                        MetalhorrorUtility.Infect(p,null,null,"Infected before arriving at the settlement.");
                        if(!MetalhorrorUtility.IsInfected(p,out var h))return false;
                        s.steps.Add("strain/"+h.Biosignature);
                    }
                    s.stageDue=Now+2*Day;
                }
                BioSupply(map,ThingDefOf.MedicineIndustrial,2*total);
                Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,
                    "Use surgical inspection on the marked visitors. "+(n is 53 or 56?"Tend any discovered ailments and keep the patients alive.":n is 95 or 101?"Isolate suspected carriers and destroy emerging metalhorrors.":"Keep the visitor safe."),
                    LetterDefOf.NeutralEvent,new LookTargets(s.subjects.Cast<Thing>()));
            }
            if(n==49)
            {
                var p=DarkGuest(s,map);
                p.SetFaction(Faction.OfAncients);
                p.guest.SetGuestStatus(Faction.OfPlayer,GuestStatus.Prisoner);
                s.subjects.Add(p);
                BioSupply(map,DarkDef("Shard"),1);
                DarkLetter(s,"A volunteer is available for ghoul infusion. Use a prison bed and the normal surgery.",p);
            }
            if(n==51)
            {
                var healer=DarkGuest(s,map,stranger:true,healer:true);
                var patient=DarkGuest(s,map);
                patient.health.AddHediff(HediffDefOf.Cut,patient.RaceProps.body.corePart).Severity=4;
                DarkLetter(s,"A visiting healer and patient are available. Use a beneficial anomalous ability on another colonist.",healer);
            }
            if(n is 50 or 54)
                foreach(var p in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive.Where(p=>p.IsGhoul && p.Faction==Faction.OfPlayer))
                    s.rescued.AddRange(p.health.hediffSet.hediffs.Where(GhoulUpgrade).Select(h=>h.loadID));
            if(n is 92 or 93)s.subjects.Add(DarkGuest(s,map,SkillDefOf.Intellectual));
            if(n==113 || n==105 && map.mapPawns.FreeColonistsSpawned.Count==1)DarkGuest(s,map,SkillDefOf.Intellectual);
            return true;
        }
        internal void Examined(Pawn patient,Pawn doctor)
        {
            if(doctor?.Faction!=Faction.OfPlayer)return;
            foreach(var s in board.active.Where(x=>x.id is "an045" or "an053" or "an056" or "an095" or "an101"))
            {
                if(!s.subjects.Contains(patient) || s.recruits.Contains(patient.thingIDNumber))continue;
                s.recruits.Add(patient.thingIDNumber);
                if(s.id is "an095" or "an101")
                {
                    if(MetalhorrorUtility.IsInfected(patient,out var implant) && !implant.Emerging)
                        MetalhorrorUtility.TryEmerge(patient,"Metalhorror discovered during surgical inspection.",false);
                }
                else if(s.id!="an045")DarkLetter(s,patient.LabelShortCap+" needs medical treatment. Tend their condition.",patient);
            }
        }
        private static bool TrialInfection(TrialState s,Pawn p)=>p?.health!=null && MetalhorrorUtility.IsInfected(p,out var h) && s.steps.Contains("strain/"+h.Biosignature);
        private static IEnumerable<Pawn> DarkPatients(TrialState s)=>Find.Maps.SelectMany(m=>m.mapPawns.AllPawns)
            .Concat(Find.WorldObjects.Caravans.SelectMany(c=>c.PawnsListForReading)).Concat(s.subjects).Distinct().Where(p=>DarkAlive(p) && TrialInfection(s,p));
        private void TickVisitors(int n,TrialState s,Map map)
        {
            if(n==46)
            {
                var fed=Ghouls(map).Where(p=>p.needs.food.CurLevelPercentage>=.4f).ToList();
                var current=s.subjects.FirstOrDefault();
                if(!fed.Contains(current))
                {
                    s.holdSince=-1;s.subjects=fed.Take(1).ToList();
                }
                BioHold(s,s.subjects.Count!=0);
            }
            if(n is 50 or 54)
                s.progress=Ghouls(map).Select(p=>p.health.hediffSet.hediffs.Where(GhoulUpgrade).ToList())
                    .Where(l=>l.Any(h=>!s.rescued.Contains(h.loadID)) && (n==50 || l.Any(h=>GhoulPart(h.def)) && l.Any(h=>h is Hediff_AddedPart)))
                    .Select(l=>l.Where(h=>n==54 || !s.rescued.Contains(h.loadID)).Select(h=>h.def).Distinct().Count()).DefaultIfEmpty().Max();
            if(n is 45 or 53 or 56)
            {
                if(s.hurt || s.subjects.Count<s.bioBaseline || s.subjects.Any(p=>!DarkAlive(p) || p.Faction!=Faction.OfPlayer))
                {FinishTrial(s,false,"a required survivor died or left");return;}
                foreach(var p in s.subjects.Where(x=>s.recruits.Contains(x.thingIDNumber)))
                    foreach(var h in p.health.hediffSet.hediffs.Where(h=>h.def.defName is "RimRogue_VoidFever" or "RimRogue_NightTremor").ToList())
                        if(h.TryGetComp<HediffComp_TendDuration>()?.IsTended==true)p.health.RemoveHediff(h);
                bool done=s.recruits.Count>=s.bioBaseline && s.subjects.All(p=>!DarkAilment(p,"RimRogue_VoidFever") && !DarkAilment(p,"RimRogue_NightTremor"));
                s.progress=n==53?(done?1:0):Math.Min((Now-s.start)/(float)Day,done?s.goal:s.goal-.01f);
            }
            if(n is 95 or 101)
            {
                int survivors=s.subjects.Count(p=>DarkAlive(p) && p.Faction==Faction.OfPlayer);
                if(n==101 && survivors*2<s.bioBaseline){FinishTrial(s,false,"fewer than half the refugees survived");return;}
                if(n==101 && Now>=s.stageDue && DarkPatients(s).FirstOrDefault(p=>p.Spawned) is Pawn carrier)
                {
                    var clue=ThingMaker.MakeThing(DarkDef("GrayFleshSample"));
                    if(GenPlace.TryPlaceThing(clue,carrier.Position,carrier.Map,ThingPlaceMode.Near))DarkLetter(s,"Fresh gray flesh has appeared near a carrier.",clue);
                    s.stageDue=Now+2*Day;
                }
                bool clear=s.recruits.Count>0 && !DarkPatients(s).Any() && s.raiders.All(p=>!DarkAlive(p)) && s.milestones.Any(x=>x.StartsWith("emerged/"));
                if(n==101)BioHold(s,clear);
                else if(clear)s.progress=1;
            }
        }
    }
}
