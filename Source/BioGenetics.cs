using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        private static void BioReimplant(Pawn __0,Pawn __1)
        {
            var run=RogueRun.Live;
            if(run?.Running("bt43")!=null){run.NewBloodUser(__0);run.NewBloodUser(__1);}
        }
    }

    public sealed partial class RogueRun
    {
        private static string Design(IEnumerable<GeneDef> genes)=>string.Join("|",genes.Select(g=>g.defName).Distinct().OrderBy(x=>x,StringComparer.Ordinal));
        internal static string Genotype(Pawn p)=>p.genes.UniqueXenotype ? Design(p.genes.GenesListForReading.Select(g=>g.def)) : p.genes.Xenotype?.defName ?? p.genes.XenotypeLabel;
        private static IEnumerable<CompGenepackContainer> BioBanks(Map map)=>BioBuildings(map).Select(b=>b.TryGetComp<CompGenepackContainer>()).Where(c=>c?.PowerOn==true);
        private static IEnumerable<Genepack> BankPacks(Map map)=>BioBanks(map).SelectMany(b=>b.innerContainer.OfType<Genepack>()).Where(p=>p.GeneSet!=null);
        private static class GeneticItems<T> where T:Thing
        {
            internal static readonly List<ThingDef> defs=DefDatabase<ThingDef>.AllDefs.Where(d=>typeof(T).IsAssignableFrom(d.thingClass)).ToList();
        }
        internal static IEnumerable<T> LooseGeneItems<T>(Map map) where T:Thing =>
            GeneticItems<T>.defs.SelectMany(d=>map.listerThings.ThingsOfDef(d)).OfType<T>();
        private static IEnumerable<Genepack> OwnedPacks(Map map)=>map.listerBuildings.allBuildingsColonist
            .Select(b=>b.TryGetComp<CompGenepackContainer>()).Where(c=>c!=null)
            .SelectMany(c=>c.innerContainer.OfType<Genepack>()).Concat(LooseGeneItems<Genepack>(map));
        private static IEnumerable<Genepack> BioPacks(Map map)=>BankPacks(map).Concat(LooseGeneItems<Genepack>(map));
        private static int BankSize(Map map)=>BankPacks(map).SelectMany(p=>p.GeneSet.GenesListForReading).Distinct().Count();
        private static bool ColdBiome(Map map)=>map.Tile.Tile.temperature<12f;
        private static bool SkillGene(GeneDef gene)=>DefDatabase<SkillDef>.AllDefs.Any(skill=>gene.AptitudeFor(skill)>0);
        private static bool CombatGene(GeneDef gene)=>gene.AptitudeFor(SkillDefOf.Melee)>0 || gene.AptitudeFor(SkillDefOf.Shooting)>0 ||
            gene.abilities?.Any(a=>a.verbProperties?.violent==true)==true ||
            gene.statFactors?.Any(v=>ImprovesCombat(v,1))==true || gene.statOffsets?.Any(v=>ImprovesCombat(v,0))==true;
        private static bool ImprovesCombat(StatModifier v,float neutral)=>v.stat?.defName switch {
                "IncomingDamageFactor" or "MeleeCooldownFactor"=>v.value<neutral,
                "MeleeDamageFactor" or "MeleeHitChance" or "MeleeDodgeChance" or "InjuryHealingFactor" or "ShootingAccuracyPawn" or "ArmorRating_Sharp" or "ArmorRating_Blunt"=>v.value>neutral,
                _=>false
            };
        private static bool ThermalGene(GeneDef gene,Map map)=>gene.statOffsets?.Any(v=>ColdBiome(map) ?
            v.stat==StatDefOf.ComfyTemperatureMin && v.value<0 : v.stat==StatDefOf.ComfyTemperatureMax && v.value>0)==true;

        private static bool GeneDesign(int n,int goal,List<GeneDef> genes,Map map)
        {
            int cpx=genes.Sum(g=>g.biostatCpx),met=genes.Sum(g=>g.biostatMet);
            return n switch {
                28=>met==0 && cpx>=goal,
                29=>genes.Count(SkillGene)>=goal,
                30=>genes.Count(CombatGene)>=goal,
                31=>genes.Any(g=>ThermalGene(g,map)),
                32=>cpx>=goal,
                33=>genes.Count(g=>g.biostatArc>0)>=goal,
                34=>genes.Count>0,
                36=>cpx>=goal && met>=0 && genes.Count(g=>g.biostatArc>0)>=2,
                _=>false
            };
        }

        private static int AvailableCapsules(Map map)=>Tech("Archogenetics") &&
            DefDatabase<ThingDef>.GetNamedSilentFail("ArchiteCapsule") is ThingDef capsule ?
            map.listerThings.ThingsOfDef(capsule).Where(t=>!t.IsForbidden(Faction.OfPlayer)).Sum(t=>t.stackCount) : 0;

        // Search real, whole linked packs. The same predicate validates the actual output.
        private static bool BioDesignPossible(Building_GeneAssembler a,int n,int goal)
        {
            int limit=a.MaxComplexity();
            if(n is 28 or 32 or 36 && limit<goal)return false;
            var options=a.GetGenepacks(true,false).Where(p=>p.GeneSet?.Empty==false)
                .Select(p=>p.GeneSet.GenesListForReading).GroupBy(Design).Select(g=>g.First()).ToList();
            int Score(List<GeneDef> gs)=>n switch {
                29=>gs.Count(SkillGene),30=>gs.Count(CombatGene),31=>gs.Count(g=>ThermalGene(g,a.Map)),
                33 or 36=>gs.Count(g=>g.biostatArc>0),_=>gs.Sum(g=>g.biostatCpx)
            };
            options=options.OrderByDescending(Score).ThenByDescending(gs=>gs.Sum(g=>g.biostatMet)).ToList();
            if(n is 29 or 30 or 31 or 33 or 36 && Score(options.SelectMany(x=>x).Distinct().ToList())<(n==36 ? 2 : goal))return false;
            int capsules=AvailableCapsules(a.Map);
            int steps=3000;
            bool Fit(int i,List<GeneDef> genes)
            {
                for(;i<options.Count && --steps>0;i++)
                {
                    var next=genes.Union(options[i]).ToList();
                    if(next.Count==genes.Count || next.Sum(g=>g.biostatCpx)>limit || next.Sum(g=>g.biostatArc)*(n==34 ? goal : 1)>capsules ||
                        next.Any(g=>next.Any(h=>h!=g && g.ConflictsWith(h))))continue;
                    if(next.Sum(g=>g.biostatMet)>=-5 && next.All(g=>g.prerequisite==null || next.Contains(g.prerequisite)) &&
                        GeneDesign(n,goal,next,a.Map) && (n!=31 || a.Map.mapPawns.FreeColonistsSpawned.Any(p=>p.genes!=null &&
                            next.Any(g=>ThermalGene(g,a.Map) && !p.genes.HasActiveGene(g)))))return true;
                    if(next.Count<40 && Fit(i+1,next))return true;
                }
                return false;
            }
            return Fit(0,new List<GeneDef>());
        }

        private static List<XenotypeDef> DonorTypes()=>DefDatabase<XenotypeDef>.AllDefs.Where(x=>
            x.genes?.Any(g=>g.canGenerateInGeneSet && g.biostatArc==0)==true && !x.genes.Any(g=>g.defName=="Deathrest")).ToList();
        private static bool GeneWork(string id)=>id is "bt28" or "bt29" or "bt30" or "bt31" or "bt32" or "bt33" or "bt34" or "bt36" or "bt85";
        internal bool MakingBioGerm=>board.active.Any(s=>GeneWork(s.id));
        private static bool GenesisLab(Building_GeneAssembler a)=>a.ConnectedFacilities.Count(b=>b.TryGetComp<CompGenepackContainer>()?.PowerOn==true)>=2 &&
            a.ConnectedFacilities.Any(b=>b.TryGetComp<CompGenepackContainer>()==null && b.TryGetComp<CompPowerTrader>()?.PowerOn!=false) && a.MaxComplexity()>6;
        private static string BioGeneRequirement(int n,Map map,int goal)
        {
            if(n==26)
            {
                if(!BioBanks(map).Any())return "Requires powered gene storage";
                if(BankSize(map)>=goal)return "Gene collection already complete";
                if(!BioBuildings(map).OfType<Building_GeneExtractor>().Any() &&
                    BioPacks(map).Where(p=>p.GeneSet!=null).SelectMany(p=>p.GeneSet.GenesListForReading).Distinct().Count()<goal)
                    return "Requires an extractor or enough different genes on hand";
                return null;
            }
            if(n is 25 or 27)return BioBuildings(map).OfType<Building_GeneExtractor>().Any() && DonorTypes().Count>=goal ? null : "Requires a powered gene extractor and distinct donor types";
            if(n==85)return Tech("GeneProcessor") && BioBuildings(map).OfType<Building_GeneAssembler>().Any() &&
                GenesisMaterial(6)!=null ? null : "Requires a gene assembler, gene processor research and compatible samples";
            if(!map.mapPawns.FreeColonistsSpawned.Any(p=>p.genes!=null))return "Requires a compatible colonist";
            if(n is 33 or 36 && !Tech("Archogenetics"))return "Requires archogenetics";
            return BioBuildings(map).OfType<Building_GeneAssembler>().Any(a=>BioDesignPossible(a,n,goal)) ? null :
                "Requires a powered assembler, compatible linked packs, enough complexity capacity and any required archite capsules";
        }

        private static void TickBioGenes(TrialState s,Map map,int n)
        {
            if(n==25)
                foreach(var pack in BioPacks(map))
                {
                    if(pack.GeneSet?.Empty!=false || s.recruits.Contains(pack.thingIDNumber))continue;
                    string sig=Design(pack.GeneSet.GenesListForReading);
                    if(!s.milestones.Contains(sig))s.milestones.Add(sig);
                    s.progress=s.milestones.Count;
                }
            if(n==26)s.progress=BankSize(map);
        }

        internal void BioAssembly(Building_GeneAssembler a,Xenogerm germ)
        {
            if(germ.GeneSet==null || a.Faction!=Faction.OfPlayer)return;
            foreach(var s in board.active.Where(s=>GeneWork(s.id)))
            {
                var genes=germ.GeneSet.GenesListForReading;
                int n=BioNumber(s.id);
                if(n==85)
                {
                    if(s.rescued.Count!=2 || !GenesisLab(a) || !genes.Any(g=>s.milestones.Contains("sample/"+g.defName)) ||
                        genes.Sum(g=>g.biostatCpx)<2+TrialWealth.Round(s.scale*4))continue;
                }
                else if(!GeneDesign(n,s.goal,genes,a.Map))continue;
                if(n is 29 or 30 or 36)s.progress=s.goal;
                else
                {
                    s.recruits.Add(germ.thingIDNumber);
                    s.milestones.Add("germ/"+germ.thingIDNumber+"/"+Design(genes));
                }
            }
        }

        internal void BioImplanted(Pawn p,Xenogerm germ,HashSet<GeneDef> before)
        {
            if(!p.IsFreeColonist || p.genes==null || germ?.GeneSet==null)return;
            NewBloodUser(p);
            var genes=germ.GeneSet.GenesListForReading;
            string design=Design(genes);
            if(!genes.All(g=>p.genes.Xenogenes.Any(x=>x.def==g)))return;
            foreach(var s in board.active.Where(s=>GeneWork(s.id)))
            {
                if(s.id=="bt31")
                {
                    if(genes.Any(g=>ThermalGene(g,TrialMap(s)) && p.genes.HasActiveGene(g) && before?.Contains(g)!=true))s.progress=1;
                    continue;
                }
                if(!s.recruits.Contains(germ.thingIDNumber) || !s.milestones.Contains("germ/"+germ.thingIDNumber+"/"+design))continue;
                if(s.id is "bt34" or "bt85")
                {
                    string key="recipient/"+(s.id=="bt34" ? design : "project")+"/";
                    string receipt=key+p.thingIDNumber;
                    if(!s.milestones.Contains(receipt))s.milestones.Add(receipt);
                    s.progress=Math.Max(s.progress,s.milestones.Count(x=>x.StartsWith(key,StringComparison.Ordinal)));
                }
                else s.progress=s.goal;
            }
        }
        internal void NewBloodUser(Pawn p)
        {
            if(Running("bt43") is TrialState s && p?.IsFreeColonist==true && IsSanguophage(p) && !s.recruits.Contains(p.thingIDNumber))
                MarkTrial(s.id,p.GetUniqueLoadID());
        }
    }
}
