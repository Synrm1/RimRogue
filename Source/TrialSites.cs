using System;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // A generated map can be open before a caravan, pod or gravship has placed its crew.
        // Prepare only sites owned by this run. A visit must never grant progress by itself.
        internal void PrepareTrialSite(Site site)
        {
            if(board.active.Count==0 || !site.HasMap)return;
            // A missing or incompatible modded definition must not interrupt loading the map.
            try { PrepareSiteObjectives(site); }
            catch(Exception e)
            {
                Log.WarningOnce("[Rim Rogue] Could not prepare trial site "+site.ID+". "+e,0x53717000^site.ID);
            }
        }

        private void PrepareSiteObjectives(Site site)
        {
            foreach(var s in board.active)
            {
                if(TrialTime(s)<=0)continue;
                if(site is WarCamp camp)
                {
                    int index=s.warSites.IndexOf(site.ID);
                    if(index<0 || s.rescued.Contains(site.ID))continue;
                    if(Trial.Get(s.id)?.Dark==true){PrepareDarkSite(s,camp);return;}
                    if(BioSiteTrial(s.id)){PrepareBioSite(s,camp);return;}
                    switch(s.id)
                    {
                        case "rpStorm":case "rpCrown":case "rpLinked":case "rpPlague":case "rpSuppress" when index<machines.Length:
                            EnsureSiteNode(s,site,PsychicNode(s.id,index));break;
                        case "im66":case "im71":
                            EnsureSiteNode(s,site,DoctrineNode(s.id));break;
                        case "rpEmperor" when camp.rival==null:
                            DeployCommander(s,camp,index);break;
                        case "ic57" when !s.fought:
                            DeployHolyGuard(s,camp,false);break;
                        case "ic62" when index==2 && !s.fought:
                            DeployHolyGuard(s,camp,true);break;
                        case "rbRebellion" when !s.milestones.Contains(site.ID.ToString()):
                            ImperialGarrison(s,camp);break;
                    }
                    return;
                }
                if(!s.destinations.Contains(site.ID))continue;
                switch(s.id)
                {
                    case "eater":case "leviathan":case "blackbox":
                        if(!s.bearers.Contains(site.ID))PrepareFleetTarget(s,site);
                        break;
                    case "harbor" when s.progress==3:
                        EnsureTrackingCore(s,site.Map);break;
                    case "gravrobber":
                        EnsureGravcore(s,site);break;
                }
                return;
            }
        }

        private void RestoreTrialSites()
        {
            foreach(var map in Find.Maps)
                if(map.Parent is Site site)PrepareTrialSite(site);
        }

        private static void SetSiteTitle(Pawn pawn,string title)
        {
            // When another site generates a spouse, RimWorld reads the human's surname.
            pawn.Name=pawn.Name is NameTriple name
                ? new NameTriple(name.First,title,name.Last)
                : new NameSingle(title);
        }

        private static void PrepareFleetTarget(TrialState s,Site site)
        {
            bool last=s.destinations.Count==4 && site.ID==s.destinations[3];
            // The recorder is deliberately sealed until the boarding party beats its echoes.
            if(last && s.id=="blackbox" && (s.wave==0 || AttackersRemain(site.Map,s)))return;
            string key=s.id switch {
                "eater"=>"Controller", "blackbox"=>last ? "Recorder" : "Cipher", _=>last ? "Reactor" : "Battery"
            };
            EnsureSiteNode(s,site,key);
        }

        private static IntVec3 ObjectiveCell(Map map,ThingDef def)
        {
            bool compact=def.size.x==1 && def.size.z==1;
            bool orbit=map.Tile.LayerDef.isSpace;
            var bounds=new CellRect(2,2,map.Size.x-4,map.Size.z-4);
            bool Clear(IntVec3 cell)=>NodeCell(cell,map) && !cell.GetTerrain(map).IsSubstructure &&
                map.terrainGrid.FoundationAt(cell)?.IsSubstructure!=true && !cell.Fogged(map) &&
                (compact || !cell.Roofed(map)) && (!orbit || cell.GetTerrain(map).defName is not ("Space" or "EmptySpace"));
            var candidates=GenRadial.RadialCellsAround(map.Center,60f,true);
            if(compact)candidates=candidates.Concat(map.AllCells);
            foreach(var cell in candidates)
            {
                if(!Clear(cell))continue;
                var rect=GenAdj.OccupiedRect(cell,Rot4.North,def.size);
                if(!rect.FullyContainedWithin(bounds) || !rect.All(Clear))continue;
                // Orbital platforms have no path to the map edge. Keep objectives on the deck.
                if(rect.AdjacentCellsCardinal.Any(c=>c.Standable(map) && !c.Fogged(map) &&
                    (orbit || map.reachability.CanReachMapEdge(c,TraverseParms.For(TraverseMode.PassDoors)))))return cell;
            }
            return IntVec3.Invalid;
        }

        private static void ObjectiveLetter(Thing node,string title,string text)
        {
            LongEventHandler.ExecuteWhenFinished(()=>{
                if(node.Spawned)Find.LetterStack.ReceiveLetter(title,text,LetterDefOf.NeutralEvent,node);
            });
        }

        private static Thing EnsureSiteNode(TrialState s,Site site,string key)
        {
            var map=site.Map;
            var compact=FleetDef(key);
            if(compact==null)return null;
            var def=s.id=="rpSuppress" ? FleetDef(key+"Site") ?? compact : compact;
            var node=map.listerThings.ThingsOfDef(def).FirstOrDefault();
            if(node==null && def!=compact)node=map.listerThings.ThingsOfDef(compact).FirstOrDefault();
            if(node==null)
            {
                var cell=ObjectiveCell(map,def);
                if(!cell.IsValid && def!=compact)
                {
                    def=compact;
                    cell=ObjectiveCell(map,def);
                }
                if(!cell.IsValid)return null;
                node=GenSpawn.Spawn(def,cell,map);
                string instruction=key=="RoyalShrine" ?
                    "Bring the wearer of the crown of madness within five cells of the shrine." :
                    "Destroy or deconstruct the marked "+node.Label+" while your expedition is here"+
                    (s.id=="rpSuppress" ? " to end its effect at home." : ".");
                ObjectiveLetter(node,Trial.Get(s.id).title+" · "+node.LabelCap,instruction);
            }
            // Recover the link to an existing objective if the recorded ID was lost.
            s.nodes[site.ID]=node.thingIDNumber;
            return node;
        }

        private static void EnsureTrackingCore(TrialState s,Map map)
        {
            var core=map.listerThings.ThingsOfDef(TrackerDef).FirstOrDefault();
            if(core==null)
            {
                var cell=ObjectiveCell(map,TrackerDef);
                if(!cell.IsValid)return;
                core=GenSpawn.Spawn(TrackerDef,cell,map);
                ObjectiveLetter(core,"Tracking core exposed","Destroy this antenna to stop the hunters.");
            }
            s.coreId=core.thingIDNumber;
        }

        private static void EnsureGravcore(TrialState s,Site site)
        {
            // Vanilla abandoned settlements normally supply a core. Never replenish looted ruins.
            string mark="stocked/"+site.ID;
            if(s.milestones.Contains(mark) || s.milestones.Contains(site.ID.ToString()))return;
            var map=site.Map;
            var def=ThingDefOf.Gravcore;
            if(!map.listerThings.ThingsOfDef(def).Any(t=>!s.recruits.Contains(t.thingIDNumber)))
            {
                var cell=ObjectiveCell(map,def);
                if(!cell.IsValid)return;
                var core=GenSpawn.Spawn(def,cell,map);
                ObjectiveLetter(core,"Gravcore located","Have a colonist pick up the marked gravcore.");
            }
            s.milestones.Add(mark);
        }
    }
}
