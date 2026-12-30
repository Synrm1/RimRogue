using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal bool Bio => group==TrialGroup.Biotech && id.StartsWith("bt",StringComparison.Ordinal);
        internal bool BioCombat => Bio && id is "bt16" or "bt17" or "bt18" or "bt19" or "bt23" or "bt44" or "bt45" or "bt46" or "bt66"
            or "bt67" or "bt68" or "bt69" or "bt70" or "bt71" or "bt72" or "bt73" or "bt74" or "bt76" or "bt77" or "bt80" or "bt82" or "bt84" or "bt85" or "bt86";
        internal bool BioTimed => id is "bt12" or "bt46" or "bt47" or "bt53" or "bt57" or "bt75" or "bt78";
        private int BioDays(double scale)
        {
            if(BioTimed)return Target(scale);
            if(id=="bt02")return 10*Target(scale);
            if(id=="bt11")return Target(scale)+Reward(18,100-30*scale);
            if(id=="bt77")return days;
            if(id is "bt63" or "bt66")return Reward(days,100+40*scale);
            if(id is "bt82" or "bt61" or "bt62" or "bt43" or "bt54")return Reward(days,100+20*scale);
            return Reward(days,100-20*scale);
        }
        private static IEnumerable<Trial> BiotechTrials()
        {
            const TrialGroup g=TrialGroup.Biotech;
            const TrialRule work=TrialRule.Deadline,story=TrialRule.Encounter;
            yield return new Trial(g,work,TrialTier.Common,"bt02","Battery Powered","Fully recharge {0} controlled mechs from 25% energy or lower. A new discharge starts another cycle.",8,3,12,8);
            yield return new Trial(g,work,TrialTier.Uncommon,"bt04","Automated Agriculture","Harvest {0} units of food with mechs. Colonists must leave food harvesting to mechs.",18,120,15,900);
            yield return new Trial(g,work,TrialTier.Rare,"bt05","Industrial Revolution","Have mechs manufacture goods worth {0:N0} silver.",32,750,20,5500);
            yield return new Trial(g,work,TrialTier.Rare,"bt06","Expanding Influence","Increase total mechanitor bandwidth by {0} above the starting capacity.",30,2,25,10);
            yield return new Trial(g,work,TrialTier.Rare,"bt07","Reassembled","Resurrect {0} destroyed friendly mechanoid{3}.",40,1,25,4);
            yield return new Trial(g,work,TrialTier.Legendary,"bt11","The Machine Collective","Keep three controlled mechanoids per human colonist for {0} consecutive days.",140,30,48,40);
            yield return new Trial(g,work,TrialTier.Legendary,"bt12","Post-Scarcity","Rely on an active mech workforce for {0} days. Humans may not build, mine, farm, haul, clean or produce goods.",155,20,20,30);
            yield return new Trial(g,work,TrialTier.Rare,"bt16","Scythe Squadron","Defeat a mass assault of scythers.",35,1,10,1);
            yield return new Trial(g,work,TrialTier.Rare,"bt17","Death from Afar","Repel a combined pikeman and lancer firing line.",40,1,10,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt18","Walking Fortresses","Destroy an armored column of centipedes and legionaries.",75,1,15,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt19","The Swarm","Defend against {0} waves of militors, two days apart.",85,3,18,6);
            yield return new Trial(g,work,TrialTier.Legendary,"bt23","The Unholy Trinity","Defeat a Diabolus, War Queen and Apocriton with their escorts in one assault.",185,1,20,1);
            yield return new Trial(g,work,TrialTier.Common,"bt25","Genetic Diversity","Acquire {0} new genepacks with distinct gene combinations. Visiting donors are provided.",8,3,15,7);
            yield return new Trial(g,work,TrialTier.Uncommon,"bt26","The Gene Bank","Store {0} different genes in powered gene banks at the same time.",18,6,20,24);
            yield return new Trial(g,work,TrialTier.Uncommon,"bt27","Genetic Research","Extract genepacks from {0} different xenotypes. Visiting donors are provided.",22,2,25,5);
            yield return new Trial(g,work,TrialTier.Rare,"bt28","Metabolic Equilibrium","Assemble and implant a xenogerm with zero metabolism and at least {0} complexity.",40,3,20,12);
            yield return new Trial(g,work,TrialTier.Rare,"bt29","Specialized Evolution","Assemble a xenogerm with {0} distinct skill-enhancing genes.",35,2,20,5);
            yield return new Trial(g,work,TrialTier.Rare,"bt30","Genetic Warfare","Assemble a xenogerm with {0} distinct combat enhancements.",40,2,20,5);
            yield return new Trial(g,work,TrialTier.Rare,"bt31","Adapt or Die","Implant a colonist with a new gene improving resistance to the local temperature extreme.",38,1,18,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt32","Beyond the Genome","Assemble and implant a xenogerm with at least {0} complexity.",65,7,25,22);
            yield return new Trial(g,work,TrialTier.Epic,"bt33","Playing God","Assemble and implant a xenogerm containing at least {0} archite gene{3}.",75,1,25,2);
            yield return new Trial(g,work,TrialTier.Epic,"bt34","A New Humanity","Implant the same newly assembled genetic design in {0} different colonists. Volunteer recipients are provided if needed.",85,2,30,5);
            yield return new Trial(g,work,TrialTier.Legendary,"bt36","The Perfect Organism","Assemble a xenogerm of complexity {0} or higher with at least two archite genes and nonnegative metabolism.",170,10,35,24);
            yield return new Trial(g,work,TrialTier.Common,"bt38","Blood Bank","Produce {0} hemogen packs by extraction.",8,3,15,10);
            yield return new Trial(g,work,TrialTier.Uncommon,"bt39","Well Fed","Keep every colonist who uses hemogen above 50% for {0} consecutive days.",20,4,18,10);
            yield return new Trial(g,work,TrialTier.Uncommon,"bt40","Eternal Slumber","Complete {0} full deathrest cycle{3} begun during the trial.",22,1,18,2);
            yield return new Trial(g,work,TrialTier.Rare,"bt41","The Crimson Chamber","Build a chamber with a deathrest bed and {0} functional deathrest devices, including a new device.",40,2,30,5);
            yield return new Trial(g,work,TrialTier.Epic,"bt43","A New Immortal","Create {0} new sanguophage colonist{3} by gene implantation. Volunteers arrive if needed.",70,1,30,2);
            yield return new Trial(g,work,TrialTier.Epic,"bt44","The Sleeping Count","Protect a visiting sanguophage through a full deathrest and defeat the hunters.",75,1,15,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt45","Vampire Hunters","Destroy a hostile sanguophage and defeat the armed entourage at a marked stronghold.",80,1,24,1);
            yield return new Trial(g,work,TrialTier.Legendary,"bt46","The Crimson Court","Host a court of sanguophages for {0} days. Keep their hemogen above zero and repel the hunters.",150,15,15,21);
            yield return new Trial(g,work,TrialTier.Legendary,"bt47","Children of the Night","Survive {0} days. Direct sunlight severely weakens every colonist.",130,30,30,40);
            yield return new Trial(g,work,TrialTier.Rare,"bt53","Clean Industry","Maintain a working mech force for {0} days without increasing settlement pollution above the starting level.",40,20,20,28);
            yield return new Trial(g,work,TrialTier.Epic,"bt54","Atomic Disposal","Destroy {0} wastepacks in wastepack atomizers. Wastepacks are supplied.",75,25,35,120);
            yield return new Trial(g,work,TrialTier.Legendary,"bt57","Environmental Disaster","Survive recurring pollution outbreaks for {0} days. Keep settlement pollution at or below 50%.",145,25,25,40);
            yield return new Trial(g,work,TrialTier.Common,"bt59","Eager Learner","Keep one child's learning above 80% for {0} consecutive days.",10,2,12,5);
            yield return new Trial(g,work,TrialTier.Uncommon,"bt60","Private Education","Have colonists complete {0} teaching sessions.",20,3,20,12);
            yield return new Trial(g,work,TrialTier.Rare,"bt61","Growing Minds","Help a child reach a growth moment at tier {0} or higher.",42,5,35,8);
            yield return new Trial(g,work,TrialTier.Rare,"bt62","Artificial Childhood","Advance one child's biological age by {0} years inside a growth vat.",45,2,35,5);
            yield return new Trial(g,work,TrialTier.Epic,"bt63","The Orphanage","Shelter {0} orphaned children until their faction collects them.",75,3,12,6);
            yield return new Trial(g,work,TrialTier.Legendary,"bt66","No Child Left Behind","Defend {0} refugee children through repeated attacks. After the first day keep each child's mood and learning above 50%.",160,4,18,7);
            yield return new Trial(g,work,TrialTier.Rare,"bt67","Neanderthal Onslaught","Defeat a mass melee assault of Neanderthals.",40,1,10,1);
            yield return new Trial(g,work,TrialTier.Rare,"bt68","Breathing Fire","Repel Impids armed with incendiary weapons.",40,1,10,1);
            yield return new Trial(g,work,TrialTier.Rare,"bt69","Chemical Warfare","Repel Wasters with tox gas weapons during a pollution outbreak.",45,1,12,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt70","The Warborn","Defeat a heavily armed Hussar squad supplied with go-juice.",75,1,15,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt71","Beneath the Mountain","Stop a Dirtmole breaching assault.",70,1,15,1);
            yield return new Trial(g,work,TrialTier.Epic,"bt72","The Genetic Menagerie","Survive {0} waves of distinct specialized xenotypes.",85,3,20,5);
            yield return new Trial(g,work,TrialTier.Legendary,"bt73","Apex Humanity","Defeat elite soldiers engineered for melee strength, speed, healing and damage resistance.",150,1,20,1);
            yield return new Trial(g,work,TrialTier.Legendary,"bt74","The Blood Legion","Defeat sanguophages and their armed human retainers during an eclipse.",165,1,20,1);
            yield return new Trial(g,story,TrialTier.Mythical,"bt75","The Great Mutation","Survive 45 days of accumulating temporary mutations. Every five days each colonist receives another genetic change.",350,45,45,45);
            yield return new Trial(g,story,TrialTier.Mythical,"bt76","The Machine Uprising","Destroy three transmission stations. A growing number of your mechanoids will turn hostile every few days. Save at least one.",400,3,55,3);
            yield return new Trial(g,story,TrialTier.Mythical,"bt77","The Last Humans","Recover samples at three laboratories to cure a worsening plague. Human recruitment is blocked for 60 days. Survive until quarantine ends.",350,3,60,3);
            yield return new Trial(g,story,TrialTier.Mythical,"bt78","The Red Sun","Survive 45 days of toxic sunlight. Shelter under roofs or use genetic toxin resistance.",375,45,45,45);
            yield return new Trial(g,story,TrialTier.Mythical,"bt80","The Blood Moon","Defeat hunting parties to reveal {0} strongholds. Clear them and destroy the ancient progenitor to end the eclipse.",400,3,55,4);
            yield return new Trial(g,story,TrialTier.Mythical,"bt82","The Perfect Replica","Repel {0} generations of enhanced replicas at ten-day intervals, then destroy the laboratory.",350,3,60,4);
            yield return new Trial(g,story,TrialTier.Mythical,"bt84","The Poisoned World","Destroy three Waster industrial facilities. Pollution spreads at every settlement until the last facility falls. Pumps slow the spread.",450,3,55,3);
            yield return new Trial(g,story,TrialTier.Mythical,"bt85","The Genesis Project","Operate an assembler with two linked gene banks and a gene processor. Recover both laboratories' gene samples and implant {0} colonists with enhanced designs using the recovered material. Repel rival assaults.",500,3,65,6);
            yield return new Trial(g,story,TrialTier.Mythical,"bt86","The Mechanical God","Defeat scouting waves, simultaneous bosses amid electronic interference, and hostile factories. Destroy the mechanical intelligence inside its fortress.",600,4,70,4);
        }
    }

    internal sealed partial class TrialState
    {
        internal List<Pawn> bioGuests=new List<Pawn>();
        internal List<Pawn> rebels=new List<Pawn>();
        internal List<Pawn> exposedPawns=new List<Pawn>();
        internal List<Gene> mutations=new List<Gene>();
        internal List<Thing> factories=new List<Thing>();
        internal int bioNext,bioStage,bioLast,bioBaseline;
        internal void ExposeBio()
        {
            if(Scribe.mode==LoadSaveMode.Saving)
            {
                mutations.RemoveAll(g=>g?.pawn?.genes?.Xenogenes.Contains(g)!=true);
                factories.RemoveAll(b=>b==null || b.Destroyed);
                raiders.RemoveAll(p=>p==null || p.Dead || p.Destroyed);
                rebels.RemoveAll(p=>p==null || p.Dead || p.Destroyed);
            }
            ExposeWar();
            ExposeFleet();
            Scribe_Values.Look(ref bioNext,"bioNext");
            Scribe_Values.Look(ref bioStage,"bioStage");
            Scribe_Values.Look(ref bioLast,"bioLast");
            Scribe_Values.Look(ref bioBaseline,"bioBaseline");
            Scribe_Collections.Look(ref bioGuests,"bioGuests",LookMode.Reference);
            Scribe_Collections.Look(ref rebels,"bioRebels",LookMode.Reference);
            if(id is "bt47" or "bt77")
            {
                if(Scribe.mode==LoadSaveMode.Saving)exposedPawns.RemoveAll(p=>p==null || p.Destroyed);
                Scribe_Collections.Look(ref exposedPawns,"trialExposedPawns",LookMode.Reference);
                if(Scribe.mode==LoadSaveMode.PostLoadInit)exposedPawns??=new List<Pawn>();
            }
            Scribe_Collections.Look(ref mutations,"trialMutations",LookMode.Reference);
            Scribe_Collections.Look(ref factories,"mechFactories",LookMode.Reference);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                bioGuests??=new List<Pawn>();
                rebels??=new List<Pawn>();
                mutations??=new List<Gene>();
                factories??=new List<Thing>();
            }
        }
    }
}
