using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    // No pawn references leave this world. The archive stores only readable text.
    internal sealed class LegacyMember : IExposable
    {
        internal int id, tenure, kills, rescues, masterpieces;
        internal bool died, raisedChild, specialist, mechanitor, psychic, recruited;
        internal string name, role, relation;

        public LegacyMember() {}
        public void ExposeData()
        {
            Scribe_Values.Look(ref id,"id");
            Scribe_Values.Look(ref tenure,"tenure");
            Scribe_Values.Look(ref kills,"kills");
            Scribe_Values.Look(ref rescues,"rescues");
            Scribe_Values.Look(ref masterpieces,"masterpieces");
            Scribe_Values.Look(ref died,"died");
            Scribe_Values.Look(ref raisedChild,"raisedChild");
            Scribe_Values.Look(ref specialist,"specialist");
            Scribe_Values.Look(ref mechanitor,"mechanitor");
            Scribe_Values.Look(ref psychic,"psychic");
            Scribe_Values.Look(ref recruited,"recruited");
            Scribe_Values.Look(ref name,"name");
            Scribe_Values.Look(ref role,"role");
            Scribe_Values.Look(ref relation,"relation");
        }
    }

    public sealed partial class RogueRun
    {
        private Dictionary<int,int> joined=new Dictionary<int,int>();
        private HashSet<int> young=new HashSet<int>(), bornHere=new HashSet<int>(), raisedHere=new HashSet<int>();
        private int lossCount, peakPopulation, lastRosterHour=-1;
        private HashSet<int> friendsAtDeath;
        private List<LegacyMember> companions=new List<LegacyMember>();
        private readonly Dictionary<int,LegacyMember> roster=new Dictionary<int,LegacyMember>();
        internal int RecruitsThisLife => companions.Count(m=>m.recruited);
        internal int LossesThisLife => lossCount;
        internal int PeakPopulation => Math.Max(1,peakPopulation);

        private void SaveColony()
        {
            Scribe_Collections.Look(ref joined,"memberSince",LookMode.Value,LookMode.Value);
            Scribe_Collections.Look(ref young,"youngColonists",LookMode.Value);
            Scribe_Collections.Look(ref bornHere,"bornHere",LookMode.Value);
            Scribe_Collections.Look(ref raisedHere,"raisedHere",LookMode.Value);
            Scribe_Values.Look(ref lossCount,"legacyLosses");
            Scribe_Values.Look(ref peakPopulation,"legacyPeak");
            Scribe_Values.Look(ref lastRosterHour,"legacyRosterHour",-1);
            Scribe_Collections.Look(ref companions,"legacyCompanions",LookMode.Deep);
            if(Scribe.mode!=LoadSaveMode.PostLoadInit)return;
            joined??=new Dictionary<int,int>();
            young??=new HashSet<int>(); bornHere??=new HashSet<int>(); raisedHere??=new HashSet<int>();
            companions??=new List<LegacyMember>();
            roster.Clear();
            foreach(var m in companions)roster[m.id]=m;
        }

        internal bool Companion(Pawn p) => p!=null && p!=hero && p.IsFreeColonist &&
            PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists_NoLodgers.Contains(p);

        internal void ColonyBirth(Pawn baby)
        {
            if(baby.RaceProps.Humanlike && baby.Faction==Faction.OfPlayer && !baby.IsSlave && !baby.IsPrisoner)
                bornHere.Add(baby.thingIDNumber);
        }

        private bool CloseFriend(Pawn p) => p!=hero && p.relations!=null && hero.relations!=null &&
            hero.relations.OpinionOf(p)>=75 && p.relations.OpinionOf(hero)>=75;
        internal void RememberFriends() => friendsAtDeath=new HashSet<int>(Colonists().Where(CloseFriend).Select(p=>p.thingIDNumber));

        private LegacyMember Member(Pawn p)
        {
            int id=p.thingIDNumber;
            if(roster.TryGetValue(id,out var m))return m;
            int since=joined.TryGetValue(id,out int tick) ? tick : Now;
            m=new LegacyMember{id=id,name=p.LabelShortCap,role="Colonist",relation="Companion",
                recruited=since-started>250 && !bornHere.Contains(id)};
            companions.Add(m);
            roster[id]=m;
            return m;
        }

        internal void CompanionDied(Pawn pawn)
        {
            var m=Member(pawn);
            m.died=true;
            lossCount++;
            Leave(m.id);
            TrialViolation("shepherd","a colonist died");
        }

        private void Leave(int id)
        {
            if(roster.TryGetValue(id,out var m) && joined.TryGetValue(id,out int since))
                m.tenure+=Math.Max(0,Now-since);
            joined.Remove(id);
            young.Remove(id);
        }

        internal void LegacyKill(Pawn victim,DamageInfo? damage)
        {
            if(damage?.Instigator is Pawn killer && victim!=killer &&
                (victim.Faction?.HostileTo(Faction.OfPlayer)==true || victim.HostileTo(Faction.OfPlayer)) &&
                Companion(killer)) Member(killer).kills++;
        }
        internal void LegacyRescue(Pawn rescuer,Pawn target)
        {
            if(target==hero && target!=null && !target.Dead && target.Downed && Companion(rescuer))
                Member(rescuer).rescues++;
        }
        internal void LegacyCraft(Pawn maker,Thing item)
        {
            if(item is MinifiedThing minified) item=minified.InnerThing;
            if(item!=null && item.TryGetQuality(out var grade) && grade==QualityCategory.Legendary &&
                Companion(maker))Member(maker).masterpieces++;
        }

        private void RememberMember(Pawn pawn,LegacyMember m)
        {
            m.name=pawn.LabelShortCap;
            m.died=false;
            var best=pawn.skills?.skills.Where(s=>!s.TotallyDisabled).OrderByDescending(s=>s.Level).FirstOrDefault();
            if(best!=null)
            {
                m.role=best.def.LabelCap+" "+best.Level;
                if(best.Level>=20)m.specialist=true;
            }
            if(ModsConfig.BiotechActive && MechanitorUtility.IsMechanitor(pawn)) m.mechanitor=true;
            if(ModsConfig.RoyaltyActive && pawn.GetPsylinkLevel()>=6)m.psychic=true;
            if(hero.Dead)return;
            bool Related(PawnRelationDef def)=>pawn.relations?.DirectRelationExists(def,hero)==true;
            m.relation=Related(PawnRelationDefOf.Spouse) ? "Spouse" :
                LovePartnerRelationUtility.LovePartnerRelationExists(pawn,hero) ? "Partner" :
                Related(PawnRelationDefOf.Parent) ? "Child" :
                hero.relations?.DirectRelationExists(PawnRelationDefOf.Parent,pawn)==true ? "Parent" :
                CloseFriend(pawn) ? "Close friend" : "Companion";
        }

        // Scratch IDs only. Rebuild from the live roster for every check so a
        // departure, rescue or caravan transfer in this tick is never missed.
        private readonly HashSet<int> rosterIds=new HashSet<int>();
        private readonly List<int> departedIds=new List<int>();
        private void CollectRosterIds(List<Pawn> group)
        {
            rosterIds.Clear();
            foreach(var p in group) rosterIds.Add(p.thingIDNumber);
        }

        private void TrackColony()
        {
            // Passengers can briefly disappear from PawnsFinder during a map transfer.
            if(GravshipInFlight)return;
            var group=Colonists();
            peakPopulation=Math.Max(peakPopulation,group.Count);
            CollectRosterIds(group);
            departedIds.Clear();
            foreach(int id in joined.Keys)
                if(!rosterIds.Contains(id)) departedIds.Add(id);
            foreach(int id in departedIds) Leave(id);
            int hour=(Now-started)/GenDate.TicksPerHour;
            bool sample=hour!=lastRosterHour;
            lastRosterHour=hour;
            foreach(var p in group)
            {
                int id=p.thingIDNumber;
                bool arrived=!joined.ContainsKey(id);
                if(arrived)joined[id]=Now-started<=250 ? started : Now;
                if(p==hero)continue;
                var m=Member(p);
                if(arrived || sample) RememberMember(p,m);

                if(!ModsConfig.BiotechActive)continue;
                if(!p.DevelopmentalStage.Adult()) young.Add(id);
                else if(young.Remove(id) && raisedHere.Add(id))
                {
                    TrialCount("generation",1);
                    foreach(var parent in group)
                        if(parent!=hero && (p.GetFather()==parent || p.GetMother()==parent))
                            Member(parent).raisedChild=true;
                }
            }
            SampleDevelopment(group);
        }

        // Accomplishments stay in the memorial. Only the colony ratings pay MP.
        internal void AppendMemorial(LegacyReport report)
        {
            var current=Colonists().Where(p=>p!=hero).ToDictionary(p=>p.thingIDNumber);
            foreach(var m in companions)
            {
                int ticks=0;
                bool present=current.TryGetValue(m.id,out var p);
                if(present && joined.TryGetValue(m.id,out int since)) ticks=Math.Max(0,Now-since);
                string status=m.died ? "Died" : present ? "In colony" : "Left";
                string line=m.name+"  ·  "+m.role+"  ·  "+m.relation+"  ·  "+((ticks+m.tenure)/(double)Day).ToString("0.#")+" days  ·  "+status;
                var story=new List<string>();
                if(m.specialist) story.Add("Reached skill level 20");
                if(m.mechanitor) story.Add("Mechanitor");
                if(m.psychic) story.Add("Psylink level 6");
                if(m.raisedChild) story.Add("Raised a child");
                if(bornHere.Contains(m.id)) story.Add(raisedHere.Contains(m.id)?"Born and raised here":"Born here");
                if(present)
                {
                    if((hero.Dead ? friendsAtDeath?.Contains(m.id)==true : CloseFriend(p)) && m.relation!="Close friend")
                        story.Add("Close friend");
                    if(p.relations!=null)
                        foreach(var link in p.relations.DirectRelations)
                            if(link.def==PawnRelationDefOf.Spouse && current.ContainsKey(link.otherPawn.thingIDNumber))
                                story.Add("Married to "+link.otherPawn.LabelShortCap);
                }
                if(m.rescues>0) story.Add("Rescued the protagonist "+m.rescues+"×");
                if(m.masterpieces>0) story.Add("Legendary crafts "+m.masterpieces);
                if(m.kills>0) story.Add("Hostile kills "+m.kills);
                if(story.Count>0) line+="\n"+string.Join("  ·  ",story);
                report.people.Add(line);
            }
        }

        private string ColonyLegacy()
        {
            TrackColony();
            foreach(var p in Colonists().Where(p=>p!=hero))RememberMember(p,Member(p));
            var report=ProjectLegacy();
            AppendMemorial(report);
            int paid=EarnMP(report.total);
            legacyResult=report.Title+"  ·  +"+paid.ToString("N0")+" permanent MP";
            string details="Peak population  "+PeakPopulation+"  ·  Recruited  "+RecruitsThisLife+"  ·  Lost  "+LossesThisLife+
                "\n"+report.SurveyText+"  ·  "+report.ScaleText;
            for(int i=0;i<report.scores.Length;i++)
                details+="\n"+LegacyReport.Labels[i]+"  "+report.scores[i].ToString("0.#")+"%  ·  +"+report.awards[i]+" base permanent MP";
            if(paid>report.total) details+="\nEarnings bonuses  +"+(paid-report.total)+" permanent MP";
            if(report.people.Count>0)details+="\n\nCompanions remembered\n"+string.Join("\n\n",report.people);
            return "  ·  "+report.Title+"  ·  Legacy +"+paid+" permanent MP\n"+details;
        }
    }
}
