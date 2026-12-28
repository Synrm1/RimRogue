using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        // The original Royalty trials use the general raid, milestone and honor trackers.
        internal bool RoyalOrder => group==TrialGroup.Royalty && id.StartsWith("r",StringComparison.Ordinal);
        internal static IEnumerable<Trial> PsychicEncounters()
        {
            yield return new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Legendary,"rpStorm","The Psychic Storm","Destroy three psychic emitters. Colonists suffer double neural heat, mood loss and psychic disturbances.",150,3,30);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Legendary,"rpSuppress","The Great Suppression","Destroy the psychic suppressor, toxic spewer, EMI dynamo and sun blocker affecting your settlement.",180,4,30);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Encounter,TrialTier.Mythical,"rpCrown","The Crown of Madness","Bring the cursed crown to the marked shrine. Keep the crown on a colonist until it breaks.",350,1,45);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Encounter,TrialTier.Mythical,"rpPlague","The Psychic Plague","Collect three psychic samples and research a cure before the colony succumbs.",325,4,45);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Encounter,TrialTier.Mythical,"rpEmperor","The God Emperor","Defeat three lieutenants and the God Emperor. End the psychic drone.",350,4,60);
            yield return new Trial(TrialGroup.Royalty,TrialRule.Encounter,TrialTier.Mythical,"rpLinked","The Fractured Mind","The colony shares pain, mental strain and neural heat. Destroy three psychic anchors.",350,3,45);
        }
    }

    internal sealed partial class TrialState
    {
        internal void ExposeRoyal()
        {
            switch(id[1])
            {
                case 'm':ExposeMind();break;
                case 'b':ExposeBattle();break;
                case 'c':ExposeCourt();break;
                case 'p':ExposePsychicSites();break;
            }
        }
    }

    public sealed partial class RogueRun
    {
        private static bool RoyalOverlap(string a,string b)=>a switch {
            "rmGrowing" or "rmCultivate"=>b is "rmGrowing" or "rmCultivate",
            "rbDuel" or "rbWarfare"=>b is "rbDuel" or "rbWarfare" or "melee" or "machinesonly" or "mindover" or "gladiator" or "defense" or "mortal" or "psy",
            "rpSuppress"=>b is "rpStorm" or "eye" or "sun" or "silence" || Trial.Get(b)?.Calamity==true,
            "rcchosen" or "rpLinked" or "rcguard" or "rchost" or "rcbanquet" or "rbShuttle" or "rbRansom" or "rmSpeech" or "rmTriad" or "rmDynasty"=>b is "solo" or "last" || a=="rpLinked" && b=="breaks",
            "rpStorm" or "rpCrown" or "rpPlague"=>b=="breaks",
            "rbRebellion"=>b is "rmPermit" or "rchost" or "rcbanquet" or "rcmarker" or "rccommission" or "rctreasury" or "rcchosen" or "rmBlood" or "rmDynasty" or "honor" or "rbRansom",
            _=>false
        };
        private static bool RoyalCombat(Trial t)=>t.id[1]=='b' || t.id[1]=='p' || t.id is "rctreasury" or "rmWanted" or "rmEnemy" or "rmOperations";
        private string RoyalRequirement(Trial t,Map map)
        {
            if(t.Encounter && board.active.Any(a=>Trial.Get(a.id)?.Encounter==true))return "Another Mythical encounter is active";
            if(RoyalCombat(t) && !RaidsEnabled)return "Raids are disabled";
            Rand.PushState();
            try
            {
                return t.id[1] switch {
                    'm'=>MindRequirement(t,map),
                    'b'=>BattleRequirement(t,map),
                    'c'=>CourtRequirement(t,map),
                    _=>PsychicSiteRequirement(t,map)
                };
            }
            finally { Rand.PopState(); }
        }

        private bool BeginRoyal(TrialState s,Map map)
        {
            try
            {
                bool ready=s.id[1] switch {
                    'm'=>StartMind(s,map),
                    'b'=>StartBattle(s,map),
                    'c'=>StartCourt(s,map),
                    _=>StartPsychicSites(s,map)
                };
                if(ready)return true;
            }
            catch(Exception e){ Log.Error("[Rim Rogue] Royalty trial could not start. "+e); }
            EndRoyal(s);
            Messages.Message("The trial could not start. Your offers are unchanged.",MessageTypeDefOf.RejectInput,false);
            return false;
        }

        private void TickRoyal(Trial t,TrialState s,Map map)
        {
            if(!ModsConfig.RoyaltyActive){FinishTrial(s,false,"Royalty unavailable");return;}
            if(GravshipInFlight && s.id[1]!='b' && s.id[1]!='c')
            {
                if(TrialTime(s)==0)EvaluateTrial(t,s);
                return;
            }
            if((s.id[1]=='b' || s.id is "rchost" or "rcbanquet" or "rcmarker" or "rctreasury" or "rcchosen" || s.id[1]=='p')
                && (map==null || !map.IsPlayerHome))
            {FinishTrial(s,false,"the original settlement was lost");return;}
            try
            {
                switch(s.id[1])
                {
                    case 'm':TickMind(s,map??hero.MapHeld);break;
                    case 'b':TickBattle(s,map);break;
                    case 'c':TickCourt(s,map??hero.MapHeld);break;
                    default:TickPsychicSites(s,map);break;
                }
            }
            catch(Exception e)
            {
                Log.Error("[Rim Rogue] Error tracking "+t.title+". "+e);
                FinishTrial(s,false,"trial unavailable");
                return;
            }
            if(board.active.Contains(s))EvaluateTrial(t,s);
        }

        private void EndRoyal(TrialState s)
        {
            try
            {
                switch(s.id[1])
                {
                    case 'm':EndMind(s);break;
                    case 'b':EndBattle(s);break;
                    case 'c':EndCourt(s);break;
                    default:EndPsychicSites(s);break;
                }
            }
            catch(Exception e){ Log.Error("[Rim Rogue] Error cleaning up "+s.id+". "+e); }
        }

        private string RoyalDetail(TrialState s)=>s.id[1] switch {
            'm'=>MindDetail(s),
            'b'=>BattleDetail(s),
            'c'=>CourtDetail(s),
            _=>PsychicSiteDetail(s)
        };
    }
}
