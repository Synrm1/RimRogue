using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class Wallet
    {
        // Descriptions, IDs and preferences only. Cart stacks and references to
        // colonists or world objects never belong in the portable record.
        internal XElement ExportRecords()
        {
            XAttribute A(string key,object value) => value==null ? null : new XAttribute(key,value);
            XElement Ids(string tag,IEnumerable<string> ids) =>
                new XElement(tag,ids.Select(id=>new XElement("id",id)));

            return new XElement("records",
                new XElement("history",history.Select((text,index)=>new XElement("entry",
                    new XElement("text",text),
                    engravings.TryGetValue(index,out var image) ? new XElement("portrait",image) : null))),
                new XElement("trials",trialRecords.Select(t=>new XElement("trial",
                    A("entry",t.entry),A("day",t.day),A("title",t.title),A("tier",t.tier),
                    A("result",t.result),A("mp",t.mp),t.detail))),
                new XElement("cycle",A("lives",cycle.lives),A("ticks",cycle.ticks),A("earned",cycle.earned),
                    A("recruits",cycle.recruits),A("losses",cycle.losses),A("peak",cycle.peak),
                    A("best",cycle.best),A("colony",cycle.colony),
                    cycle.endings.Select(p=>new XElement("ending",A("name",p.Key),A("wins",p.Value)))),
                new XElement("preferences",A("enabled",hasPawnSettings),A("selfTend",selfTend),
                    A("hostility",hostility),A("manual",manualPriorities),
                    workPriorities==null ? null : new XElement("work",workPriorities.Select(p=>
                        new XElement("priority",A("id",p.Key),A("rank",p.Value))))),
                Ids("events",eventFavorites),Ids("favorites",favorites),Ids("recent",recentPurchases),
                new XElement("shopping",shoppingLists.Select(list=>new XElement("list",A("name",list.name),
                    list.goods.Select(g=>new XElement("item",A("id",g.item),A("material",g.material),
                        A("quality",g.quality),A("quantity",g.quantity)))))),
                new XElement("genes",geneLists.Select(list=>new XElement("list",A("name",list.name),
                    list.genes.Select(id=>new XElement("id",id))))));
        }

        // Read into the new wallet only. History order is significant because a
        // trial's entry is its history index, including intervening prestiges.
        internal void ImportRecords(XElement data,List<string> warnings)
        {
            FormatException Invalid(string field) => new FormatException("Invalid backup record for "+field+".");
            XElement Section(string name) => data?.Element(name) ?? throw Invalid(name);
            string Required(string value,string field)
            {
                if(string.IsNullOrWhiteSpace(value) || value.Length>1024)throw Invalid(field);
                return value;
            }
            string Attr(XElement e,string field) => Required((string)e.Attribute(field),field);
            int Number(XElement e,string key,int min=0,int max=int.MaxValue)
            {
                int value=(int?)e.Attribute(key) ?? throw Invalid(key);
                return value>=min && value<=max ? value : throw Invalid(key);
            }
            T Choice<T>(XElement e,string key) where T:struct,Enum =>
                Enum.TryParse(Attr(e,key),out T value) && Enum.IsDefined(typeof(T),value) ? value : throw Invalid(key);
            IEnumerable<string> Ids(XElement e) => e.Elements("id").Select(id=>Required(id.Value,"id")).Distinct();

            history=new List<string>();
            engravings=new Dictionary<int,string>();
            foreach(var entry in Section("history").Elements("entry"))
            {
                var text=(string)entry.Element("text");
                if(string.IsNullOrEmpty(text)) throw Invalid("history");
                var portrait=(string)entry.Element("portrait");
                if(portrait!=null)
                {
                    // Engrave stores exactly one byte for each of 40 × 40 pixels.
                    if(ValidPortrait(portrait))engravings.Add(history.Count,portrait);
                    else warnings.Add("Skipped a damaged portrait in history entry "+(history.Count+1)+".");
                }
                history.Add(text);
            }
            trialRecords=Section("trials").Elements("trial").Select(t=>new TrialRecord{
                entry=Number(t,"entry",0,history.Count),day=Number(t,"day"),title=Attr(t,"title"),
                tier=Choice<TrialTier>(t,"tier"),result=Choice<TrialOutcome>(t,"result"),mp=Number(t,"mp"),
                detail=string.IsNullOrEmpty(t.Value) ? null : t.Value
            }).ToList();
            var c=Section("cycle");
            cycle=new PrestigeCycle{
                lives=Number(c,"lives"),ticks=(long?)c.Attribute("ticks") ?? -1,
                earned=(long?)c.Attribute("earned") ?? -1,recruits=Number(c,"recruits"),losses=Number(c,"losses"),
                peak=Number(c,"peak"),best=Number(c,"best",-1),colony=(string)c.Attribute("colony"),
                endings=c.Elements("ending").ToDictionary(e=>Attr(e,"name"),e=>Number(e,"wins"))
            };
            if(cycle.ticks<0 || cycle.earned<0)throw Invalid("cycle");

            var p=Section("preferences");
            hasPawnSettings=(bool?)p.Attribute("enabled") ?? throw Invalid("enabled");
            selfTend=(bool?)p.Attribute("selfTend") ?? throw Invalid("selfTend");
            hostility=Choice<HostilityResponseMode>(p,"hostility");
            manualPriorities=(bool?)p.Attribute("manual") ?? throw Invalid("manual");
            workPriorities=p.Element("work")?.Elements("priority").ToDictionary(w=>Attr(w,"id"),w=>Number(w,"rank"));
            if(workPriorities!=null)
                foreach(string id in workPriorities.Keys.ToList())
                {
                    if(workPriorities[id]<=Pawn_WorkSettings.LowestPriority) continue;
                    workPriorities[id]=Pawn_WorkSettings.LowestPriority;
                    warnings.Add("Work priority for "+id+" adjusted to the lowest vanilla priority.");
                }

            eventFavorites=new HashSet<string>(Ids(Section("events")));
            favorites=new HashSet<string>(Ids(Section("favorites")));
            recentPurchases=Ids(Section("recent")).Take(20).ToList();
            shoppingLists=Section("shopping").Elements("list").Select(list=>new ShoppingList{
                name=Attr(list,"name"),
                goods=list.Elements("item").Select(item=>new ShoppingEntry{
                    item=Attr(item,"id"),material=item.Attribute("material")==null ? null : Attr(item,"material"),
                    quantity=Number(item,"quantity",1),quality=Choice<QualityCategory>(item,"quality")
                }).ToList()
            }).ToList();
            if(shoppingLists.Any(list=>list.goods.Count==0))throw Invalid("shopping list");
            geneLists=Section("genes").Elements("list").Select(list=>new GeneList{
                name=Attr(list,"name"),genes=Ids(list).ToList()
            }).ToList();

            // Missing template IDs are dormant. Re-enabling the mod makes them
            // usable again, without automatically buying or equipping anything.
            void Missing<T>(IEnumerable<string> ids,string label) where T:Def
            {
                var missing=ids.Where(id=>id!=null).Distinct().Where(id=>DefDatabase<T>.GetNamedSilentFail(id)==null).ToList();
                if(missing.Count>0)warnings.Add("Kept unavailable "+label+" for later use · "+
                    string.Join(", ",missing.Take(5))+(missing.Count>5 ? " and "+(missing.Count-5)+" more." : "."));
            }
            var goods=shoppingLists.SelectMany(list=>list.goods);
            Missing<ThingDef>(goods.SelectMany(g=>new[]{g.item,g.material}).Concat(favorites).Concat(recentPurchases),"item IDs");
            Missing<GeneDef>(geneLists.SelectMany(list=>list.genes),"gene list IDs");
            if(workPriorities!=null)Missing<WorkTypeDef>(workPriorities.Keys,"work priorities");
        }

        private static bool ValidPortrait(string image)
        {
            const int size=40*40;
            if(image.Length!=4*((size+2)/3))return false;
            return Convert.TryFromBase64String(image,stackalloc byte[size],out int count) && count==size;
        }
    }
}
