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
        private static IEnumerable<CompEntityHolder> DarkPlatforms(Map map)=>BioBuildings(map)
            .Select(b=>b.TryGetComp<CompEntityHolder>()).Where(c=>c!=null);
        private static IEnumerable<Thing> DarkLinks(Thing thing)
        {
            var comp=thing.TryGetComp<CompAffectedByFacilities>();
            return comp==null ? Enumerable.Empty<Thing>() : comp.LinkedFacilitiesListForReading.Where(x=>x.Spawned && comp.IsFacilityActive(x));
        }
        private static bool Inhibited(CompEntityHolder platform)=>DarkLinks(platform.parent)
            .Any(f=>DarkNamed(f.def,"inhibitor") || f.def.GetStatValueAbstract(StatDefOf.ContainmentStrength)>0);
        private static bool DarkNamed(Def def,string key)=>def?.defName.IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0;
        private static bool AnomalySerum(ThingDef d)=>d.HasComp<CompSerum>() ||
            d.thingCategories?.Any(c=>c.defName=="Serum")==true ||
            DarkNamed(d,"serum") && !DarkNamed(d,"MechSerum") && d.recipeMaker?.recipeUsers?.Any(u=>DarkNamed(u,"SerumCentrifuge"))==true;
        private static bool MadnessWeapon(ThingDef d)
        {
            if(!d.IsWeapon && !d.IsApparel)return false;
            bool shard=DarkNamed(d,"shard") || d.costList?.Any(c=>c.thingDef?.defName=="Shard")==true;
            if(DarkNamed(d,"lance") && (DarkNamed(d,"biomutat") || shard && (DarkNamed(d,"insanity") || DarkNamed(d,"shock"))))return true;
            return shard && d.comps?.Any(c=>c.compClass?.Name is string name &&
                (name.Contains("PsychicShock") || name.Contains("Insanity") || name.Contains("Biomutation")))==true;
        }
        internal static bool DarkGenerator(Building b)=>b is Building_BioferriteGenerator || b.TryGetComp<CompPowerTrader>() is CompPowerPlantElectroharvester ||
            DarkNamed(b.def,"electroharvest") || DarkNamed(b.def,"bioferritegenerator");
        private static float DarkPower(Map map,bool all)=>BioBuildings(map).Where(b=>DarkGenerator(b) &&
            (all || DarkNamed(b.def,"electroharvest") || b.TryGetComp<CompPowerTrader>() is CompPowerPlantElectroharvester))
            .Sum(b=>b.TryGetComp<CompPowerTrader>() is CompPowerTrader power && power.PowerOn && power.PowerNet!=null ? Math.Max(0,power.PowerOutput):0);
        private static bool DarkStudy(Map map)=>Find.Anomaly.AnomalyStudyEnabled && map.mapPawns.FreeColonistsSpawned.Any(p=>
            !p.Downed && p.skills!=null && !p.skills.GetSkill(SkillDefOf.Intellectual).TotallyDisabled);

        private string LabCheck(int n,Map map,int goal)
        {
            var platforms=DarkPlatforms(map).ToList();
            var held=platforms.Where(x=>DarkAlive(x.HeldPawn)).ToList();
            int empty=platforms.Count(c=>c.Available);
            bool CanMake(Func<ThingDef,bool> match,SkillDef skill=null)=>CraftableProducts(map,match,skill??SkillDefOf.Crafting).Any();
            if(n is 5 or 9 or 10 or 12)
            {
                var existing=held.Select(x=>x.HeldPawn.def).Distinct().ToList();
                int need=n==9?goal:n==10?goal-existing.Count:1;
                if(need<=0)return "Already have the required species";
                if(empty<need)return "Requires "+need+" free holding platforms";
                if(!ChooseSpecimens(n,map,existing,need,out _))return "No suitable specimens at this threat level";
            }
            if(n is 2 or 15 && (!Tech("BioferriteExtraction") || !held.Any(c=>c.HeldPawn.HasComp<CompProducesBioferrite>())))
                if(n==2 || !map.listerThings.ThingsOfDef(DarkDef("Plant_TreeHarbinger")).Any() && !BioBuildings(map).Any(b=>b is Building_BioferriteHarvester))return "Requires accessible bioferrite";
            return n switch {
                1 when !DarkStudy(map) || !held.Any(x=>x.HeldPawn.TryGetComp<CompStudiable>() is CompStudiable c && !c.Completed && c.StudyUnlocked())=>"Requires a researcher and a studyable captive",
                4 when held.Count<goal || !held.Any(Inhibited) && !new[]{"ElectricInhibitor","ShardInhibitor"}.Any(key=>DarkDef(key).researchPrerequisites?.All(r=>r.IsFinished)==true)=>"Requires occupied platforms and inhibitors",
                6 when !Tech("EntityContainment") || !WorkshopWorkers(map).Any(p=>!p.skills.GetSkill(SkillDefOf.Construction).TotallyDisabled)=>"Requires containment research and a builder",
                7 when held.Count==0 || !BioBuildings(map).Any(b=>b.TryGetComp<CompPowerTrader>() is CompPowerPlantElectroharvester || DarkNamed(b.def,"electroharvest"))=>"Requires an electroharvester and a captive",
                8 when held.Count<goal=>"Requires enough living captives",
                16 when !WorkshopWorkers(map).Any(p=>!p.skills.GetSkill(SkillDefOf.Plants).TotallyDisabled) || DarkSoil(map,goal).Count()<goal=>"Requires a grower and suitable soil",
                17 or 20 when CraftableProducts(map,AnomalySerum,SkillDefOf.Intellectual).Distinct().Count()<(n==20?goal:1)=>"Requires researched serums, a working bench and a capable worker",
                18 when !CanMake(d=>DarkNamed(d,"VoidSculpture") && d.HasComp<CompQuality>(),SkillDefOf.Artistic)=>"Requires void sculpture research, materials and an artist",
                19 when held.Count==0 || !BioBuildings(map).Any(b=>b is Building_BioferriteHarvester || DarkNamed(b.def,"bioferriteharvest"))=>"Requires a working harvester and captive",
                21 when !CanMake(d=>DarkNamed(d,"Hellcat") && d.IsWeapon) || !CanMake(d=>DarkNamed(d,"Incinerator") && d.IsWeapon)=>"Requires both weapons to be craftable",
                22 when !CanMake(MadnessWeapon)=>"Requires a craftable anomalous lance",
                65 when empty==0=>"Requires an empty platform for the spine",
                104 when held.Count==0 || DarkPower(map,true)<=0=>"Requires occupied containment and active anomalous power",
                110 when held.Count(c=>c.HeldPawn.RaceProps.IsAnomalyEntity && DarkCost(c.HeldPawn.kindDef)<=DarkBudget(map,TrialScale)/3)<3=>"Requires three mobile captives within the encounter budget",
                115 when held.Count==0=>"Requires occupied containment",
                _=>null
            };
        }

        private bool StartLab(int n,TrialState s,Map map)
        {
            var platforms=DarkPlatforms(map).ToList();
            var held=platforms.Select(b=>b.HeldPawn).Where(DarkAlive).ToList();
            if(n==6)s.recruits.AddRange(platforms.Select(c=>c.parent.thingIDNumber));
            if(n==8)s.subjects.AddRange(held.Take(s.goal));
            if(n==14)return StartDelivery(s,map);
            if(n==16)return PlantGrove(s,map,s.goal,false);
            if(n is not (5 or 9 or 10 or 12))return true;
            var existing=held.Select(p=>p.def).Distinct().ToList();
            if(!ChooseSpecimens(n,map,existing,n==9?s.goal:n==10?s.goal-existing.Count:1,out var list))return false;
            if(n==5)BioSupply(map,DarkDef("Apparel_ShardPsychicShockLance"),1);
            foreach(var kind in list)
            {
                var p=DarkPawn(s,map,kind,n==5 ? DarkEdge(map,0) : DarkCenter(map),false);
                if(n!=5)
                {
                    p.health.AddHediff(HediffDefOf.Anesthetic);
                    if(!p.Downed)HealthUtility.DamageUntilDowned(p,false);
                    if(!DarkAlive(p) || !p.Downed)return false;
                }
                else DarkAssault(map,new List<Pawn>{p});
                s.subjects.Add(p);
                ObjectiveLetter(p,Trial.Get(s.id).title,"Capture this specimen alive.");
            }
            return true;
        }
        private void TickLab(int n,TrialState s,Map map,int dt)
        {
            if(n==4)
            {
                int count=DarkPlatforms(map).Count(c=>DarkAlive(c.HeldPawn) && Inhibited(c));
                if(count<s.goal)s.holdSince=-1;
                else if(s.holdSince<0)s.holdSince=Now;
                s.progress=s.holdSince>=0 && Now-s.holdSince>=3*Day?s.goal:Math.Min(s.goal-1,count);
            }
            if(n==6)s.progress=Math.Min(s.goal,DarkPlatforms(map).Where(c=>!s.recruits.Contains(c.parent.thingIDNumber)).Select(c=>c.ContainmentStrength).DefaultIfEmpty().Max());
            if(n==7)s.progress+=DarkPower(map,false)*dt/Day;
            if(n is 5 or 8 or 9 or 12 && (s.hurt || s.subjects.Count==0 || s.subjects.Any(p=>!DarkAlive(p)) || n==8 && s.subjects.Any(p=>!DarkHeld(p))))
            {FinishTrial(s,false,"a specimen was lost");return;}
            if(n is 5 or 9)s.progress=s.subjects.Count(DarkHeld);
            if(n==8 && TrialTime(s)==0)s.progress=s.goal;
            if(n==10)s.progress=DarkPlatforms(map).Select(c=>c.HeldPawn).Where(DarkAlive).Select(p=>p.def).Distinct().Count();
            if(n==12)
            {
                var p=s.subjects[0];
                BioHold(s,DarkHeld(p));
                if(Now>=s.bioNext && DarkHeld(p))
                {
                    s.bioNext=Now+Day;
                    var platform=p.TryGetComp<CompHoldingPlatformTarget>().EntityHolder;
                    if(!Inhibited(platform) && Rand.Chance(.12f+.15f*(float)s.scale))
                        p.TryGetComp<CompHoldingPlatformTarget>().Escape(false);
                }
            }
            if(n==14)TickDelivery(s,map);
        }

        internal void DarkProduct(Thing item,RecipeDef recipe)
        {
            if(item==null || board.active.Count==0)return;
            var d=item.def;
            if(AnomalySerum(d)){TrialCount("an017",item.stackCount);MarkTrial("an020",d.defName);}
            if(MadnessWeapon(d))TrialCount("an022",item.stackCount);
            if(!item.TryGetQuality(out var quality))return;
            if(DarkNamed(d,"VoidSculpture") && Running("an018") is TrialState art && quality>=art.minQuality)art.progress++;
            if(d.IsWeapon && Running("an021") is TrialState guns && quality>=guns.minQuality &&
                (DarkNamed(d,"Hellcat") || DarkNamed(d,"Incinerator")))
            {
                DarkOnce(guns,DarkNamed(d,"Hellcat")?"rifle":"flamer");
                guns.bioStage++;
                guns.progress=Math.Min(guns.bioStage,guns.milestones.Count<2 ? guns.goal-1 : guns.goal);
            }
        }
        internal void DarkJob(Pawn pawn,Job job)
        {
            if(pawn?.Faction!=Faction.OfPlayer || board.active.Count==0)return;
            if(job.def.defName=="ExtractBioferrite" && job.targetA.Thing?.TryGetComp<CompEntityHolder>()?.HeldPawn is Pawn captive)
            {
                int amount=Mathf.FloorToInt(CompProducesBioferrite.BioferritePerDay(captive)*4);
                if(DarkAlive(captive))TrialCount("an002",amount);
                TrialCount("an015",amount);
            }
            if(job.bill?.recipe is RecipeDef recipe && job.targetA.Pawn is Pawn patient)
                DarkSurgery(patient,recipe);
        }
    }
}
