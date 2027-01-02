using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    // Portable slots are recipes, never serialized Things. Preview only resolves
    // definitions. Creating a Thing assigns a world ID and can run mod callbacks.
    internal static class BackupVault
    {
        private static readonly ConditionalWeakTable<Wallet,List<Func<Thing>>> pending=new();
        internal static int Count(Wallet target) => pending.TryGetValue(target,out var slots) ? slots.Count : target.vault.Count;

        private static bool Portable(ThingDef d)
        {
            if(d==null || d.category!=ThingCategory.Item || !ThingSetMakerUtility.CanGenerate(d))return false;
            var type=d.thingClass;
            return (type==typeof(Thing) || type==typeof(ThingWithComps) || typeof(Apparel).IsAssignableFrom(type) ||
                    (type==typeof(Genepack) && ModsConfig.BiotechActive)) &&
                !typeof(IThingHolder).IsAssignableFrom(type) && !d.HasAssignableCompFrom(typeof(IThingHolder)) &&
                !d.HasAssignableCompFrom(typeof(CompHatcher)) && !d.HasAssignableCompFrom(typeof(CompUniqueWeapon));
        }

        private static bool Custom(ThingDef d) => d.thingClass.Assembly!=typeof(Thing).Assembly ||
            d.comps.Any(c=>c.compClass.Assembly!=typeof(Thing).Assembly);

        private static XElement Describe(Thing item)
        {
            var d=item.def;
            if(item.Destroyed || !Portable(d) || !item.questTags.NullOrEmpty() ||
                (item.TryGetComp<CompBiocodable>() is {Biocoded:true} coded && coded is not CompBladelinkWeapon) ||
                item.TryGetComp<CompFoodPoisonable>()?.PoisonPercent>0)
                return new XElement("skipped",new XAttribute("def",d.defName));

            var e=new XElement("slot",new XAttribute("def",d.defName),new XAttribute("count",item.stackCount));
            e.SetAttributeValue("stuff",item.Stuff?.defName);
            e.SetAttributeValue("name",item.TryGetComp<CompGeneratedNames>()?.Name);
            if(Custom(d))e.SetAttributeValue("custom",true);
            if(d.useHitPoints)e.SetAttributeValue("hp",item.HitPoints);
            if(item.TryGetQuality(out var quality))e.SetAttributeValue("quality",(int)quality);
            if(item is Apparel {WornByCorpse:true})e.SetAttributeValue("tainted",true);
            e.SetAttributeValue("rot",item.TryGetComp<CompRottable>()?.RotProgress);
            e.SetAttributeValue("charges",item.TryGetComp<CompApparelVerbOwner_Charged>()?.RemainingCharges ??
                item.TryGetComp<CompEquippableAbilityReloadable>()?.RemainingCharges);
            if(item.TryGetComp<CompArt>()?.Active==true || item.TryGetComp<CompColorable>()?.Active==true || item.StyleDef!=null)
                e.SetAttributeValue("cosmetics",true);
            if(item is Genepack pack)
                foreach(var gene in pack.GeneSet.GenesListForReading)e.Add(new XElement("gene",gene.defName));
            if(item.TryGetComp<CompIngredients>() is CompIngredients food)
                foreach(var ingredient in food.ingredients)e.Add(new XElement("ingredient",ingredient.defName));
            if(item.TryGetComp<CompBladelinkWeapon>() is CompBladelinkWeapon persona)
                foreach(var trait in persona.TraitsListForReading)e.Add(new XElement("persona",trait.defName));
            return e;
        }

        internal static XElement Export(Wallet source,List<string> warnings)
        {
            var vault=new XElement("vault");
            foreach(var item in source.vault)
            {
                XElement e;
                try { e=Describe(item); }
                catch(Exception) { e=new XElement("skipped",new XAttribute("def",item.def.defName)); }
                if(e.Name=="skipped")warnings.Add("Vault • "+item.def.defName+" cannot be transferred safely.");
                vault.Add(e);
            }
            return vault;
        }

        private static T Resolve<T>(string id) where T:Def
        {
            if(string.IsNullOrWhiteSpace(id) || id.Length>512)throw new FormatException("Invalid definition name.");
            return DefDatabase<T>.GetNamedSilentFail(id) ?? throw new FormatException("Missing "+id+".");
        }

        private static Func<Thing> Plan(XElement e,List<string> warnings)
        {
            var d=Resolve<ThingDef>((string)e.Attribute("def"));
            if(!Portable(d))throw new FormatException("Unsupported item type.");
            var stuff=e.Attribute("stuff") is XAttribute s ? Resolve<ThingDef>(s.Value) : null;
            if(d.MadeFromStuff!=(stuff!=null) || (stuff!=null && !GenStuff.AllowedStuffsFor(d,TechLevel.Archotech,false).Contains(stuff)))
                throw new FormatException("Incompatible material.");
            int count=(int)e.Attribute("count");
            string name=(string)e.Attribute("name");
            int? hp=(int?)e.Attribute("hp"), quality=(int?)e.Attribute("quality"), charges=(int?)e.Attribute("charges");
            float? rot=(float?)e.Attribute("rot");
            bool tainted=(bool?)e.Attribute("tainted")??false;
            if(name!=null && (name.Length>512 || !d.HasAssignableCompFrom(typeof(CompGeneratedNames))))
                throw new FormatException("Changed weapon name component.");
            if(count<1 || count>d.stackLimit || hp<=0 || hp.HasValue!=d.useHitPoints ||
                quality<0 || quality>(int)QualityCategory.Legendary || quality.HasValue!=d.HasAssignableCompFrom(typeof(CompQuality)) ||
                charges<0 || charges.HasValue!=(d.HasAssignableCompFrom(typeof(CompApparelVerbOwner_Charged)) ||
                    d.HasAssignableCompFrom(typeof(CompEquippableAbilityReloadable))) ||
                rot.HasValue!=d.HasAssignableCompFrom(typeof(CompRottable)) ||
                (rot.HasValue && (!float.IsFinite(rot.Value) || rot<0)) || (tainted && !d.IsApparel))
                throw new FormatException("Invalid stack size or changed item properties.");
            if(e.Elements().Take(1025).Count()>1024)throw new FormatException("Too many item details.");
            var genes=e.Elements("gene").Select(x=>Resolve<GeneDef>(x.Value)).ToList();
            var ingredients=e.Elements("ingredient").Select(x=>Resolve<ThingDef>(x.Value)).ToList();
            var traits=e.Elements("persona").Select(x=>Resolve<WeaponTraitDef>(x.Value)).ToList();
            if((genes.Count>0)!=(d.thingClass==typeof(Genepack)) ||
                (ingredients.Count>0 && !d.HasAssignableCompFrom(typeof(CompIngredients))) ||
                (traits.Count>0)!=d.HasAssignableCompFrom(typeof(CompBladelinkWeapon)) ||
                traits.Any(t=>t.weaponCategory!=WeaponCategoryDefOf.BladeLink))
                throw new FormatException("Incompatible genes, ingredients or persona traits.");
            if(e.Attribute("cosmetics")!=null)warnings.Add("Vault • "+d.defName+" loses custom artwork, style or color.");
            if(e.Attribute("custom")!=null || Custom(d))
                warnings.Add("Vault • "+d.defName+" may lose custom mod data.");

            return ()=>{
                var item=ThingMaker.MakeThing(d,stuff);
                item.stackCount=count;
                if(name!=null)AccessTools.Field(typeof(CompGeneratedNames),"name").SetValue(item.TryGetComp<CompGeneratedNames>(),name);
                if(quality.HasValue)item.TryGetComp<CompQuality>().SetQuality((QualityCategory)quality.Value,null);
                if(hp.HasValue)item.HitPoints=Math.Min(item.MaxHitPoints,hp.Value);
                if(tainted)((Apparel)item).WornByCorpse=true;
                if(rot.HasValue)item.TryGetComp<CompRottable>().RotProgress=rot.Value;
                if(charges.HasValue)
                {
                    if(item.TryGetComp<CompApparelVerbOwner_Charged>() is CompApparelVerbOwner_Charged gear)
                        AccessTools.Field(typeof(CompApparelVerbOwner_Charged),"remainingCharges").SetValue(gear,Math.Min(charges.Value,gear.MaxCharges));
                    else if(item.TryGetComp<CompEquippableAbilityReloadable>() is CompEquippableAbilityReloadable weapon)
                        weapon.RemainingCharges=Math.Min(charges.Value,weapon.MaxCharges);
                }
                if(item is Genepack pack)pack.Initialize(genes);
                foreach(var ingredient in ingredients)item.TryGetComp<CompIngredients>().RegisterIngredient(ingredient);
                if(traits.Count>0)
                {
                    var list=item.TryGetComp<CompBladelinkWeapon>().TraitsListForReading;
                    list.Clear();
                    list.AddRange(traits);
                }
                return item;
            };
        }

        internal static void Import(XElement vault,Wallet target,List<string> warnings)
        {
            if(vault==null)return;
            var slots=new List<Func<Thing>>();
            pending.Add(target,slots);
            int seen=0;
            foreach(var e in vault.Elements())
            {
                if(++seen>Math.Min(4096,target.shipLaunches))
                {
                    warnings.Add("Vault • Excess slots have been skipped.");
                    break;
                }
                string id=(string)e.Attribute("def")??"unknown item";
                if(e.Name!="slot"){warnings.Add("Vault • "+id+" cannot be transferred safely.");continue;}
                try { slots.Add(Plan(e,warnings)); }
                catch(Exception ex)
                {
                    warnings.Add("Vault • Skipped "+id+". "+(ex is FormatException ? ex.Message : "Invalid item data."));
                }
            }
        }

        internal static bool Restore(Wallet target,List<string> warnings)
        {
            if(!pending.TryGetValue(target,out var slots))return true;
            try
            {
                if(target.vault.Count!=0 || slots.Count>target.shipLaunches)return false;
                foreach(var make in slots)
                    if(!target.vault.TryAdd(make(),false))throw new InvalidOperationException();
                pending.Remove(target);
                return true;
            }
            catch(Exception)
            {
                target.vault.Clear();
                warnings.Add("Could not recreate a vault item. Import cancelled.");
                return false;
            }
        }
    }
}
