using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using UnityEngine;

namespace RimRogue
{
    // Snapshot the loadout before combat. Recovering the original corpse is never
    // required, and a return cannot take weapons or genes off the original pawn.
    internal sealed class WarGear : IExposable
    {
        private ThingDef def,stuff;
        private QualityCategory grade;
        public WarGear() {}
        internal WarGear(ThingWithComps item)
        {
            def=item.def;
            stuff=item.Stuff;
            item.TryGetQuality(out grade);
        }
        public void ExposeData()
        {
            Scribe_Defs.Look(ref def,"def");
            Scribe_Defs.Look(ref stuff,"stuff");
            Scribe_Values.Look(ref grade,"grade");
        }
        internal void Equip(Pawn p)
        {
            if(def==null)return;
            var item=ThingMaker.MakeThing(def,def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
            item.TryGetComp<CompQuality>()?.SetQuality(grade,ArtGenerationContext.Outsider);
            if(item is Apparel apparel && p.apparel!=null) p.apparel.Wear(apparel,false);
            else if(item is ThingWithComps weapon && p.equipment!=null)p.equipment.AddEquipment(weapon);
        }
    }

    internal sealed class WarEcho : IExposable
    {
        internal int pawnId;
        internal bool fallen;
        private PawnKindDef kind;
        private string name;
        private Gender gender;
        private HairDef hair;
        private Color hairColor;
        private HeadTypeDef head;
        private BodyTypeDef body;
        private List<WarGear> equipment;
        private bool generatedGear;
        private List<GeneDef> natural,acquired;
        private XenotypeDef xenotype;
        private List<AbilityDef> abilities;
        private int psylink;
        private List<SkillDef> skills;
        private List<int> levels;
        public WarEcho(){}
        internal WarEcho(Pawn original,bool protagonist,bool afterDeath=false)
        {
            pawnId=original.thingIDNumber;
            name=original.Name?.ToStringShort ?? original.LabelShort;
            gender=original.gender;
            kind=original.kindDef;
            hair=original.story?.hairDef;
            hairColor=original.story?.HairColor ?? Color.white;
            head=original.story?.headType;
            body=original.story?.bodyType;
            equipment=new List<WarGear>();
            generatedGear=afterDeath;
            if(original.apparel!=null)
                foreach(var piece in original.apparel.WornApparel)equipment.Add(new WarGear(piece));
            if(original.equipment?.Primary!=null)equipment.Add(new WarGear(original.equipment.Primary));
            skills=original.skills?.skills.Select(s=>s.def).ToList();
            levels=original.skills?.skills.Select(s=>s.levelInt).ToList();
            if(!protagonist)return;
            if(ModsConfig.BiotechActive && original.genes!=null)
            {
                natural=original.genes.Endogenes.Select(g=>g.def).ToList();
                acquired=original.genes.Xenogenes.Select(g=>g.def).ToList();
                xenotype=original.genes.Xenotype;
            }
            abilities=original.abilities?.abilities.Select(a=>a.def).Distinct().ToList();
            if(ModsConfig.RoyaltyActive)psylink=original.GetPsylinkLevel();
        }
        public void ExposeData()
        {
            Scribe_Values.Look(ref pawnId,"source");
            Scribe_Values.Look(ref fallen,"fallen");
            Scribe_Values.Look(ref name,"name");
            Scribe_Values.Look(ref gender,"gender");
            Scribe_Defs.Look(ref kind,"kind");
            Scribe_Defs.Look(ref hair,"hair");
            Scribe_Values.Look(ref hairColor,"hairColor");
            Scribe_Defs.Look(ref head,"head");
            Scribe_Defs.Look(ref body,"body");
            Scribe_Collections.Look(ref equipment,"equipment",LookMode.Deep);
            Scribe_Values.Look(ref generatedGear,"generatedGear");
            Scribe_Collections.Look(ref skills,"skills",LookMode.Def);
            Scribe_Collections.Look(ref levels,"levels",LookMode.Value);
            Scribe_Collections.Look(ref natural,"natural",LookMode.Def);
            Scribe_Collections.Look(ref acquired,"acquired",LookMode.Def);
            Scribe_Defs.Look(ref xenotype,"xenotype");
            Scribe_Collections.Look(ref abilities,"abilities",LookMode.Def);
            Scribe_Values.Look(ref psylink,"psylink");
        }
        internal Pawn Create(Map map,Faction faction,bool usurper)
        {
            var request=new PawnGenerationRequest(kind ?? PawnKindDefOf.Colonist,faction,tile:map.Tile,
                forceGenerateNewPawn:true,canGeneratePawnRelations:false,allowAddictions:false,
                fixedGender:gender,forceNoGear:!generatedGear,forbidAnyTitle:true);
            Pawn p=PawnGenerator.GeneratePawn(request);
            // Parent name generation assumes that a humanlike relative has a NameTriple.
            // A returning fighter may be snapshotted repeatedly over the six waves.
            string title=usurper ? "Usurper" : "Returned";
            string suffix=" the "+title;
            string callsign=name.EndsWith(suffix,StringComparison.Ordinal) ? name : name+suffix;
            p.Name=p.RaceProps.Humanlike ? new NameTriple(name,callsign,title) : new NameSingle(callsign);
            if(p.genes!=null && natural!=null && acquired!=null)
            {
                foreach(var old in p.genes.GenesListForReading.ToList())p.genes.RemoveGene(old);
                if(xenotype!=null)p.genes.SetXenotypeDirect(xenotype);
                foreach(var gene in natural)if(gene!=null)p.genes.AddGene(gene,false);
                foreach(var gene in acquired)if(gene!=null)p.genes.AddGene(gene,true);
            }
            if(p.story!=null)
            {
                if(hair!=null)p.story.hairDef=hair;
                p.story.HairColor=hairColor;
                if(head!=null)p.story.headType=head;
                if(body!=null)p.story.bodyType=body;
            }
            if(p.skills!=null && skills!=null && levels!=null)
                for(int i=0;i<Math.Min(skills.Count,levels.Count);i++)
                    if(skills[i]!=null)p.skills.GetSkill(skills[i]).levelInt=levels[i];
            if(ModsConfig.RoyaltyActive && psylink>p.GetPsylinkLevel())
            {
                p.ChangePsylinkLevel(psylink-p.GetPsylinkLevel(),false);
                p.psychicEntropy?.OffsetPsyfocusDirectly(1f);
            }
            if(abilities!=null && p.abilities!=null)
            {
                foreach(var extra in p.abilities.abilities.ToList())
                    if(extra.def.IsPsycast && !abilities.Contains(extra.def))p.abilities.RemoveAbility(extra.def);
                foreach(var def in abilities)
                    if(def!=null && p.abilities.GetAbility(def)==null)p.abilities.GainAbility(def);
            }
            if(!generatedGear)
            {
                p.equipment?.DestroyAllEquipment();
                p.apparel?.DestroyAll();
                foreach(var item in equipment)item?.Equip(p);
            }
            if(!usurper)
            {
                foreach(var skill in new[]{SkillDefOf.Melee,SkillDefOf.Shooting})
                    if(p.skills?.GetSkill(skill) is SkillRecord r && !r.TotallyDisabled)
                        r.Level=Math.Max(r.Level,Math.Min(20,r.Level+3));
                p.health.AddHediff(DefDatabase<HediffDef>.GetNamed("RimRogue_Juggernaut"));
            }
            return p;
        }
    }
}
