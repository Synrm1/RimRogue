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
        private static IEnumerable<IntVec3> DarkSoil(Map map,int max)=>GenRadial.RadialCellsAround(DarkCenter(map),45,true).Where(c=>
            c.InBounds(map) && c.Standable(map) && !c.Fogged(map) && !c.Roofed(map) && c.GetFertility(map)>=.5f &&
            c.GetEdifice(map)==null && (c.GetPlant(map)==null || !c.GetPlant(map).def.plant.Sowable && !c.GetPlant(map).def.plant.IsTree) &&
            c.GetThingList(map).All(x=>x is Plant || x.def.category==ThingCategory.Filth)).Take(max);
        private bool PlantGrove(TrialState s,Map map,int count,bool spread)
        {
            var cells=DarkSoil(map,Math.Max(24,count)).InRandomOrder().Take(count).ToList();
            foreach(var cell in cells)
            {
                cell.GetPlant(map)?.Destroy();
                var tree=(HarbingerTree)GenSpawn.Spawn(DarkDef("Plant_TreeHarbinger"),cell,map);
                tree.Growth=spread?.4f:1f;
                s.evidence.Add(tree);
            }
            if(!spread && cells.Count>0)
            {
                s.bioBaseline=s.evidence[0].thingIDNumber;
                DarkLetter(s,s.id=="an108"?"This is the original tree. Keep it intact until three mature offshoots yield their seeds. Feeding the grove slows its spread but attracts predators.":"Harvest the supplied mature harbinger trees.",s.evidence[0]);
            }
            return cells.Count>=count;
        }
        internal void GroveHarvest(Plant tree)
        {
            TrialCount("an015",tree.YieldNow());
            if(tree.Growth<.99f)return;
            TrialCount("an016",1);
            var s=Running("an108");
            if(s==null || !s.evidence.Contains(tree) || tree.thingIDNumber==s.bioBaseline || !DarkOnce(s,"seed/"+tree.thingIDNumber))return;
            s.bioStage++;
            foreach(var x in s.evidence.OfType<Plant>().Where(p=>p.Spawned && p!=tree))x.Growth=Math.Min(1,x.Growth+.15f);
            if(s.bioStage==3)DarkLetter(s,"You have all three seeds. Cut down the original tree to end the infestation.",s.evidence.FirstOrDefault(x=>x.thingIDNumber==s.bioBaseline));
        }
        internal void FeedGrove(HarbingerTree tree)
        {
            if(Running("an108") is TrialState s && s.evidence.Contains(tree))
            {
                s.bioNext=Math.Min(Now+5*Day,s.bioNext+Day/2);
                s.stageDue=Math.Min(s.stageDue,Now+GenDate.TicksPerHour*6);
            }
        }
        private void TickOrchard(TrialState s,Map map)
        {
            if(map.mapPawns.FreeColonistsSpawned.Any(p=>p.needs?.food?.CurLevelPercentage<=.01f))
            {
                if(s.holdSince<0)s.holdSince=Now;
                if(Now-s.holdSince>Day){FinishTrial(s,false,"the colony went hungry for a day");return;}
            }
            else s.holdSince=-1;
            var root=s.evidence.FirstOrDefault(x=>x?.thingIDNumber==s.bioBaseline);
            if(root==null || root.Destroyed)
            {
                if(s.bioStage<3){FinishTrial(s,false,"the original tree died before the seeds matured");return;}
                if(!DarkEnemies(s))s.progress=3;
                return;
            }
            s.progress=Math.Min(2.9f,s.bioStage);
            if(Now>=s.bioNext)
            {
                PlantGrove(s,map,DarkCount(s.scale,2,5),true);
                s.bioNext=Now+DarkCount(s.scale,3,1)*Day;
            }
            if(Now>=s.stageDue && !DarkEnemies(s))
            {
                DarkWave(s,map,108,Math.Min(1f,.5f+.1f*s.wave)*s.raidPoints);
                s.stageDue=Now+Day*5;
            }
        }
        private bool StartDarkStory(int n,TrialState s,Map map)
        {
            switch(n)
            {
                case 104:s.bioNext=Now+5*Day;break;
                case 105:return StartArtifact(n,s,map);
                case 108:s.stageDue=Now+Day*4;return PlantGrove(s,map,4,false);
                case 110:
                    s.subjects=DarkPlatforms(map).Select(c=>c.HeldPawn).Where(p=>DarkAlive(p) && p.RaceProps.IsAnomalyEntity &&
                        DarkCost(p.kindDef)<=s.raidPoints/3).Take(3).ToList();
                    s.bioNext=Now+7*Day;
                    if(s.subjects.Count!=3)return false;
                    Find.LetterStack.ReceiveLetter("The siege from within","These three specimens are linked. A pulse strikes every seven days. Recapture them alive after each pulse and destroy the transmitters.",LetterDefOf.ThreatBig,new LookTargets(s.subjects.Cast<Thing>()));
                    break;
                case 112:s.bioNext=Now+2*Day;break;
                case 113:HollowPulse(s,map);break;
                case 114:
                    bool fighter=hero.skills.skills.Any(k=>(k.def==SkillDefOf.Melee || k.def==SkillDefOf.Shooting) && k.Level>=12);
                    if(fighter){BioEffect(hero,"RimRogue_AimCounter",1);s.milestones.Add("marksman");}
                    if(hero.GetPsylinkLevel()>0)BioEffect(hero,"RimRogue_PsiCounter",1);
                    if(hero.genes?.GenesListForReading.Count>=5)BioEffect(hero,"RimRogue_GeneCounter",1);
                    s.bioNext=Now;
                    break;
                case 115:
                    DarkGuest(s,map,SkillDefOf.Intellectual,true);
                    s.bioNext=Now+2*Day;
                    BioCondition(s,map,GameConditionDefOf.PsychicDrone,2*Day);
                    break;
            }
            return true;
        }
        private void TickDarkStory(int n,TrialState s,Map map,int dt)
        {
            switch(n)
            {
                case 101:TickVisitors(n,s,map);break;
                case 104:
                    bool secure=DarkPlatforms(map).Any(c=>DarkAlive(c.HeldPawn)) && DarkPower(map,true)>0;
                    if(!secure)
                    {
                        if(s.holdSince<0)s.holdSince=Now;
                        if(Now-s.holdSince>=Day){FinishTrial(s,false,"containment or anomalous power offline for a day");return;}
                    }
                    else s.holdSince=-1;
                    if(Now>=s.bioNext && s.wave<5)
                    {
                        DarkWave(s,map,104,s.raidPoints);
                        s.bioNext+=5*Day;
                        var target=DarkPlatforms(map).FirstOrDefault(c=>DarkAlive(c.HeldPawn))?.parent;
                        if(target!=null)
                            foreach(var p in s.raiders.Where(p=>p?.Spawned==true && !p.DeadOrDowned && p.CanReach(target,PathEndMode.Touch,Danger.Deadly)).Take(2))
                                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee,target),JobCondition.InterruptForced);
                    }
                    s.progress=Math.Min((Now-s.start)/(float)Day,secure && s.wave==5 && !DarkEnemies(s)?30:29.99f);
                    break;
                case 105:TickArtifact(n,s,map,dt);break;
                case 108:TickOrchard(s,map);break;
                case 110:
                    if(s.hurt || s.subjects.Count!=3 || !s.subjects.All(DarkAlive)){FinishTrial(s,false,"a marked specimen died");return;}
                    if(Now>=s.bioNext && s.wave<3)
                    {
                        if(!s.subjects.All(DarkHeld)){FinishTrial(s,false,"failed to recapture the specimens before the next pulse");return;}
                        s.wave++;s.bioNext+=7*Day;
                        foreach(var p in s.subjects.Take(s.wave))p.TryGetComp<CompHoldingPlatformTarget>().Escape(false);
                        DarkLetter(s,"Pulse "+s.wave+" has released "+s.wave+" specimen(s). Recapture them alive.",s.subjects[0]);
                    }
                    s.progress=Math.Min(s.rescued.Count,s.wave==3 && s.subjects.All(DarkHeld)?3:2);
                    break;
                case 112:
                    if(s.hurt || s.subjects.Any(p=>!DarkAlive(p))){FinishTrial(s,false,"a rescued researcher died");return;}
                    if(s.rescued.Count==2 && s.warSites.Count<3 && !OpenDarkSites(n,s,map,true)){FinishTrial(s,false,"no route to the city");return;}
                    if(Now>=s.bioNext && (s.rescued.Count<3 || s.wave==0) && !DarkEnemies(s))
                    {
                        DarkWave(s,map,112,s.raidPoints);
                        s.bioNext=Now+Day*BioInterval(s);
                    }
                    s.progress=Math.Min(s.rescued.Count,s.wave>0 && !DarkEnemies(s)?3:2);
                    break;
                case 113:TickHollow(s,map,dt);break;
                case 114:
                    if(Now>=s.bioNext && !DarkEnemies(s) && s.rescued.Count==0)
                    {
                        var stash=map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).Where(x=>x.Spawned && x.IsInAnyStorage())
                            .OrderByDescending(x=>x.MarketValue*x.stackCount).FirstOrDefault();
                        DarkWave(s,map,n,s.raidPoints,stash?.Position);
                        s.bioNext=Now+Day*BioInterval(s);
                    }
                    if(s.wave>=2 && s.warSites.Count==0 && !DarkEnemies(s) && !OpenDarkSites(n,s,map,true))
                    {FinishTrial(s,false,"the intelligence could not be located");return;}
                    if(s.rescued.Count==1 && !DarkEnemies(s))s.progress=1;
                    break;
                case 115:TickFalseAwakening(s,map);break;
            }
        }
        private void TickFalseAwakening(TrialState s,Map map)
        {
            if(Now<s.bioNext || DarkEnemies(s))return;
            switch(s.bioStage)
            {
                case 0:
                    foreach(var p in DarkPlatforms(map).Select(c=>c.HeldPawn).Where(DarkAlive).Where(p=>p.RaceProps.IsAnomalyEntity && DarkCost(p.kindDef)<=s.raidPoints*.3f).Take(1))
                        p.TryGetComp<CompHoldingPlatformTarget>().Escape(false);
                    DarkWave(s,map,115,s.raidPoints*.6f);break;
                case 1:
                    Nightfall(s,map,115);DarkWave(s,map,115,s.raidPoints*.8f);break;
                case 2:
                    EndConditions(s);s.conditions.Clear();
                    if(!OpenDarkSites(115,s,map,true)){FinishTrial(s,false,"the pilgrimage has no reachable destination");return;}
                    break;
                case 3:
                    if(s.rescued.Count<3)return;
                    var god=DarkObject(map,"RimRogue_FalseGod");
                    if(god==null){FinishTrial(s,false,"the breach could not open");return;}
                    s.factories.Add(god);
                    DarkLetter(s,"Destroy the false god and defeat its final guard. This is not a story ending.",god);
                    DarkWave(s,map,115,s.raidPoints,god.Position);
                    break;
                case 4:
                    if(s.factories.Any(x=>x?.Spawned==true))return;
                    s.progress=5;return;
            }
            s.progress=++s.bioStage;
            s.bioNext=Now+Day;
        }
        private void EndDarkStory(TrialState s)
        {
            if(s.id=="an113")foreach(var p in s.subjects.Append(hero).Where(p=>p?.health!=null))ClearBioEffect(p,"RimRogue_TrialHollow");
            if(s.id=="an114" && hero?.health!=null)
                foreach(string id in new[]{"RimRogue_AimCounter","RimRogue_PsiCounter","RimRogue_GeneCounter"})ClearBioEffect(hero,id);
            if(s.id=="an108")foreach(var tree in s.evidence.Where(x=>x?.Spawned==true).ToList())tree.Destroy();
        }
        private string StoryProgress(int n,TrialState s)=>n switch {
            101=>"Surgical inspection "+Math.Min(1,s.recruits.Count)+"/1 · Clean days · "+s.progress.ToString("0.0")+" / 5 · Refugees alive "+s.subjects.Count(DarkAlive)+" / "+s.bioBaseline,
            104=>"Sabotage waves · "+s.wave+" / 5 · Restore any power or containment outage within a day.",
            105=>"Studied · "+s.subjects.Count(p=>StudiedCorpse(s,p))+" / "+s.subjects.Count+" · Finish a psychic ritual together.",
            108=>"Mature seeds · "+s.bioStage+" / 3 · No starvation lasting a full day.",
            110=>"Pulses · "+s.wave+" / 3 · Specimens held "+s.subjects.Count(DarkHeld)+" / 3 · Transmitters "+s.rescued.Count+" / 3",
            112=>"Researchers · "+s.subjects.Count(DarkAlive)+" / 2 · Home outbreaks "+s.wave,
            113=>s.bioStage==2?"Defend the stabilizer · "+TrialClock(s.stageDue-Now):(s.bioStage==0?"Investigate":"Construct")+" at a research bench · "+(100*s.darkAmount/HollowTarget(s)).ToString("0")+"%",
            114=>s.warSites.Count==0?"Repel two hunting parties to locate the intelligence.":"Destroy the intelligence and repel all hunters.",
            _=>new[]{"I · The Signal","II · The Breach","III · The Eclipse","IV · The Pilgrimage · "+s.rescued.Count+" / 3","V · The False God"}[Math.Min(4,s.bioStage)]
        };
    }
}
