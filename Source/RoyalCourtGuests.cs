using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static IEnumerable<RoyalTitleDef> CourtTitles()=>
            Faction.OfEmpire?.def.RoyalTitlesAwardableInSeniorityOrderForReading ??
            DefDatabase<RoyalTitleDef>.AllDefsListForReading;

        private static RoyalTitleDef CourtRank(int step)
        {
            var ranks=CourtTitles().Where(t=>!t.throneRoomRequirements.NullOrEmpty())
                .OrderBy(t=>t.seniority).ToList();
            if(ranks.Count==0)return null;
            // Use the colony's live titles. A replacement hierarchy can have more steps than vanilla.
            if(step==0)return ranks.FirstOrDefault(t=>t.defName=="Acolyte") ?? ranks[0];
            return ranks[TrialWealth.Round(Math.Min(4,step)*(ranks.Count-1)/4d)];
        }

        private static bool CourtBuildable(RoyalTitleDef rank,bool bedroom)=>rank!=null &&
            rank.throneRoomRequirements.All(r=>r.PlayerCanBuildNow()) &&
            (!bedroom || rank.bedroomRequirements==null || rank.bedroomRequirements.All(r=>r.PlayerCanBuildNow()));

        private static bool CourtThrone(Map map,RoyalTitleDef rank,Pawn owner)
        {
            if(rank==null)return false;
            var subject=owner ?? map.mapPawns.FreeColonistsSpawned.FirstOrDefault();
            if(subject==null)return false;
            foreach(var seat in map.listerBuildings.AllBuildingsColonistOfClass<Building_Throne>())
            {
                if(owner!=null && seat.AssignedPawn!=null && seat.AssignedPawn!=owner)continue;
                var room=seat.GetRoom();
                if(room?.ProperRoom!=true)continue;
                // Quest lodgers and an untitled chosen companion cannot always be assigned a throne.
                // An unclaimed throne of the required type is sufficient for the temporary court.
                if(rank.throneRoomRequirements.All(req=>req is RoomRequirement_HasAssignedThroneAnyOf throne ?
                    throne.things.Contains(seat.def) : req.MetOrDisabled(room,subject)))return true;
            }
            return false;
        }

        private static string CourtNeeds(Pawn p,Map map,RoyalTitleDef rank)
        {
            if(rank==null || p==null || p.MapHeld!=map)return "Return to the court";
            if(!CourtThrone(map,rank,p))return "Provide a suitable throne room";
            var bedroom=p.ownership?.Bedroom;
            if(bedroom?.ProperRoom!=true || !rank.GetBedroomRequirements(p).All(r=>r.MetOrDisabled(bedroom,p)))
                return "Provide a suitable bedroom";
            if(rank.requiredApparel!=null && rank.requiredApparel.Any(r=>!r.IsMet(p)))
                return "Provide suitable royal clothing";
            return null;
        }

        private static IList<Building_Bed> CourtBeds(Map map)=>map.listerBuildings.AllBuildingsColonistOfClass<Building_Bed>()
            .Where(b=>!b.Medical && !b.ForPrisoners && b.def.building.bed_humanlike &&
                b.OwnersForReading.Count==0 && b.GetRoom()?.ProperRoom==true).ToList();

        private bool ReceiveCourt(TrialState s,Map map,int count)
        {
            var leader=map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>!p.Downed);
            if(leader==null)return false;
            var q=Quest.MakeRaw();
            q.name=Trial.Get(s.id).title;
            q.root=DefDatabase<QuestScriptDef>.GetNamedSilentFail("RimRogue_TrialGuests");
            q.hidden=q.hiddenInUI=true;
            q.AddPart(new QuestPart_ExtraFaction{
                extraFaction=new ExtraFaction(Faction.OfAncients,ExtraFactionType.HomeFaction),
                affectedPawns=new List<Pawn>()
            });
            q.SetInitiallyAccepted();
            Find.QuestManager.Add(q);
            s.guestQuest=q;
            var beds=CourtBeds(map);
            for(int i=0;i<count;i++)
            {
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    i==0 ? PawnKindDefOf.Empire_Royal_NobleWimp : PawnKindDefOf.SpaceRefugee,
                    i==0 ? Faction.OfEmpire : Faction.OfAncients,tile:map.Tile,forceGenerateNewPawn:true,
                    canGeneratePawnRelations:false,forceAddFreeWarmLayerIfNeeded:true,allowAddictions:false,
                    developmentalStages:DevelopmentalStage.Adult,dontGiveWeapon:true));
                s.Guests.Add(p);
                p.SetFaction(Faction.OfPlayer);
                TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(leader.Position,map,8),map);
                if(i==0)s.courtNoble=p;
                if(i<beds.Count)p.ownership.ClaimBedIfNonMedical(beds[i]);
            }
            return true;
        }

        private bool StartNoble(TrialState s,Map map)
        {
            bool chosen=s.id=="rcchosen";
            if(chosen)s.courtNoble=Guards(map).Where(p=>p!=hero && !p.Downed && p.needs?.mood!=null)
                .RandomElementWithFallback();
            if(s.courtNoble==null && !ReceiveCourt(s,map,1))return false;
            var noble=s.courtNoble;
            string greeting=chosen ?
                "The court has chosen "+noble.LabelShort+". Ordinary work ceases for 60 days. Meet each rank’s bedroom, clothing and throne requirements by the end of its ten-day term. Keep this pawn here, free and alive. Mood must stay above 70% from day 45 until the trial ends." :
                "Host "+noble.LabelShort+" here and keep the visitor free and alive. Meet the noble’s requirements continuously for "+s.goal+" days. The clock resets if a requirement lapses.";
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,greeting+
                "\n\nProvide an unassigned or personally assigned throne and a private bedroom. "+NobleDetail(s),
                LetterDefOf.NeutralEvent,noble);
            return true;
        }

        private static bool CourtPresent(Pawn p,Map map)=>p!=null && !p.Dead && !p.Destroyed &&
            p.Faction==Faction.OfPlayer && !p.IsPrisoner && p.MapHeld==map;

        private static RoyalTitleDef NobleRank(TrialState s)=>CourtRank(s.id=="rchost" ? 0 : Math.Min(4,s.wave));

        private static string NobleShortfall(TrialState s,Map map)
        {
            var unmet=CourtNeeds(s.courtNoble,map,NobleRank(s));
            if(unmet!=null || s.id!="rcchosen")return unmet;
            int target=TrialWealth.Round(30*s.scale*s.scale)+(s.wave>=5 ? 130 : 0);
            if(target>0 && s.courtNoble.ownership.Bedroom.GetStat(RoomStatDefOf.Impressiveness)<target)
                return "Bedroom impressiveness "+target+" required";
            return null;
        }

        private static string NobleDetail(TrialState s)
        {
            var p=s.courtNoble;
            if(p?.MapHeld==null)return "Noble absent";
            var rank=NobleRank(s);
            return p.LabelShort+"  ·  "+rank?.GetLabelFor(p)+(s.id=="rcchosen" ? " by day "+Math.Min(60,10*(1+s.wave)) : "")+
                "  ·  "+(NobleShortfall(s,p.MapHeld) ?? "Requirements met");
        }

        private void TickNoble(TrialState s,Map map)
        {
            var p=s.courtNoble;
            if(!CourtPresent(p,map)){FinishTrial(s,false,"noble lost or absent");return;}
            if(s.id=="rchost")
            {
                if(NobleShortfall(s,map)!=null)s.holdSince=-1;
                else if(s.holdSince<0)s.holdSince=Now;
                s.progress=s.holdSince<0 ? 0 : (Now-s.holdSince)/(float)Day;
                return;
            }
            if(Now-s.start>=45*Day && !(p.needs?.mood?.CurLevelPercentage>.70f))
            {FinishTrial(s,false,"the chosen noble’s mood fell to 70% or lower");return;}
            if(Now-s.start>=(s.wave+1)*10*Day)
            {
                if(NobleShortfall(s,map) is string missing){FinishTrial(s,false,missing);return;}
                if(++s.wave==6){s.progress=1;return;}
                Find.LetterStack.ReceiveLetter("The court demands more",NobleDetail(s)+
                    (s.wave==5 ? "\nBedroom impressiveness must reach "+(130+TrialWealth.Round(30*s.scale*s.scale))+"." : "")+
                    "\nMood must stay above 70% throughout the final 15 days.",LetterDefOf.NeutralEvent,p);
            }
            if(s.wave==4 && Now-s.start>=44*Day && !s.milestones.Contains("mood"))
            {
                s.milestones.Add("mood");
                Messages.Message("The Divine Right · Keep "+p.LabelShort+" above 70% mood from day 45.",p,MessageTypeDefOf.CautionInput,false);
            }
        }

        private static int BanquetMeals(TrialState s)=>100+TrialWealth.Round(100*s.scale*s.scale);
        private static int BanquetGuests(TrialState s)=>4+TrialWealth.Round(4*s.scale*s.scale);
        private static bool BanquetHall(Map map)=>map.regionGrid.AllRooms.Any(room=>
            room.ProperRoom && room.Role?.defName=="DiningRoom" && room.GetStat(RoomStatDefOf.Impressiveness)>=120);

        private void TickBanquet(TrialState s,Map map)
        {
            int amount=BanquetGuests(s);
            if(s.wave==0)
            {
                if(Now-s.start<15*Day)return;
                if(s.courtMeals<BanquetMeals(s)){FinishTrial(s,false,"too few lavish meals prepared");return;}
                if(!BanquetHall(map)){FinishTrial(s,false,"dining room not ready");return;}
                if(CourtBeds(map).Count<amount){FinishTrial(s,false,"insufficient indoor beds");return;}
                if(!ReceiveCourt(s,map,amount)){FinishTrial(s,false,"no host for the delegation");return;}
                s.wave=1;
                Find.LetterStack.ReceiveLetter("Imperial guests arrive","House and feed the delegation until day "+s.duration+
                    ". Keep them safe, free and on this map. Starvation, mental breaks or death will end the banquet.",
                    LetterDefOf.NeutralEvent,s.courtNoble);
            }
            if(s.Guests?.Count!=amount || s.Guests.Any(p=>!CourtPresent(p,map) || p.InMentalState || p.needs?.food?.Starving==true))
                FinishTrial(s,false,"the delegation was lost, starved or suffered a mental break");
        }
    }
}
