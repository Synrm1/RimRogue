using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class Wallet
    {
        // The snapshot updates only its own skill peaks and work settings.
        internal Wallet BackupSnapshot(Pawn living)
        {
            if(living==null)return this;
            var copy=(Wallet)MemberwiseClone();
            copy.peakSkillLevels=new Dictionary<string,int>(peakSkillLevels);
            copy.workPriorities=workPriorities==null ? null : new Dictionary<string,int>(workPriorities);
            copy.RememberPawnSettings(living);
            return copy;
        }

        internal void KeepLocalCharacter(Wallet previous)
        {
            firstAge=previous.firstAge;
            firstChrono=previous.firstChrono;
            firstStage=previous.firstStage;
            innateTraits=previous.innateTraits;
            peakSkillLevels=previous.peakSkillLevels;
            hasPawnSettings=previous.hasPawnSettings;
            hostility=previous.hostility;
            selfTend=previous.selfTend;
            manualPriorities=previous.manualPriorities;
            workPriorities=previous.workPriorities;
            // Challenges, contracts and the scenario in effect are part of the destination life.
            contracts=previous.contracts;
            scenario=previous.scenario;
            deposit=previous.deposit;
            biome=previous.biome;
            preferCaves=previous.preferCaves;
            nextChallenges=previous.nextChallenges;
        }

        internal XElement ExportProgress(bool setup)
        {
            XElement Map<T>(string key,Dictionary<string,T> values) =>
                new XElement(key,values.Select(p=>new XElement("entry",new XAttribute("id",p.Key),p.Value)));
            XElement Ids(string key,IEnumerable<string> ids) => new XElement(key,ids.Select(id=>new XElement("id",id)));
            return new XElement("progress",
                new XAttribute("mp",mp),new XAttribute("rp",rp),new XAttribute("prestiges",prestiges),
                new XAttribute("sacrificed",prestigeMP),new XAttribute("mpFraction",mpFraction),
                new XAttribute("trialFraction",trialFraction),new XAttribute("miracles",miraclePoints),
                new XAttribute("maximum",maximumMiraclePoints),new XAttribute("ship",shipLaunches),
                new XAttribute("royal",royalAscents),new XAttribute("bonusLinks",bonusPsylinkLevels),
                new XAttribute("archonexus",archonexusWins),new XAttribute("archogenes",archo),
                new XAttribute("void",awakenings),new XAttribute("hive",mechhiveWins),
                new XAttribute("mechlink",startWithMechlink),new XAttribute("age",firstAge),
                new XAttribute("chronological",firstChrono),new XAttribute("stage",(int)firstStage),
                Map("milestones",modVictories),Map("baseline",prestigeBaseline),Map("peaks",peakSkillLevels),
                Map("upgrades",upgrades),Map("shards",shardUpgrades),
                Ids("psycasts",permanentCasts.Where(d=>d!=null).Select(d=>d.defName)),
                Ids("reserved",passions.Where(d=>d!=null).Select(d=>d.defName)),
                new XElement("passions",purchased.Select(p=>new XElement("skill",new XAttribute("id",p.Key.defName),(int)p.Value))),
                new XElement("mechs",startingMechs.Select(m=>new XElement("order",new XAttribute("id",m.model),m.paid))),
                setup ? new XElement("choices",new XAttribute("scenario",scenario??""),new XAttribute("deposit",deposit),
                    new XAttribute("biome",biome??""),new XAttribute("caves",preferCaves),
                    Ids("contracts",contracts),Ids("challenges",nextChallenges)) : null);
        }

        internal static Wallet ImportProgress(XElement data,List<string> warnings)
        {
            int Number(string name,int max=int.MaxValue)
            {
                int n=(int)data.Attribute(name);
                if(n<0 || n>max)throw new InvalidDataException("Invalid backup value for "+name+".");
                return n;
            }
            var w=new Wallet {
                mp=Number("mp"),rp=Number("rp"),prestiges=Number("prestiges"),prestigeMP=(long)data.Attribute("sacrificed"),
                mpFraction=Number("mpFraction",99999),trialFraction=Number("trialFraction"),
                miraclePoints=Number("miracles"),maximumMiraclePoints=Number("maximum"),
                shipLaunches=Number("ship"),royalAscents=Number("royal"),bonusPsylinkLevels=Number("bonusLinks"),
                archonexusWins=Number("archonexus"),archo=(bool)data.Attribute("archogenes"),
                awakenings=Number("void"),mechhiveWins=Number("hive"),startWithMechlink=(bool)data.Attribute("mechlink"),
                firstAge=(long)data.Attribute("age"),firstChrono=(long)data.Attribute("chronological"),
                firstStage=(DevelopmentalStage)Number("stage")
            };
            if(w.firstAge<0 || w.firstChrono<0 || !Enum.IsDefined(typeof(DevelopmentalStage),w.firstStage) ||
                w.prestigeMP<0 || w.miraclePoints>w.maximumMiraclePoints ||
                (long)w.royalAscents+w.bonusPsylinkLevels>int.MaxValue)
                throw new InvalidDataException("Invalid character or progression values.");
            static string Id(XElement e) => !string.IsNullOrWhiteSpace((string)e.Attribute("id")) ?
                (string)e.Attribute("id") : throw new InvalidDataException("Missing item identifier.");
            IEnumerable<XElement> Map(string key) => data.Element(key).Elements("entry");
            IEnumerable<string> Ids(string key) => data.Element(key).Elements("id").Select(e=>e.Value);
            foreach(var e in Map("milestones"))w.modVictories.Add(Id(e),e.Value);
            foreach(var e in Map("baseline"))w.prestigeBaseline.Add(Id(e),(int)e);
            foreach(var e in Map("peaks"))w.peakSkillLevels.Add(Id(e),(int)e);
            foreach(var id in Ids("psycasts").Distinct())
            {
                var d=DefDatabase<AbilityDef>.GetNamedSilentFail(id);
                if(ModsConfig.RoyaltyActive && d?.IsPsycast==true)w.permanentCasts.Add(d);
                else warnings.Add("Permanent psycast unavailable · "+id);
            }
            foreach(var id in Ids("reserved").Distinct())
            {
                var skill=DefDatabase<SkillDef>.GetNamedSilentFail(id);
                if(skill!=null)w.passions.Add(skill);
                else warnings.Add(id+" passion · released 25 reserved MP");
            }
            foreach(var e in data.Element("passions").Elements("skill"))
            {
                var skill=DefDatabase<SkillDef>.GetNamedSilentFail(Id(e));
                int tier=(int)e;
                if(tier!=(int)Passion.Minor && tier!=(int)Passion.Major)throw new InvalidDataException("Invalid passion.");
                if(skill!=null)w.purchased.Add(skill,(Passion)tier);
                else warnings.Add(Id(e)+" passion · released "+(tier==(int)Passion.Major?100:25)+" reserved MP");
            }

            foreach(var e in Map("upgrades"))w.RestoreReservation(Id(e),(int)e,false,warnings);
            foreach(var e in Map("shards"))w.RestoreReservation(Id(e),(int)e,true,warnings);
            var orders=data.Element("mechs").Elements("order");
            if(orders.Any())
            {
                var models=ModsConfig.BiotechActive ? new HashSet<string>(StarterMech.Catalog().Select(m=>m.Id)) : new HashSet<string>();
                foreach(var e in orders)
                {
                    int price=(int)e;
                    if(price<=0)throw new InvalidDataException("Invalid mech order.");
                    if(models.Contains(Id(e)))w.startingMechs.Add(new MechOrder{model=Id(e),paid=price});
                    else warnings.Add(Id(e)+" · released "+price+" NanoMachine Points");
                }
            }
            if(data.Element("choices") is XElement setup)
            {
                string scenario=(string)setup.Attribute("scenario"), biome=(string)setup.Attribute("biome");
                if(!scenario.NullOrEmpty())
                {
                    var choice=Start.Available().FirstOrDefault(c=>c.def.defName==scenario);
                    int cost=(int)setup.Attribute("deposit");
                    if(choice!=null && cost>=0){w.scenario=scenario;w.deposit=cost;}
                    else warnings.Add("Scenario "+scenario+" unavailable · released "+cost+" reserved MP");
                }
                if(!biome.NullOrEmpty())
                {
                    if(DefDatabase<BiomeDef>.GetNamedSilentFail(biome)!=null)w.biome=biome;
                    else warnings.Add("Biome "+biome+" unavailable · random landing");
                }
                w.preferCaves=(bool)setup.Attribute("caves");
                foreach(var e in setup.Element("contracts").Elements("id"))
                    if(ModsConfig.AnomalyActive && Contract.All.Any(c=>c.id==e.Value))w.contracts.Add(e.Value);
                    else warnings.Add("Contract unavailable · "+e.Value);
                foreach(var e in setup.Element("challenges").Elements("id"))w.nextChallenges.Add(e.Value);
                if(Challenge.Normalize(w.nextChallenges))warnings.Add("Unsupported challenges were removed.");
            }
            if(w.shardUpgrades.Values.Sum(v=>(long)v)>w.awakenings || w.startingMechs.Sum(m=>(long)m.paid)>w.mechhiveWins ||
                w.upgrades.Values.Sum(v=>Math.Abs((long)v))>int.MaxValue ||
                w.mp+w.upgrades.Values.Where(v=>v<0).Sum(v=>-(long)v)>int.MaxValue)
                throw new InvalidDataException("Inconsistent balances in backup.");
            return w;
        }

        private void RestoreReservation(string key,int amount,bool shard,List<string> warnings)
        {
            var parts=key.Split('/');
            if(parts.Length<2 || string.IsNullOrEmpty(parts[1]) || (shard && amount<1))
                throw new InvalidDataException("Invalid upgrade entry.");
            var id=parts[1];
            bool allowed=parts[0] switch
            {
                "t" when parts.Length==3 && int.TryParse(parts[2],out int degree) =>
                    DefDatabase<TraitDef>.GetNamedSilentFail(id)?.degreeDatas?.Any(x=>x.degree==degree)==true,
                "g" when !shard && parts.Length==2 && ModsConfig.BiotechActive =>
                    DefDatabase<GeneDef>.GetNamedSilentFail(id) is GeneDef gene && !Filters.Astrogene(gene),
                "a" when parts.Length==2 && ModsConfig.AnomalyActive => RogueRun.CreepPowers.Any(d=>d.defName==id),
                "v" when parts.Length==2 && ModsConfig.AnomalyActive => id=="VoidTouched" && DefDatabase<HediffDef>.GetNamedSilentFail(id)!=null,
                _=>false
            };
            if(allowed)(shard ? shardUpgrades : upgrades).Add(key,amount);
            else warnings.Add(id+" unavailable · "+(shard ? "released "+amount+" Shards" :
                amount<0 ? "removed "+(-(long)amount)+" temporary MP" : "released "+amount+" reserved MP"));
        }
    }
}
