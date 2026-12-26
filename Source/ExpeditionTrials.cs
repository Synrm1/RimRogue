using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        internal List<int> destinations=new List<int>();
        // Each seal is bound to the companion who recovered it until they return home.
        internal List<int> bearers=new List<int>();
        internal int coreId=-1, trackedEngine=-1;
        internal void ExposeExpedition()
        {
            Scribe_Collections.Look(ref destinations,"expeditionSites",LookMode.Value);
            Scribe_Collections.Look(ref bearers,"artifactBearers",LookMode.Value);
            Scribe_Values.Look(ref coreId,"trackingCore",-1);
            Scribe_Values.Look(ref trackedEngine,"trackedEngine",-1);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                destinations??=new List<int>();
                bearers??=new List<int>();
            }
        }
    }

    public sealed class HunterCore : Building
    {
        public override void Destroy(DestroyMode mode=DestroyMode.Vanish)
        {
            var s=RogueRun.Live?.Running("harbor");
            if(s!=null && Spawned && s.coreId==thingIDNumber && s.mapId==Map.uniqueID &&
                (mode==DestroyMode.KillFinalize || mode==DestroyMode.Deconstruct))s.progress=4;
            base.Destroy(mode);
        }
    }

    public sealed partial class RogueRun
    {
        private static HediffDef Dreaming => DefDatabase<HediffDef>.GetNamedSilentFail("RimRogue_Dreaming");
        private static ThingDef TrackerDef => DefDatabase<ThingDef>.GetNamedSilentFail("RimRogue_TrackingCore");
        private static WorldObjectDef FlagshipDef => DefDatabase<WorldObjectDef>.GetNamedSilentFail("SpaceSite");
        private static Site Destination(int id) => Find.WorldObjects.Sites.FirstOrDefault(x=>x.ID==id);
        private static Building_GravEngine TrialShip(Map m) => m.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>()
            .FirstOrDefault(e=>e.MissingComponents.Count==0 && e.MaxLaunchDistance>0 && e.MaxFuel>0);
        private string ExpeditionRequirement(Trial t,Map map)
        {
            if(map.Tile.Layer!=Find.WorldGrid.Surface)return "Requires a surface home";
            if(!WarForces(map).Any(WarCampFaction))return "No hostile camp faction";
            if(t.id=="sleeper")
            {
                if(Dreaming==null || hero.Downed || hero.health.hediffSet.HasHediff(Dreaming))return "Requires a conscious protagonist";
                if(map.mapPawns.FreeColonistsSpawned.Count(p=>p!=hero && !p.Downed && !p.IsQuestLodger())<2)
                    return "Requires two able companions here";
                if(!CanRaid(map))return "A raid cannot start here right now";
            }
            else if(!ModsConfig.OdysseyActive || Find.WorldGrid.Orbit==null || Faction.OfMechanoids==null ||
                SitePartDefOf.OrbitalMechanoidPlatform==null || FlagshipDef==null || TrackerDef==null)
                return "Requires Odyssey and an orbital layer";
            else if(TrialShip(map)==null)return "Requires a gravship with launch facilities and fuel storage";
            Rand.PushState();
            try
            {
                var sites=new List<PlanetTile>();
                for(int i=0;i<t.target-1;i++)
                {
                    if(!FindWarTile(map,sites,out var tile))return "No reachable sites nearby";
                    sites.Add(tile);
                }
            }
            finally{Rand.PopState();}
            return null;
        }

        private bool StartExpedition(TrialState s,Map map)
        {
            bool ship=s.id=="harbor";
            var locations=new List<PlanetTile>();
            var camps=new List<Site>();
            var factions=WarForces(map).Where(WarCampFaction).ToList();
            if(factions.Count==0)return false;
            for(int i=0;i<s.goal-1;i++)
            {
                if(!FindWarTile(map,locations,out var tile))return false;
                locations.Add(tile);
                var site=SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tile,factions.RandomElement(),true,s.raidPoints*.75f);
                if(site==null || (ship && !site.GravShipCanLandOn))return false;
                site.customLabel=ship ? "Hunter relay "+(i+1) : (i==0 ? "Sun artifact" : "Moon artifact")+" · guarded camp";
                camps.Add(site);
            }
            foreach(var site in camps)
            {
                s.destinations.Add(site.ID);
                Find.WorldObjects.Add(site);
            }
            if(ship)
            {
                s.trackedEngine=TrialShip(map).thingIDNumber;
                s.nextWave=Now+5*Day;
            }
            else
            {
                hero.health.AddHediff(Dreaming);
                if(!hero.health.hediffSet.HasHediff(Dreaming) || !hero.Downed)return false;
            }
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,ship ?
                "Land your gravship at each marked relay and defeat its defenders. The recovered navigation fragments will reveal the flagship. The hunters catch up after five days on any map." :
                "The protagonist is unconscious. Send companions to the two marked camps and defeat the defenders. Each artifact binds to a surviving companion. Bring both bearers home and repel the final attack.",
                LetterDefOf.ThreatBig,new LookTargets(camps.Cast<WorldObject>()));
            return true;
        }

        private void TickExpedition(TrialState s,Map home)
        {
            if(s.id=="harbor")
            {
                TickPursuit(s,home);
                return;
            }
            if(hero.MapHeld!=home || !hero.health.hediffSet.HasHediff(Dreaming) || !hero.Downed)
            { FinishTrial(s,false,"the sleeper was moved or awakened");return; }
            foreach(int id in s.destinations.ToList())
            {
                var camp=Destination(id);
                if(camp==null){FinishTrial(s,false,"an artifact camp was lost");return;}
                if(!camp.HasMap || GenHostility.AnyHostileActiveThreatToPlayer(camp.Map,true,true))continue;
                var bearer=camp.Map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>p!=hero && !p.Downed && !p.IsQuestLodger());
                if(bearer==null)continue;
                s.bearers.Add(bearer.thingIDNumber);
                s.destinations.Remove(id);
                camp.forceRemoveWorldObjectWhenMapRemoved=true;
                Find.LetterStack.ReceiveLetter("Artifact recovered",bearer.LabelShort+" bears the "+camp.Label+". Bring them back to the sleeping protagonist.",LetterDefOf.PositiveEvent,bearer);
            }
            foreach(int id in s.bearers.ToList())
            {
                var bearer=People.FirstOrDefault(p=>p.thingIDNumber==id);
                if(bearer==null){FinishTrial(s,false,"an artifact bearer was lost");return;}
                if(bearer.MapHeld!=home)continue;
                s.bearers.Remove(id);
                s.progress++;
            }
            if(s.progress<2)return;
            if(s.wave==0)
            {
                if(Now<s.nextWave)return;
                if(LaunchTrialRaid(home,s))
                    Messages.Message("The artifacts are reunited. Defend the sleeper!",hero,MessageTypeDefOf.ThreatBig,false);
                else s.nextWave=Now+GenDate.TicksPerHour;
            }
            else if(!AttackersRemain(home,s))s.progress=3;
        }

        private void HunterLanding(TrialState s,Map destination)
        {
            if(!destination.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>().Any(e=>e.thingIDNumber==s.trackedEngine))return;
            if(destination.uniqueID!=s.mapId)
            {
                s.mapId=destination.uniqueID;
                s.nextWave=Now+5*Day;
                s.raiders.Clear();
            }
        }

        private bool RevealFlagship(TrialState s,Map map)
        {
            var layer=Find.WorldGrid.Orbit;
            if(layer==null)return false;
            var center=layer.GetClosestTile(map.Tile);
            if(!center.Valid)return false;
            var tiles=new List<PlanetTile>();
            layer.GetTileNeighbors(center,tiles);
            tiles.Add(center);
            var tile=tiles.FirstOrDefault(c=>c.Valid && !Find.WorldObjects.ObjectsAt(c).Any());
            if(!tile.Valid || tile.Layer!=layer || Find.WorldObjects.ObjectsAt(tile).Any())return false;
            var site=SiteMaker.MakeSite(SitePartDefOf.OrbitalMechanoidPlatform,tile,Faction.OfMechanoids,true,s.raidPoints,FlagshipDef);
            if(site==null)return false;
            site.customLabel="Hunter flagship";
            s.destinations.Add(site.ID);
            Find.WorldObjects.Add(site);
            Find.LetterStack.ReceiveLetter("Hunter flagship located","The fragments point to an orbital mechanoid platform. Land there and destroy the tracking core. Bring vacuum protection and fuel for your return.",LetterDefOf.ThreatBig,site);
            return true;
        }

        private bool InstallCore(TrialState s,Map map)
        {
            var cells=map.AllCells.Where(c=>c.GetTerrain(map).defName=="MechanoidPlatform" &&
                c.Standable(map) && c.GetEdifice(map)==null && !c.Roofed(map)).ToList();
            if(cells.Count==0)cells=map.AllCells.Where(c=>c.GetTerrain(map).defName=="MechanoidPlatform" &&
                c.Standable(map) && c.GetEdifice(map)==null).ToList();
            if(cells.Count==0)return false;
            var target=cells.OrderBy(c=>c.DistanceToSquared(map.Center)).First();
            var core=GenSpawn.Spawn(TrackerDef,target,map);
            s.coreId=core.thingIDNumber;
            Find.LetterStack.ReceiveLetter("Tracking core exposed","Destroy this antenna to stop the hunters.",LetterDefOf.ThreatBig,core);
            return true;
        }

        private void TickPursuit(TrialState s,Map map)
        {
            if(s.progress>=4)return;
            if(!map.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>().Any(e=>e.thingIDNumber==s.trackedEngine))
            { FinishTrial(s,false,"tracked grav engine lost");return; }
            foreach(int id in s.destinations.ToList())
            {
                var site=Destination(id);
                if(site==null){FinishTrial(s,false,"a marked destination was lost");return;}
                if(site.Map!=map || !map.mapPawns.FreeColonistsSpawned.Any())continue;
                if(s.progress>=3)
                {
                    if(s.coreId<0 && !InstallCore(s,map)){FinishTrial(s,false,"no location for the core");return;}
                    break;
                }
                if(GenHostility.AnyHostileActiveThreatToPlayer(map,true,true))continue;
                s.destinations.Remove(id);
                s.progress++;
                site.forceRemoveWorldObjectWhenMapRemoved=true;
                Messages.Message("Navigation fragment recovered  ·  "+s.progress+" / 3",MessageTypeDefOf.PositiveEvent,false);
                if(s.progress==3 && !RevealFlagship(s,map)){FinishTrial(s,false,"could not locate flagship");return;}
            }
            if(Now<s.nextWave || TrialTime(s)==0)return;
            s.raiders.RemoveAll(p=>p==null || !p.Spawned || p.Dead);
            if(HunterAttack(s,map))s.nextWave=Now+2*Day;
            else s.nextWave=Now+GenDate.TicksPerHour;
        }

        private static bool HunterAttack(TrialState s,Map map)
        {
            if(Faction.OfMechanoids==null)return false;
            var cells=map.AllCells.Where(c=>c.Standable(map) && !c.Fogged(map) &&
                !c.Roofed(map) && c.GetEdifice(map)==null && !c.GetTerrain(map).IsWater).ToList();
            if(cells.Count==0)return false;
            var center=map.mapPawns.FreeColonistsSpawned.FirstOrDefault()?.Position ?? map.Center;
            var edge=cells.OrderByDescending(c=>c.DistanceToSquared(center))
                .FirstOrDefault(c=>map.reachability.CanReach(c,center,Verse.AI.PathEndMode.Touch,
                    TraverseParms.For(TraverseMode.PassDoors)));
            if(edge==default)return false;
            var hunters=new List<Pawn>();
            var kind=PawnKindDefOf.Mech_Scyther;
            int count=Math.Max(1,TrialWealth.Round(s.raidPoints/Math.Max(1,kind.combatPower)));
            foreach(var cell in cells.OrderBy(c=>c.DistanceToSquared(edge))
                .Where(c=>map.reachability.CanReach(c,center,Verse.AI.PathEndMode.Touch,TraverseParms.For(TraverseMode.PassDoors))).Take(count))
            {
                var p=PawnGenerator.GeneratePawn(kind,Faction.OfMechanoids);
                GenSpawn.Spawn(p,cell,map);
                hunters.Add(p);
            }
            Verse.AI.Group.LordMaker.MakeNewLord(Faction.OfMechanoids,new LordJob_AssaultColony(Faction.OfMechanoids),map,hunters);
            s.raiders.AddRange(hunters);
            Messages.Message("The hunter fleet has caught up. Another attack follows in two days.",hunters[0],MessageTypeDefOf.ThreatBig,false);
            return true;
        }

        private static string ExpeditionDetail(TrialState s)
        {
            if(s.id=="harbor")
                return (s.progress<3 ? (int)s.progress+" / 3 relays" : "Destroy the flagship core")+"  ·  Hunters in "+TrialClock(s.nextWave-Find.TickManager.TicksGame);
            if(s.progress>=2)return "Defend the awakening";
            if(s.bearers.Count>0)return "Bring home "+string.Join(", ",s.bearers.Select(id=>People.FirstOrDefault(p=>p.thingIDNumber==id)?.LabelShort));
            return "Clear the marked camps and bring both artifacts home";
        }

        private void EndExpedition(TrialState s)
        {
            if(s.id=="sleeper" && hero?.health?.hediffSet?.GetFirstHediffOfDef(Dreaming) is Hediff h)
                hero.health.RemoveHediff(h);
            if(s.id=="harbor" && s.coreId>=0)
                TrialMap(s)?.listerThings.ThingsOfDef(TrackerDef).FirstOrDefault(c=>c.thingIDNumber==s.coreId)?.Destroy();
            foreach(int id in s.destinations)
            {
                var site=Destination(id);
                if(site==null)continue;
                if(site.HasMap)site.forceRemoveWorldObjectWhenMapRemoved=true;
                else site.Destroy();
            }
            s.destinations.Clear();
        }
    }
}
