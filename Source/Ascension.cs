using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace RimRogue
{
    internal static partial class Hooks
    {
        internal static void InstallAscension(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Building),nameof(Building.GetGizmos)),
                postfix:new HarmonyMethod(typeof(Hooks),nameof(AscensionGizmo)));
        }
        private static void AscensionGizmo(Building __instance,ref IEnumerable<Gizmo> __result)
        {
            if(RogueRun.Live is RogueRun r && r.Running("im74") is TrialState s &&
                r.AscensionAction(__instance,s) is Command_Action action)__result=__result.Append(action);
        }
    }

    public sealed partial class RogueRun
    {
        private string AscensionRequirement(Map map)
        {
            if(GrandFaithTemple(map,hero.Ideo))return null;
            return FaithBuildingRequirement(Trial.Get("if12"),map,hero.Ideo,int.MaxValue);
        }

        private bool BeginAscension(TrialState s,Map map)
        {
            var choices=map.mapPawns.FreeColonistsSpawned.Where(p=>Companion(p) && !p.Downed &&
                p.needs?.mood!=null && p.DevelopmentalStage.Adult() && p.Ideo!=null).ToList();
            choices.TryRandomElement(out s.zealot);
            if(!ReceiveMindGuests(s,map,s.zealot==null ? 2 : 1))return false;
            if(s.zealot==null)
            {
                s.zealot=s.Guests.First();
                s.zealot.ideo.SetIdeo(s.belief);
            }
            foreach(var p in s.Guests)p.ideo.SetIdeo(s.belief);
            s.guestArrived=1;
            s.nextWave=Now+7*Day;
            s.sermonTick=Now+10*Day;
            Find.LetterStack.ReceiveLetter("A God Among Men",s.zealot.LabelShortCap+" has been chosen. Keep this companion here and above 70% mood for 45 consecutive days. "+
                "A dip resets the streak. Visitors will arrive every ten days, and assassins will pursue the chosen. Prepare a temple of "+s.belief.name+
                " with at least 120 impressiveness. After the vigil, gather the chosen and a witness there and select the altar or ideogram to hold the ceremony.",
                LetterDefOf.NeutralEvent,s.zealot);
            return true;
        }

        private static bool Devoted(TrialState s)=>s.zealot?.Spawned==true && !s.zealot.Dead &&
            s.zealot.needs?.mood?.CurLevel>.7f;

        private void AscensionVisitors(TrialState s,Map map)
        {
            if(!RCellFinder.TryFindRandomPawnEntryCell(out var edge,map,0))return;
            int count=1+TrialWealth.Round(2*s.scale*s.scale);
            var followers=new List<Pawn>();
            for(int i=0;i<count;i++)
            {
                var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee,
                    Faction.OfAncients,tile:map.Tile,forceGenerateNewPawn:true,canGeneratePawnRelations:false,
                    forceAddFreeWarmLayerIfNeeded:true,allowAddictions:false,developmentalStages:DevelopmentalStage.Adult,dontGiveWeapon:true));
                s.Guests.Add(p);
                p.SetFaction(Faction.OfPlayer);
                p.ideo.SetIdeo(s.belief);
                GenSpawn.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(edge,map,7),map);
                followers.Add(p);
            }
            s.guestArrived+=count;
            s.sermonTick=Now+10*Day;
            Find.LetterStack.ReceiveLetter("Pilgrims arrive","More followers have come to witness the ascension of "+s.zealot.LabelShort+".",
                LetterDefOf.NeutralEvent,followers);
        }

        private void TickAscension(TrialState s,Map map)
        {
            var chosen=s.zealot;
            if(chosen==null || chosen.Dead || chosen.MapHeld!=map || chosen.Faction!=Faction.OfPlayer ||
                chosen.IsPrisoner || s.guestQuest?.State!=QuestState.Ongoing)
            {FinishTrial(s,false,"the chosen companion was lost");return;}
            if(!Devoted(s))
            {
                s.holdSince=-1;
                s.ceremonyTick=-1;
                s.progress=0;
            }
            else
            {
                if(s.holdSince<0)s.holdSince=Now;
                if(s.progress<45 && Now-s.holdSince>=45*Day)
                    Find.LetterStack.ReceiveLetter("Time for ascension","Gather "+chosen.LabelShort+
                        " and another colonist in a temple of "+s.belief.name+" with 120 impressiveness. Select its altar or ideogram to begin the ceremony.",
                        LetterDefOf.PositiveEvent,chosen);
                s.progress=Math.Max(s.progress,Math.Min(45,(Now-s.holdSince)/(float)Day));
            }
            if(s.ceremonyTick>=0)
            {
                if(!AscensionGathered(s,chosen.GetRoom()))s.ceremonyTick=-1;
                else if(Now-s.ceremonyTick>=GenDate.TicksPerHour)s.progress=46;
            }
            if(s.progress>=s.goal || TrialTime(s)==0)return;
            if(Now>=s.sermonTick)AscensionVisitors(s,map);
            if(s.wave<4 && Now>=s.nextWave)
            {
                s.nextWave=Now+GenDate.TicksPerHour;
                if(RoyalAttack(s,map,SpecialistKind("industrial"),s.raidPoints*(.55f+.2f*s.wave),
                    "Assassins are hunting "+chosen.LabelShort))
                {s.wave++;s.nextWave=Now+10*Day;}
            }
            PruneRoyalAttack(s,map);
            if(!chosen.Spawned || s.raiders.Count==0)return;
            if(!chosen.Downed)Pursue(s,map,chosen);
            else if(!s.raiders.Any(p=>p.CurJobDef==JobDefOf.Kidnap))
            {
                var captor=s.raiders.FirstOrDefault(p=>!p.InMentalState && p.CanReserveAndReach(chosen,PathEndMode.Touch,Danger.Deadly));
                if(captor!=null && RCellFinder.TryFindBestExitSpot(captor,out var exit,TraverseMode.ByPawn,true))
                    captor.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Kidnap,chosen,exit),JobCondition.InterruptForced);
            }
        }

        private static bool AscensionGathered(TrialState s,Room room)
        {
            if(s.progress<45 || !Devoted(s) || !s.zealot.Awake() || s.zealot.Downed || room==null || s.zealot.GetRoom()!=room ||
                room.GetStat(RoomStatDefOf.Impressiveness)<120 || !FaithTemples(s.zealot.Map,s.belief).Contains(room))return false;
            return s.zealot.Map.mapPawns.FreeColonistsSpawned.Any(p=>p!=s.zealot && !p.Downed && p.Awake() && p.GetRoom()==room);
        }

        internal Command_Action AscensionAction(Building altar,TrialState s)
        {
            if(!altar.Spawned || altar.Map!=TrialMap(s) || !FaithAltar(altar.def) || !SacredBuilding(altar,s.belief))return null;
            var action=new Command_Action {
                defaultLabel="Hold ascension",
                defaultDesc="Keep the chosen companion and one witness in this temple for one hour to complete A God Among Men.",
                icon=altar.def.uiIcon,action=()=>{
                    if(Running("im74")==s && s.ceremonyTick<0 && AscensionGathered(s,altar.GetRoom()))
                    {
                        s.ceremonyTick=Now;
                        Messages.Message("Ascension has begun. Remain in the temple for one hour.",altar,MessageTypeDefOf.PositiveEvent,false);
                    }
                }
            };
            if(s.ceremonyTick>=0)action.Disable("Ascension in progress");
            else if(s.progress<45)action.Disable("Complete the 45-day vigil first.");
            else if(!AscensionGathered(s,altar.GetRoom()))action.Disable("Bring the chosen and a witness to a temple with 120 impressiveness.");
            return action;
        }

        internal void OnAscension(LordJob_Ritual ritual)
        {
            if(Running("im74") is TrialState s && s.progress>=45 && ritual.Ritual?.ideo==s.belief &&
                ritual.IsParticipating(s.zealot) && AscensionGathered(s,s.zealot.GetRoom()))s.progress=46;
        }

        private string AscensionDetail(TrialState s)
        {
            string stage=s.ceremonyTick>=0 ? "Ceremony  ·  "+TrialClock(s.ceremonyTick+GenDate.TicksPerHour-Now) :
                s.progress>=45 ? "Hold ascension at the altar (120 impressiveness)" :
                "Mood "+(s.zealot?.needs?.mood?.CurLevel??0).ToString("P0")+"  ·  Keep above 70%";
            return s.zealot?.LabelShort+"  ·  "+stage+"  ·  Attacks "+s.wave+" / 4";
        }
    }
}
