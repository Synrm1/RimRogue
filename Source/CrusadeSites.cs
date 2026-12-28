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
    public sealed class SacredRelic : ThingWithComps
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn pawn)
        {
            foreach(var option in base.GetFloatMenuOptions(pawn))yield return option;
            if(RogueRun.Live?.Running("ic59")?.sacredObject==this ||
                !pawn.IsFreeColonist || pawn.inventory==null || !Spawned ||
                !pawn.CanReserveAndReach(this,PathEndMode.ClosestTouch,Danger.Deadly))yield break;
            yield return new FloatMenuOption("Carry sacred relic",()=>{
                if(!Spawned || pawn.Map!=Map)return;
                var job=JobMaker.MakeJob(JobDefOf.TakeInventory,this);
                job.count=1;
                pawn.jobs.TryTakeOrderedJob(job);
            });
        }
    }

    public sealed partial class RogueRun
    {
        private static WarCamp AncientReliquary(PlanetTile tile,float points,double scale)
        {
            int size=25+2*TrialWealth.Round(10*scale*scale);
            var layout=LayoutDefOf.AncientComplex_Loot.Worker.GenerateStructureSketch(
                new StructureGenParams{size=new IntVec2(size,size)});
            var part=new SitePartParams{threatPoints=points,ancientLayoutStructureSketch=layout,
                ancientComplexRewardMaker=ThingSetMakerDefOf.MapGen_AncientComplexRoomLoot_Better};
            return SiteMaker.MakeSite(new[]{new SitePartDefWithParams(SitePartDefOf.AncientComplex,part)},
                tile,Faction.OfAncients,true,WarCampDef) as WarCamp;
        }

        private static bool OpenHolySites(TrialState s,Map map)
        {
            int count=s.id=="ic57" ? 1 : 3;
            var tiles=RecoveryTiles(map,count);
            if(tiles.Count!=count)return false;
            Faction enemy=null;
            if(s.id!="ic57" && !WarForces(map).Where(WarCampFaction).TryRandomElement(out enemy))return false;
            var destinations=new List<WorldObject>();
            for(int i=0;i<count;i++)
            {
                var camp=s.id=="ic57" ? AncientReliquary(tiles[i],s.raidPoints*.65f,s.scale) :
                    SiteMaker.MakeSite(SitePartDefOf.BanditCamp,tiles[i],enemy,true,
                        Math.Max(300,s.raidPoints*(s.id=="ic68"?.5f:.7f+.15f*i)),WarCampDef) as WarCamp;
                if(camp==null)return false;
                camp.customLabel=s.id switch {
                    "ic57"=>"Ancient reliquary",
                    "ic68"=>"Occupied pilgrimage site "+(i+1),
                    _=>i==2 ? "Citadel of the high priest" : "Zealot stronghold "+(i+1)
                };
                s.warSites.Add(camp.ID);
                Find.WorldObjects.Add(camp);
                destinations.Add(camp);
            }
            string notice=s.id switch {
                "ic57"=>"The relic lies inside a defended ancient complex. Select a colonist and right-click the relic to carry it, or collect it when forming a caravan. Return it to a player home for safekeeping.",
                "ic68"=>"Drive the occupiers from each sacred site and protect the relic from hunters. Each vigil requires three uninterrupted days with the relic and an able colonist present.",
                _=>"Clear every marked stronghold. The high priest guards the citadel. Defeat the priest and all active defenders."
            };
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,notice,LetterDefOf.NeutralEvent,new LookTargets(destinations));
            return true;
        }

        private static bool DeployHolyGuard(TrialState s,WarCamp site,bool priest)
        {
            var map=site.Map;
            // GenStep_AncientComplex can release the sketch when it finishes generating the map.
            var center=map.Center;
            if(s.id=="ic57")
                center=site.GetComponent<FormCaravanComp>()?.foggedRoomsCheckRect?.CenterCell ??
                    site.parts[0].parms.ancientLayoutStructureSketch?.center ??
                    map.listerThings.ThingsOfDef(ThingDefOf.AncientHermeticCrate).FirstOrDefault()?.Position ?? map.Center;
            if(!center.InBounds(map) || center==default)center=map.Center;
            var cells=GenRadial.RadialCellsAround(center,40f,true).Where(c=>NodeCell(c,map) &&
                !c.GetTerrain(map).IsSubstructure && map.terrainGrid.FoundationAt(c)?.IsSubstructure!=true);
            // The relic belongs inside a room even if its door is sealed.
            var position=s.id=="ic57" ? cells.FirstOrDefault(c=>c.Roofed(map)) : default;
            if(position==default)position=cells.FirstOrDefault(c=>map.reachability.CanReachMapEdge(c,TraverseParms.For(TraverseMode.PassDoors)));
            if(position==default)return false;
            var faction=s.id=="ic57" ? Faction.OfAncientsHostile : site.Faction;
            int count=priest ? 1 : Math.Max(2,TrialWealth.Round(s.raidPoints/280));
            var guards=new List<Pawn>();
            for(int i=0;i<count;i++)
            {
                var kind=SpecialistKind("shieldwall");
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,faction,tile:map.Tile,
                    forceGenerateNewPawn:true,canGeneratePawnRelations:false,mustBeCapableOfViolence:true));
                GenSpawn.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(position,map,5),map);
                if(priest)
                {
                    p.Name=new NameSingle("High Priest");
                    if(DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_PowerArmor")!=null)Gear(p,"Apparel_PowerArmor");
                    Train(p,SkillDefOf.Melee,14+TrialWealth.Round(6*s.scale));
                    site.rival=p;
                    s.fought=true;
                    Find.LetterStack.ReceiveLetter("The high priest","The leader of the zealots guards the citadel.",
                        LetterDefOf.ThreatBig,p);
                }
                guards.Add(p);
            }
            LordMaker.MakeNewLord(faction,new LordJob_DefendBase(faction,position,0),map,guards);
            site.defended=true;
            if(s.id=="ic57")
            {
                s.sacredObject=GenSpawn.Spawn(HolyObject(s.id),position,map);
                s.fought=true;
                Find.LetterStack.ReceiveLetter("Sacred relic located","The ancient guard has awakened. Take the relic home.",
                    LetterDefOf.ThreatBig,s.sacredObject);
            }
            return true;
        }

        internal void CheckCrusadeExit(WarCamp camp)
        {
            if(Running("ic62") is TrialState s && s.warSites.Contains(camp.ID) && !s.rescued.Contains(camp.ID))
                CheckStronghold(s,camp);
        }

        private void CheckStronghold(TrialState s,WarCamp camp)
        {
            if(!camp.HasMap || !camp.defended || !WarHostile(camp.Faction))return;
            if(camp.ID==s.warSites[2] && (!s.fought || camp.rival is Pawn p && !p.DeadOrDowned &&
                !p.IsPrisonerOfColony && p.HostileTo(Faction.OfPlayer)))return;
            if(!GenHostility.AnyHostileActiveThreatToPlayer(camp.Map,true,true))CompleteSite(s,camp);
        }

        private void VisitHolySites(TrialState s)
        {
            var relic=s.sacredObject;
            if(s.id=="ic68" || s.id=="ic57" && s.fought)
            {
                if(relic==null || relic.Destroyed){FinishTrial(s,false,"sacred relic lost");return;}
                if(s.id=="ic57")
                {
                    if(relic.MapHeld?.IsPlayerHome==true && !s.warSites.Contains(relic.MapHeld.Parent.ID))s.progress=1;
                    return;
                }
                if(s.rescued.Count==3)
                {
                    var home=relic.MapHeld;
                    if(home!=null && home.Tile.Layer==Find.WorldGrid.Surface && home.Tile.tileId==s.origin &&
                        home.mapPawns.FreeColonistsSpawned.Any(p=>!p.IsQuestLodger()))s.progress=s.goal;
                    // A gravship can leave an abandoned settlement that blocks landing. A caravan
                    // can still return the tablet to its original tile without founding a new base.
                    if(relic.ParentHolder is Pawn_InventoryTracker bag && bag.pawn.GetCaravan() is Caravan c &&
                        c.IsPlayerControlled && c.Tile.Layer==Find.WorldGrid.Surface && c.Tile.tileId==s.origin)
                        s.progress=s.goal;
                    return;
                }
                if(relic.MapHeld?.Parent?.ID!=s.linkBaseline)s.holdSince=-1;
            }
            foreach(int id in s.warSites)
            {
                if(s.rescued.Contains(id))continue;
                var site=WarSite(id);
                if(site==null || s.id!="ic57" && !WarHostile(site.Faction))
                {FinishTrial(s,false,"a required holy site was lost");return;}
                if(!site.HasMap)continue;
                var map=site.Map;
                if(!map.mapPawns.FreeColonistsSpawned.Any(p=>!p.DeadOrDowned && !p.IsQuestLodger()))
                {
                    if(s.linkBaseline==id)s.holdSince=-1;
                    continue;
                }
                if(s.id=="ic57"){DeployHolyGuard(s,site,false);return;}
                if(s.id=="ic62" && id==s.warSites[2] && !s.fought)
                {
                    if(!DeployHolyGuard(s,site,true))continue;
                }
                else if(!site.defended && !DeployHolyGuard(s,site,false))continue;
                if(s.id=="ic62")CheckStronghold(s,site);
                else if(relic.MapHeld==map)TickVigil(s,site);
            }
        }

        private void TickVigil(TrialState s,WarCamp site)
        {
            var map=site.Map;
            if(s.holdSince<0 || s.linkBaseline!=site.ID)
            {
                s.holdSince=Now;
                s.linkBaseline=site.ID;
                s.nextWave=Now+Day;
                Messages.Message("Three-day vigil started.",site,MessageTypeDefOf.NeutralEvent,false);
            }
            if(!s.recruits.Contains(site.ID) && Now>=s.nextWave && TrialTime(s)>0)
            {
                s.nextWave=Now+GenDate.TicksPerHour;
                if(RoyalAttack(s,map,SpecialistKind("industrial"),s.raidPoints*(.65f+.25f*s.rescued.Count),
                    "Hunters have tracked the relic to this site.",2))s.recruits.Add(site.ID);
            }
            if(Now-s.holdSince<3*Day || !s.recruits.Contains(site.ID) || AttackersRemain(map,s) ||
                GenHostility.AnyHostileActiveThreatToPlayer(map,true,true))return;
            CompleteSite(s,site);
            s.holdSince=-1;
            if(s.rescued.Count==3)Find.LetterStack.ReceiveLetter("The final vigil","Return the relic to your original home on tile "+
                s.origin+".",LetterDefOf.NeutralEvent,s.sacredObject);
        }

        private string PilgrimageDetail(TrialState s)
        {
            if(s.rescued.Count==3)return "Return to tile "+s.origin+" with the relic (caravans count)";
            if(s.holdSince>=0)return Now-s.holdSince>=3*Day ? "Defeat all remaining enemies" :
                "Vigil  ·  "+TrialClock(s.holdSince+3*Day-Now)+" left";
            return "Bring the relic to tile "+string.Join(" / ",s.warSites.Where(id=>!s.rescued.Contains(id))
                .Select(id=>WarSite(id)?.Tile.tileId.ToString()??"?"));
        }
    }
}
