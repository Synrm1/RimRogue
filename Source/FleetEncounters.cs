using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static string Fault(int index)=>index switch {
            1=>"Fuel leak · flights cost 50% more fuel.",
            2=>"Overheating · launch cooldowns are 50% longer.",
            _=>"Guidance fault · landing accident chance rises by 15 percentage points."
        };

        internal void BreakFleetNode(Site site,int thing)
        {
            if(site is WarCamp camp && (ClaimPsychicNode(camp,thing) || ClaimDoctrineNode(camp,thing)))return;
            var s=Running("leviathan") ?? Running("eater") ?? Running("blackbox");
            if(s==null || !s.nodes.TryGetValue(site.ID,out int target) || target!=thing ||
                TrialTime(s)==0 || !s.destinations.Contains(site.ID) || s.bearers.Contains(site.ID))return;
            if(!site.Map.mapPawns.FreeColonistsSpawned.Any())return;
            s.bearers.Add(site.ID);
            site.forceRemoveWorldObjectWhenMapRemoved=true;
            s.progress=s.bearers.Count;
            if(s.id=="blackbox" && s.progress<=3)
                Find.LetterStack.ReceiveLetter("Fragment "+s.progress+" recovered",Fault((int)s.progress)+
                    " Repairs will take effect when the trial ends.",LetterDefOf.ThreatSmall);
            else Messages.Message(site.LabelCap+" neutralized.",MessageTypeDefOf.PositiveEvent,false);
        }

        private void DrawInfestation()
        {
            if(Running("eater") is not TrialState s || !WorldRendererUtility.WorldRendered || !Find.WorldGrid.Surface.IsSelected)return;
            foreach(int id in s.infected)
                GenDraw.DrawWorldRadiusRing(new PlanetTile(id,Find.WorldGrid.Surface),InfestedRadius(s),null);
        }

        private void SpreadInfestation(TrialState s,Map origin)
        {
            var settlements=Find.WorldObjects.Settlements.Where(p=>p.Tile.Layer==Find.WorldGrid.Surface &&
                !s.infected.Contains(p.Tile.tileId)).ToList();
            int radius=InfestedRadius(s);
            // The first outbreak is a warning. From day seven inhabited colonies are priority targets.
            bool first=s.infected.Count==0;
            bool Outside(PlanetTile t)=>s.infected.All(i=>t.Layer.ApproxDistanceInTiles(t.tileId,i)>radius);
            var target=settlements.Where(p=>Outside(p.Tile) && (!first || !p.HasMap))
                .OrderByDescending(p=>p.HasMap && p.Map.IsPlayerHome)
                .ThenBy(p=>p.Tile.Layer.ApproxDistanceInTiles(p.Tile.tileId,s.origin)).FirstOrDefault();
            var tile=target?.Tile ?? origin?.Tile ?? new PlanetTile(s.origin,Find.WorldGrid.Surface);
            if(tile.Layer!=Find.WorldGrid.Surface || !Outside(tile))
            {
                var candidates=Find.WorldObjects.AllWorldObjects.Where(x=>x.Tile.Valid &&
                    x.Tile.Layer==Find.WorldGrid.Surface && Outside(x.Tile)).ToList();
                if(candidates.Count>0)tile=candidates.RandomElement().Tile;
                else return;
            }
            s.infected.Add(tile.tileId);
            Find.LetterStack.ReceiveLetter("Infestation spreads","A "+radius+" tile region around "+
                (target?.Label ?? "tile "+tile.tileId)+" is overrun. Colonies inside the marked region face mechanoid attacks. Leave the area or destroy the three controllers.",
                LetterDefOf.ThreatBig,new GlobalTargetInfo(tile));
        }

        private void TickEater(TrialState s)
        {
            if(s.infected.Count<1+(Now-s.start)/(7*Day) && Now>=s.holdSince)
            {
                SpreadInfestation(s,hero.MapHeld);
                s.holdSince=Now+Day;
            }
            if(Now<s.nextWave)return;
            var maps=Find.Maps.Where(m=>Infested(m.Tile) && m.mapPawns.FreeColonistsSpawnedCount>0).ToList();
            s.nextWave=Now+GenDate.TicksPerHour;
            if(maps.Count==0)return;
            var map=maps[s.wave%maps.Count];
            var faction=FinderMechFaction();
            if(faction==null || !CanRaid(map))return;
            s.mapId=map.uniqueID;
            s.raiders.RemoveAll(p=>p==null || p.Dead || p.Downed || p.MapHeld==null);
            int before=s.raiders.Count;
            bool fired=LaunchWarRaid(s,map,faction,WavePoints(s.raidPoints,s.wave),true);
            if(fired || before<s.raiders.Count)
            {
                s.wave++;
                s.nextWave=Now+Math.Max(Day,3*Day-s.wave*(Day/4));
            }
        }

        private static IntVec3 TargetCell(Map map,Pawn visitor,bool far)
        {
            var candidates=map.AllCells.Where(c=>NodeCell(c,map) && !c.GetTerrain(map).IsSubstructure &&
                map.terrainGrid.FoundationAt(c)?.IsSubstructure!=true);
            // Prefer the station deck, never the player's gravship or an empty vacuum tile.
            if(map.Tile.LayerDef.isSpace)candidates=candidates.Where(c=>c.GetTerrain(map).defName!="Space" &&
                c.GetTerrain(map).defName!="EmptySpace");
            return candidates.OrderBy(c=>far ? -c.DistanceToSquared(visitor.Position) : c.DistanceToSquared(map.Center))
                .FirstOrDefault(c=>map.reachability.CanReach(visitor.Position,c,PathEndMode.Touch,
                    TraverseParms.For(TraverseMode.PassDoors)));
        }

        private static bool InstallNode(TrialState s,Site site,Pawn visitor,string key)
        {
            var cell=TargetCell(site.Map,visitor,false);
            // Drop pods can leave the first visitor inside a sealed pocket.
            if(cell==default && site is WarCamp)
            {
                var map=site.Map;
                cell=map.AllCells.Where(c=>c!=default && NodeCell(c,map) && !c.GetTerrain(map).IsSubstructure &&
                    map.terrainGrid.FoundationAt(c)?.IsSubstructure!=true)
                    .OrderBy(c=>c.DistanceToSquared(map.Center))
                    .FirstOrDefault(c=>map.reachability.CanReachMapEdge(c,TraverseParms.For(TraverseMode.PassDoors)));
            }
            if(cell==default)return false;
            var node=GenSpawn.Spawn(FleetDef(key),cell,site.Map);
            s.nodes[site.ID]=node.thingIDNumber;
            string instruction=key=="RoyalShrine"
                ? "Bring the wearer of the crown of madness within five cells of the shrine."
                : "Destroy or deconstruct the marked "+node.Label+" while your expedition is here.";
            Find.LetterStack.ReceiveLetter(node.LabelCap,instruction,LetterDefOf.NeutralEvent,node);
            return true;
        }

        private bool LaunchHunters(TrialState s,Map map,float points)
        {
            var victim=map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.Downed);
            if(victim==null || FinderMechFaction()==null)return false;
            var edge=TargetCell(map,victim,true);
            if(edge==default)return false;
            int count=Math.Max(1,TrialWealth.Round(points/Math.Max(1,HunterDrone.combatPower)));
            var drones=new List<Pawn>();
            foreach(var c in GenRadial.RadialCellsAround(edge,18f,true).Where(c=>NodeCell(c,map) &&
                map.reachability.CanReach(c,victim.Position,PathEndMode.Touch,TraverseParms.For(TraverseMode.PassDoors))).Take(count))
            {
                var p=PawnGenerator.GeneratePawn(HunterDrone,Faction.OfMechanoids);
                GenSpawn.Spawn(p,c,map);
                drones.Add(p);
            }
            if(drones.Count==0)return false;
            LordMaker.MakeNewLord(Faction.OfMechanoids,new LordJob_AssaultColony(Faction.OfMechanoids),map,drones);
            s.raiders.RemoveAll(p=>p==null || p.Dead || p.MapHeld==null);
            s.raiders.AddRange(drones);
            RememberRaid(drones);
            Find.LetterStack.ReceiveLetter("Leviathan hunter drones","A swarm has located the gravship. Each disabled platform weakens the following attacks.",LetterDefOf.ThreatBig,drones);
            return true;
        }

        private static bool DeployDuplicates(TrialState s,Map map,Pawn visitor)
        {
            var position=TargetCell(map,visitor,true);
            if(position==default)return false;
            var crew=map.mapPawns.FreeColonistsSpawned.Where(p=>!p.IsQuestLodger() && p.RaceProps.Humanlike).ToList();
            if(crew.Count==0)return false;
            var copies=new List<Pawn>();
            foreach(var member in crew)
            {
                var copy=new WarEcho(member,true).Create(map,Faction.OfAncientsHostile,true);
                copy.Name=new NameTriple(member.LabelShort,member.LabelShort+" (echo)","Echo");
                copy.health.AddHediff(DefDatabase<HediffDef>.GetNamed("RimRogue_VacuumEcho"));
                GenSpawn.Spawn(copy,CellFinder.RandomClosewalkCellNear(position,map,6),map);
                copies.Add(copy);
            }
            LordMaker.MakeNewLord(Faction.OfAncientsHostile,new LordJob_AssaultColony(Faction.OfAncientsHostile),map,copies);
            s.raiders.AddRange(copies);
            s.wave=1;
            Find.LetterStack.ReceiveLetter("Your own distress call","The wreck holds armed copies of the boarding party. Defeat them to expose the flight recorder.",LetterDefOf.ThreatBig,copies);
            return true;
        }

        private void TickFleet(TrialState s)
        {
            if(s.progress>=s.goal || TrialTime(s)==0 || GravshipInFlight)return;
            bool shipTrial=s.id!="eater";
            var ship=shipTrial ? Find.Maps.SelectMany(m=>m.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>())
                .FirstOrDefault(e=>e.thingIDNumber==s.trackedEngine) : null;
            if(shipTrial && ship==null){FinishTrial(s,false,"grav engine lost");return;}
            if(shipTrial && s.progress==3 && s.destinations.Count==3)
            {
                if(Now<s.holdSince)return;
                s.holdSince=Now+GenDate.TicksPerHour;
                var tiles=OrbitTargets(ship,1);
                if(tiles.Count==0)
                {
                    if(!s.milestones.Contains("range"))
                    {
                        s.milestones.Add("range");
                        Messages.Message("Refuel your gravship or move within reach of orbit to locate the final signal.",MessageTypeDefOf.CautionInput,false);
                    }
                    return;
                }
                var end=FleetLocation(s,tiles[0],3);
                if(end==null){FinishTrial(s,false,"signal lost");return;}
                Find.LetterStack.ReceiveLetter(end.LabelCap,s.id=="leviathan" ?
                    "The weapons network is down. Board the flagship and destroy its reactor." :
                    "The transmission is coming from a wreck in orbit. Board it to recover the recording.",LetterDefOf.ThreatBig,end);
            }
            foreach(int id in s.destinations.ToList())
            {
                if(s.bearers.Contains(id))continue;
                var site=Destination(id);
                if(site==null){FinishTrial(s,false,"an objective was lost");return;}
                var m=site.Map;
                // A regenerated map or a stray explosion can remove an unclaimed objective.
                if(m==null || (s.nodes.TryGetValue(id,out int nodeId) &&
                    m.listerThings.AllThings.OfType<FleetObjective>().Any(n=>n.thingIDNumber==nodeId)))continue;
                var visitor=m.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.Downed && !p.IsQuestLodger());
                if(visitor==null)continue;
                bool last=s.destinations.Count==4 && id==s.destinations[3];
                if(last && s.id=="blackbox")
                {
                    if(s.wave==0)
                    {
                        if(!DeployDuplicates(s,m,visitor))FinishTrial(s,false,"could not locate the crew");
                        return;
                    }
                    if(AttackersRemain(m,s))continue;
                }
                string kind=s.id switch {
                    "eater"=>"Controller", "blackbox"=>last ? "Recorder" : "Cipher", _=>last ? "Reactor" : "Battery"
                };
                if(!InstallNode(s,site,visitor,kind)){FinishTrial(s,false,"no accessible objective location");return;}
            }
            if(s.id=="eater")TickEater(s);
            else if(s.id=="leviathan" && Now>=s.nextWave)
            {
                float strength=s.raidPoints*(1f-.2f*s.progress);
                s.nextWave=Now+(LaunchHunters(s,ship.Map,strength) ? 4*Day : GenDate.TicksPerHour);
            }
        }

        private static string FleetDetail(TrialState s)=>s.id switch {
            "eater"=>s.infected.Count+" infested regions · "+s.progress+" / 3 controllers destroyed",
            "blackbox" when s.progress>=3=>s.wave==0 ? "Board the wreck in orbit" : "Defeat the echoes and recover the recording",
            "blackbox"=>s.progress+" / 3 fragments · "+(s.progress==0 ? "Find the marked archives" : Fault((int)s.progress)),
            _=>s.progress>=3 ? "Destroy the flagship reactor" : s.progress+" / 3 weapons platforms disabled"
        };

        private void EndFleet(TrialState s)
        {
            foreach(var m in Find.Maps)
                foreach(var node in m.listerThings.AllThings.OfType<FleetObjective>()
                    .Where(n=>s.nodes.ContainsValue(n.thingIDNumber) || n.thingIDNumber==s.recorderBox).ToList())
                    node.Destroy();
            s.nodes.Clear();
            EndExpedition(s);
        }
    }
}
