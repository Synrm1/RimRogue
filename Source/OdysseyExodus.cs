using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        internal static void InstallExodus(Harmony h)
        {
            try
            {
                h.Patch(AccessTools.Method(typeof(TileTemperaturesComp),"GetOutdoorTemp"),
                    postfix:new HarmonyMethod(typeof(Hooks),nameof(ExodusTemperature)));
                ExodusClimateAvailable=true;
            }
            catch(Exception e) { Log.Warning("[Rim Rogue] The Exodus is unavailable. "+e); }
        }

        internal static bool ExodusClimateAvailable { get; private set; }

        // Apply the offset once to both caravans and loaded surface maps, after
        // the game reads its cache. Ending the encounter restores normal weather.
        private static void ExodusTemperature(PlanetTile __0,ref float __result)
        {
            if(Current.ProgramState==ProgramState.Playing && __0.Valid && __0.Layer==Find.WorldGrid.Surface &&
                RogueRun.Live?.Running("exodus") is TrialState s)
                __result=Math.Max(-273.15f,__result-RogueRun.ExodusCold(s));
        }
    }

    public sealed partial class RogueRun
    {
        private const int EvacuationTime=7*Day;

        // Use Odyssey's own threshold so genes, modded suits and non-breathing
        // colonists count just as they do for the normal vacuum warnings.
        private static bool VacuumReady(Pawn p) => p!=null && !p.DeadOrDowned && !p.ConcernedByVacuum;

        private static bool OrbitalCrewReady(Map map,Building_GravEngine engine)
        {
            if(map==null || engine==null || engine.Map!=map)return false;
            if(map.mapPawns.FreeColonistsSpawned.Any(p=>!p.IsQuestLodger() && VacuumReady(p)))return true;
            foreach(var b in map.listerBuildings.allBuildingsColonist)
            {
                var outlet=b.Position;
                if(b.TryGetComp<CompOxygenPusher>() is CompOxygenPusher pump)
                {
                    if(pump.PowerTrader?.PowerOn==false)continue;
                }
                else if(!ExpandedGravships.OxygenOutlet(b,out outlet))continue;
                if(!engine.OnValidSubstructure(b))continue;
                var room=outlet.GetRoom(map);
                if(room!=null && !room.UsesOutdoorTemperature && VacuumUtility.IsRoomAirtight(room))return true;
            }
            return false;
        }

        private static bool CanReachOrbit(Building_GravEngine engine,PlanetTile tile)
        {
            if(engine?.Map==null || !tile.Valid || !tile.LayerDef.isSpace || tile==engine.Map.Tile ||
                engine.MissingComponents.Count>0 || engine.MaxLaunchDistance<=0)return false;
            var parent=Find.WorldObjects.MapParentAt(tile);
            if(parent?.RequiresSignalJammerToReach==true && !engine.HasSignalJammer)return false;
            return CanFlyTo(engine,tile,false);
        }

        private static bool TryExodusTile(Building_GravEngine engine,out PlanetTile tile)
        {
            tile=PlanetTile.Invalid;
            var layer=Find.WorldGrid.Orbit;
            if(layer==null || engine?.Map==null)return false;
            var closest=layer.GetClosestTile(engine.Map.Tile);
            if(!closest.Valid)return false;
            var nearby=new List<PlanetTile>();
            layer.GetTileNeighbors(closest,nearby);
            nearby.Insert(0,closest);
            foreach(var candidate in nearby)
            {
                if(!candidate.Valid || Find.WorldObjects.ObjectsAt(candidate).Any() || !CanReachOrbit(engine,candidate))continue;
                tile=candidate;
                return true;
            }
            return false;
        }

        private static SitePartDef ExodusPlatform => DefDatabase<SitePartDef>.GetNamedSilentFail("Opportunity_AbandonedPlatform");
        private static WorldObjectDef ExodusSite => DefDatabase<WorldObjectDef>.GetNamedSilentFail("ClaimableSpaceSite") ?? FlagshipDef;

        private bool ExodusRoute(Map map,out MapParent refuge,out PlanetTile newSite)
        {
            refuge=null;
            newSite=PlanetTile.Invalid;
            foreach(var ship in ReadyVoyageShips(map))
            {
                if(!OrbitalCrewReady(map,ship))continue;
                refuge=Find.WorldObjects.MapParents.FirstOrDefault(p=>
                    p.Tile.Valid && p.Tile.LayerDef.isSpace && p.GravShipCanLandOn &&
                    (p is not Site site || (!site.preventGravshipLanding &&
                        (!site.HasWorldObjectTimeout || site.WorldObjectTimeoutTicksLeft>=EvacuationTime))) &&
                    CanReachOrbit(ship,p.Tile));
                if(refuge!=null)return true;
                if(ExodusPlatform?.gravShipsCanLandOn==true && ExodusSite!=null && TryExodusTile(ship,out newSite))
                    return true;
            }
            return false;
        }

        private string ExodusRequirement(Map map)
        {
            if(!Hooks.ExodusClimateAvailable || map==null || map.Tile.Layer!=Find.WorldGrid.Surface)
                return "Requires a surface settlement";
            if(!Tech("BasicGravtech") || !Tech("OrbitalTech"))return "Requires basic gravtech and orbital tech";
            if(map.gameConditionManager.ConditionIsActive(MiracleDefs.RimRogue_Paradise))return "Wait for Paradise to end";
            return ExodusRoute(map,out _,out _) ? null : "Requires vacuum protection and a fueled gravship able to reach orbit";
        }

        private bool StartExodus(TrialState s,Map map)
        {
            if(!ExodusRoute(map,out var refuge,out var tile))return false;
            if(refuge==null)
            {
                var site=SiteMaker.MakeSite(ExodusPlatform,tile,Faction.OfAncientsHostile,true,s.raidPoints,ExodusSite);
                if(site==null || !site.GravShipCanLandOn)return false;
                site.customLabel="Exodus · derelict platform";
                s.destinations.Add(site.ID);
                Find.WorldObjects.Add(site);
                refuge=site;
            }
            s.recruits.AddRange(PawnsFinder.AllMaps_FreeColonists.Where(p=>p.MapHeld==map && !p.IsQuestLodger()).Select(p=>p.thingIDNumber));
            Find.LetterStack.ReceiveLetter("The Exodus",
                "The planet will freeze in seven days. Get the protagonist and every surviving colonist from this settlement into orbit together before then. "+
                "One reachable destination is marked. Any orbital landing counts. Expect possible hostiles and bring enough fuel, heat and oxygen for the crew.\n\n"+
                "After evacuation you can make surface expeditions. Temperatures will plummet across the planet. Survive until day "+s.duration+" of the trial.",
                LetterDefOf.ThreatBig,refuge);
            return true;
        }

        internal static float ExodusCold(TrialState s)
        {
            float days=(Find.TickManager.TicksGame-s.start-EvacuationTime)/(float)Day;
            return Math.Max(0f,Math.Min(1f,days/10f))*(150f+30f*(float)s.scale);
        }

        private void TickExodus(TrialState s,Map map)
        {
            if(!Hooks.ExodusClimateAvailable){FinishTrial(s,false,"planetary climate unavailable");return;}
            if(s.milestones.Contains("evacuated"))return;
            int left=s.start+EvacuationTime-Now;
            // The board polls every 250 ticks. Credit a landing on the last tick
            // even if the next poll happens just after the evacuation deadline.
            if(left>-250 && !GravshipInFlight && hero.MapHeld?.Tile.LayerDef.isSpace==true &&
                PawnsFinder.AllMapsWorldAndTemporary_Alive.All(p=>!s.recruits.Contains(p.thingIDNumber) || p.MapHeld?.Tile.LayerDef.isSpace==true))
            {
                s.milestones.Add("evacuated");
                Messages.Message("The Exodus · Evacuation complete. Surface expeditions are now permitted.",MessageTypeDefOf.PositiveEvent,false);
            }
            else if(left<=0)FinishTrial(s,false,"evacuation deadline missed");
            else if(left<=Day && !s.milestones.Contains("finalCall"))
            {
                s.milestones.Add("finalCall");
                Messages.Message("The Exodus · Less than a day remains to reach orbit.",MessageTypeDefOf.ThreatBig,false);
            }
        }

        private string ExodusDetail(TrialState s) =>
            !s.milestones.Contains("evacuated") ? "Evacuate the settlement to orbit in "+TrialClock(s.start+EvacuationTime-Now) :
            Now<s.start+EvacuationTime ? "Evacuated · Freeze begins in "+TrialClock(s.start+EvacuationTime-Now) :
            "Evacuated · Surface "+ExodusCold(s).ToString("0.#")+"°C below normal";

        private void EndExodus(TrialState s)
        {
            // Only remove sites created by this encounter. Never remove an occupied map.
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
