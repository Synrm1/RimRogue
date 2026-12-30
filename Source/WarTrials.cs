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
        private static WorldObjectDef WarCampDef=>DefDatabase<WorldObjectDef>.GetNamedSilentFail("RimRogue_WarCamp");
        private static bool WarHostile(Faction faction)=>faction!=null && !faction.defeated &&
            !faction.temporary && faction.HostileTo(Faction.OfPlayer);
        private static IEnumerable<Faction> WarForces(Map map)
        {
            if(!(IncidentDefOf.RaidEnemy.Worker is IncidentWorker_PawnsArrive worker))yield break;
            var parms=new IncidentParms{target=map,forced=true,points=1000,
                raidStrategy=RaidStrategyDefOf.ImmediateAttack,raidArrivalMode=PawnsArrivalModeDefOf.EdgeWalkIn};
            foreach(var faction in Find.FactionManager.AllFactionsListForReading)
                if(WarHostile(faction) && faction.def.pawnGroupMakers?.Any(g=>g.kindDef==PawnGroupKindDefOf.Combat)==true &&
                    worker.FactionCanBeGroupSource(faction,parms,false))yield return faction;
        }
        private static bool WarCampFaction(Faction f)=>f.def.humanlikeFaction && !f.Hidden;
        private static bool FindWarTile(Map map,List<PlanetTile> taken,out PlanetTile tile) =>
            TileFinder.TryFindNewSiteTile(out tile,map.Tile,4,18,layer:map.Tile.Layer,
                validator:c=>!taken.Contains(c) && Find.WorldReachability.CanReach(map.Tile,c));

        private string WarRequirement(Trial t,Map map)
        {
            if(!RaidsEnabled)return "Requires hostile threats";
            if(t.id!="usurper" && !CanRaid(map))return "A raid cannot start here right now";
            if(!WarForces(map).Any(WarCampFaction))return "Requires a hostile faction with humanlike fighters";
            if(t.id=="undying")return HasEffect("RimRogue_Juggernaut") ? null : "Missing combat enhancement";
            if(t.id=="usurper" && !hero.RaceProps.Humanlike)return "Requires a humanlike protagonist";
            if(t.id=="totalwar" && WarForces(map).Count()<2)return "Requires at least two hostile armies";
            if(map.Tile.Layer!=Find.WorldGrid.Surface)return "Requires a surface settlement";
            if(SitePartDefOf.BanditCamp==null || WarCampDef==null)return "Missing forward base";
            Rand.PushState();
            try
            {
                var chosen=new List<PlanetTile>();
                for(int i=0;i<t.target;i++)
                {
                    if(!FindWarTile(map,chosen,out var tile))return "No reachable location for enemy bases";
                    chosen.Add(tile);
                }
                return null;
            }
            finally {Rand.PopState();}
        }

        private bool StartWar(TrialState s,Map map)
        {
            var forces=WarForces(map).ToList();
            var armies=forces.Where(WarCampFaction).ToList();
            if(armies.Count==0)return false;
            if(s.id=="undying")
            {
                s.warFactions.Add(armies.RandomElement());
                return UndyingWave(s,map);
            }
            var chosen=new List<PlanetTile>();
            var camps=new List<WarCamp>();
            bool rival=s.id=="usurper";
            for(int i=0;i<s.goal;i++)
            {
                if(!FindWarTile(map,chosen,out PlanetTile tile))return false;
                chosen.Add(tile);
                Faction owner=armies[i%armies.Count];
                float points=Math.Max(400,s.raidPoints)*(rival ? 1f : .75f);
                if(!(SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tile,owner,true,points,WarCampDef) is WarCamp camp))
                    return false;
                camp.customLabel=rival ? "The Usurper’s stronghold" : "Forward base "+(i+1)+" · "+owner.Name;
                if(rival)camp.duplicate=new WarEcho(hero,true);
                camps.Add(camp);
            }
            foreach(var camp in camps)
            {
                s.warSites.Add(camp.ID);
                Find.WorldObjects.Add(camp);
            }
            if(!rival)
            {
                s.warFactions=forces;
                s.nextWave=Now+Day;
            }
            string notice=rival
                ? "A copy of "+hero.LabelShort+" has occupied a stronghold and taken half your daily RP recovery. Defeat the copy and its defenders within 45 days."
                : "Three forward bases have appeared near your settlement. "+forces.Count+" hostile armies will begin attacking tomorrow. Eliminate all defenders at each marked base to stop reinforcements.";
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,notice,LetterDefOf.ThreatBig,new LookTargets(camps.Cast<WorldObject>()));
            return true;
        }

        private static WarCamp WarSite(int id)=>Find.WorldObjects.Sites.FirstOrDefault(w=>w.ID==id) as WarCamp;

        internal void CheckWarExit(WarCamp camp)
        {
            var s=Running("usurper") ?? Running("totalwar");
            if(s!=null && s.warSites.Contains(camp.ID))CheckCamp(s,camp);
        }

        private void CheckCamp(TrialState s,WarCamp camp)
        {
            if(!camp.HasMap || !camp.defended || camp.duplicate!=null || !WarHostile(camp.Faction))return;
            if(s.id=="usurper")
            {
                var rival=camp.rival;
                if(rival!=null && !rival.Dead && !rival.Downed && !rival.IsPrisonerOfColony &&
                    rival.HostileTo(Faction.OfPlayer))return;
            }
            if(GenHostility.AnyHostileActiveThreatToPlayer(camp.Map,true,true))return;
            if(!s.warSites.Remove(camp.ID))return;
            s.progress++;
            camp.forceRemoveWorldObjectWhenMapRemoved=true;
            Messages.Message(camp.LabelCap+" cleared.",camp,MessageTypeDefOf.PositiveEvent,false);
        }

        private void TickWar(TrialState s,Map map)
        {
            if(!RaidsEnabled){FinishTrial(s,false,"raids disabled");return;}
            if(s.id=="undying"){TickUndying(s,map);return;}
            foreach(int id in s.warSites.ToArray())
            {
                var camp=WarSite(id);
                if(camp==null || !WarHostile(camp.Faction))
                { FinishTrial(s,false,"enemy base lost before its defenders were defeated");return; }
                if(!camp.HasMap)continue;
                if(camp.duplicate!=null || !camp.defended)
                { FinishTrial(s,false,"the enemy could not deploy");return; }
                CheckCamp(s,camp);
            }
            if(s.id!="totalwar" || s.warSites.Count==0 || Now<s.nextWave || TrialTime(s)==0)return;
            s.warFactions.RemoveAll(f=>!WarHostile(f));
            if(s.warFactions.Count==0){FinishTrial(s,false,"enemy coalition disbanded");return;}
            // Cycle through the coalition. Every destroyed outpost delays the
            // next reinforcement cycle and cuts the strength of later assaults.
            var faction=s.warFactions[s.wave%s.warFactions.Count];
            float points=Math.Max(300,s.raidPoints)*(.4f+.15f*s.warSites.Count);
            if(LaunchWarRaid(s,map,faction,points,false))
            {
                s.wave++;
                s.nextWave=Now+Math.Min((6-s.warSites.Count)*Day,Math.Max(Day/4,20*Day/s.warFactions.Count));
            }
            else
            {
                // Allow another army to approach if this faction can't raid the map.
                s.wave++;
                s.nextWave=Now+GenDate.TicksPerHour;
            }
        }

        private static string WarDetail(TrialState s)
        {
            if(s.id=="undying")return "Wave "+s.wave+" / 6  ·  "+s.echoes.Count(e=>e.fallen)+" fallen will return";
            if(s.warSites.Count==0)return "All forward bases cleared";
            string tiles=string.Join(", ",s.warSites.Select(id=>WarSite(id)?.Tile.tileId.ToString() ?? "?"));
            return s.id=="usurper" ? "Stronghold tile "+tiles+"  ·  Half daily RP recovery" : "Forward bases  ·  Tiles "+tiles;
        }

        private void EndWar(TrialState s)
        {
            foreach(int id in s.warSites)
            {
                var camp=WarSite(id);
                if(camp==null)continue;
                // Never unload a battlefield occupied by the player's expedition.
                if(camp.HasMap)camp.forceRemoveWorldObjectWhenMapRemoved=true;
                else camp.Destroy();
            }
            s.warSites.Clear();
        }

        private bool LaunchWarRaid(TrialState s,Map map,Faction faction,float points,bool tracked)
        {
            var def=IncidentDefOf.RaidEnemy;
            var parms=StorytellerUtility.DefaultParmsNow(def.category,map);
            parms.forced=true;
            parms.faction=faction;
            parms.points=points;
            parms.raidStrategy=RaidStrategyDefOf.ImmediateAttack;
            parms.raidArrivalMode=PawnsArrivalModeDefOf.EdgeWalkIn;
            var prior=spawningTrialRaid;
            spawningTrialRaid=tracked ? s : null;
            try {return def.Worker.TryExecute(parms);}
            finally {spawningTrialRaid=prior;}
        }

        private bool UndyingWave(TrialState s,Map map)
        {
            var faction=s.warFactions.FirstOrDefault();
            var fallen=s.echoes.Where(e=>e.fallen).ToList();
            s.raiders.Clear();
            float points=WavePoints(Math.Max(250,s.raidPoints),s.wave);
            // A faction can become friendly or reject this raid budget between waves.
            // Retry only if the incident produced no attackers.
            var hosts=WarForces(map).Where(WarCampFaction).OrderByDescending(f=>f==faction).ToList();
            foreach(var host in hosts)
            {
                LaunchWarRaid(s,map,host,points,true);
                if(s.raiders.Count==0)continue;
                faction=host;
                s.warFactions.Clear();
                s.warFactions.Add(host);
                break;
            }
            if(s.raiders.Count==0)return false;
            if(fallen.Count>0)
            {
                var returned=new List<Pawn>();
                var center=s.raiders.FirstOrDefault(p=>p?.Spawned==true)?.Position ?? IntVec3.Invalid;
                if(!center.IsValid && !RCellFinder.TryFindRandomPawnEntryCell(out center,map,0))return false;
                foreach(var echo in fallen)
                {
                    Pawn p=echo.Create(map,faction,false);
                    TrialArrivals.Spawn(p,CellFinder.RandomClosewalkCellNear(center,map,10),map,skip:true);
                    returned.Add(p);
                }
                LordMaker.MakeNewLord(faction,new LordJob_AssaultColony(faction),map,returned);
                s.raiders.AddRange(returned);
                RecordRaiders(returned);
                Messages.Message(returned.Count+" fallen attackers have returned stronger.",returned[0],MessageTypeDefOf.ThreatBig,false);
            }
            s.echoes=s.raiders.Where(p=>p!=null).Select(p=>new WarEcho(p,false)).ToList();
            s.wave++;
            s.nextWave=Now+5*Day;
            return true;
        }

        // Record a death before the corpse can be incinerated or the map saved.
        // Ordinary raids at the besieged home also feed the next wave.
        internal void UndyingCasualty(Pawn pawn,bool prisonerOrColonist)
        {
            var s=Running("undying");
            if(s==null || s.wave>=6 || pawn==null)return;
            var profile=s.echoes.FirstOrDefault(e=>e.pawnId==pawn.thingIDNumber);
            if(prisonerOrColonist || pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony || pawn.Faction==Faction.OfPlayer)
            {
                if(profile!=null)s.echoes.Remove(profile);
                return;
            }
            if(profile!=null){profile.fallen=true;return;}
            if(pawn.Corpse?.MapHeld?.uniqueID!=s.mapId || pawn.Faction?.HostileTo(Faction.OfPlayer)!=true ||
                pawn.kindDef==null)return;
            try { s.echoes.Add(new WarEcho(pawn,false,true){fallen=true}); }
            catch(Exception e){ Log.Warning("[Rim Rogue] Could not record a returning enemy. "+e.Message); }
        }

        private void TickUndying(TrialState s,Map map)
        {
            // Remember the dead while the wave is clearing and during its
            // aftermath, even if a corpse is destroyed before reinforcements arrive.
            var current=new Dictionary<int,Pawn>();
            foreach(var raider in s.raiders)
                if(raider!=null)current[raider.thingIDNumber]=raider;
            foreach(var echo in s.echoes)
                if(current.TryGetValue(echo.pawnId,out Pawn p))
                    echo.fallen=p.Dead && !p.IsPrisonerOfColony && !p.IsSlaveOfColony && p.Faction!=Faction.OfPlayer;
            if(AttackersRemain(map,s))return;
            s.progress=s.wave;
            if(s.wave>=6 || Now<s.nextWave || TrialTime(s)==0)return;
            if(!UndyingWave(s,map))s.nextWave=Now+GenDate.TicksPerHour;
        }
    }
}
