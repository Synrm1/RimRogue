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
        private static IntVec3 BattleLanding(Map map)
        {
            return DropCellFinder.FindSafeLandingSpot(out var spot,Faction.OfPlayer,map,distToHostiles:12,
                size:new IntVec2(5,5)) ? spot : IntVec3.Invalid;
        }

        private static void BattleVisitors(TrialState s,Map map,IntVec3 point,int count,bool wounded,bool asylum=false)
        {
            var q=Quest.MakeRaw();
            q.name=Trial.Get(s.id).title;
            q.root=DefDatabase<QuestScriptDef>.GetNamed("RimRogue_TrialGuests");
            q.hidden=q.hiddenInUI=true;
            q.AddPart(new QuestPart_ExtraFaction {
                extraFaction=new ExtraFaction(Faction.OfAncients,ExtraFactionType.HomeFaction),
                affectedPawns=new List<Pawn>()
            });
            q.SetInitiallyAccepted();
            Find.QuestManager.Add(q);
            s.guestQuest=q;
            for(int i=0;i<count;i++)
            {
                var kind=asylum ? (i==0 ? PawnKindDefOf.Empire_Fighter_Trooper : PawnKindDefOf.SpaceRefugee) :
                    (i==0 ? PawnKindDefOf.Empire_Royal_NobleWimp : PawnKindDefOf.Empire_Common_Lodger);
                var guest=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,
                    kind==PawnKindDefOf.SpaceRefugee ? Faction.OfAncients : Faction.OfEmpire,
                    tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,forceAddFreeWarmLayerIfNeeded:true,
                    allowAddictions:false,developmentalStages:DevelopmentalStage.Adult,dontGiveWeapon:!asylum));
                s.Guests.Add(guest);
                guest.SetFaction(Faction.OfPlayer);
                var arrival=CellFinder.RandomSpawnCellForPawnNear(point,map,6);
                if(wounded)GenSpawn.Spawn(guest,arrival,map);
                else TrialArrivals.Spawn(guest,arrival,map);
                if(wounded)
                {
                    HealthUtility.TryAnesthetize(guest);
                    guest.health.AddHediff(HediffDefOf.BloodLoss).Severity=.36f;
                    guest.health.AddHediff(HediffDefOf.Cut,guest.RaceProps.body.corePart).Severity=4f+(float)s.scale*3;
                }
            }
            s.guestArrived=count;
        }

        private bool StartCrash(TrialState s,Map map)
        {
            var cell=BattleLanding(map);
            if(!cell.IsValid)return false;
            var wreck=GenSpawn.Spawn(ThingDefOf.ShuttleCrashed,cell,map);
            BattleVisitors(s,map,cell,3+TrialWealth.Round(3*s.scale),true);
            s.nextWave=Now+Day;
            Find.LetterStack.ReceiveLetter("The Broken Shuttle","An imperial shuttle has crashed. Rescue and stabilize all "+
                s.guestArrived+" wounded guests. Armed pursuers arrive tomorrow. An evacuation shuttle will land when the guests are mobile, bleeding is under control and the area is secure.",
                LetterDefOf.ThreatSmall,wreck);
            return true;
        }

        private static bool StableGuest(Pawn p)=>p.Spawned && !p.Downed && !p.InMentalState &&
            (p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss)?.Severity ?? 0f)<.2f &&
            p.health.hediffSet.BleedRateTotal<=0f;

        private static TransportShip ExtractionShip(TrialState s)=>s.rbShip<0 ? null :
            Find.TransportShipManager.AllTransportShips.FirstOrDefault(x=>x.loadID==s.rbShip && !x.Disposed);

        private static void RecallExtraction(TrialState s)
        {
            var ship=ExtractionShip(s);
            if(ship==null)return;
            // A rescue can be abandoned during the landing animation. Queue departure
            // without interrupting an incoming skyfaller or touching another shuttle.
            ship.ForceJob(ShipJobDefOf.FlyAway);
        }

        private void TickExtraction(TrialState s,Map map)
        {
            var guests=s.Guests;
            if(map==null || guests==null || guests.Count!=s.guestArrived ||
                guests.Any(p=>p==null || p.Destroyed || p.Dead || p.MapHeld!=map || p.Faction!=Faction.OfPlayer || p.IsSlave || p.IsPrisoner))
            {FinishTrial(s,false,"an evacuee was lost or left the rescue area");return;}
            if(s.wave==0)
            {
                if(Now<s.nextWave || TrialTime(s)==0)return;
                s.nextWave=Now+GenDate.TicksPerHour;
                bool ransom=s.id=="rbRansom";
                if(RoyalAttack(s,map,SpecialistKind("industrial"),s.raidPoints*(ransom ? 1.2f : .85f),
                    ransom ? "The captors are mounting a counterattack!" : "The delegation's pursuers have arrived!",2))
                    s.wave=1;
                return;
            }
            if(AttackersRemain(map,s))return;
            if(s.rbShip>=0)
            {
                var ship=ExtractionShip(s);
                if(ship==null || ship.shipThing.Destroyed){FinishTrial(s,false,"rescue shuttle lost");return;}
                if(!ship.ShipExistsAndIsSpawned)return;
                if(guests.All(p=>StableGuest(p) && p.Position.InHorDistOf(ship.shipThing.Position,6)))
                {
                    // ExitMap handles quest lodgers consistently with guest trials and keeps
                    // all player equipment in their inventories on the map.
                    s.progress=s.goal;
                }
                return;
            }
            if(!guests.All(StableGuest) || Now<s.nextWave || TrialTime(s)==0)return;
            s.nextWave=Now+GenDate.TicksPerHour;
            var cell=BattleLanding(map);
            if(!cell.IsValid)return;
            var rescue=TransportShipMaker.MakeTransportShip(TransportShipDefOf.Ship_Shuttle,null);
            s.rbShip=rescue.loadID;
            rescue.ShuttleComp.acceptColonists=false;
            rescue.ShuttleComp.acceptColonyPrisoners=false;
            var wait=(ShipJob_WaitTime)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitTime);
            wait.duration=TrialTime(s)+Day;
            rescue.AddJob(wait);
            rescue.AddJob(ShipJobDefOf.FlyAway);
            rescue.ArriveAt(cell,map.Parent);
            Find.LetterStack.ReceiveLetter("Extraction shuttle","Move all rescued guests within six tiles of the landed shuttle. Evacuation is automatic once everyone is together and stable.",
                LetterDefOf.PositiveEvent,new TargetInfo(cell,map));
        }

        private bool StartRoyalCamps(TrialState s,Map map)
        {
            bool rebellion=s.id=="rbRebellion";
            int count=rebellion ? 3 : 1;
            var tiles=RecoveryTiles(map,count);
            if(tiles.Count<count || !WarForces(map).Where(WarCampFaction).TryRandomElement(out var host))return false;
            var camps=new List<WorldObject>();
            foreach(var tile in tiles)
            {
                var part=SitePartDefOf.BanditCamp;
                if(SiteMaker.MakeSite(part,tile,host,true,Math.Max(400,s.raidPoints)*(rebellion ? .7f : 1.3f),WarCampDef)
                    is not WarCamp camp)return false;
                camp.customLabel=rebellion ? "Imperial forward base "+(camps.Count+1) : "Kidnappers’ stronghold";
                s.warSites.Add(camp.ID);
                Find.WorldObjects.Add(camp);
                camps.Add(camp);
            }
            s.nextWave=Now+2*Day;
            s.rbRefuge=Now+3*Day;
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,rebellion ?
                "The Empire has imposed an embargo. Imperial permits, trade and military aid are unavailable. Three forward bases support the siege. Clear each to weaken attacks. Expect deserters and refugees seeking shelter, then a final expeditionary force." :
                "A kidnapped noble is being held underground. Defeat the stronghold guards to free the captive. Keep your party there to protect the noble from a counterattack until the shuttle arrives.",
                LetterDefOf.ThreatBig,new LookTargets(camps));
            return true;
        }

        internal void CheckRebelExit(WarCamp camp)
        {
            var s=Running("rbRebellion");
            if(s!=null && s.warSites.Contains(camp.ID) && s.milestones.Contains(camp.ID.ToString()))CheckCamp(s,camp);
        }

        private static void ImperialGarrison(TrialState s,WarCamp camp)
        {
            var army=new List<Pawn>();
            var map=camp.Map;
            int count=Math.Max(2,TrialWealth.Round(.5f*s.raidPoints/160));
            for(int i=0;i<count;i++)
            {
                var kind=i==0 ? PawnKindDefOf.Empire_Fighter_Cataphract : PawnKindDefOf.Empire_Fighter_Trooper;
                var guard=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,camp.Faction,
                    tile:camp.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,mustBeCapableOfViolence:true));
                GenSpawn.Spawn(guard,CellFinder.RandomSpawnCellForPawnNear(map.Center,map,10),map);
                army.Add(guard);
            }
            LordMaker.MakeNewLord(camp.Faction,new LordJob_DefendBase(camp.Faction,map.Center,0),map,army);
            camp.defended=true;
            s.milestones.Add(camp.ID.ToString());
        }

        private void OfferRefuge(TrialState s,Map map)
        {
            s.rbRefuge=Now+8*Day;
            if(s.guestQuest!=null)EndGuests(s);
            if(Running("solo")!=null || Running("last")!=null)return;
            var prompt=Dialog_MessageBox.CreateConfirmation("A deserter and a refugee need shelter. Host them for five days? They can help with the defense. Refusing does not fail The Long Rebellion.",()=>{
                if(Running(s.id)!=s || TrialMap(s)!=map || s.guestQuest!=null || !map.IsPlayerHome ||
                    !RCellFinder.TryFindRandomPawnEntryCell(out var cell,map,0))return;
                BattleVisitors(s,map,cell,2,false,true);
                s.guestSaved=Now+5*Day;
            });
            prompt.forcePause=true;
            Find.WindowStack.Add(prompt);
        }

        private void TickRoyalCamps(TrialState s,Map home)
        {
            bool rebel=s.id=="rbRebellion";
            if(!rebel && s.extractionTile>=0){TickExtraction(s,WarSite(s.extractionTile)?.Map);return;}
            foreach(int id in s.warSites.ToArray())
            {
                var camp=WarSite(id);
                if(camp==null || !WarHostile(camp.Faction))
                {FinishTrial(s,false,"enemy stronghold lost");return;}
                if(!camp.HasMap)continue;
                if(rebel && !s.milestones.Contains(id.ToString()))ImperialGarrison(s,camp);
                if(!camp.defended){FinishTrial(s,false,"no defenders present");return;}
                if(rebel){CheckCamp(s,camp);continue;}
                var map=camp.Map;
                var escort=map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.IsQuestLodger() && !p.Downed);
                if(escort==null || GenHostility.AnyHostileActiveThreatToPlayer(map,true,true))continue;
                BattleVisitors(s,map,CellFinder.RandomClosewalkCellNear(escort.Position,map,7),1,false);
                s.extractionTile=camp.ID;
                s.nextWave=Now+3*GenDate.TicksPerHour;
                Find.LetterStack.ReceiveLetter("The noble is free","Guard the rescued noble here. The captors' counterattack arrives in three hours.",LetterDefOf.ThreatBig,s.Guests[0]);
                return;
            }
            if(!rebel || TrialTime(s)==0)return;
            if(s.guestQuest!=null && Now>=s.guestSaved)EndGuests(s);
            if(s.warSites.Count>0 && Now>=s.rbRefuge)OfferRefuge(s,home);
            PruneRoyalAttack(s,home);
            if(s.warSites.Count==0)
            {
                if(s.fought)
                {
                    if(s.raiders.Count==0)s.progress=s.goal;
                    return;
                }
                if(Now<s.rbAttack)return;
                s.rbAttack=Now+GenDate.TicksPerHour;
                if(RoyalAttack(s,home,PawnKindDefOf.Empire_Fighter_Cataphract,s.raidPoints*1.8f,
                    "The final imperial expeditionary force has arrived.",3))s.fought=true;
                return;
            }
            if(Now<s.nextWave)return;
            s.nextWave=Now+GenDate.TicksPerHour;
            float pressure=.4f+.2f*s.warSites.Count+.07f*s.wave;
            if(RoyalAttack(s,home,PawnKindDefOf.Empire_Fighter_Trooper,s.raidPoints*pressure,
                "Imperial reinforcements have reached the settlement.",2))
            {
                s.wave++;
                s.nextWave=Now+(7-s.warSites.Count)*Day;
            }
        }
    }
}
