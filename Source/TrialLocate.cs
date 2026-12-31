using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        // Navigation only. No references to unloaded maps or targets survive a jump.
        internal int nextLocation;
    }

    public sealed partial class RogueRun
    {
        internal static List<GlobalTargetInfo> TrialLocations(TrialState s)
        {
            var targets=new List<GlobalTargetInfo>();
            var seen=new HashSet<GlobalTargetInfo>();
            void Add(GlobalTargetInfo target)
            {
                if(target.IsValid && seen.Add(target) && CameraJumper.CanJump(target)) targets.Add(target);
            }
            void Track(Thing thing)
            {
                if(thing==null || thing.Destroyed || thing is Pawn { Dead:true })return;
                // Follow a carried objective to its visible holder or player caravan.
                var visible=thing.SpawnedParentOrMe;
                if(visible==null)
                {
                    var pawn=thing as Pawn ?? (thing.ParentHolder as Pawn_InventoryTracker)?.pawn;
                    if(pawn?.GetCaravan() is Caravan caravan && caravan.IsPlayerControlled) Add(caravan);
                    return;
                }
                if(visible.Fogged() || visible is Pawn p && InvisibilityUtility.IsHiddenFromPlayer(p))return;
                Add(visible);
            }

            // Prefer the actual objective on a loaded map. Looking up an unvisited
            // site must never generate its map or advance a staged encounter.
            void SiteTarget(int id)
            {
                var site=Destination(id);
                if(site==null || !site.Spawned)return;
                int before=targets.Count;
                if(site.HasMap)
                {
                    var things=site.Map.listerThings;
                    if(s.nodes.TryGetValue(id,out int node))
                        Track(things.AllThings.FirstOrDefault(t=>t.thingIDNumber==node));
                    if(s.id=="harbor" && s.coreId>=0)
                        Track(things.ThingsOfDef(TrackerDef).FirstOrDefault(t=>t.thingIDNumber==s.coreId));
                    if(s.id=="gravrobber")
                        Track(things.ThingsOfDef(ThingDefOf.Gravcore).FirstOrDefault(t=>!s.recruits.Contains(t.thingIDNumber)));
                    if(site is WarCamp camp && camp.rival?.DeadOrDowned==false)Track(camp.rival);
                }
                if(targets.Count==before)Add(site);
            }
            foreach(int id in s.warSites)
                if(!s.rescued.Contains(id))SiteTarget(id);
            foreach(int id in s.destinations)
            {
                if(s.id=="gravrobber" && s.milestones.Contains(id.ToString()))continue;
                if(s.id=="exodus" && s.milestones.Contains("evacuated"))continue;
                if((s.id is "eater" or "leviathan" or "blackbox") && s.bearers.Contains(id))continue;
                SiteTarget(id);
            }
            if(s.id=="sleeper" && s.bearers.Count>0)
                foreach(var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
                    if(s.bearers.Contains(pawn.thingIDNumber))Track(pawn);
            if(s.id=="exile" && s.extractionTile>=0)Add(new GlobalTargetInfo(new PlanetTile(s.extractionTile)));
            if(s.rbShip>=0)Track(ExtractionShip(s)?.shipThing);
            if(s.rbTree>=0)Track(RoyalTree(s));
            if(s.worldTree>=0)Track(WorldTree(s));
            if(s.visitingAlpha!=0 || s.rbChampion>=0)
                Track(TrialMap(s)?.mapPawns.AllPawnsSpawned.FirstOrDefault(p=>
                    p.thingIDNumber==s.visitingAlpha || p.thingIDNumber==s.rbChampion));
            if(s.id=="eye" && TrialMap(s) is Map map && s.stormEye.InBounds(map))
                Add(new GlobalTargetInfo(s.stormEye,map));
            Track(s.zealot);
            Track(s.sacredObject);
            Track(s.curse);
            Track(s.courtMarker);
            Track(s.courtNoble);
            foreach(var item in s.evidence)Track(item);
            foreach(var factory in s.factories)Track(factory);
            foreach(var cargo in s.courtShipment)Track(cargo);
            foreach(var p in s.subjects)Track(p);
            foreach(var p in s.afflicted)Track(p);
            foreach(var p in s.bioGuests)Track(p);
            if(s.Guests is List<Pawn> guests)foreach(var p in guests)Track(p);
            foreach(var p in s.raiders.Concat(s.rebels))
                if(p?.Spawned==true && !p.DeadOrDowned && (p.HostileTo(Faction.OfPlayer) || p.InAggroMentalState))
                    Track(p);
            return targets;
        }
    }

    public sealed partial class RogueTab
    {
        private readonly Dictionary<Trial,int> locationCounts=new Dictionary<Trial,int>();

        private void LocateTrial(TrialState state)
        {
            if(owner.Running(state.id)!=state)return;
            var locations=RogueRun.TrialLocations(state);
            if(locations.Count==0)
            {
                locationCounts.Clear();
                Messages.Message("This trial has no visible target right now.",MessageTypeDefOf.RejectInput,false);
                return;
            }
            int index=state.nextLocation%locations.Count;
            state.nextLocation=(index+1)%locations.Count;
            Find.MainTabsRoot.EscapeCurrentTab(false);
            CameraJumper.TryJumpAndSelect(locations[index]);
        }
    }
}
