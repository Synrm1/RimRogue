using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private bool BeginOdyssey(Trial t,TrialState s,Map map)
        {
            try
            {
                bool started=t.id=="gravrobber" ? StartGravcores(s,map) :
                    t.Voyage ? StartTravelTrial(s,map) : StartResourceTrial(s,map);
                if(started)return true;
            }
            catch(Exception e){Log.Error("[Rim Rogue] Could not start "+t.id+" "+e);}
            EndOdyssey(t,s);
            Messages.Message("The trial could not start. Your offers are unchanged.",MessageTypeDefOf.RejectInput,false);
            return false;
        }

        private void EndOdyssey(Trial t,TrialState s)
        {
            if(t.id=="gravrobber")EndExpedition(s);
            else if(t.Voyage)EndTravelTrial(s);
            else EndResourceTrial(s);
        }

        // These sites are owned by the trial. Never delete an existing quest's sites.
        private static List<PlanetTile> RecoveryTiles(Map map,int count)
        {
            var sites=new List<PlanetTile>();
            while(sites.Count<count && FindWarTile(map,sites,out var tile))sites.Add(tile);
            return sites;
        }

        private string GravcoreRequirement(Trial t,Map map)
        {
            if(!Tech("BasicGravtech"))return "Requires basic gravtech";
            if(map.Tile.Layer!=Find.WorldGrid.Surface || SitePartDefOf.AbandonedSettlement==null ||
               ThingDefOf.Gravcore==null)return "Requires surface ruins";
            if(!map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)))
                return "Requires an able expedition member";
            Rand.PushState();
            try
            {
                int count=TrialTarget(t);
                return RecoveryTiles(map,count).Count<count ? "Not enough reachable ruins" : null;
            }
            finally { Rand.PopState(); }
        }

        private bool StartGravcores(TrialState s,Map map)
        {
            var tiles=RecoveryTiles(map,s.goal);
            if(tiles.Count<s.goal)return false;
            var targets=new List<WorldObject>();
            foreach(var tile in tiles)
            {
                var site=SiteMaker.MakeSite(SitePartDefOf.AbandonedSettlement,tile,Faction.OfAncients,true,s.raidPoints);
                if(site==null)return false;
                site.customLabel="Gravcore ruins "+(targets.Count+1);
                s.destinations.Add(site.ID);
                Find.WorldObjects.Add(site);
                targets.Add(site);
            }
            foreach(var world in Find.Maps)
                foreach(var core in world.listerThings.ThingsOfDef(ThingDefOf.Gravcore))
                    if(world.Parent is not Site || world.IsPlayerHome)s.recruits.Add(core.thingIDNumber);
            foreach(var p in People)
                foreach(var core in p.inventory.innerContainer.Where(x=>x.def==ThingDefOf.Gravcore))
                    s.recruits.Add(core.thingIDNumber);
            Find.LetterStack.ReceiveLetter("Gravcore signatures","Send any colonist to pick up gravcores from the marked ruins or other exploration sites. Existing cargo and purchased cores do not count.",
                LetterDefOf.NeutralEvent,new LookTargets(targets));
            return true;
        }

        internal void RecoveredCore(Thing item,ThingOwner holder)
        {
            if(Running("gravrobber") is not TrialState s || TrialTime(s)==0 || s.recruits.Contains(item.thingIDNumber))return;
            Pawn p=holder.Owner switch {Pawn_CarryTracker c=>c.pawn,Pawn_InventoryTracker i=>i.pawn,_=>null};
            if(p?.IsFreeColonist!=true || !p.Spawned)return;
            s.recruits.Add(item.thingIDNumber);
            if(p.Map.Parent is Site site && !s.milestones.Contains(site.ID.ToString()))
            {
                s.milestones.Add(site.ID.ToString());
                s.progress++;
            }
        }

        private void TickGravcores(TrialState s)
        {
            if(s.progress>=s.goal)return;
            foreach(int id in s.destinations)
            {
                if(s.milestones.Contains(id.ToString()))continue;
                var site=Destination(id);
                if(site==null){FinishTrial(s,false,"a marked gravcore was left behind");return;}
                if(site.HasMap)EnsureGravcore(s,site);
            }
        }
    }
}
