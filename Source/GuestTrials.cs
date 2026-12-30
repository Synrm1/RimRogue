using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace RimRogue
{
    internal sealed partial class TrialState
    {
        // Native lodger tracking keeps visitors distinct from permanent recruits.
        internal Quest guestQuest;
        internal int guestArrived, guestSaved, guestStrikes, extractionTile=-1;
        internal List<Pawn> Guests => guestQuest?.PartsListForReading.OfType<QuestPart_ExtraFaction>()
            .FirstOrDefault()?.affectedPawns;
        internal void ExposeGuests()
        {
            Scribe_References.Look(ref guestQuest,"guestQuest");
            Scribe_Values.Look(ref guestArrived,"guestArrived");
            Scribe_Values.Look(ref guestSaved,"guestSaved");
            Scribe_Values.Look(ref guestStrikes,"guestStrikes");
            Scribe_Values.Look(ref extractionTile,"extractionTile",-1);
        }
    }

    public sealed partial class RogueRun
    {
        private static IEnumerable<Settlement> ExilePorts(Map map) => Find.WorldObjects.Settlements.Where(site=>
            site.Tile.Layer==map.Tile.Layer && site.Faction!=null && !site.Faction.IsPlayer &&
            !site.Faction.HostileTo(Faction.OfPlayer) && site.Faction!=Faction.OfEmpire &&
            map.Tile.Layer.ApproxDistanceInTiles(map.Tile,site.Tile) is >=15 and <=65 &&
            Find.WorldReachability.CanReach(map.Tile,site.Tile));

        private string GuestRequirement(Trial t,Map map)
        {
            if(map==null || !map.IsPlayerHome || map.Tile.Layer!=Find.WorldGrid.Surface || map.Biome.inVacuum)
                return "Requires a habitable surface home";
            if(Running("last")!=null || Running("solo")!=null)return "Solo trial active";
            if(Faction.OfAncients==null || PawnKindDefOf.SpaceRefugee==null)return "No visitors available";
            if(t.id=="hospital")return CanWork(SkillDefOf.Medicine) ? null : "Requires a doctor";
            if(!RaidsEnabled || Faction.OfAncientsHostile?.HostileTo(Faction.OfPlayer)!=true)
                return "Requires hostile pursuers";
            if(t.id=="exile")
            {
                if(!ModsConfig.RoyaltyActive || Faction.OfEmpire==null || PawnKindDefOf.Empire_Royal_NobleWimp==null ||
                    PawnKindDefOf.Empire_Fighter_Trooper==null || PawnKindDefOf.Empire_Fighter_Janissary==null)
                    return "Requires the Empire";
                if(!ExilePorts(map).Any())return "No reachable neutral extraction port 15–65 tiles away";
            }
            return null;
        }

        private bool StartGuests(TrialState s,Map map)
        {
            if(s.id=="exile")
            {
                if(!ExilePorts(map).TryRandomElement(out var site))return false;
                s.extractionTile=site.Tile.tileId;
            }
            var q=Quest.MakeRaw();
            q.name=Trial.Get(s.id).title;
            q.root=DefDatabase<QuestScriptDef>.GetNamedSilentFail("RimRogue_TrialGuests");
            q.hidden=true;
            q.hiddenInUI=true;
            q.AddPart(new QuestPart_ExtraFaction {
                extraFaction=new ExtraFaction(Faction.OfAncients,ExtraFactionType.HomeFaction),
                affectedPawns=new List<Pawn>()
            });
            q.SetInitiallyAccepted();
            Find.QuestManager.Add(q);
            s.guestQuest=q;
            if(ReceiveGuests(s,map))return true;
            EndGuests(s);
            return false;
        }

        private static int CohortSize(TrialState s) => 4+TrialWealth.Round(2*s.scale);
        private static int ShelterTarget(TrialState s) => (int)Math.Ceiling(6*CohortSize(s)*.8);

        private bool ReceiveGuests(TrialState s,Map map)
        {
            bool hospital=s.id=="hospital", exile=s.id=="exile";
            int count=hospital ? 5 : exile ? 4 : CohortSize(s);
            var entry=hero.Spawned && hero.Map==map ? hero.Position : map.mapPawns.FreeColonistsSpawned.FirstOrDefault()?.Position ?? IntVec3.Invalid;
            if(!entry.IsValid)return false;
            if(!hospital && !RCellFinder.TryFindRandomPawnEntryCell(out entry,map,0))return false;
            var guests=s.Guests;
            for(int i=0;i<count;i++)
            {
                bool noble=exile && i==0;
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    noble ? PawnKindDefOf.Empire_Royal_NobleWimp : PawnKindDefOf.SpaceRefugee,
                    noble ? Faction.OfEmpire : Faction.OfAncients,tile:map.Tile,forceGenerateNewPawn:true,
                    canGeneratePawnRelations:false,forceAddFreeWarmLayerIfNeeded:true,allowAddictions:false,
                    developmentalStages:DevelopmentalStage.Adult,dontGiveWeapon:true));
                guests.Add(p);
                p.SetFaction(Faction.OfPlayer);
                TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(entry,map,7),map);
                if(hospital)
                {
                    HealthUtility.TryAnesthetize(p);
                    p.health.AddHediff(HediffDefOf.BloodLoss).Severity=.51f;
                    p.health.AddHediff(HediffDefOf.Cut,p.RaceProps.body.corePart).Severity=8f+(float)s.scale*4;
                }
                else if(!exile && i==0)
                    p.health.AddHediff(HediffDefOf.Cut,p.RaceProps.body.corePart).Severity=4f;
                s.guestArrived++;
            }
            s.wave++;
            s.nextWave=s.start+s.wave*(hospital ? 7 : 10)*Day;
            string text=hospital ? "Five wounded patients have arrived near the colony. Rescue and treat them. Each will be evacuated automatically when mobile, stable and nearly healed." :
                exile ? "A deposed noble and three attendants need protection. Keep all four here through an assassination attempt on day 2 and an imperial attack on day 7. After both groups are defeated, take the party in a caravan with a permanent colonist to the extraction point." :
                "Refugees have arrived, including one injured person. Keep them free and in this settlement for nine days. Pursuers follow groups 2, 4 and 6 after one day. At least "+ShelterTarget(s)+" must survive to evacuation overall.";
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title+(exile ? "" : "  ·  Group "+s.wave+"/6"),
                text,LetterDefOf.NeutralEvent,guests[guests.Count-count]);
            if(exile) ShowExtraction(s);
            return true;
        }

        private static void ShowExtraction(TrialState s)
        {
            var tile=new PlanetTile(s.extractionTile);
            var site=Find.WorldObjects.SettlementAt(tile);
            Find.LetterStack.ReceiveLetter("Imperial extraction", "The rescue shuttle will rendezvous at "+
                (site?.LabelCap ?? "the former port")+" (tile "+s.extractionTile+
                "). After both attacks, bring all four guests and an escort to the port or an adjacent tile by caravan. Unload any personal gear first.",
                LetterDefOf.NeutralEvent,new GlobalTargetInfo(tile));
        }

        private static bool GuestStrike(TrialState s,Map map,bool assassins)
        {
            if(!RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))return false;
            var faction=Faction.OfAncientsHostile;
            bool imperial=s.id=="exile";
            var kind=imperial ? assassins ? PawnKindDefOf.Empire_Fighter_Janissary : PawnKindDefOf.Empire_Fighter_Trooper :
                SpecialistKind("industrial");
            if(faction==null || kind==null)return false;
            // Deniable troops avoid permanently rewriting the player's relations with the Empire.
            int count=Math.Max(2,TrialWealth.Round((assassins ? 350 : 650)*(1+3*s.scale)/Math.Max(100,kind.combatPower)));
            var squad=new List<Pawn>();
            for(int i=0;i<count;i++)
            {
                var attacker=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,faction,tile:map.Tile,
                    forceGenerateNewPawn:true,canGeneratePawnRelations:false,mustBeCapableOfViolence:true));
                TrialArrivals.Spawn(attacker,CellFinder.RandomSpawnCellForPawnNear(edge,map,7),map);
                squad.Add(attacker);
            }
            LordMaker.MakeNewLord(faction,new LordJob_AssaultColony(faction,canKidnap:true,canSteal:false),map,squad);
            s.raiders.AddRange(squad);
            s.guestStrikes++;
            string text=assassins ? "Imperial assassins have come for the noble." : imperial ?
                "Imperial troopers are assaulting the settlement." : "Armed pursuers are hunting your guests.";
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,text,LetterDefOf.ThreatBig,squad);
            return true;
        }

        private static bool CanEvacuate(Pawn p) => p.Spawned && !p.Downed &&
            (p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.BloodLoss)?.Severity ?? 0)<=.15f &&
            !p.health.hediffSet.hediffs.OfType<Hediff_Injury>().Any(h=>!h.IsPermanent() && (h.Severity>2 || h.TendableNow()));

        private static void ReleaseVisitor(Pawn pawn,List<Pawn> guests)
        {
            if(pawn==null || pawn.Dead || pawn.Destroyed || pawn.Faction!=Faction.OfPlayer)return;
            var caravan=pawn.GetCaravan();
            if(caravan!=null)
            {
                if(caravan.PawnsListForReading.Any(p=>!guests.Contains(p)))
                    CaravanInventoryUtility.MoveAllInventoryToSomeoneElse(pawn,caravan.PawnsListForReading,guests);
                caravan.RemovePawn(pawn);
            }
            else if(pawn.Spawned)pawn.inventory?.DropAllNearPawn(pawn.Position);
            pawn.SetFaction(Faction.OfAncients);
            if(pawn.Spawned)pawn.ExitMap(false,Rot4.Invalid);
            else if(pawn.ParentHolder==null && !pawn.IsWorldPawn())Find.WorldPawns.PassToWorld(pawn);
            if(caravan?.Spawned==true && caravan.PawnsListForReading.Count==0)caravan.Destroy();
        }

        private void EndGuests(TrialState s)
        {
            if(s.guestQuest==null)return;
            var guests=s.Guests;
            if(guests!=null)
            {
                foreach(var guest in guests.ToArray())ReleaseVisitor(guest,guests);
                guests.Clear();
            }
            if(s.guestQuest.State==QuestState.Ongoing)s.guestQuest.End(QuestEndOutcome.Unknown,false,false);
            s.guestQuest=null;
        }

        private void TickGuests(TrialState s,Map map)
        {
            var guests=s.Guests;
            if(map==null || !map.IsPlayerHome || guests==null || s.guestQuest.State!=QuestState.Ongoing)
            { FinishTrial(s,false,"host settlement unavailable"); return; }
            int age=Now-s.start;
            if(s.id!="hospital" && !RaidsEnabled)
            { FinishTrial(s,false,"threats disabled"); return; }
            guests.RemoveAll(p=>p==null || p.Dead || p.Destroyed || p.Faction!=Faction.OfPlayer || p.IsPrisoner || p.IsSlave);
            s.raiders.RemoveAll(p=>p==null || p.Dead || p.Downed || p.MapHeld!=map || !p.HostileTo(Faction.OfPlayer));
            if(s.id=="exile")
            {
                if(guests.Count!=4){ FinishTrial(s,false,"a member of the court was lost"); return; }
                if(s.guestStrikes<2)
                {
                    if(guests.Any(p=>p.MapHeld!=map)){ FinishTrial(s,false,"the court left before the second attack"); return; }
                    if(age>=(s.guestStrikes==0 ? 2 : 7)*Day && !GuestStrike(s,map,s.guestStrikes==0))
                        FinishTrial(s,false,"the imperial force could not arrive");
                    return;
                }
                if(s.raiders.Count>0)return;
                if(s.progress==0){ s.progress=1; ShowExtraction(s); }
                var caravan=guests[0].GetCaravan();
                if(caravan!=null && caravan.IsPlayerControlled && caravan.Tile.Layer==Find.WorldGrid.Surface &&
                    caravan.PawnsListForReading.Any(p=>p.IsColonist && !p.IsQuestLodger() && !p.Downed) &&
                    guests.All(p=>p.GetCaravan()==caravan) && caravan.Tile.Layer.ApproxDistanceInTiles(caravan.Tile.tileId,s.extractionTile)<=1.1f)
                    s.progress=s.goal;
                return;
            }

            if(s.id=="sanctuary" && TrialTime(s)==0 && AttackersRemain(map,s))
            {FinishTrial(s,false,"pursuers are still attacking");return;}
            if(guests.Any(p=>p.MapHeld!=map)){ FinishTrial(s,false,"visitors must remain at their host settlement"); return; }
            if(s.id=="hospital")
            {
                foreach(var p in guests.Where(CanEvacuate).ToArray())
                {
                    ReleaseVisitor(p,guests);
                    guests.Remove(p);
                    s.guestSaved++;
                    s.progress=Math.Min(s.goal,s.guestSaved);
                }
            }
            else
            {
                if(s.wave>=2*(s.guestStrikes+1) && age>=(s.wave-1)*10*Day+Day && !GuestStrike(s,map,false))
                { FinishTrial(s,false,"the pursuers could not arrive"); return; }
                if(age>=s.wave*10*Day-Day && s.progress<s.wave)
                {
                    if(s.wave==6 && s.guestSaved+guests.Count<ShelterTarget(s))
                    { FinishTrial(s,false,"too few survivors"); return; }
                    s.guestSaved+=guests.Count;
                    foreach(var p in guests.ToArray())ReleaseVisitor(p,guests);
                    guests.Clear();
                    s.progress=s.wave;
                }
            }
            int lost=s.guestArrived-s.guestSaved-guests.Count;
            if(lost>(s.id=="hospital" ? 5 : 6*CohortSize(s)-ShelterTarget(s)))
            { FinishTrial(s,false,"too many guests were lost"); return; }
            if(s.wave<6 && Now>=s.nextWave && !ReceiveGuests(s,map))
                FinishTrial(s,false,"no safe arrival point");
        }

        private string GuestDetail(TrialState s)
        {
            if(s.id=="hospital" && s.guestSaved>=25)return s.guestArrived<30 ? "Target met   ·   Await the last group" :
                "Target met   ·   Finish treating the last patients or hold to day 45";
            if(s.id=="exile")
                return s.guestStrikes<2 ? "Protect the court at home until both attacks on days 2 and 7" :
                    s.raiders.Count>0 ? "Defeat the remaining imperial attackers" :
                    "Escort all four by caravan to tile "+s.extractionTile+" or its neighbor";
            return "Group "+s.wave+"/6   ·   "+(s.Guests?.Count ?? 0)+" here   ·   "+
                s.guestSaved+"/"+(s.id=="hospital" ? 25 : ShelterTarget(s))+" evacuated";
        }
    }
}
