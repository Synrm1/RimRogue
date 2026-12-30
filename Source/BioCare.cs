using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void BioExtractedBlood(Pawn __2)
        {
            if(__2?.Faction==Faction.OfPlayer)RogueRun.Live?.TrialCount("bt38",1);
        }
        private static void BioSleeping(Gene_Deathrest __instance)
        {
            if(__instance.pawn.IsFreeColonist && RogueRun.Live?.Running("bt40") is TrialState s)
                s.nodes[__instance.pawn.thingIDNumber]=1;
        }
        private static void BioWaking(Gene_Deathrest __instance)
        {
            if(RogueRun.Live is not RogueRun run)return;
            var p=__instance.pawn;
            bool full=__instance.DeathrestPercent>=.999f;
            if(run.Running("bt40") is TrialState s && s.nodes.Remove(p.thingIDNumber) && full && p.IsFreeColonist)s.progress++;
            if(run.Running("bt44") is TrialState visitor && visitor.bioGuests.Contains(p) && full)visitor.fought=true;
        }
        private static void BioGrowthMoment(Pawn_AgeTracker __instance,Pawn ___pawn,int __0)
        {
            if(___pawn.IsFreeColonist && __0 is 7 or 10 or 13 && RogueRun.Live?.Running("bt61") is TrialState s)
                s.progress=Math.Max(s.progress,__instance.GrowthTier);
        }
    }

    public sealed partial class RogueRun
    {
        private static Gene_Resource Hemogen(Pawn p)=>p.genes?.GenesListForReading.OfType<Gene_Resource>()
            .FirstOrDefault(g=>g.Active && (g is Gene_Hemogen || g.def.defName.IndexOf("hemogen",StringComparison.OrdinalIgnoreCase)>=0));
        private static bool BloodUser(Pawn p)=>p?.genes!=null && Hemogen(p)!=null;
        private static bool CanTeach(Pawn p)=>p.ageTracker.Adult && !p.WorkTypeIsDisabled(WorkTypeDefOf.Childcare) && !p.Downed;
        private static bool Doctor(Pawn p)=>p.skills!=null && !p.skills.GetSkill(SkillDefOf.Medicine).TotallyDisabled &&
            !p.WorkTypeIsDisabled(WorkTypeDefOf.Doctor) && !p.Downed;
        private static bool Child(Pawn p)=>p.DevelopmentalStage.Child() && p.needs?.TryGetNeed<Need_Learning>()!=null;
        private static bool BioDesk(Building b)=>b.def.defName=="SchoolDesk" || b.def.building?.isSittable==true && b.def.defName.Contains("School");
        private static bool DeathBed(Building b)=>b is Building_Bed && b.def.HasComp<CompAssignableToPawn_DeathrestCasket>();
        private static bool CanGrow(Pawn p,int days)
        {
            float age=p.ageTracker.AgeBiologicalYearsFloat;
            return Child(p) && new[]{7,10,13}.Any(y=>y>age && (y-age)*60<=days*Find.Storyteller.difficulty.childAgingRate);
        }
        private static bool IsSanguophage(Pawn p)=>BloodUser(p) &&
            (p.genes.Xenotype==XenotypeDefOf.Sanguophage || GeneUtility.CanDeathrest(p) && (GeneUtility.IsBloodfeeder(p) || ImplantDonor(p)));
        private static bool ImplantDonor(Pawn p)=>BloodUser(p) && p.abilities?.abilities.Any(a=>
            a.def.defName=="ReimplantXenogerm" || a.def.comps?.Any(c=>c.compClass!=null &&
                (typeof(CompAbilityEffect_ReimplantXenogerm).IsAssignableFrom(c.compClass) || c.compClass.Name.Contains("ReimplantXenogerm")))==true)==true;

        private string BioCareRequirement(int n,Map map,int goal)
        {
            var locals=map.mapPawns.FreeColonistsSpawned;
            bool vampires=locals.Any(p=>GeneUtility.CanDeathrest(p));
            if(n is 44 or 45 or 46 && BloodType==null)return "Requires a sanguophage xenotype";
            return n switch {
                38 when !locals.Any(p=>p.ageTracker.Adult && SanguophageUtility.CanSafelyBeQueuedForHemogenExtraction(p))=>"Requires a healthy adult donor",
                39 when !locals.Any(BloodUser)=>"Requires a colonist who uses hemogen",
                40 when !vampires=>"Requires a colonist capable of deathrest",
                41 when !vampires || !Tech("Deathrest")=>"Requires deathrest and its research",
                43 when locals.Count(p=>IsSanguophage(p) && ImplantDonor(p) && !p.health.hediffSet.HasHediff(HediffDefOf.XenogermReplicating))<goal=>"Requires "+goal+" ready sanguophage donor"+(goal==1?"":"s")+" with an implantation ability",
                46 when !locals.Any(Doctor) && !map.listerThings.ThingsOfDef(ThingDefOf.HemogenPack).Any()=>"Requires access to hemogen or a doctor",
                59 when !locals.Any(Child)=>"Requires a child with a learning need",
                60 when !locals.Any(Child) || !BioBuildings(map).Any(BioDesk)=>"Requires a child and functional school desk",
                61 when !locals.Any(p=>CanGrow(p,Trial.Get("bt61").Days(TrialScale)))=>"Requires a child with a growth moment before the deadline",
                62 when !BioBuildings(map).OfType<Building_GrowthVat>().Any(v=>locals.Any(p=>Child(p) && p.ageTracker.AgeBiologicalYearsFloat+goal<18 && v.CanAcceptPawn(p).Accepted))=>"Requires an available growth vat and a young enough child",
                63 or 66 when !Find.FactionManager.AllFactionsVisible.Any(f=>f!=Faction.OfPlayer && f.def.humanlikeFaction && !f.defeated && !f.HostileTo(Faction.OfPlayer))=>"Requires a friendly host faction",
                _=>null
            };
        }

        private static void BioSupply(Map map,ThingDef def,int count)
        {
            if(count<=0)return;
            var items=new List<Thing>();
            while(count>0)
            {
                var stack=ThingMaker.MakeThing(def);
                stack.stackCount=Math.Min(count,def.stackLimit);
                count-=stack.stackCount;
                items.Add(stack);
            }
            var near=Live.hero.MapHeld==map ? Live.hero.PositionHeld :
                map.mapPawns.FreeColonistsSpawned.FirstOrDefault()?.Position ?? map.Center;
            if(!TrialSupplies.Deliver(map,near,items))throw new InvalidOperationException("No delivery space");
        }

        private bool InviteBioGuests(TrialState s,Map map,int n)
        {
            var locals=map.mapPawns.FreeColonistsSpawned.ToList();
            bool child=n is 63 or 66;
            int count=n switch {
                25 or 27=>s.goal,34 or 85=>Math.Max(0,s.goal-locals.Count(p=>p.genes!=null)),
                43=>Math.Max(0,s.goal-locals.Count(p=>p.genes!=null && !IsSanguophage(p))),
                44=>1,46=>2+TrialWealth.Round(2*s.scale),63 or 66=>s.goal,_=>0
            };
            var types=n is 25 or 27 ? DonorTypes().InRandomOrder().ToList() : null;
            if(!RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))return false;
            Pawn Join(XenotypeDef x,bool young,Predicate<Pawn> validator=null)
            {
                var host=young ? Find.FactionManager.AllFactionsVisible.Where(f=>f!=Faction.OfPlayer && f.def.humanlikeFaction && !f.defeated && !f.HostileTo(Faction.OfPlayer))
                    .OrderByDescending(f=>f.PlayerRelationKind==FactionRelationKind.Ally).First() : Faction.OfAncients;
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee,host,tile:map.Tile,
                    forceGenerateNewPawn:true,canGeneratePawnRelations:false,allowAddictions:false,dontGiveWeapon:true,
                    fixedBiologicalAge:young ? 6f : null,developmentalStages:young ? DevelopmentalStage.Child : DevelopmentalStage.Adult,
                    forcedXenotype:x??XenotypeDefOf.Baseliner,forceAddFreeWarmLayerIfNeeded:true,validatorPreGear:validator));
                s.bioGuests.Add(p);
                p.SetFaction(Faction.OfPlayer);
                TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(n==44 ? hero.Position : edge,map,5),map);
                if(young)
                {
                    p.needs.TryGetNeed<Need_Learning>().CurLevelPercentage=.85f;
                    p.needs.mood.CurLevelPercentage=.8f;
                }
                return p;
            }
            for(int i=0;i<count;i++)
            {
                var p=Join(types!=null ? types[i] : n is 44 or 46 ? BloodType : null,child);
                if(n is 44 or 46)
                {
                    if(Hemogen(p) is not Gene_Resource pool)return false;
                    pool.ValuePercent=n==44 ? 1f : .65f;
                    if(n==44 && !SanguophageUtility.TryStartDeathrest(p,DeathrestStartReason.PlayerForced))return false;
                }
            }
            bool teach=n==60 && !locals.Any(CanTeach);
            bool doctor=(n is 28 or 31 or 32 or 33 or 34 or 38 or 85) && (!locals.Any(Doctor) || locals.Count==1);
            if(teach || doctor)
            {
                var specialist=Join(null,false,teach ? CanTeach : Doctor);
                var skill=teach ? SkillDefOf.Social : SkillDefOf.Medicine;
                if(teach ? !CanTeach(specialist) : !Doctor(specialist))return false;
                Train(specialist,skill,12);
                specialist.workSettings.EnableAndInitialize();
                specialist.workSettings.SetPriority(teach ? WorkTypeDefOf.Childcare : WorkTypeDefOf.Doctor,1);
            }
            if(s.bioGuests.Count>0)
                Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,s.bioGuests.Count+" temporary guests have arrived. Keep them alive and on this map until the trial ends.",
                    LetterDefOf.NeutralEvent,s.bioGuests);
            return true;
        }

        private void TickBioCare(TrialState s,Map map,int n)
        {
            int elapsed=Now-s.start;
            if(n==39)
            {
                var users=People.Select(Hemogen).Where(g=>g!=null).ToList();
                BioHold(s,users.Count>0 && users.All(g=>g.ValuePercent>.5f));
            }
            if(n==41)
            {
                foreach(var bed in BioBuildings(map).Where(DeathBed))
                {
                    var devices=BioBuildings(map).Where(b=>b!=bed && !DeathBed(b) && b.GetRoom()!=null && b.GetRoom()==bed.GetRoom() &&
                        b.TryGetComp<CompDeathrestBindable>()!=null && b.TryGetComp<CompRefuelable>()?.HasFuel!=false).ToList();
                    if(devices.Any(b=>!s.recruits.Contains(b.thingIDNumber)))s.progress=Math.Max(s.progress,devices.Count);
                }
            }
            if(n==59)
            {
                var learners=People.Where(p=>Child(p) && p.needs.TryGetNeed<Need_Learning>().CurLevelPercentage>.8f).ToList();
                foreach(var id in s.nodes.Keys.Where(id=>!learners.Any(p=>p.thingIDNumber==id)).ToArray())s.nodes.Remove(id);
                foreach(var p in learners)s.nodes.TryAdd(p.thingIDNumber,Now);
                s.progress=s.nodes.Count==0 ? 0 : (Now-s.nodes.Values.Min())/(float)Day;
            }
            if(n==62)
            {
                var inside=BioBuildings(map).OfType<Building_GrowthVat>().SelectMany(v=>v.innerContainer.OfType<Pawn>()).Where(p=>p.Faction==Faction.OfPlayer).ToList();
                foreach(var id in s.nodes.Keys.Where(id=>!inside.Any(p=>p.thingIDNumber==id)).ToArray())s.nodes.Remove(id);
                foreach(var p in inside)
                {
                    int id=p.thingIDNumber;
                    if(!p.DevelopmentalStage.Child() && !s.recruits.Contains(id))continue;
                    if(!s.recruits.Contains(id))s.recruits.Add(id);
                    int now=(int)p.ageTracker.AgeBiologicalTicks;
                    if(s.nodes.TryGetValue(id,out int last))s.infected[s.recruits.IndexOf(id)]+=Math.Max(0,now-last);
                    else if(s.infected.Count<s.recruits.Count)s.infected.Add(0);
                    s.nodes[id]=now;
                    s.progress=Math.Max(s.progress,s.infected[s.recruits.IndexOf(id)]/(float)GenDate.TicksPerYear);
                }
            }
            if(n is not (44 or 46 or 63 or 66))return;
            if(n==46 && s.bioGuests.Any(p=>Hemogen(p)?.ValuePercent is not >0))
            {FinishTrial(s,false,"the court ran out of hemogen");return;}
            if(n==66 && elapsed>Day && s.bioGuests.Any(p=>p.needs.mood.CurLevelPercentage<=.5f || p.needs.TryGetNeed<Need_Learning>()?.CurLevelPercentage<=.5f))
            {FinishTrial(s,false,"a child's mood or learning fell too low");return;}
            int waves=n switch {63=>0,44=>1,_=>3+TrialWealth.Round(2*s.scale)};
            if(s.wave<waves && Now>=s.bioNext && SendBioWave(s,map,n))
                s.bioNext=s.start+Day+s.wave*(s.duration-3)*Day/waves;
            bool safe=s.wave==waves && !AttackersRemain(map,s);
            if(n==44)
            {
                var rest=s.bioGuests[0].genes.GenesListForReading.OfType<Gene_Deathrest>().FirstOrDefault();
                if(rest?.DeathrestPercent>=.999f)s.fought=true;
                if(!s.fought && !s.bioGuests[0].Deathresting){FinishTrial(s,false,"deathrest interrupted");return;}
                if(s.fought && safe)s.progress=1;
            }
            else s.progress=s.goal*Math.Min(safe ? 1f : .99f,elapsed/(float)(s.duration*Day));
        }
    }
}
