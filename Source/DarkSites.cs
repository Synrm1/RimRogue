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
        private static int DarkSiteCount(int n,int goal)=>n switch {
            14 or 78 or 114=>1,89=>goal,110 or 112 or 115=>3,_=>0
        };
        private static string DarkSiteCheck(int n,Map map,int goal)
        {
            if(WarCampDef==null || !WarForces(map).Any(WarCampFaction))return "Requires a hostile site faction";
            var tiles=new List<PlanetTile>();
            for(int i=0;i<DarkSiteCount(n,goal);i++)
            {
                if(!FindWarTile(map,tiles,out var tile))return "No reachable destination";
                tiles.Add(tile);
            }
            return null;
        }
        private static string DarkNode(int n,int i)=>n switch {
            14=>"ContainmentDock",78=>"Distress",89=>"ShardCache",110=>"Pulse",112=>i<2?"Outpost":"Nucleus",114=>"Memory",_=>"Signal"
        };
        private bool OpenDarkSites(int n,TrialState s,Map map,bool final=false)
        {
            if(!final && n is 114 or 115)return true;
            var tiles=new List<PlanetTile>();
            var faction=WarForces(map).FirstOrDefault(WarCampFaction);
            if(faction==null)return false;
            var sites=new List<WarCamp>();
            int count=n==112?(final?1:2):DarkSiteCount(n,s.goal);
            for(int i=0;i<count;i++)
            {
                if(!FindWarTile(map,tiles,out var tile))return false;
                tiles.Add(tile);
                var camp=SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tile,faction,true,s.raidPoints*(n==14?.45f:.62f),WarCampDef) as WarCamp;
                if(camp==null)return false;
                camp.customLabel=n switch {
                    14=>"Quarantine station",78=>"Distress beacon",89=>"Shard vault "+(i+1),110=>"Containment signal "+(i+1),
                    112=>final?"City of meat":"Research outpost "+(i+1),114=>"The remembering intelligence",_=>"Breach signal "+(i+1)
                };
                sites.Add(camp);
            }
            foreach(var camp in sites){s.warSites.Add(camp.ID);Find.WorldObjects.Add(camp);}
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,"Expedition targets · "+string.Join(", ",sites.Select(c=>c.LabelCap))+
                ". Break the marked structures while a colonist is present.",LetterDefOf.ThreatBig,new LookTargets(sites.Cast<WorldObject>()));
            return true;
        }
        private static void PrepareDarkSite(TrialState s,WarCamp site)
        {
            int n=Trial.Get(s.id).DarkNo,index=s.warSites.IndexOf(site.ID);
            var node=EnsureSiteNode(s,site,DarkNode(n,index));
            if(node==null || !DarkOnce(s,"deployed/"+site.Map.uniqueID))return;
            if(n==112 || n==114 || n==78 || n==89 || n==115)
            {
                string name=n switch {112=>"Fingerspike",114=>"Chimera",78=>"Gorehulk",_=>"Sightstealer"};
                var kind=DarkKind(name);
                int count=Math.Min(14,(int)(s.raidPoints*.35f/DarkCost(kind)));
                var guards=new List<Pawn>();
                for(int i=0;i<count;i++)guards.Add(DarkPawn(s,site.Map,kind,node.Position,false));
                if(count>0)LordMaker.MakeNewLord(Faction.OfEntities,new LordJob_DefendBase(Faction.OfEntities,node.Position,0),site.Map,guards);
                if(n==112 && index==2)
                {
                    foreach(var cell in GenRadial.RadialCellsAround(node.Position,8,true).Where(c=>c.InBounds(site.Map) && !c.Fogged(site.Map) &&
                        c.Standable(site.Map) && !c.GetThingList(site.Map).Any() && c.DistanceTo(node.Position)>2 && Rand.Chance(.32f)).ToList())
                        GenSpawn.Spawn(DarkDef("Fleshmass"),cell,site.Map);
                }
            }
            site.defended=true;
        }
        private bool TrackDarkSites(TrialState s)
        {
            foreach(int id in s.warSites)
            {
                if(s.rescued.Contains(id))continue;
                var site=WarSite(id);
                if(site==null){FinishTrial(s,false,"an expedition target was lost");return false;}
                if(!site.HasMap)continue;
                if(!s.nodes.TryGetValue(id,out int key) || !site.Map.listerThings.ThingsOfDef(FleetDef(DarkNode(Trial.Get(s.id).DarkNo,s.warSites.IndexOf(id)))).Any(x=>x.thingIDNumber==key))
                    PrepareDarkSite(s,site);
            }
            return true;
        }
        private bool ClaimDarkNode(WarCamp site,int thing)
        {
            var s=board.active.FirstOrDefault(a=>Trial.Get(a.id)?.Dark==true && a.warSites.Contains(site.ID));
            if(s==null || !s.nodes.TryGetValue(site.ID,out int key) || key!=thing || s.rescued.Contains(site.ID))return false;
            if(!site.Map.mapPawns.FreeColonistsSpawned.Any() || TrialTime(s)<=0)return true;
            int n=Trial.Get(s.id).DarkNo;
            if(n==14)
            {
                if(s.wave<2 || !Delivered(s,site.Map) || GenHostility.AnyHostileActiveThreatToPlayer(site.Map,true,true))
                {
                    Messages.Message("Bring all the cases and clear both ambushes before opening the dock.",MessageTypeDefOf.RejectInput,false);
                    return true;
                }
                foreach(var item in s.evidence.ToList())item.Destroy();
            }
            if(n==89)
            {
                var carrier=site.Map.mapPawns.FreeColonistsSpawned.Where(p=>!p.Downed && p.inventory!=null)
                    .OrderBy(p=>MassUtility.Capacity(p)-MassUtility.GearAndInventoryMass(p)).LastOrDefault();
                var shard=ThingMaker.MakeThing(DarkDef("Shard"));
                if(carrier==null || !carrier.inventory.innerContainer.TryAdd(shard))
                {
                    shard.Destroy();
                    Messages.Message("Bring an able colonist to carry the shard.",MessageTypeDefOf.RejectInput,false);
                    return true;
                }
                ObjectiveLetter(carrier,"Shard recovered",carrier.LabelShortCap+" is carrying the physical archotech shard.");
            }
            if(n==112 && s.rescued.Count<2)
            {
                var survivor=DarkGuest(s,site.Map,SkillDefOf.Intellectual);
                s.subjects.Add(survivor);
                DarkLetter(s,"The surviving researcher has handed over their records. Keep them alive until the nucleus is destroyed.",survivor);
            }
            s.rescued.Add(site.ID);
            site.forceRemoveWorldObjectWhenMapRemoved=true;
            if(n is 14 or 78 or 89)s.progress=s.rescued.Count;
            Messages.Message(site.LabelCap+" secured.",site,MessageTypeDefOf.PositiveEvent,false);
            return true;
        }
        private static bool Delivered(TrialState s,Map map)=>s.evidence.Count==s.goal && s.evidence.All(x=>x!=null && !x.Destroyed && x.MapHeld==map);
        private bool StartDelivery(TrialState s,Map map)
        {
            for(int i=0;i<s.goal;i++)
            {
                var item=ThingMaker.MakeThing(FleetDef("SpecimenCase"));
                if(!GenPlace.TryPlaceThing(item,DarkCenter(map),map,ThingPlaceMode.Near))return false;
                s.evidence.Add(item);
            }
            TrialArrivals.Land(s.evidence[0].Position,map);
            if(map.mapPawns.FreeColonistsSpawned.Count==1)DarkGuest(s,map,SkillDefOf.Shooting);
            DarkLetter(s,"Load every specimen case into the expedition. Expect two ambushes at the destination. Open the dock only after the area is secure.",s.evidence[0]);
            return true;
        }
        private void TickDelivery(TrialState s,Map home)
        {
            if(s.progress>=s.goal)return;
            if(s.evidence.Count<s.goal || s.evidence.Any(x=>x==null || x.Destroyed)){FinishTrial(s,false,"specimen cargo lost");return;}
            var map=WarSite(s.warSites[0])?.Map;
            if(map==null || !Delivered(s,map) || !map.mapPawns.FreeColonistsSpawned.Any() || s.wave==2 || AttackersRemain(map,s))return;
            if(s.wave==0 || Now>=s.stageDue)
            {
                DarkWave(s,map,14,s.raidPoints*.5f);
                s.stageDue=Now+GenDate.TicksPerHour;
            }
        }
    }
}
