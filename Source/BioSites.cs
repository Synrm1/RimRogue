using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static readonly string[] GenesisSamples={"Robust","MoveSpeed_Quick"};
        // A player can meet the complexity requirement with the two archives alone.
        // Keep the supporting genes separate so players can substitute their own packs.
        private static List<GeneDef> GenesisMaterial(int complexity)
        {
            var genes=new List<GeneDef>();
            foreach(var key in GenesisSamples.Concat(new[]{"FireWeakness","RobustDigestion","UVSensitivity_Mild","Pain_Reduced"}))
            {
                var g=DefDatabase<GeneDef>.GetNamedSilentFail(key);
                if(g==null || g.biostatArc>0 || g.prerequisite!=null || genes.Any(other=>other.ConflictsWith(g)))return null;
                genes.Add(g);
                if(genes.Count>=2 && genes.Sum(x=>x.biostatCpx)>=complexity && genes.Sum(x=>x.biostatMet)>=-5)return genes;
            }
            return null;
        }
        private static string BioNode(string id)=>id switch {
            "bt76"=>"BioStation","bt77" or "bt85"=>"BioLab","bt82"=>"BioReplica","bt84"=>"BioIndustry",_=>null
        };
        private static int BioSites(int n,int goal)=>n switch {45 or 82 or 86=>1,85=>2,_=>goal};
        private static string BioSiteRequirement(Trial t,Map map,int goal)
        {
            if(map.Tile.Layer!=Find.WorldGrid.Surface || WarCampDef==null || !WarForces(map).Any(WarCampFaction))
                return "Requires a surface base and hostile site defenders";
            if(BioNode(t.id) is string key && FleetDef(key)==null)return "Missing Biotech site objective";
            if(t.id=="bt84" && AssaultType(69)==null)return "Requires Waster defenders";
            var tiles=new List<PlanetTile>();
            for(int i=0;i<BioSites(BioNumber(t.id),goal);i++)
            {
                if(!FindWarTile(map,tiles,out var tile))return "No reachable tiles for the trial sites";
                tiles.Add(tile);
            }
            return null;
        }

        private bool OpenBioSites(TrialState s,Map map,int n)
        {
            if(n is 80 or 82 or 86 && s.wave==0)return true;
            var tiles=new List<PlanetTile>();
            var faction=WarForces(map).FirstOrDefault(WarCampFaction);
            if(faction==null)return false;
            int count=n==80 ? 1 : BioSites(n,s.goal);
            var sites=new List<WarCamp>();
            for(int i=0;i<count;i++)
            {
                if(!FindWarTile(map,tiles,out var tile))return false;
                tiles.Add(tile);
                var camp=SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tile,faction,true,Math.Max(250,s.raidPoints*.65f),WarCampDef) as WarCamp;
                if(camp==null)return false;
                camp.customLabel=n switch {
                    45=>"Vampire stronghold",76=>"Transmission station "+(i+1),77=>"Quarantine laboratory "+(i+1),
                    80=>s.warSites.Count+1==s.goal ? "The ancient progenitor" : "Blood stronghold "+(s.warSites.Count+1),
                    82=>"Replication laboratory",84=>"Polluting factory "+(i+1),85=>"Genesis archive "+(i+1),_=>"Fortress of the mechanical god"
                };
                sites.Add(camp);
            }
            foreach(var camp in sites){s.warSites.Add(camp.ID);Find.WorldObjects.Add(camp);}
            string instruction=BioNode(s.id)!=null ? "Destroy or deconstruct the marked terminals while a colonist is present. " :
                "Kill the marked leader and defeat the defenders. Downed sanguophages can regenerate. ";
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,instruction+string.Join(", ",sites.Select(c=>c.LabelCap)),
                LetterDefOf.ThreatBig,new LookTargets(sites.Cast<WorldObject>()));
            return true;
        }

        private static void PrepareBioSite(TrialState s,WarCamp site)
        {
            var map=site.Map;
            if(BioNode(s.id) is string key)EnsureSiteNode(s,site,key);
            if(s.milestones.Contains("deployed/"+site.ID))return;
            int n=BioNumber(s.id);
            if(n is not (45 or 80 or 84 or 86))return;
            bool mech=n==86;
            var faction=mech ? FinderMechFaction() : site.Faction;
            var squad=new List<Pawn>();
            int count=mech ? 1 : 1+TrialWealth.Round(2+4*s.scale);
            for(int i=0;i<count;i++)
            {
                Pawn guard;
                if(mech)
                {
                    var kind=BioBosses().OrderByDescending(k=>k.combatPower).First();
                    guard=PawnGenerator.GeneratePawn(kind,faction);
                    guard.health.AddHediff(DefDatabase<HediffDef>.GetNamed("RimRogue_MachineGod"));
                }
                else guard=BioSoldier(map,faction,n==84 ? 69 : i==0 ? 74 : 0,i);
                if(i==0 && n!=84)
                {
                    site.rival=guard;
                    if(!mech)
                    {
                        bool ancient=n==80 && s.warSites.IndexOf(site.ID)==s.goal-1;
                        SetSiteTitle(guard,ancient ? "Ancient Progenitor" : "Blood Lord");
                        if(ancient)EnhanceBio(guard,4);
                    }
                }
                GenSpawn.Spawn(guard,CellFinder.RandomSpawnCellForPawnNear(map.Center,map,12),map);
                squad.Add(guard);
            }
            LordMaker.MakeNewLord(faction,new LordJob_DefendBase(faction,squad[0].Position,0),map,squad);
            if(site.rival!=null)ObjectiveLetter(site.rival,site.LabelCap,"Kill this target and defeat its guards.");
            s.milestones.Add("deployed/"+site.ID);
            site.defended=true;
        }

        private bool ClaimBioNode(WarCamp site,int thing)
        {
            var s=board.active.FirstOrDefault(a=>BioSiteTrial(a.id) && a.warSites.Contains(site.ID));
            if(s==null || !s.nodes.TryGetValue(site.ID,out int id) || id!=thing || s.rescued.Contains(site.ID))return false;
            if(!site.Map.mapPawns.FreeColonistsSpawned.Any() || TrialTime(s)<=0)return true;
            if(s.id=="bt85")
            {
                var def=DefDatabase<GeneDef>.GetNamed(GenesisSamples[s.warSites.IndexOf(site.ID)]);
                var home=TrialMap(s);
                Genepack Sample(List<GeneDef> genes)
                {
                    var item=(Genepack)ThingMaker.MakeThing(ThingDefOf.Genepack);
                    item.Initialize(genes);
                    return item;
                }
                var samples=new List<Thing>{Sample(new List<GeneDef>{def})};
                if(s.rescued.Count==1 && GenesisMaterial(2+TrialWealth.Round(s.scale*4)) is List<GeneDef> material && material.Count>2)
                    samples.Add(Sample(material.Skip(2).ToList()));
                bool sentHome=home!=null && TrialSupplies.Deliver(home,home.mapPawns.FreeColonistsSpawned.FirstOrDefault()?.Position ?? home.Center,samples);
                if(!sentHome && !TrialSupplies.Deliver(site.Map,site.Map.mapPawns.FreeColonistsSpawned[0].Position,samples))
                {
                    foreach(var sample in samples)sample.Destroy();
                    Messages.Message("Clear space for the gene samples and try again.",MessageTypeDefOf.RejectInput,false);
                    return true;
                }
                s.milestones.Add("sample/"+def.defName);
                Find.LetterStack.ReceiveLetter("Genesis sample recovered",def.LabelCap+(sentHome ? " sent to the colony." : " delivered to the expedition.")+
                    " Store it in a connected bank and use it to assemble your xenogerms.",LetterDefOf.PositiveEvent,samples[0]);
            }
            CompleteBioSite(s,site);
            return true;
        }

        private void CompleteBioSite(TrialState s,WarCamp site)
        {
            if(s.rescued.Contains(site.ID))return;
            s.rescued.Add(site.ID);
            site.forceRemoveWorldObjectWhenMapRemoved=true;
            if(s.id!="bt85")s.progress=s.id is "bt82" or "bt86" ? s.goal : s.rescued.Count;
            Messages.Message(site.LabelCap+" neutralized.",site,MessageTypeDefOf.PositiveEvent,false);
        }

        private void CheckBioBoss(TrialState s,WarCamp camp)
        {
            if(camp.rival?.Dead==true && !s.milestones.Contains("defeated/"+camp.ID))s.milestones.Add("defeated/"+camp.ID);
            if(camp.HasMap && camp.defended && s.milestones.Contains("defeated/"+camp.ID) &&
                !GenHostility.AnyHostileActiveThreatToPlayer(camp.Map,true,true))CompleteBioSite(s,camp);
        }

        internal void BioSiteExit(WarCamp site)
        {
            foreach(var s in board.active.Where(a=>BioSiteTrial(a.id) && a.warSites.Contains(site.ID) && !a.rescued.Contains(site.ID)))
            {
                CheckBioBoss(s,site);
                s.milestones.Remove("deployed/"+site.ID);
            }
        }

        private void TrackBioSites(TrialState s)
        {
            foreach(int id in s.warSites)
            {
                if(s.rescued.Contains(id))continue;
                var site=WarSite(id);
                if(site==null){FinishTrial(s,false,"a target was lost");return;}
                if(!site.HasMap)continue;
                if(BioNode(s.id) is string key && (!s.nodes.TryGetValue(id,out var node) ||
                    !site.Map.listerThings.ThingsOfDef(FleetDef(key)).Any(t=>t.thingIDNumber==node)))PrepareBioSite(s,site);
                if(!s.milestones.Contains("deployed/"+id) && s.id is "bt45" or "bt80" or "bt84" or "bt86")PrepareBioSite(s,site);
                if(s.id is "bt45" or "bt80" or "bt86")CheckBioBoss(s,site);
            }
        }
    }
}
