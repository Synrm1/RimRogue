using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    // Portable records contain Def names and plain values. Never resolve an
    // arbitrary class name or construct a Pawn while inspecting a backup.
    internal static class BackupIdentity
    {
        internal static T Resolve<T>(string id,List<string> warnings) where T:Def
        {
            if(string.IsNullOrEmpty(id))return null;
            var def=DefDatabase<T>.GetNamedSilentFail(id);
            if(def==null)warnings.Add("Missing "+typeof(T).Name+"  ·  "+id);
            return def;
        }

        internal static XElement ColorNode(string key,Color c) => new XElement(key,
            new XAttribute("r",c.r),new XAttribute("g",c.g),new XAttribute("b",c.b),new XAttribute("a",c.a));

        internal static Color ReadColor(XElement node)
        {
            float Channel(string id)
            {
                var v=(float)node.Attribute(id);
                if(!float.IsFinite(v))throw new InvalidDataException("Invalid protagonist color.");
                return v;
            }
            if(node==null)throw new InvalidDataException("Missing protagonist color.");
            return new Color(Channel("r"),Channel("g"),Channel("b"),Channel("a"));
        }

        internal static T ReadEnum<T>(XAttribute attribute) where T:struct,Enum
        {
            if(Enum.TryParse<T>((string)attribute,out var result) && Enum.IsDefined(typeof(T),result))return result;
            throw new InvalidDataException("Invalid protagonist "+typeof(T).Name+".");
        }
    }

    public sealed partial class LifeMemory
    {
        internal XElement ExportPawn(List<string> warnings)
        {
            var identity=name is NameTriple triple
                ? new XElement("name",new XAttribute("first",triple.First??""),
                    new XAttribute("last",triple.Last??""),triple.NickSet ? new XAttribute("nick",triple.Nick) : null)
                : new XElement("name",new XAttribute("single",name?.ToStringFull??""),
                    new XAttribute("numerical",name?.Numerical==true));
            XAttribute Id(string key,Def def) => def==null ? null : new XAttribute(key,def.defName);
            var result=new XElement("pawn",new XAttribute("gender",gender),new XAttribute("touched",touched),
                Id("childhood",childhood),Id("adulthood",adulthood),Id("body",body),Id("head",head),
                Id("hair",hair),Id("beard",beard),Id("xenotype",xenotype),
                xenotypeName==null ? null : new XAttribute("xenotypeName",xenotypeName),identity,
                BackupIdentity.ColorNode("hairColor",hairColor),BackupIdentity.ColorNode("skinColor",skinColor),
                new XElement("skills",skills.Where(s=>s?.Def!=null).Select(s=>s.ExportSkill())),
                new XElement("traits",traits.Where(t=>t?.Def!=null).Select(t=>t.ExportTrait())),
                endogenes==null ? null : new XElement("endogenes",endogenes.Where(g=>g!=null).Select(g=>new XElement("gene",g.defName))),
                new XElement("powers",powers?.Where(a=>a!=null).Select(a=>new XElement("ability",a.defName))),
                faceParts?.Where(f=>f!=null).Select(f=>f.ExportFace()));
            if(isekai!=null)result.Add(isekai.ExportData(warnings));
            return result;
        }

        internal static LifeMemory ImportPawn(XElement data,Wallet wallet,List<string> warnings)
        {
            var identity=data?.Element("name");
            if(identity==null || data.Element("skills")==null || data.Element("traits")==null ||
                wallet.firstAge<0 || wallet.firstChrono<0 || wallet.firstStage==DevelopmentalStage.None ||
                !Enum.IsDefined(typeof(DevelopmentalStage),wallet.firstStage))
                throw new InvalidDataException("Incomplete protagonist record.");
            string Ref(string key)=>(string)data.Attribute(key);
            var result=new LifeMemory
            {
                name=identity.Attribute("single")!=null
                    ? (Name)new NameSingle((string)identity.Attribute("single"),(bool?)identity.Attribute("numerical")??false)
                    : new NameTriple((string)identity.Attribute("first")??"",(string)identity.Attribute("nick"),
                        (string)identity.Attribute("last")??""),
                age=wallet.firstAge,chronologicalAge=wallet.firstChrono,stage=wallet.firstStage,
                gender=BackupIdentity.ReadEnum<Gender>(data.Attribute("gender")),
                childhood=BackupIdentity.Resolve<BackstoryDef>(Ref("childhood"),warnings),
                adulthood=BackupIdentity.Resolve<BackstoryDef>(Ref("adulthood"),warnings),
                head=BackupIdentity.Resolve<HeadTypeDef>(Ref("head"),warnings),
                body=BackupIdentity.Resolve<BodyTypeDef>(Ref("body"),warnings),
                beard=BackupIdentity.Resolve<BeardDef>(Ref("beard"),warnings),
                hair=BackupIdentity.Resolve<HairDef>(Ref("hair"),warnings),
                hairColor=BackupIdentity.ReadColor(data.Element("hairColor")),
                skinColor=BackupIdentity.ReadColor(data.Element("skinColor")),
                skills=new List<RememberedSkill>(),traits=new List<RememberedTrait>(),powers=new List<AbilityDef>()
            };
            if(string.IsNullOrWhiteSpace(result.name.ToStringFull))
                throw new InvalidDataException("Missing protagonist name.");
            if(result.childhood!=null && result.childhood.slot!=BackstorySlot.Childhood)
            {
                warnings.Add("Replaced incompatible childhood "+result.childhood.defName);
                result.childhood=null;
            }
            if(result.adulthood!=null && result.adulthood.slot!=BackstorySlot.Adulthood)
            {
                warnings.Add("Replaced incompatible adulthood "+result.adulthood.defName);
                result.adulthood=null;
            }

            // Include newly installed skills in the between-lives passion picker.
            var known=new HashSet<SkillDef>();
            foreach(var s in data.Element("skills").Elements("skill"))
            {
                var def=BackupIdentity.Resolve<SkillDef>((string)s.Attribute("id"),warnings);
                if(def!=null && known.Add(def))result.skills.Add(RememberedSkill.ImportSkill(def,s,warnings));
            }
            foreach(var def in DefDatabase<SkillDef>.AllDefsListForReading)
                if(!known.Contains(def))result.skills.Add(RememberedSkill.ImportSkill(def,null,warnings));

            if(data.Element("endogenes") is XElement genes)
            {
                if(ModsConfig.BiotechActive)
                {
                    result.xenotype=BackupIdentity.Resolve<XenotypeDef>(Ref("xenotype"),warnings)??XenotypeDefOf.Baseliner;
                    result.xenotypeName=Ref("xenotypeName");
                    result.endogenes=genes.Elements("gene").Select(x=>BackupIdentity.Resolve<GeneDef>(x.Value,warnings))
                        .Where(g=>g!=null).Distinct().ToList();
                }
                else warnings.Add("Biotech is disabled. Skipping xenotype and inherited genes.");
            }

            // Prepared memories contain only innate and inherited gene traits.
            // A missing source gene must never turn its trait into an innate one.
            wallet.innateTraits.Clear();
            foreach(var node in data.Element("traits").Elements("trait"))
            {
                var t=RememberedTrait.ImportTrait(node,result.Genes,warnings);
                if(t==null || result.traits.Any(existing=>existing.Def==t.Def))continue;
                result.traits.Add(t);
                if(!t.FromGene)wallet.innateTraits.Add(t);
            }
            result.touched=(bool?)data.Attribute("touched")==true;
            var powers=data.Element("powers")?.Elements("ability")??Enumerable.Empty<XElement>();
            if(ModsConfig.AnomalyActive)
            {
                foreach(var element in powers)
                {
                    var ability=BackupIdentity.Resolve<AbilityDef>(element.Value,warnings);
                    if(ability==null)continue;
                    if(!RogueRun.Anomaly(ability))warnings.Add("Skipped incompatible Anomaly ability "+element.Value);
                    else if(!result.powers.Contains(ability))result.powers.Add(ability);
                }
            }
            else if(result.touched || powers.Any())
            {
                warnings.Add("Anomaly is disabled. Skipping inherited Anomaly powers.");
                result.touched=false;
            }
            if(data.Elements("face").Any())
                result.faceParts=data.Elements("face").Select(x=>RememberedFacePart.ImportFace(x,warnings))
                    .Where(p=>p!=null).ToList();
            if(data.Element("isekai") is XElement addon)result.isekai=IsekaiProgress.ImportData(addon,warnings);
            return result;
        }
    }

    public sealed partial class RememberedSkill
    {
        internal XElement ExportSkill() => new XElement("skill",new XAttribute("id",def.defName),
            new XAttribute("level",level),new XAttribute("passion",passion),new XAttribute("xp",xp));

        internal static RememberedSkill ImportSkill(SkillDef def,XElement data,List<string> warnings)
        {
            var skill=new RememberedSkill{def=def};
            if(data==null)return skill;
            skill.level=(int)data.Attribute("level");
            skill.xp=(float)data.Attribute("xp");
            if(skill.level<0 || !float.IsFinite(skill.xp))throw new InvalidDataException("Invalid skill progress.");
            if(Enum.TryParse<Passion>((string)data.Attribute("passion"),out var passion) &&
                Enum.IsDefined(typeof(Passion),passion))skill.passion=passion;
            else warnings.Add("Skipped unsupported passion on "+def.defName);
            return skill;
        }
    }

    public sealed partial class RememberedTrait
    {
        internal XElement ExportTrait() => new XElement("trait",new XAttribute("id",def.defName),
            new XAttribute("degree",degree),new XAttribute("forced",forced),
            gene==null ? null : new XAttribute("gene",gene.defName));

        internal static RememberedTrait ImportTrait(XElement data,IEnumerable<GeneDef> genes,List<string> warnings)
        {
            var def=BackupIdentity.Resolve<TraitDef>((string)data.Attribute("id"),warnings);
            if(def==null)return null;
            int degree=(int)data.Attribute("degree");
            if(def.degreeDatas?.Any(d=>d.degree==degree)!=true)
            {
                warnings.Add("Skipped unavailable trait degree "+def.defName+" "+degree);
                return null;
            }
            GeneDef gene=null;
            if(data.Attribute("gene") is XAttribute source)
            {
                gene=genes.FirstOrDefault(g=>g.defName==source.Value);
                if(gene?.forcedTraits?.Any(t=>t.def==def && t.degree==degree)!=true)
                {
                    warnings.Add("Skipped "+def.defName+" from missing or changed gene "+source.Value);
                    return null;
                }
            }
            return new RememberedTrait{def=def,degree=degree,gene=gene,forced=(bool?)data.Attribute("forced")==true};
        }
    }

    internal sealed partial class RememberedFacePart
    {
        internal XElement ExportFace() => new XElement("face",new XAttribute("controller",controller),
            new XAttribute("id",defName),BackupIdentity.ColorNode("color",color),BackupIdentity.ColorNode("second",secondColor));

        internal static RememberedFacePart ImportFace(XElement data,List<string> warnings)
        {
            string id=(string)data.Attribute("controller");
            if(ThingDefOf.Human.comps?.Any(c=>c.compClass?.Namespace=="FacialAnimation" && c.compClass.FullName==id)!=true)
            {
                warnings.Add("Missing Facial Animation controller "+id);
                return null;
            }
            return new RememberedFacePart{controller=id,defName=(string)data.Attribute("id"),
                color=BackupIdentity.ReadColor(data.Element("color")),secondColor=BackupIdentity.ReadColor(data.Element("second"))};
        }
    }

    internal sealed partial class IsekaiProgress
    {
        // Isekai's transfer type is fixed in IsekaiProgress. Imported XML
        // cannot choose an assembly, a member name or an object type.
        private static readonly string[] TransferStats={"currentLevel","currentXP","strength","dexterity","vitality",
            "intelligence","wisdom","charisma","availableStatPoints","availablePoints","respecCount"};

        internal XElement ExportData(List<string> warnings)
        {
            if(transfer==null)return null;
            var result=new XElement("isekai",
                TransferStats.Select(key=>new XAttribute(key,Read<int>(transfer,key))),
                new XAttribute("initialized",Read<bool>(transfer,"statsInitialized")),
                new XAttribute("fragments",fragments),new XAttribute("psycastTier",psycastTier),
                new XAttribute("auto",autoDistribute),new XAttribute("locked",forgeLocked),
                new XAttribute("kills",hasKilled),new XAttribute("traits",traitsRolled),
                aura==null ? null : new XAttribute("aura",aura),
                constellation==null ? null : new XAttribute("constellation",constellation));
            if(Read<string>(transfer,"assignedTree") is string tree)result.SetAttributeValue("tree",tree);
            if(Read<Def>(transfer,"activeTitle") is Def selected)result.SetAttributeValue("active",selected.defName);
            if(Read<IEnumerable>(transfer,"earnedTitles") is IEnumerable titles)
                foreach(var def in titles.OfType<Def>())result.Add(new XElement("title",def.defName));
            if(Read<List<string>>(transfer,"unlockedNodeIds") is List<string> nodes)
                foreach(string id in nodes)result.Add(new XElement("node",id));
            if(mastery!=null)foreach(var entry in mastery)
                result.Add(new XElement("mastery",new XAttribute("id",entry.Key),new XAttribute("xp",entry.Value)));
            return result;
        }

        internal static IsekaiProgress ImportData(XElement node,List<string> warnings)
        {
            var type=GenTypes.GetTypeInAnyAssembly(TransferName);
            if(type==null || !typeof(IExposable).IsAssignableFrom(type))
            {
                warnings.Add("Isekai RPG Leveling is unavailable. Skipping its character progression.");
                return null;
            }
            try
            {
                var transfer=(IExposable)Activator.CreateInstance(type);
                foreach(string key in TransferStats)Set(transfer,key,(int)node.Attribute(key));
                Set(transfer,"statsInitialized",(bool)node.Attribute("initialized"));
                Set(transfer,"assignedTree",(string)node.Attribute("tree"));
                Set(transfer,"unlockedNodeIds",node.Elements("node").Select(n=>n.Value).Distinct().ToList());
                var titleType=type.GetField("activeTitle")?.FieldType;
                if(titleType!=null && typeof(Def).IsAssignableFrom(titleType))
                {
                    var titles=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(titleType));
                    foreach(var id in node.Elements("title").Select(x=>x.Value).Distinct())
                    {
                        var title=GenDefDatabase.GetDefSilentFail(titleType,id,false);
                        if(title==null)warnings.Add("Missing Isekai title "+id);
                        else
                        {
                            titles.Add(title);
                            if(id==(string)node.Attribute("active"))Set(transfer,"activeTitle",title);
                        }
                    }
                    Set(transfer,"earnedTitles",titles);
                }
                return new IsekaiProgress
                {
                    transfer=transfer,mastery=node.Elements("mastery").ToDictionary(
                        x=>(string)x.Attribute("id"),x=>(int)x.Attribute("xp")),
                    fragments=(int)node.Attribute("fragments"),psycastTier=(int)node.Attribute("psycastTier"),
                    autoDistribute=(bool)node.Attribute("auto"),forgeLocked=(bool)node.Attribute("locked"),
                    hasKilled=(bool)node.Attribute("kills"),traitsRolled=(bool)node.Attribute("traits"),
                    aura=(string)node.Attribute("aura"),constellation=(string)node.Attribute("constellation")
                };
            }
            catch(Exception)
            {
                warnings.Add("Skipped incompatible Isekai RPG Leveling character data.");
                return null;
            }
        }
    }
}
