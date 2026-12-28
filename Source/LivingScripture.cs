using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static string CommandName(string code)=>code switch {
            "trade"=>"No trading", "shop"=>"No Rogue purchases", "meat"=>"No meat",
            "shots"=>"No ranged weapons", "drugs"=>"No recreational drugs",
            "power"=>"No electricity", "lights"=>"No electric lighting",
            "turrets"=>"No automated defenses", "study"=>"No research", "ore"=>"No mining",
            _=>code
        };
        private IEnumerable<string> PossibleCommands(Map map)
        {
            yield return "trade";
            if(MP>0)yield return "shop";
            var adults=People.Where(p=>p.RaceProps.Humanlike && p.DevelopmentalStage.Adult()).ToList();
            if(adults.Any(p=>!p.WorkTagIsDisabled(WorkTags.Violent)))yield return "shots";
            if(!adults.Any(p=>p.Ideo!=null && (FoodUtility.HasMeatEatingRequiredPrecept(p.Ideo) ||
                FoodUtility.HasHumanMeatEatingRequiredPrecept(p.Ideo)) ||
                p.RaceProps.Eats(FoodTypeFlags.Meat) && !p.RaceProps.Eats(FoodTypeFlags.VegetableOrFruit)))
                yield return "meat";
            if(!adults.Any(p=>p.Ideo?.memes.Any(m=>m.defName=="HighLife")==true ||
                p.health.hediffSet.hediffs.Any(h=>h is Hediff_Addiction)))yield return "drugs";
            if(CanWork(SkillDefOf.Mining) && map.listerThings.AllThings.Any(t=>t.def.building?.mineableThing!=null))yield return "ore";
            if(CanWork(SkillDefOf.Intellectual) && (Hooks.CanBankResearch || DefDatabase<ResearchProjectDef>.AllDefs.Any(x=>!x.IsFinished && x.knowledgeCost==0)))
                yield return "study";
            if(UsingPower() && !adults.Any(p=>p.Ideo?.memes.Any(m=>m.defName=="Transhumanist")==true))yield return "power";
            if(ElectricLights())yield return "lights";
            if(Find.Maps.Any(m=>m.IsPlayerHome && m.listerBuildings.allBuildingsColonist.Any(b=>b is Building_Turret)))
                yield return "turrets";
        }

        private static bool ElectricLights()=>Find.Maps.Any(m=>m.IsPlayerHome &&
            m.listerBuildings.allBuildingsColonist.Any(b=>b.TryGetComp<CompPowerTrader>()?.PowerOn==true &&
                b.TryGetComp<CompGlower>()?.Glows==true));

        private List<string> ScripturePlan(Map map)
        {
            var options=PossibleCommands(map).ToList();
            // A complete power ban already covers electric lamps.
            if(options.Contains("power") && options.Contains("lights"))
                options.Remove(Rand.Bool ? "power" : "lights");
            return options;
        }

        private bool BeginScripture(TrialState s,Map map)
        {
            var choices=ScripturePlan(map);
            if(choices.Count<6)return false;
            choices.Shuffle();
            // Wealthier settlements face the most disruptive restrictions earlier.
            s.priorMastery=choices.OrderByDescending(k=>Rand.Value+s.scale*(k is "power" or "shots" or "shop" ? 1 : 0)).Take(6).ToList();
            RevealCommand(s);
            return true;
        }

        private void RevealCommand(TrialState s)
        {
            var code=s.priorMastery[s.milestones.Count];
            s.milestones.Add(code);
            bool shutdown=code is "power" or "lights";
            if(shutdown)s.nextWave=Now+Day;
            string note=shutdown ? " You have one day to switch off affected devices at all home maps." :
                code=="shots" ? " Colonists and controlled mechs must not fire ranged weapons." :
                code=="turrets" ? " No automatic turret may fire." : "";
            Find.LetterStack.ReceiveLetter("The Living Scripture  ·  "+s.milestones.Count+" / 6",
                CommandName(code)+"."+note+" All commandments apply until the end of day 30. Breaking any one fails the trial.\n\n"+
                ScriptureDetail(s),LetterDefOf.NegativeEvent);
        }

        internal bool Commanded(string code)=>Running("im67")?.milestones.Contains(code)==true;
        internal void CheckCommand(string code,string reason)
        {
            if(Commanded(code))TrialViolation("im67",reason);
        }

        private void TickScripture(TrialState s)
        {
            while(s.milestones.Count<6 && Now-s.start>=s.milestones.Count*5*Day)RevealCommand(s);
            if(Now<s.nextWave)return;
            if(s.milestones.Contains("power") && UsingPower())TrialViolation(s.id,"electricity used");
            if(s.milestones.Contains("lights") && ElectricLights())TrialViolation(s.id,"electric lights left on");
        }

        private string ScriptureDetail(TrialState s)
        {
            string after=s.milestones.Count<6 ? "Next in "+TrialClock(s.start+s.milestones.Count*5*Day-Now) : "All six binding";
            if(Now<s.nextWave)after="Shutdown in "+TrialClock(s.nextWave-Now);
            return after+"  ·  "+string.Join(", ",s.milestones.Select(CommandName));
        }
    }
}
