using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private static XenotypeDef BloodType=>DefDatabase<XenotypeDef>.GetNamedSilentFail("Sanguophage") ??
            DefDatabase<XenotypeDef>.AllDefs.FirstOrDefault(x=>x.genes.Any(g=>typeof(Gene_Hemogen).IsAssignableFrom(g.geneClass)) &&
                x.genes.Any(g=>typeof(Gene_Deathrest).IsAssignableFrom(g.geneClass)));
        private static XenotypeDef AssaultType(int n)=>n switch {
            67=>DefDatabase<XenotypeDef>.GetNamedSilentFail("Neanderthal"),
            68=>DefDatabase<XenotypeDef>.GetNamedSilentFail("Impid"),
            69=>DefDatabase<XenotypeDef>.GetNamedSilentFail("Waster"),
            70=>DefDatabase<XenotypeDef>.GetNamedSilentFail("Hussar"),
            71=>DefDatabase<XenotypeDef>.GetNamedSilentFail("Dirtmole"),
            74 or 80=>BloodType,
            _=>XenotypeDefOf.Baseliner
        };
        private static PawnKindDef MechKind(string key)=>DefDatabase<PawnKindDef>.GetNamedSilentFail("Mech_"+key);
        private static IEnumerable<PawnKindDef> BioBosses()=>DefDatabase<BossgroupDef>.AllDefs
            .Select(d=>d.boss?.kindDef).Where(k=>k?.RaceProps.IsMechanoid==true && k.combatPower>0).Distinct();
        private static PawnKindDef[] Formation(int n)=>n switch {
            16=>new[]{MechKind("Scyther")},
            17=>new[]{MechKind("Pikeman"),MechKind("Lancer")},
            18=>new[]{MechKind("CentipedeBlaster")??MechKind("CentipedeGunner"),MechKind("Legionary")},
            19=>new[]{MechKind("Militor")},
            23=>new[]{"Diabolus","Warqueen","Apocriton"}.Select(key=>DefDatabase<BossgroupDef>.GetNamedSilentFail(key)?.boss?.kindDef ?? MechKind(key)).ToArray(),
            _=>new[]{MechKind("Militor"),MechKind("Scyther"),MechKind("Pikeman")}
        };
        private static string WeaponFor(int n,int i)=>n switch {
            67=>"MeleeWeapon_LongSword",68=>i%2==0 ? "Gun_IncendiaryLauncher" : "Weapon_GrenadeMolotov",
            69=>i%2==0 ? "Gun_ToxbombLauncher" : "Weapon_GrenadeTox",70=>"Gun_ChargeRifle",
            71=>"MeleeWeapon_BreachAxe",73 or 74=>"MeleeWeapon_LongSword",_=>"Gun_AssaultRifle"
        };
        private static string BioForceRequirement(int n,Map map,int goal)
        {
            if(!RCellFinder.TryFindRandomPawnEntryCell(out _,map,0))return "No reachable attack route";
            if(n<=23 || n is 76 or 86)
            {
                if(FinderMechFaction()==null || Formation(n).Any(k=>k?.RaceProps.IsMechanoid!=true || k.combatPower<=0))
                    return "Requires a hostile mechanoid faction and compatible combat mechs";
                if(n==86 && (!BioBosses().Any() || FleetDef("BioFactory")==null || !HasEffect("RimRogue_MachineGod")))return "Requires mechanoid boss groups and factories";
                if(n is 23 or 86 && !Tech("HighMechtech") && TrialThreatAt(map)<1000)return "Requires high mechtech or 1,000 threat points";
                return null;
            }
            if(Faction.OfAncientsHostile==null || SpecialistKind("industrial")==null || SpecialistKind("shieldwall")==null)return "Requires human combatants";
            if((n is 70 or 73 || n==72 && goal>=4) && !HasEffect("GoJuiceHigh"))return "Requires go-juice";
            if((n is 45 or 80) && BloodType==null)return "Requires a sanguophage xenotype";
            foreach(int squad in n==72 ? Enumerable.Range(67,goal) : new[]{n})
            {
                if(AssaultType(squad)==null)return "Required xenotype unavailable";
                if(Enumerable.Range(0,2).Any(i=>DefDatabase<ThingDef>.GetNamedSilentFail(WeaponFor(squad,i))==null))return "Required weapons unavailable";
            }
            if(n is 73 or 82 && EliteGenes.Any(k=>DefDatabase<GeneDef>.GetNamedSilentFail(k)==null))return "Requires combat enhancement genes";
            return null;
        }

        private static readonly string[] EliteGenes={"MeleeDamage_Strong","MoveSpeed_VeryQuick","WoundHealing_SuperFast","Robust"};
        private static void EnhanceBio(Pawn p,int count)
        {
            if(p.genes==null)return;
            foreach(var key in EliteGenes.Take(count))
                if(DefDatabase<GeneDef>.GetNamedSilentFail(key) is GeneDef g && !p.genes.HasActiveGene(g))p.genes.AddGene(g,true);
        }
        private static Pawn BioSoldier(Map map,Faction faction,int n,int index)
        {
            var kind=SpecialistKind(n is 67 or 71 or 73 or 74 ? "shieldwall" : "industrial");
            var p=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,faction,tile:map.Tile,forceGenerateNewPawn:true,
                canGeneratePawnRelations:false,mustBeCapableOfViolence:true,allowAddictions:false,forcedXenotype:AssaultType(n),
                developmentalStages:DevelopmentalStage.Adult,forbidAnyTitle:true));
            if(n is 70 or 73)EquipSpecialist("vanguard",p);
            if(n==73)EnhanceBio(p,4);
            Gear(p,WeaponFor(n,index));
            return p;
        }

        private static IEnumerable<PawnKindDef> BioFormation(TrialState s,int n,float budget)
        {
            var group=Formation(n);
            if(n==86 && s.bioStage==1)
            {
                var bosses=BioBosses().InRandomOrder().Take(3+TrialWealth.Round(2*s.scale)).ToArray();
                foreach(var b in bosses){yield return b;budget-=b.combatPower;}
                if(budget<=0)yield break;
            }
            if(n==23)
            {
                foreach(var k in group){yield return k;budget-=k.combatPower;}
                group=Formation(86);
                budget=Math.Max(budget,(float)(250+850*s.scale));
            }
            float pool=Math.Max(budget,group.Sum(k=>k.combatPower));
            if(n==16)pool*=1.5f;
            for(int i=0;i<120;i++)
            {
                var kind=group[i%group.Length];
                if(i>=group.Length && pool<kind.combatPower)yield break;
                yield return kind;
                pool-=Math.Max(35,kind.combatPower);
            }
        }

        private bool SendBioWave(TrialState s,Map map,int n,IntVec3? origin=null)
        {
            IntVec3 center;
            if(origin.HasValue)center=origin.Value;
            else if(!RCellFinder.TryFindRandomPawnEntryCell(out center,map,0))return false;
            int mode=n==72 ? 67+s.wave%5 : n;
            float budget=s.raidPoints*(1+.18f*s.wave);
            bool mech=n<=23 || n==86;
            var faction=mech ? FinderMechFaction() : Faction.OfAncientsHostile;
            if(faction==null)return false;
            var squad=new List<Pawn>();
            try
            {
                if(mech)
                {
                    if(n==19 || origin.HasValue)budget*=.6f;
                    foreach(var k in BioFormation(s,n,budget))squad.Add(PawnGenerator.GeneratePawn(k,faction));
                }
                else if(n==82)
                {
                    var people=People.Where(p=>p.ageTracker.Adult && p.skills!=null && !IsBioGuest(p)).ToList();
                    if(people.Count==0)people.Add(hero);
                    foreach(var original in people)
                    {
                        var replica=new WarEcho(original,true).Create(map,faction,true);
                        SetSiteTitle(replica,"Replica "+(s.wave+1));
                        EnhanceBio(replica,Math.Min(4,1+s.wave+TrialWealth.Round(s.scale)));
                        squad.Add(replica);
                    }
                }
                else
                {
                    bool vampires=n is 74 or 80;
                    int cost=mode switch {67=>90,70=>220,73=>280,74 or 80=>200,_=>130};
                    int count=Math.Clamp((int)(budget/cost),vampires ? 3 : 2,100);
                    for(int i=0;i<count;i++)
                        squad.Add(BioSoldier(map,faction,vampires ? (i%2==0 ? 74 : 0) : mode,i));
                }
                if(squad.Count==0)return false;
                foreach(var p in squad)TrialArrivals.Spawn(p,CellFinder.RandomSpawnCellForPawnNear(center,map,8),map);
                LordMaker.MakeNewLord(faction,new LordJob_AssaultColony(faction,canKidnap:false,canTimeoutOrFlee:false,
                    canSteal:false,breachers:mode==71),map,squad);
                s.raiders.AddRange(squad);
                RecordRaiders(squad);
            }
            catch
            {
                foreach(var p in squad)if(p.Spawned)p.Destroy();
                throw;
            }
            if(!origin.HasValue)s.wave++;
            Find.LetterStack.ReceiveLetter(Trial.Get(s.id).title,"An attack has begun. Defeat "+squad.Count+" attackers.",LetterDefOf.ThreatBig,squad);
            return true;
        }

        private void TickBioWave(TrialState s,Map map,int n)
        {
            if(!AttackersRemain(map,s))
            {
                s.raiders.Clear();
                s.progress=s.wave;
            }
            if(s.wave<s.goal && (n==19 ? Now>=s.start+s.wave*2*Day : s.raiders.Count==0))
            {
                int wave=s.wave;
                if(SendBioWave(s,map,n) && n==72 && wave==2)SpreadBioPollution(s,map,1);
            }
        }
    }
}
