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
        private static Map DarkMaze(Thing obelisk)=>Find.Maps.FirstOrDefault(m=>m.GetComponent<LabyrinthMapComponent>()?.abductorObelisk==obelisk);
        private static Thing DarkObject(Map map,string defName)
        {
            var def=DarkDef(defName);
            var cell=ObjectiveCell(map,def);
            if(!cell.IsValid)return null;
            var thing=ThingMaker.MakeThing(def);
            if(thing is Book book)book.GenerateBook(null,null);
            GenSpawn.Spawn(thing,cell,map);
            thing.SetForbidden(false,false);
            return thing;
        }
        private static UnnaturalCorpseTracker DarkTracker(Pawn pawn)=>pawn!=null &&
            Find.Anomaly.TryGetUnnaturalCorpseTrackerForHaunted(pawn,out var tracker)?tracker:null;
        private static bool StudiedCorpse(TrialState s,Pawn p)=>DarkTracker(p)?.CanDestroyViaResearch==true ||
            s.milestones.Contains("researched/"+p.thingIDNumber);
        private bool MarkHaunted(TrialState s,Map map,Pawn target)
        {
            var body=AnomalyUtility.MakeUnnaturalCorpse(target);
            if(!GenPlace.TryPlaceThing(body,target.Position,map,ThingPlaceMode.Near))return false;
            if(DarkTracker(target)==null)Find.Anomaly.RegisterUnnaturalCorpse(target,body);
            s.subjects.Add(target);
            DarkLetter(s,target.LabelShortCap+" is haunted. Study the corpse and keep its victim alive.",body);
            return DarkTracker(target)!=null;
        }
        private static int CubeLimit(Map map)=>map.mapPawns.FreeColonistsSpawned.Count/2+1;
        private bool StartArtifact(int n,TrialState s,Map map)
        {
            if(n is 89 or 95)return true;
            if(n is 90 or 96 or 105)
            {
                int total=n==105?s.goal:1;
                var targets=map.mapPawns.FreeColonistsSpawned.Where(p=>CanHost(p) && DarkTracker(p)==null).InRandomOrder().Take(total).ToList();
                while(targets.Count<total)targets.Add(DarkGuest(s,map));
                return targets.All(p=>MarkHaunted(s,map,p));
            }
            var defs=n switch {
                87=>new[]{"Tome"},88=>new[]{"WarpedObelisk_Mutator"},92=>new[]{"WarpedObelisk_Duplicator"},
                93=>new[]{"WarpedObelisk_Abductor"},94=>new[]{"GoldenCube"},
                _=>new[]{"WarpedObelisk_Mutator","WarpedObelisk_Duplicator","WarpedObelisk_Abductor"}
            };
            foreach(string def in defs)
            {
                var item=DarkObject(map,def);
                if(item==null)return false;
                if(n is 87 or 94)TrialArrivals.Land(item.Position,map);
                s.evidence.Add(item);
                item.TryGetComp<CompStudiable>()?.SetStudyEnabled(true);
                DarkLetter(s,n switch {
                    87=>"Read this tome to accumulate colonist-hours.",92=>"Use "+s.subjects[0].LabelShortCap+" as the volunteer at this obelisk.",
                    93=>"Enter the labyrinth through this obelisk. Bring the marked relic home.",
                    94=>"Study and deactivate the cube. Keep the number of obsessed colonists below "+CubeLimit(map)+".",
                    97=>"Study and deactivate this obelisk before it activates.",_=>"Study this obelisk."
                },item);
            }
            if(n==94)s.bioBaseline=CubeLimit(map);
            if(n is 94 or 97)BioSupply(map,DarkDef("Shard"),n==97?3:1);
            return true;
        }
        private void TickArtifact(int n,TrialState s,Map map,int dt)
        {
            if(n==95){TickVisitors(n,s,map);return;}
            if(n==89)return;
            if(n is 90 or 96 or 105)
            {
                if(s.hurt || s.subjects.Count<s.goal || s.subjects.Any(p=>!DarkAlive(p))){FinishTrial(s,false,"a haunted victim died");return;}
                var ghosts=s.subjects.Select(DarkTracker).ToList();
                if(n==90 && ghosts.Any(g=>g?.CanDestroyViaResearch==true))s.progress=1;
                if(n==96 && ghosts[0]==null && s.fought)s.progress=1;
                if(n==96 && ghosts[0]?.CanDestroyViaResearch==true)s.fought=true;
                if(n==105)
                {
                    if(s.fought){s.progress=s.goal;return;}
                    foreach(var pawn in s.subjects)
                    {
                        if(DarkTracker(pawn)?.CanDestroyViaResearch==true)DarkOnce(s,"researched/"+pawn.thingIDNumber);
                        else if(DarkTracker(pawn)==null && !StudiedCorpse(s,pawn))
                        {FinishTrial(s,false,"an unstudied haunting ended");return;}
                    }
                    if(s.bioStage>0)
                    {
                        s.bioStage--;
                        if(s.subjects.Count<s.goal+3)MarkHaunted(s,map,DarkGuest(s,map));
                    }
                    s.progress=Math.Min(s.goal-.1f,s.subjects.Count(p=>StudiedCorpse(s,p)));
                }
                return;
            }
            if(n==94)
            {
                if(map.mapPawns.FreeColonistsSpawned.Count(p=>DarkAilment(p,"CubeInterest"))>=s.bioBaseline){FinishTrial(s,false,"the cube took hold of the colony");return;}
                if(s.fought){s.progress=1;return;}
            }
            if(s.evidence.Count==0 || s.evidence[0].Destroyed || n==97 && s.evidence.Count!=3)
            {FinishTrial(s,false,"a marked artifact was lost");return;}
            var first=s.evidence[0];
            if(n==88 && first.TryGetComp<CompObelisk>()?.StudyFinished==true)s.progress=1;
            if(n==92)
            {
                if(s.hurt || !DarkAlive(s.subjects.FirstOrDefault())){FinishTrial(s,false,"the original volunteer was lost");return;}
                if(s.fought && !DarkEnemies(s) && Now-s.holdSince>=3*Day)s.progress=1;
            }
            if(n==93)
            {
                var maze=DarkMaze(first);
                if(maze!=null && maze.mapPawns.FreeColonistsSpawned.Count>0 && s.evidence.Count==1)
                {
                    var relic=ThingMaker.MakeThing(FleetDef("LostRelic"));
                    var pos=CellFinder.RandomSpawnCellForPawnNear(DarkCenter(maze),maze,15);
                    if(GenPlace.TryPlaceThing(relic,pos,maze,ThingPlaceMode.Near))
                    {
                        s.evidence.Add(relic);
                        ObjectiveLetter(relic,"Lost labyrinth relic","Pick this up and escape through the obelisk.");
                    }
                }
                if(s.evidence.Count==2 && s.evidence[1].MapHeld==map)s.progress=1;
            }
            if(n==97)
            {
                if(s.evidence.Any(x=>x.Destroyed || x.TryGetComp<CompObelisk>()?.Activated==true)){FinishTrial(s,false,"an obelisk activated or was destroyed");return;}
                s.progress=s.evidence.Count(x=>x.TryGetComp<CompActivity>()?.Deactivated==true);
            }
        }
        private void EndArtifact(TrialState s)
        {
            if(s.id is "an090" or "an096" or "an105")
                foreach(var p in s.subjects.Where(p=>DarkTracker(p)!=null).ToList())Find.Anomaly.DevRemoveUnnaturalCorpse(p);
            if(s.id is "an095" or "an101")
                foreach(var p in DarkPatients(s).Append(hero).Where(p=>p!=null && TrialInfection(s,p)).Distinct().ToList())
                    ClearBioEffect(p,"MetalhorrorImplant");
            if(s.id is "an053" or "an056")
                foreach(var p in s.subjects.Where(DarkAlive)){ClearBioEffect(p,"RimRogue_VoidFever");ClearBioEffect(p,"RimRogue_NightTremor");}
            if(s.id is "an033" or "an034" or "an049")
                foreach(var p in s.bioGuests.Where(p=>DarkAlive(p) && p.IsPrisonerOfColony))p.guest.SetGuestStatus(null);
            if(s.id is "an014" or "an080" or "an087" or "an088" or "an092" or "an093" or "an094" or "an097")
                foreach(var x in s.evidence.Where(x=>x!=null && !x.Destroyed).ToList())
                {
                    // Never remove an obelisk that is the only exit from an occupied pocket map.
                    if(DarkMaze(x)?.mapPawns.FreeColonistsSpawned.Any()==true)continue;
                    x.Destroy();
                }
        }
    }
}
