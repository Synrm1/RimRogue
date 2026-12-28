using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal bool IdeologyOrder=>group==TrialGroup.Ideology && id.StartsWith("i",StringComparison.Ordinal);
        internal bool IdeologyCombat=>IdeologyOrder && (id[1]=='c' || id is "ig26" or "im66" or "im71" or "im74");
        internal bool MobileIdeology=>IdeologyOrder && id[1]!='c' && id is not ("ig26" or "im74");
        internal static IEnumerable<Trial> DoctrineTrials()
        {
            const TrialGroup g=TrialGroup.Ideology;
            const TrialRule r=TrialRule.Encounter;
            const TrialTier m=TrialTier.Mythical;
            yield return new Trial(g,r,m,"im66","The Age of Apostasy","Destroy three broadcasts draining certainty before the last follower of your starting faith converts.",300,3,45);
            yield return new Trial(g,r,m,"im67","The Living Scripture","Survive 30 days. A new commandment takes effect every five days. All earlier commandments remain binding.",350,0,30);
            yield return new Trial(g,r,m,"im71","The False Prophet","Recover evidence at three marked sites before a majority converts. Killing the prophet triggers an uprising.",325,3,45);
            yield return new Trial(g,r,m,"im74","A God Among Men","Protect the chosen companion, keep mood above 70% for 45 consecutive days and hold an ascension ceremony at a magnificent temple.",400,46,60);
        }
    }

    internal sealed partial class TrialState
    {
        internal void ExposeIdeologyOrder()
        {
            switch(id[1])
            {
                case 'f':ExposeBelief();break;
                case 'g':ExposeGrove();break;
                case 'c':ExposeCrusade();break;
                case 'm':ExposeDoctrine();break;
            }
        }
    }

    public sealed partial class RogueRun
    {
        private static bool IdeologyOverlap(string a,string b)=>a switch {
            "im67"=>b is "shop" or "reject" or "mortal" or "rebellion" or "embargo" or "power" or "drugs" or "melee" or "ig28" or "ig29" or "ig30" or "ig31" or "ig34"
                or "sales" or "science" or "mine" or "vegetarian" or "carnivore" or "machinesonly" or "flare",
            "im66"=>b is "if07" or "if09" or "if54",
            "im71"=>b is "if07" or "if09" or "if54" or "solo" or "last",
            "if54"=>b is "if08" or "convert" or "solo" or "last",
            "if08" or "if09" or "if50" or "if51" or "im74" or "if03" or "if04" or "if05"=>b is "solo" or "last",
            "ig28" or "ig29" or "ig30" or "ig31" or "ig34"=>b is "silence" or "power",
            _=>false
        };

        private string IdeologyRequirement(Trial t,Map map)
        {
            if(!ModsConfig.IdeologyActive)return "Requires Ideology";
            if(t.id[1]!='g' && (Find.IdeoManager.classicMode || hero?.Ideo==null))return "Requires an active ideology";
            if(t.Encounter && board.active.Any(a=>Trial.Get(a.id)?.Encounter==true))return "Another Mythical encounter is active";
            if(t.IdeologyCombat && !RaidsEnabled)return "Raids are disabled";
            // The offer screen must never advance the storyteller's random sequence.
            Rand.PushState();
            try
            {
                return t.id[1] switch {
                    'f'=>BeliefRequirement(t,map),
                    'g'=>GroveRequirement(t,map),
                    'c'=>CrusadeRequirement(t,map),
                    _=>DoctrineRequirement(t,map)
                };
            }
            finally { Rand.PopState(); }
        }

        private bool BeginIdeologyOrder(TrialState s,Map map)
        {
            try
            {
                bool ready=s.id[1] switch {
                    'f'=>BeginBelief(s,map),
                    'g'=>BeginGrove(s,map),
                    'c'=>BeginCrusade(s,map),
                    _=>BeginDoctrine(s,map)
                };
                if(ready)return true;
            }
            catch(Exception e){ Log.Error("[Rim Rogue] Unable to start "+s.id+". "+e); }
            EndIdeologyOrder(s);
            Messages.Message("The trial could not start. Your offers are unchanged.",MessageTypeDefOf.RejectInput,false);
            return false;
        }

        private void TickIdeologyOrder(Trial t,TrialState s,Map map)
        {
            if(!ModsConfig.IdeologyActive){FinishTrial(s,false,"Ideology unavailable");return;}
            if(map==null && t.MobileIdeology)map=Find.Maps.FirstOrDefault(m=>m.IsPlayerHome);
            if(map==null && s.id is not ("ic57" or "ic62" or "ic68")){FinishTrial(s,false,"settlement lost");return;}
            try
            {
                switch(s.id[1])
                {
                    case 'f':TickBelief(s,map);break;
                    case 'g':TickGrove(s,map);break;
                    case 'c':TickCrusade(s,map);break;
                    default:TickDoctrine(s,map);break;
                }
            }
            catch(Exception e)
            {
                Log.Error("[Rim Rogue] Error tracking "+s.id+". "+e);
                FinishTrial(s,false,"trial unavailable");
                return;
            }
            if(board.active.Contains(s))EvaluateTrial(t,s);
        }

        private void EndIdeologyOrder(TrialState s)
        {
            try
            {
                switch(s.id[1])
                {
                    case 'f':EndBelief(s);break;
                    case 'g':EndGrove(s);break;
                    case 'c':EndCrusade(s);break;
                    default:EndDoctrine(s);break;
                }
            }
            catch(Exception e){ Log.Error("[Rim Rogue] Error cleaning up "+s.id+". "+e); }
        }

        private string IdeologyDetail(TrialState s)=>s.id[1] switch {
            'f'=>BeliefDetail(s),
            'g'=>GroveDetail(s),
            'c'=>CrusadeDetail(s),
            _=>DoctrineDetail(s)
        };
    }
}
