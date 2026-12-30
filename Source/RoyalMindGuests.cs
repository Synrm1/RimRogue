using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static string MindVisitorsAvailable(Map map,int count)
        {
            if(count<=0)return null;
            return Faction.OfAncients!=null && PawnKindDefOf.SpaceRefugee!=null && !map.Biome.inVacuum &&
                map.Tile.Layer==Find.WorldGrid.Surface && RCellFinder.TryFindRandomPawnEntryCell(out _,map,0)
                ? null : "Requires a safe arrival point for visiting guests";
        }

        private bool ReceiveMindGuests(TrialState s,Map map,int count)
        {
            if(count<=0)return true;
            if(!RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))return false;
            var q=Quest.MakeRaw();
            q.name=Trial.Get(s.id).title;
            q.root=DefDatabase<QuestScriptDef>.GetNamedSilentFail("RimRogue_TrialGuests");
            var guests=new List<Pawn>();
            q.hidden=true;
            q.hiddenInUI=true;
            q.AddPart(new QuestPart_ExtraFaction {
                extraFaction=new ExtraFaction(Faction.OfAncients,ExtraFactionType.HomeFaction),affectedPawns=guests
            });
            q.SetInitiallyAccepted();
            Find.QuestManager.Add(q);
            s.guestQuest=q;
            for(int i=0;i<count;i++)
            {
                var visitor=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee,
                    Faction.OfAncients,tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,
                    forceAddFreeWarmLayerIfNeeded:true,allowAddictions:false,developmentalStages:DevelopmentalStage.Adult,
                    dontGiveWeapon:true));
                guests.Add(visitor);
                visitor.SetFaction(Faction.OfPlayer);
                TrialArrivals.Spawn(visitor,CellFinder.RandomSpawnCellForPawnNear(edge,map,7),map);
                if(s.id=="rmDynasty")
                {
                    if(visitor.royalty==null)return false;
                    visitor.royalty.SetTitle(Faction.OfEmpire,DynastyRank(),false,false,false);
                }
                if(s.id=="rmTriad")
                {
                    var taken=People.Where(MindPawn).Concat(guests.Take(i))
                        .SelectMany(RoyalMindMods.Known).Select(RoyalMindMods.Path).ToList();
                    var options=RoyalMindMods.Paths.OrderBy(path=>taken.Count(x=>x==path));
                    if(!RoyalMindMods.VisitingSpecialist(visitor,options,s.goal))return false;
                }
            }
            Find.LetterStack.ReceiveLetter(q.name,"Temporary visitors have arrived for this trial. They leave when it ends.",
                LetterDefOf.NeutralEvent,guests);
            return true;
        }
    }
}
