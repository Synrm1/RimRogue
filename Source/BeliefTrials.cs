using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal static IEnumerable<Trial> BeliefTrials()
        {
            const TrialGroup g=TrialGroup.Ideology;
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"if01","A Higher Calling","Assign a colonist to an ideological role.",8,1,10);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"if02","Sacred Gathering","Finish a ritual with at least {0}% of local colonists attending.",10,80,15,100);
            yield return new Trial(g,TrialRule.Quantity,TrialTier.Uncommon,"if03","Inspired Preaching","Reassure {0} different colonists. Visiting believers can participate.",15,3,30,5);
            yield return new Trial(g,TrialRule.Quantity,TrialTier.Uncommon,"if04","Guiding Light","Successfully counsel {0} different colonists. Visiting believers can participate.",18,3,45,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"if05","A Moving Speech","Give a leader speech with a positive outcome.",15,1,25);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"if06","Divine Revelation","Achieve the best positive outcome in a ritual.",30,1,30);
            yield return new Trial(g,TrialRule.Hold,TrialTier.Rare,"if07","Unwavering Faith","Keep average certainty above 90% for {0} consecutive days.",35,15,30,25);
            yield return new Trial(g,TrialRule.Quantity,TrialTier.Rare,"if08","Shepherd of Souls","Convert and then recruit {0} prisoners into your faith. Wounded enemies arrive if needed.",40,3,60,6);
            yield return new Trial(g,TrialRule.Hold,TrialTier.Epic,"if09","The Faithful","Keep 10 followers of your largest local faith above 90% certainty for {0} consecutive days. Visitors can help.",75,20,45,35);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"if11","Hallowed Ground","Build an altar or ideogram for your ideology.",8,1,15);
            yield return new Trial(g,TrialRule.Quantity,TrialTier.Uncommon,"if12","House of Worship","Build or improve a dedicated temple to {0} impressiveness.",18,60,20,110);
            yield return new Trial(g,TrialRule.Quantity,TrialTier.Rare,"if14","Holy Artisan","Make {0} religious furnishings or styled artworks ({2}).",35,3,30,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"if16","Divine Architecture","Build or improve a temple to 170 impressiveness with {0} Masterwork or better furnishings.",80,3,55,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"if49","Alms for the Poor","Fulfil the arriving beggars’ request before they leave.",10,1,5);
            yield return new Trial(g,TrialRule.Hold,TrialTier.Uncommon,"if50","Open Doors","Host 3 visiting guests for {0} consecutive days. Give them indoor beds and keep them fed.",20,5,12,10);
            yield return new Trial(g,TrialRule.Hold,TrialTier.Rare,"if51","Religious Tolerance","Maintain 3 different ideologies for {0} consecutive days. Visitors can help.",35,15,30,25);
            yield return new Trial(g,TrialRule.Quantity,TrialTier.Rare,"if52","Mercy Above All","Capture, treat and release {0} different enemy combatants. Wounded enemies will arrive.",40,5,25,9);
            yield return new Trial(g,TrialRule.Hold,TrialTier.Epic,"if54","Common Ground","Maintain 4 ideologies for {0} consecutive days without conversion attempts or social fights. Visitors can help.",80,20,45,35);
        }
    }

    internal sealed partial class TrialState
    {
        internal Ideo belief;
        internal Quest alms;
        internal void ExposeBelief()
        {
            Scribe_References.Look(ref belief,"trialBelief");
            Scribe_References.Look(ref alms,"almsRequest");
            ExposeGuests();
        }
    }

    public sealed partial class RogueRun
    {
        private static bool Believer(Pawn p)=>p?.IsFreeColonist==true && !p.Dead && p.Ideo!=null;
        private static QuestScriptDef AlmsQuest=>DefDatabase<QuestScriptDef>.GetNamedSilentFail("Beggars");
        private static Slate AlmsSlate(Map map,double scale)
        {
            var slate=new Slate();
            slate.Set("map",map);
            slate.Set("points",150f+(float)(900*scale*scale));
            return slate;
        }

        private string BeliefRequirement(Trial t,Map map)
        {
            var faith=hero.Ideo;
            var team=map.mapPawns.FreeColonistsSpawned.Where(Believer).ToList();
            int count=t.Target(TrialScale);
            switch(t.id)
            {
                case "if01":
                    return team.Any(p=>!p.IsQuestLodger() && !p.Downed && p.Ideo.RolesListForReading.Any(role=>
                        role.Active && role.RequirementsMet(p) && p.Ideo.GetRole(p)!=role)) ? null : "Requires an eligible colonist and an active role";
                case "if02": case "if06":
                    var rituals=faith.GetAllPreceptsOfType<Precept_Ritual>().Where(r=>!r.def.isNonIdeoRitual &&
                        r.behavior!=null && (r.behavior.def?.RequiredRoles().Sum(x=>x.MinCount)??0)<=team.Count);
                    return rituals.Any(r=>r.outcomeEffect is RitualOutcomeEffectWorker_FromQuality &&
                        r.outcomeEffect.def.outcomeChances?.Any(o=>o.Positive)==true && (r.canBeAnytime ||
                        !r.IsDateTriggered && r.def.sourceAbilityDef!=null && team.Any(p=>p.abilities?.AllAbilitiesForReading.Any(a=>a.def==r.def.sourceAbilityDef)==true))) ?
                        null : "Requires a performable ritual with a positive outcome";
                case "if03": case "if04": case "if05": case "if08": case "if09": case "if50": case "if51": case "if52": case "if54":
                    return BeliefVisitorRequirement(t,map,team,count);
                case "if11": case "if12": case "if14": case "if16":
                    return FaithBuildingRequirement(t,map,faith,count);
                case "if49":
                    return AlmsQuest!=null && map.Tile.Layer==Find.WorldGrid.Surface && !map.Biome.inVacuum &&
                        AlmsQuest.CanRun(AlmsSlate(map,TrialScale),map) ? null : "Requires a safe visit and suitable supplies for the beggars";
                default:return team.Count>0 ? null : "Requires a colonist with an ideology";
            }
        }

        private bool BeginBelief(TrialState s,Map map)
        {
            s.belief=hero.Ideo;
            if(s.id=="if49")
            {
                s.alms=QuestUtility.GenerateQuestAndMakeAvailable(AlmsQuest,AlmsSlate(map,s.scale));
                if(s.alms==null)return false;
                QuestUtility.SendLetterQuestAvailable(s.alms);
            }
            if(s.id is "if03" or "if04" or "if05" or "if08" or "if09" or "if50" or "if51" or "if52" or "if54")
                return BeginBeliefVisit(s,map);
            return true;
        }

        private void TrackFaithDays(TrialState s,bool eligible)
        {
            if(!eligible)s.holdSince=-1;
            else if(s.holdSince<0)s.holdSince=Now;
            s.progress=s.holdSince<0 ? 0 : (Now-s.holdSince)/(float)Day;
        }

        private void TickBelief(TrialState s,Map map)
        {
            if(s.guestQuest!=null && s.guestQuest.State!=QuestState.Ongoing)
            {FinishTrial(s,false,"the visiting party has departed");return;}
            switch(s.id)
            {
                case "if07":
                    var followers=People.Where(p=>Believer(p) && !p.IsQuestLodger()).ToList();
                    TrackFaithDays(s,followers.Count>0 && followers.Average(p=>p.ideo.Certainty)>.9f);break;
                case "if09":TrackFaithDays(s,People.Count(p=>Believer(p) && p.Ideo==s.belief && p.ideo.Certainty>.9f)>=10);break;
                case "if12": case "if16":CheckTemple(s);break;
                case "if49":
                    if(s.alms?.State==QuestState.EndedSuccess)s.progress=1;
                    else if(s.alms==null || s.alms.State!=QuestState.Ongoing && s.alms.State!=QuestState.NotYetAccepted)
                        FinishTrial(s,false,"the request was not fulfilled");
                    break;
                case "if50":CheckBeliefVisitors(s,map);break;
                case "if51": case "if54":TrackFaithDays(s,People.Where(Believer).Select(p=>p.Ideo).Distinct().Count()>=(s.id=="if51"?3:4));break;
            }
        }
        private void EndBelief(TrialState s)
        {
            if(s.guestQuest!=null)EndGuests(s);
        }

        private string BeliefDetail(TrialState s)=>s.id switch {
            "if02"=>"Best attendance   "+s.progress+"%",
            "if03" or "if04" when s.guestQuest!=null=>"Temporary visiting believers count as targets",
            "if05" when s.guestQuest!=null=>"Visiting believers have arrived for the speech",
            "if07"=>"Average certainty   "+People.Where(p=>Believer(p) && !p.IsQuestLodger()).Select(p=>p.ideo.Certainty).DefaultIfEmpty().Average().ToString("P1"),
            "if08"=>s.recruits.Count+" converted in prison   ·   "+s.milestones.Count+" recruited",
            "if09"=>People.Count(p=>Believer(p) && p.Ideo==s.belief && p.ideo.Certainty>.9f)+" / 10 devout followers of "+s.belief?.name,
            "if12"=>"Best temple   "+s.progress+" impressiveness",
            "if16"=>"Best temple   "+s.linkBaseline+" impressiveness   ·   "+s.progress+" qualifying furnishings",
            "if49"=>"Complete the request   ·   "+s.alms?.name,
            "if50"=>"Keep all visitors fed in the settlement with an indoor bed each",
            "if51" or "if54"=>People.Where(Believer).Select(p=>p.Ideo).Distinct().Count()+" ideologies represented",
            "if52"=>s.recruits.Count+" captured   ·   "+s.rescued.Count+" treated   ·   "+s.milestones.Count+" released",
            _=>null
        };
    }
}
