using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static bool BioOverlap(string a,string b)=>a switch {
            "bt12"=>b is "delegate" or "build" or "mine" or "ig32" or "im67" or "bt60" or "bt41" || Trial.Get(b)?.group==TrialGroup.Production,
            "bt53"=>b is "bt57" or "bt69" or "bt84",
            "bt57"=>b=="bt84",
            "bt76"=>b is "bt11" or "bt12" or "bt53",
            "bt77"=>b is "recruits" or "refuge" or "shepherd" or "if54",
            "bt74" or "bt80"=>b is "night" or "apocalypse" or "longwinter" or "bt47" or "bt78" or "bt74" or "bt80",
            _ when a.StartsWith("bt") && a.Length==4 && BioVisit(BioNumber(a))=>b is "solo" or "last",
            _=>false
        };
        private static int BioNumber(string id)=>(id[2]-'0')*10+id[3]-'0';
        private static IEnumerable<Building> BioBuildings(Map map)=>map.listerBuildings.allBuildingsColonist.Where(UsableDevice);
        private static bool BioSiteTrial(string id)=>id is "bt45" or "bt76" or "bt77" or "bt80" or "bt82" or "bt84" or "bt85" or "bt86";
        private static bool BioRaid(int n)=>n>=16 && n<=23 || n>=67 && n<=74;
        private static bool BioVisit(int n)=>n is 25 or 27 or 28 or 31 or 32 or 33 or 34 or 38 or 43 or 44 or 46 or 60 or 63 or 66 or 85;
        private static bool IsBioGuest(Pawn p)=>Live?.board.active.Any(s=>s.bioGuests.Contains(p))==true;
        private string BioRequirement(Trial t,Map map)
        {
            if(!ModsConfig.BiotechActive)return "Requires Biotech";
            if(t.Encounter && board.active.Any(s=>Trial.Get(s.id)?.Encounter==true))return "Another Mythical encounter is active";
            if(t.BioCombat && !RaidsEnabled)return "Requires hostile threats";
            int n=BioNumber(t.id),goal=t.Target(TrialScale);
            Rand.PushState();
            try
            {
                if(t.BioCombat && BioForceRequirement(n,map,goal) is string combat)return combat;
                if(BioSiteTrial(t.id) && BioSiteRequirement(t,map,goal) is string site)return site;
                if(BioVisit(n) && (!RCellFinder.TryFindRandomPawnEntryCell(out _,map,0) || Faction.OfAncients==null))return "Requires an entry point for visitors";
                if(n is 74 or 80 && map.gameConditionManager.ConditionIsActive(GameConditionDefOf.Eclipse))return "Wait for the eclipse to end";
                if(n is 47 or 78 && (map.Tile.LayerDef.isSpace || map.gameConditionManager.ConditionIsActive(GameConditionDefOf.Eclipse)))return "Requires a surface settlement with daylight";
                if(n is 53 or 57 or 69 or 84 && map.pollutionGrid?.AllPollutableCells.Count is not >0)return "Requires pollutable terrain";
                if(n==57 && map.pollutionGrid.TotalPollutionPercent>.5f)return "Reduce pollution below 50%";
                if(n<=12 || n is 53 or 54 or 76)return BioMechRequirement(n,map,goal,t.Days(TrialScale));
                if(n>=25 && n<=36 || n==85)return BioGeneRequirement(n,map,goal);
                if(n>=38 && n<=46 || n>=59 && n<=66)return BioCareRequirement(n,map,goal);
                if(n is 75 or 77 or 82 && !map.mapPawns.FreeColonistsSpawned.Any(p=>p.genes!=null))return "Requires a colonist with genes";
                return null;
            }
            catch(Exception ex)
            {
                Log.WarningOnce("[Rim Rogue] Checking "+t.id+" failed. "+ex,GenText.StableStringHash(t.id));
                return "Incompatible Biotech definitions";
            }
            finally { Rand.PopState(); }
        }

        private bool BeginBio(TrialState s,Map map)
        {
            int n=BioNumber(s.id);
            try
            {
                if(SetupBio(s,map,n))return true;
            }
            catch(Exception ex){ Log.Warning("[Rim Rogue] Could not start "+s.id+". "+ex); }
            EndBio(s);
            Messages.Message("Biotech trial unavailable. Your offers are unchanged.",MessageTypeDefOf.RejectInput,false);
            return false;
        }

        private bool SetupBio(TrialState s,Map map,int n)
        {
            s.bioLast=Now;
            s.bioNext=Now+Day;
            if(n is 74 or 80)BioCondition(s,map,GameConditionDefOf.Eclipse,TrialTime(s)+500);
            if(BioSiteTrial(s.id) && !OpenBioSites(s,map,n))return false;
            if(BioVisit(n) && !InviteBioGuests(s,map,n))return false;
            if(n==6)s.bioBaseline=Bandwidth();
            if(n==7)SupplyWrecks(s,map);
            if(n==53)s.bioBaseline=map.pollutionGrid.TotalPollution;
            if(n==54)BioSupply(map,ThingDefOf.Wastepack,s.goal);
            if(n==25)s.recruits.AddRange(Find.Maps.SelectMany(OwnedPacks).Select(p=>p.thingIDNumber));
            if(n==41)s.recruits.AddRange(map.listerBuildings.allBuildingsColonist.Where(b=>b.TryGetComp<CompDeathrestBindable>()!=null).Select(b=>b.thingIDNumber));
            if(n==43)s.recruits.AddRange(People.Where(IsSanguophage).Select(p=>p.thingIDNumber));
            if(n==69)SpreadBioPollution(s,map,1);
            if(n is 75 or 77)s.bioNext=Now+5*Day;
            if(n==82)s.bioNext=Now+10*Day;
            if(n==44)s.bioNext=Now+Day;
            if(n is 76 or 80 or 85)s.bioNext=Now+BioInterval(s)*Day;
            if(n==86 || BioRaid(n))return SendBioWave(s,map,n);
            return true;
        }

        private static void BioCondition(TrialState s,Map map,GameConditionDef def,int duration)
        {
            var effect=GameConditionMaker.MakeCondition(def,duration);
            s.conditions.Add(effect.uniqueID);
            map.gameConditionManager.RegisterCondition(effect);
        }

        private static int BioInterval(TrialState s)=>5-TrialWealth.Round(2*s.scale);
        private void BioHold(TrialState s,bool met)
        {
            if(!met)s.holdSince=-1;
            else if(s.holdSince<0)s.holdSince=Now;
            s.progress=s.holdSince<0 ? 0 : (Now-s.holdSince)/(float)Day;
        }

        private void TickBio(Trial t,TrialState s,Map map)
        {
            if(!ModsConfig.BiotechActive || map==null){FinishTrial(s,false,"Biotech or home unavailable");return;}
            int n=BioNumber(s.id);
            try
            {
                if(s.bioGuests.Any(p=>p==null || p.Dead || p.Destroyed || p.Faction!=Faction.OfPlayer || p.MapHeld!=map))
                {FinishTrial(s,false,"a visitor was lost");return;}
                if(n is 74 or 80 && !EffectsActive(map,s) && TrialTime(s)>0)
                {
                    s.conditions.Clear();
                    BioCondition(s,map,GameConditionDefOf.Eclipse,TrialTime(s)+500);
                }
                if(BioRaid(n))TickBioWave(s,map,n);
                else if(n<=12 || n is 53 or 54)TickBioMechs(s,map,n);
                else if(n>=25 && n<=36)TickBioGenes(s,map,n);
                else if(n>=38 && n<=46 || n>=59 && n<=66)TickBioCare(s,map,n);
                else TickBioStory(s,map,n);
                if(!board.active.Contains(s))return;
                if(BioSiteTrial(s.id))TrackBioSites(s);
                if(!board.active.Contains(s))return;
                if(t.BioTimed && n!=46)s.progress=(Now-s.start)/(float)Day;
                if(n==85 && s.progress>=s.goal && AttackersRemain(map,s))
                {
                    if(TrialTime(s)<=0)FinishTrial(s,false,"rivals still attacking");
                    return;
                }
                EvaluateTrial(t,s);
            }
            catch(Exception e)
            {
                Log.Error("[Rim Rogue] Error tracking "+s.id+". "+e);
                FinishTrial(s,false,"Biotech objective unavailable");
            }
        }

        private void EndBio(TrialState s)
        {
            foreach(var gene in s.mutations.ToList())
                if(gene?.pawn?.genes?.Xenogenes.Contains(gene)==true)gene.pawn.genes.RemoveGene(gene);
            s.mutations.Clear();
            if(s.id is "bt47" or "bt77")
                foreach(var p in People.Concat(PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_PrisonersOfColony)
                    .Concat(s.bioGuests).Concat(s.exposedPawns).Append(hero).Where(p=>p?.health!=null).Distinct())
                    ClearBioEffect(p,s.id=="bt47" ? "RimRogue_SunWeakness" : "RimRogue_GenePlague");
            EndConditions(s);
            EndWar(s);
            foreach(var guest in s.bioGuests.ToArray())
            {
                if(guest!=null && !guest.Spawned && guest.ParentHolder is Building_GeneExtractor extractor &&
                    extractor.innerContainer.Contains(guest) && extractor.Spawned)
                    extractor.innerContainer.TryDrop(guest,extractor.InteractionCell,extractor.Map,ThingPlaceMode.Near,out _);
                ReleaseVisitor(guest,s.bioGuests);
            }
            s.bioGuests.Clear();
            if(s.id=="bt76" && s.progress>=s.goal)RestoreBioMechs(s);
            foreach(var f in s.factories)if(f?.Spawned==true)f.Destroy();
        }

        private string BioDetail(TrialState s)
        {
            int n=BioNumber(s.id);
            if(n==86)return new[]{"I · Repel the scouts","II · Defeat the bosses","III · Destroy the factories","IV · Destroy the intelligence"}[Math.Min(3,s.bioStage)];
            if(n==85)return "Lab samples "+s.rescued.Count+" / 2 · Use a sampled gene and at least "+(2+TrialWealth.Round(s.scale*4))+" complexity per design.";
            if(n==77 && s.progress>=3)return "Cure synthesized · Hold quarantine until day 60.";
            if(n==82 && s.bioStage==0)return "Generations defeated "+s.wave+" · Next attack in "+TrialClock(s.bioNext-Now);
            if(n==80)return "Strongholds cleared "+s.rescued.Count+" / "+s.goal+" · Defeat each hunting party to reveal the next.";
            if(BioSiteTrial(s.id))return "Targets · "+string.Join(", ",s.warSites.Where(i=>!s.rescued.Contains(i)).Select(i=>WarSite(i)?.LabelCap.ToString()));
            if(BioRaid(n))return "Waves sent "+s.wave+" / "+s.goal+" · "+s.raiders.Count(p=>p?.Spawned==true && !p.DeadOrDowned)+" active attackers";
            if(n is 44 or 46 or 66)return "Guests "+s.bioGuests.Count+" · Attacks launched "+s.wave;
            if(n==31)return ColdBiome(TrialMap(s)) ? "Implant a gene reducing minimum comfortable temperature." : "Implant a gene raising maximum comfortable temperature.";
            if(n==75)return "Mutation cycles "+s.wave+" · All trial mutations are temporary.";
            if(n==2)return s.recruits.Count+" depleted mechs awaiting a full recharge";
            return null;
        }
    }
}
