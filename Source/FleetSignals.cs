using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        internal Dictionary<int,int> nodes=new Dictionary<int,int>();
        internal List<int> infected=new List<int>();
        internal int recorderBox=-1;
        internal void ExposeFleet()
        {
            Scribe_Collections.Look(ref nodes,"fleetObjectives",LookMode.Value,LookMode.Value);
            Scribe_Collections.Look(ref infected,"infestedRegions",LookMode.Value);
            Scribe_Values.Look(ref recorderBox,"flightBox",-1);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                nodes??=new Dictionary<int,int>();
                infected??=new List<int>();
            }
        }
    }

    public sealed class FleetObjective : Building
    {
        public override void Destroy(DestroyMode mode=DestroyMode.Vanish)
        {
            if(Spawned && Map.Parent is Site site && (mode==DestroyMode.KillFinalize || mode==DestroyMode.Deconstruct))
                RogueRun.Live?.BreakFleetNode(site,thingIDNumber);
            base.Destroy(mode);
        }
    }

    internal static partial class Hooks
    {
        internal static void InstallFleet(Harmony h)
        {
            void Post(Type type,string method,string after)
            {
                try { h.Patch(AccessTools.Method(type,method),postfix:new HarmonyMethod(typeof(Hooks),after)); }
                catch(Exception ex) { Log.Warning("[Rim Rogue] Cannot observe "+method+" "+ex); }
            }
            Post(typeof(ThingOwner),"NotifyAdded",nameof(CorePickedUp));
            Post(typeof(ThingOwner),"NotifyAddedAndMergedWith",nameof(CorePickedUp));
            Post(typeof(GravshipUtility),"LaunchCooldownFromQuality",nameof(BoxCooldown));
            Post(typeof(GravshipUtility),"NegativeLandingOutcomeFromQuality",nameof(BoxAccident));
            Post(typeof(Settlement),"get_CanTradeNow",nameof(InfestedTrade));
            Post(typeof(Settlement),"GetInspectString",nameof(InfestedInfo));
            Post(typeof(Site),"PostMapGenerate",nameof(GeneratedExpeditionSite));
        }
        private static void GeneratedExpeditionSite(Site __instance)
        {
            // WarCamp has its own post-generation work after calling the base implementation.
            if(__instance is not WarCamp)Current.Game?.GetComponent<RogueRun>()?.PrepareTrialSite(__instance);
        }
        private static void CorePickedUp(ThingOwner __instance,Thing __0)
        {
            if(__0?.def==ThingDefOf.Gravcore && Scribe.mode==LoadSaveMode.Inactive && Current.ProgramState==ProgramState.Playing)
                RogueRun.Live?.RecoveredCore(__0,__instance);
        }
        private static void BoxCooldown(ref float __result)
        {
            if(RogueRun.Live?.Running("blackbox")?.progress>=2)__result*=1.5f;
        }
        private static void BoxAccident(ref float __result)
        {
            if(RogueRun.Live?.Running("blackbox")?.progress>=3)__result=Math.Min(1f,__result+.15f);
        }
        private static void InfestedTrade(Settlement __instance,ref bool __result)
        {
            if(__result && RogueRun.Live?.Infested(__instance.Tile)==true)__result=false;
        }
        private static void InfestedInfo(Settlement __instance,ref string __result)
        {
            if(RogueRun.Live?.Infested(__instance.Tile)==true)__result+="\nThe World Eater · Infested region";
        }
    }

    public sealed partial class RogueRun
    {
        private static ThingDef FleetDef(string key)=>DefDatabase<ThingDef>.GetNamedSilentFail("RimRogue_"+key);
        private static PawnKindDef HunterDrone=>DefDatabase<PawnKindDef>.GetNamedSilentFail("Drone_Hunter");
        private static SitePartDef Derelict=>DefDatabase<SitePartDef>.GetNamedSilentFail("Opportunity_AbandonedPlatform");
        private static int InfestedRadius(TrialState s)=>12+TrialWealth.Round(13*s.scale);
        internal bool Infested(PlanetTile tile)=>tile.Valid && tile.Layer==Find.WorldGrid.Surface &&
            Running("eater") is TrialState s && s.infected.Any(i=>tile.Layer.ApproxDistanceInTiles(i,tile.tileId)<=InfestedRadius(s));

        private static List<PlanetTile> OrbitTargets(Building_GravEngine engine,int count)
        {
            var tiles=new List<PlanetTile>();
            var layer=Find.WorldGrid.Orbit;
            if(layer==null || engine?.Map==null)return tiles;
            var center=layer.GetClosestTile(engine.Map.Tile);
            if(!center.Valid)return tiles;
            var nearby=new List<PlanetTile>();
            layer.GetTileNeighbors(center,nearby);
            nearby.Insert(0,center);
            foreach(var t in nearby)
            {
                if(!Find.WorldObjects.ObjectsAt(t).Any() && CanReachOrbit(engine,t))tiles.Add(t);
                if(tiles.Count>=count)break;
            }
            return tiles;
        }

        private static bool NodeCell(IntVec3 c,Map m)=>c.InBounds(m) && c.Standable(m) &&
            c.GetEdifice(m)==null && !c.GetTerrain(m).IsWater &&
            !c.GetThingList(m).Any(t=>t is Building || t is Pawn || t.def.category==ThingCategory.Item);
        private static IntVec3 BoxCell(Building_GravEngine ship)=>ship.ValidSubstructure
            .Where(c=>NodeCell(c,ship.Map)).OrderBy(c=>c.DistanceToSquared(ship.Position)).DefaultIfEmpty(IntVec3.Invalid).First();

        private string FleetRequirement(Trial t,Map map)
        {
            if(!Tech("BasicGravtech") || map.Tile.Layer!=Find.WorldGrid.Surface)return "Requires a surface home and basic gravtech";
            if(!map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed && !p.IsQuestLodger()))return "Needs an expedition member";
            if(t.id!="blackbox" && FinderMechFaction()==null)return "Requires mechanoids";
            if(t.id=="eater" && (!CanRaid(map) || SitePartDefOf.MechanoidRelay==null))return "Mechanoid assaults unavailable";
            if(t.id!="eater")
            {
                if(!Tech("OrbitalTech") || FlagshipDef==null || Find.WorldGrid.Orbit==null ||
                   !map.mapPawns.FreeColonistsSpawned.Any(p=>!p.IsQuestLodger() && VacuumReady(p)))
                    return "Requires orbital tech and a vacuum-equipped crew member";
                if(t.id=="leviathan" && (HunterDrone==null || SitePartDefOf.OrbitalMechanoidPlatform==null))return "Missing orbital defenders";
                if(t.id=="blackbox" && (Derelict==null || Faction.OfAncientsHostile==null || SitePartDefOf.AbandonedSettlement==null))
                    return "Requires derelict sites";
                if(FleetShip(t.id,map)==null)return "No equipped gravship with reachable destinations";
            }
            if(t.id=="leviathan")return null;
            Rand.PushState();
            try{return RecoveryTiles(map,3).Count<3 ? "Not enough reachable targets" : null;}
            finally{Rand.PopState();}
        }

        private static Building_GravEngine FleetShip(string id,Map map)
        {
            int count=id=="leviathan" ? 4 : 1;
            return ReadyVoyageShips(map).FirstOrDefault(ship=>
                (id!="blackbox" || BoxCell(ship).IsValid) && OrbitTargets(ship,count).Count==count);
        }

        private static Site FleetLocation(TrialState s,PlanetTile tile,int index)
        {
            bool orbit=tile.LayerDef.isSpace;
            bool box=s.id=="blackbox";
            var part=orbit ? (box ? Derelict : SitePartDefOf.OrbitalMechanoidPlatform) :
                (box ? SitePartDefOf.AbandonedSettlement : SitePartDefOf.MechanoidRelay);
            var faction=box ? Faction.OfAncientsHostile : Faction.OfMechanoids;
            var site=SiteMaker.MakeSite(part,tile,faction,true,s.raidPoints*(.7f+.15f*index),orbit ? FlagshipDef : null);
            if(site==null || (orbit && !site.GravShipCanLandOn))return null;
            site.customLabel=s.id switch {
                "eater"=>"Infestation controller "+(index+1),
                "blackbox"=>orbit ? "Future wreckage" : "Encrypted ruins "+(index+1),
                _=>index==3 ? "The Leviathan" : "Weapons platform "+(index+1)
            };
            s.destinations.Add(site.ID);
            Find.WorldObjects.Add(site);
            return site;
        }

        private bool StartFleet(TrialState s,Map map)
        {
            bool leviathan=s.id=="leviathan";
            var ship=s.id=="eater" ? null : FleetShip(s.id,map);
            if(s.id!="eater" && ship==null)return false;
            if(ship!=null)s.trackedEngine=ship.thingIDNumber;
            var tiles=leviathan ? OrbitTargets(ship,4) : RecoveryTiles(map,3);
            if(tiles.Count<3)return false;
            var locations=new List<WorldObject>();
            for(int i=0;i<3;i++)
            {
                var site=FleetLocation(s,tiles[i],i);
                if(site==null)return false;
                locations.Add(site);
            }
            if(s.id=="blackbox")
            {
                var device=GenSpawn.Spawn(FleetDef("BlackBox"),BoxCell(ship),map);
                s.recorderBox=device.thingIDNumber;
            }
            s.nextWave=Now+(leviathan ? 3 : 2)*Day;
            if(s.id=="eater")SpreadInfestation(s,map);
            string orders=s.id switch {
                "eater"=>"Break the three marked controllers to stop the infestation. Every seven days another region falls. Infested settlements cannot trade and any colony in range faces escalating attacks.",
                "leviathan"=>"Hunter drones are coming. Destroy the control at each weapons platform to weaken their numbers. Board the exposed flagship and destroy its reactor. Keep the original grav engine intact.",
                _=>"An unidentified black box is broadcasting a message from the future aboard your ship. Break open the archives in the three marked ruins. Each fragment causes a new malfunction. Keep the original grav engine intact."
            };
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,orders,LetterDefOf.ThreatBig,new LookTargets(locations));
            return true;
        }
    }
}
