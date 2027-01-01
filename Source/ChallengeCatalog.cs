using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal sealed class Challenge
    {
        internal readonly string group,id,name,description,alternative;
        internal readonly int bonus;
        private Challenge(string group,string id,string name,int bonus,string description,string alternative=null)
        {
            this.group=group; this.id=id; this.name=name; this.bonus=bonus;
            this.description=description; this.alternative=alternative;
        }

        internal static readonly Challenge[] All={
            new Challenge("Skills","combat","Rusty Aim",5,"Start Shooting and Melee at zero."),
            new Challenge("Skills","field","Green Hands",8,"Start Construction, Mining, Plants and Animals at zero."),
            new Challenge("Skills","craft","Apprentice",7,"Start Cooking, Crafting and Artistic at zero."),
            new Challenge("Skills","study","Lost Knowledge",5,"Start Medical, Social, Intellectual and extra modded skills at zero."),
            new Challenge("Skills","passions","Fading Fire",10,"Suspend purchased passions. Natural passions stay."),

            new Challenge("Supplies","half","Half Rations",10,"Start with half your available RP, rounded down. Your RP limit stays the same.","empty"),
            new Challenge("Supplies","empty","Empty Pockets",20,"Start with zero RP. Recover RP up to your normal limit.","half"),
            new Challenge("Supplies","road","The Long Road",25,"Recover half your usual daily RP, including prestige bonuses."),
            new Challenge("Supplies","items","Self Made",15,"Close the item shop, including shopping lists and instant installs."),
            new Challenge("Supplies","events","Fate's Hands",10,"Close the event shop. Natural events still occur."),
            new Challenge("Supplies","offers","Luck of the Draw",5,"Give up buying trial offers. Free offers arrive as usual."),

            new Challenge("Legacy","traits","Unwritten",10,"Suspend positive traits bought with MP. Keep drawbacks and innate traits."),
            new Challenge("Legacy","deposit","Leave No Trace",4,"No vault deposits. Items already stored stay safe."),
            new Challenge("Legacy","withdraw","Under Seal",4,"No vault withdrawals. Items can still carry over to later lives."),
            new Challenge("Legacy","repair","Wear and Tear",2,"Disable vault repairs. Ordinary repairs are unaffected."),
            new Challenge("Legacy","mechs","Cold Start",5,"Leave your purchased starting mechs behind. Keep the mechlink and bandwidth."),
            new Challenge("Legacy","endo","Original Blood",8,"Suspend purchased endogenes. Keep your natural genes."),
            new Challenge("Legacy","xeno","Fixed Genome",7,"Close the xenogene shop. Ordinary gene implantation still works."),

            new Challenge("Powers","casts","Forgotten Arts",5,"Suspend permanent psycasts. Keep your inherited psylink levels.","psychic"),
            new Challenge("Powers","psychic","Severance",12,"Suspend the entire psychic inheritance, including psylink levels and permanent psycasts.","casts"),
            new Challenge("Powers","heat","Burnout",5,"Disable Erase Heat. Use normal ways to reduce neural heat."),
            new Challenge("Powers","abilities","Dormant Gifts",6,"Suspend inherited Anomaly abilities. Void touched is a separate choice."),
            new Challenge("Powers","anomalyTraits","Human Nature",5,"Suspend beneficial Anomaly traits. Keep drawbacks."),
            new Challenge("Powers","void","Beyond Reach",7,"Suspend Void touched and its granted effects.")
        };

        internal bool Available => id switch
        {
            "endo" or "xeno" or "mechs" => ModsConfig.BiotechActive,
            "casts" => ModsConfig.RoyaltyActive && !RogueRun.Expanded,
            "heat" or "psychic" => ModsConfig.RoyaltyActive,
            "abilities" or "anomalyTraits" or "void" => ModsConfig.AnomalyActive,
            _ => true
        };

        // Convert saved bundles for both active lives and between-life checkpoints.
        internal static bool Normalize(HashSet<string> ids)
        {
            if(ids.Remove("skills")) ids.UnionWith(new[]{"combat","field","craft","study"});
            if(ids.Remove("sealed")) ids.UnionWith(new[]{"deposit","withdraw","repair"});
            if(ids.Remove("genes")) ids.UnionWith(new[]{"endo","xeno"});
            if(ids.Remove("mortal")) ids.UnionWith(new[]{"psychic","abilities","anomalyTraits","void"});
            if(ids.Contains("empty")) ids.Remove("half");
            if(ids.Contains("psychic")) ids.Remove("casts");
            return ids.RemoveWhere(id=>!All.Any(c=>c.id==id))>0;
        }

        internal static string SkillGroup(SkillDef def)
        {
            if(def==SkillDefOf.Shooting || def==SkillDefOf.Melee) return "combat";
            if(def==SkillDefOf.Construction || def==SkillDefOf.Mining || def==SkillDefOf.Plants || def==SkillDefOf.Animals) return "field";
            if(def==SkillDefOf.Cooking || def==SkillDefOf.Crafting || def==SkillDefOf.Artistic) return "craft";
            return "study";
        }
    }
}
