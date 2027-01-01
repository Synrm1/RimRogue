using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private sealed class DevelopmentDay : IExposable
        {
            internal int day;
            internal float colonists,settlement,science;
            public DevelopmentDay() {}
            public void ExposeData()
            {
                Scribe_Values.Look(ref day,"day");
                Scribe_Values.Look(ref colonists,"colonists");
                Scribe_Values.Look(ref settlement,"settlement");
                Scribe_Values.Look(ref science,"science");
            }
        }

        private const int LegacyWindowDays=15, LegacyFullDays=60;
        private List<DevelopmentDay> readings=new List<DevelopmentDay>();
        private string colonistBreakdown,settlementBreakdown,scienceBreakdown,legacyResult;
        private void SaveDevelopment()
        {
            Scribe_Collections.Look(ref readings,"colonyDevelopment",LookMode.Deep);
            Scribe_Values.Look(ref colonistBreakdown,"colonyPeopleDetail");
            Scribe_Values.Look(ref settlementBreakdown,"colonySettlementDetail");
            Scribe_Values.Look(ref scienceBreakdown,"colonyScienceDetail");
            Scribe_Values.Look(ref legacyResult,"colonyLegacyResult");
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                readings??=new List<DevelopmentDay>();
                readings.RemoveAll(d=>d==null);
            }
        }

        private void LoadDevelopment()
        {
            if(wallet==null || memory!=null || hero==null)return;
            LoadScience();
            // On a pre-development save we can only observe the colony as it is now.
            if(readings.Count==0)
                LongEventHandler.ExecuteWhenFinished(()=>{
                    if(Live==this) SampleDevelopment(Colonists());
                });
        }

        // Called from the existing colony tracker. Never measure an empty ship in
        // transit, or let a new map, a menu refresh or a reload add another sample.
        private void SampleDevelopment(List<Pawn> people)
        {
            if(GravshipInFlight || openingPending || memory!=null || hero==null || hero.Dead || started<0)return;
            int day=Math.Max(0,(Now-started)/Day);
            if(readings.Count>0 && readings[readings.Count-1].day>=day)return;
            var today=new DevelopmentDay{day=day};
            // A day-zero reading previews the colony, but never earns MP.
            readings.RemoveAll(r=>r.day==0 || day-r.day>=LegacyWindowDays);
            readings.Add(today);
            today.colonists=ReadScore("Colonists",()=>ColonistScore(people),d=>d.colonists);
            today.settlement=ReadScore("Settlement",()=>SettlementScore(people),d=>d.settlement);
            today.science=ReadScore("Research",ScienceScore,d=>d.science);
        }

        // A broken modded definition should not abort ticking or corrupt unrelated scores.
        private float ReadScore(string name,Func<double> measure,Func<DevelopmentDay,float> previous)
        {
            try
            {
                double score=measure();
                if(!double.IsNaN(score) && !double.IsInfinity(score))return (float)Math.Max(0,score);
                throw new ArithmeticException("Non-finite score");
            }
            catch(Exception e)
            {
                Log.WarningOnce("[Rim Rogue] "+name+" assessment failed. Keeping the previous rating. "+e,
                    ("RimRogue.ColonyLegacy."+name).GetHashCode());
                return readings.Count>1 ? previous(readings[readings.Count-2]) : 0;
            }
        }

        internal sealed class LegacyReport
        {
            internal static readonly string[] Labels={"Colonists","Settlement","Science"};
            private static readonly string[] ranks={
                "Survivors","Encampment","Frontier Settlement","Established Colony",
                "Prosperous Settlement","City-State","Regional Power","Advanced Civilization",
                "Planetary Power","Golden Civilization","Transcendent Civilization"
            };
            internal readonly List<string> people=new List<string>();
            internal int total, projected, day, samples;
            internal readonly double[] scores=new double[3];
            internal readonly int[] awards=new int[3];
            internal string[] details;
            internal double Overall => Math.Round(scores.Average(),1,MidpointRounding.AwayFromZero);
            internal string Rank => ranks[Math.Min(ranks.Length-1,(int)(Overall/10))];
            internal string Title => Rank+"  ·  "+Overall.ToString("0.#")+"%";
            internal double Share => Math.Min(day,LegacyFullDays)/(double)LegacyFullDays;
            internal string ScaleText => day<LegacyFullDays
                ? "Day "+day+" / "+LegacyFullDays+"  ·  "+Share.ToString("0.#%")+" payout"
                : "Day "+day+"  ·  Full payout";
            internal string SurveyText => samples==0 ? "First assessment pending" : day==0 ? "Arrival estimate" :
                samples==1 ? "1 daily assessment" : samples+"-day average";
            internal static string DaysLeft(int ticks)
            {
                int days=Math.Max(1,(int)Math.Ceiling(ticks/(double)Day));
                return days+(days==1 ? " day" : " days");
            }

            internal void Calculate()
            {
                // Carry the fractional part between rows so their sum always
                // matches rounding the whole colony's scaled payout once.
                decimal accumulated=0;
                total=0;
                for(int i=0;i<scores.Length;i++)
                {
                    scores[i]=Math.Round(scores[i],1,MidpointRounding.AwayFromZero);
                    accumulated+=(decimal)scores[i]*5*Math.Min(day,LegacyFullDays);
                    int throughRow=(int)Math.Round(accumulated/LegacyFullDays,MidpointRounding.AwayFromZero);
                    awards[i]=throughRow-total;
                    total=throughRow;
                }
            }
        }

        // Only the archived report credits MP. Previews and summaries use the
        // same observations and do not run a second settlement or research scan.
        internal LegacyReport ProjectLegacy()
        {
            var report=new LegacyReport{
                samples=readings.Count,details=new[]{colonistBreakdown,settlementBreakdown,scienceBreakdown}
            };
            if(readings.Count>0)
            {
                report.day=readings[readings.Count-1].day;
                report.scores[0]=readings.Average(d=>(double)d.colonists);
                report.scores[1]=readings.Average(d=>(double)d.settlement);
                report.scores[2]=readings.Average(d=>(double)d.science);
                report.Calculate();
            }
            report.projected=PreviewMP(report.total);
            return report;
        }
    }
}
