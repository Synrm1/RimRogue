using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal bool Dark=>group==TrialGroup.Anomaly && id.Length==5 && id.StartsWith("an",StringComparison.Ordinal) && char.IsDigit(id[2]);
        internal int DarkNo=>(id[2]-'0')*100+(id[3]-'0')*10+id[4]-'0';
        internal bool DarkCombat=>DarkNo is 5 or 12 or 14 or 37 or 43 or 44 or 53 or 56 or 57 or 59 or 60 or 61 or 62 or 65 or 66 or 67 or 68 or 69 or 70 or 73 or 76 or 77 or 78 or 80 or 83 or 89 or 92 or 93 or 95 or 96 or 97 or >=101;
        private int DarkDays(double scale)
        {
            int goal=Target(scale);
            return DarkNo switch {
                8 or 104=>days,
                83=>goal,
                45 or 46 or 56 or 75 or 77 or 12 or 65=>days+goal-target,
                110=>days,
                101 or 105 or 108 or 112 or 113 or 114 or 115 or 14 or 78 or 89 or 90 or 94 or 96 or 97=>Reward(days,100-15*scale),
                4 or 7 or 10 or 16 or 18 or 19 or 20 or 21 or 22 or 31 or 32 or 33 or 34 or 43 or 44 or 50 or 54 or 69=>Reward(days,100+40*scale),
                _=>Reward(days,100-20*scale)
            };
        }
        private static IEnumerable<Trial> DarkTrials()
        {
            const TrialGroup g=TrialGroup.Anomaly;
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"an001","Field Research","Study contained entities {0} times.",8,2,15,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"an002","First Extraction","Manually extract {0} bioferrite from living captives.",10,5,20,25);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an004","High Security","Keep {0} occupied platforms under active inhibitors for three consecutive days.",18,2,20,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an005","Living Specimen","Subdue and contain the marked entity alive. A shock lance is supplied.",20,1,12,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an006","Maximum Security","Build a new holding platform with at least {0} containment strength.",35,100,30,180);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an007","The Screaming Grid","Generate {0} watt-days using electroharvesters.",40,1000,25,10000);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an008","Humane Containment","Keep {0} starting captives alive and contained for 15 days. No deaths or escapes among the marked specimens.",45,2,15,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an009","Dangerous Cargo","Contain all {0} incoming incapacitated specimens alive.",45,2,10,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an010","The Menagerie","Maintain {0} different captive species at once. Missing specimens arrive for capture.",70,4,45,8);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an012","The Impossible Prison","Confine a supplied high-risk entity for {0} consecutive days under increased escape pressure.",85,5,25,12);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an014","The Last Delivery","Bring {0} sealed live specimens by caravan to a marked containment station. Protect the cargo through two ambushes and secure the destination.",170,3,40,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"an015","Strange Materials","Extract or harvest {0} bioferrite from entities or harbinger trees.",8,10,20,40);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an016","The Dark Harvest","Harvest {0} mature harbinger tree{3} for twisted meat and bioferrite.",20,1,30,3);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an017","Experimental Medicine","Synthesize {0} doses of anomalous serum.",18,2,25,8);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an018","Dark Artistry","Make {0} void sculpture{3} of {2} quality.",22,1,25,4);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an019","Industrialized Horror","Collect {0} bioferrite from automated harvesters only.",40,30,35,160);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an020","The Apothecary","Produce {0} different kinds of anomalous serum.",45,2,30,4);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an021","Hellfire","Craft {0} hellcat rifles and incinerators of {2} quality. Make at least one of each.",45,2,40,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an022","Weapons of Madness","Craft {0} shard insanity, shard shock or biomutation lance{3}.",40,1,40,4);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"an028","The First Circle","Successfully perform a psychic ritual.",10,1,15,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an029","Proper Attire","Finish a psychic ritual with every invoker and chanter in ritual apparel.",20,1,18,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an031","A Strong Connection","Successfully perform a psychic ritual at {0}% quality or better.",40,55,25,90);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an032","The Sanctum","Link {0} functional shard beacons and void sculptures to one indoor ritual spot. Include both types.",40,3,30,8);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an033","Stolen Knowledge","Transfer {0} skill XP to an invoker through philophagy.",40,1000,35,8000);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an034","Borrowed Time","Reclaim {0} biological years with chronophagy.",40,2,35,8);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an035","Unwanted Guests","Use skip abduction, then imprison the abducted pawn.",40,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an036","Second Life","Successfully imbue a colonist with death refusal.",45,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an037","The Great Provocation","Complete Void Provocation and overcome the resulting threat.",45,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an041","A Perfect Ceremony","Complete a psychic ritual at 100% quality.",90,100,30,100);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an043","War of the Occult","Break {0} Horaxian ritual sieges, performing a successful psychic counter-ritual during each.",160,3,40,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an044","Communion","Complete five indicated psychic rituals in order. Repel each attempt to disrupt the circle.",175,5,60,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"an045","A Strange Visitor","Perform one surgical inspection on the visitor and keep them alive for {0} days.",10,3,10,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an046","Carnivorous Appetite","Keep one ghoul at or above 40% food for {0} consecutive days.",20,10,25,14);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an049","Beyond Humanity","Complete a ghoul infusion.",40,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an050","Reinforced Flesh","Install {0} different new enhancements in one ghoul.",40,2,40,3);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an051","A Gift from the Void","Use a beneficial creepjoiner ability on another colonist.",45,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an053","The Stranger's Secret","Surgically inspect and treat the visitor without a colony casualty.",80,1,20,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an054","Flesh and Steel","Give one ghoul {0} enhancements including a ghoul implant and an artificial body part. At least one enhancement must be new.",85,3,45,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an056","The Unwelcome Guests","Host several strangers for {0} days. Surgically inspect and treat every visitor.",85,10,25,18);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an057","The Ghoul King","Defeat the augmented ghoul king and the royal pack.",165,1,15,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an059","Tripwire","Detect a trial sightstealer with a proximity detector, then clear the attack.",20,1,10,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an060","Something in the Dark","Repel {0} sightstealer incursions from different directions.",40,3,14,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an061","The Hunt Begins","Protect the marked herd from the chimera pack. All of the animals must survive.",35,1,12,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an062","Artillery of Flesh","Defeat a ranged gorehulk assault.",40,1,12,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an065","A Spine in a Box","Defeat the revenant and keep its recovered spine contained for {0} days.",80,5,30,12);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an066","Biological Warfare","Eliminate the fleshbeasts erupting inside the settlement.",80,1,10,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an067","The Beast Below","Descend into the pit gate, kill the dreadmeld and bring the expedition back alive before collapse.",90,1,30,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an068","Predator and Prey","Defeat a coordinated assault of devourers, chimeras and sightstealers.",85,1,12,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an069","The Necromancer","Have your deadlife shamblers eliminate {0} marked attackers.",85,2,15,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an070","The Unseen War","Defeat a revenant and its sightstealers during a solar flare.",170,1,12,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an073","The Promised Death","Survive a nociosphere onslaught and defeat the simultaneous raiders.",160,1,15,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an075","Red Skies","Weather {0} days of blood rain without a colonist entering a murderous rage.",20,3,12,7);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an076","The Walking Cemetery","Dispose of {0} delivered corpses during a deathpall. Eliminate any that rise and dispose of their remains.",45,5,15,12);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an077","Let There Be Light","Keep colonists, prisoners and guests in the light indoors for {0} consecutive days of unnatural darkness.",45,3,18,8);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an078","The Distress Signal","Recover evidence from a generated distress site while a colonist is present.",45,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an080","Nocturnal Extermination","Destroy {0} marked noctoliths and defeat their noctol guardians.",85,2,20,5);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an083","No Body Left Behind","Survive {0} days of deathpall and three raids. No fallen friendly or guest may reanimate.",175,7,20,14);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Common,"an087","Forbidden Texts","Spend {0} colonist-hours reading the supplied anomalous tome.",8,2,12,6);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Uncommon,"an088","Strange Geometry","Finish studying the marked obelisk.",20,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an089","The Collector","Recover {0} physical archotech shards from marked anomalous sites.",45,2,35,4);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Rare,"an090","An Unnatural Reflection","Investigate the supplied unnatural corpse until you discover how to destroy it.",40,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an092","Seeing Double","Duplicate a volunteer using the corrupted obelisk. Resolve any hostility and keep the original safe for three days.",85,1,25,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an093","Lost in Translation","Recover the marked artifact in the warped obelisk’s labyrinth and escape with it.",90,1,30,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an094","The Golden Obsession","Study and deactivate the golden cube before too many colonists become obsessed.",90,1,40,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an095","The Thing Among Us","Surgically inspect at least one visitor, expose the metalhorror infection and destroy the parasites.",85,1,20,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Epic,"an096","The Exorcist","Permanently destroy the unnatural corpse while its marked victim is alive.",80,1,30,1);
            yield return new Trial(g,TrialRule.Deadline,TrialTier.Legendary,"an097","Three Monuments","Investigate and safely deactivate all three obelisks before any activates.",175,3,55,3);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an101","The Last Uninfected","Surgically inspect at least one refugee, find all hidden metalhorrors, destroy them and keep at least half the refugees alive through five clean days.",400,5,35,5);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an104","The Prison Is the Power Plant","Survive 30 days without conventional generation. Maintain occupied containment and anomalous power, and repel sabotage every five days.",375,30,30,30);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an105","The Funeral That Never Ends","Research every marked corpse and complete a psychic ritual to destroy them together. Keep every victim alive. Failed disposal accelerates awakening.",400,2,45,4);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an108","The Orchard of the Dead","Feed or contain the invading harbinger grove. Keep the colony fed, harvest three mature seeds and destroy the original tree.",375,3,45,3);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an110","The Siege From Within","Recapture the escapees of each seven-day pulse and destroy all three transmitters.",425,3,28,3);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an112","A City of Meat","Rescue the researchers and recover their work from two outposts. Contain outbreaks at home and destroy the city’s central nucleus.",500,3,50,3);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an113","The Hollow Colony","Investigate a worsening affliction, construct the stabilizer and defend it until recovery. Needs remain active as work, movement and consciousness deteriorate.",450,1,40,1);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an114","The Thing That Remembers","Survive adaptive hunters and destroy the intelligence at its site. It counters the protagonist’s skills, powers, genes and wealth.",500,1,40,1);
            yield return new Trial(g,TrialRule.Encounter,TrialTier.Mythical,"an115","The False Awakening","Endure five stages of a false awakening. Recover three anomalous components, defeat the false god and seal the breach.",600,5,60,5);
        }
    }
    internal sealed partial class TrialState
    {
        // Save only references to game-owned pawns and things. Do not carry them through LifeMemory.
        internal List<Pawn> subjects=new List<Pawn>();
        internal List<Thing> evidence=new List<Thing>();
        internal List<string> steps=new List<string>();
        internal int stageDue;
        internal float darkAmount;
        internal void ExposeDark()
        {
            ExposeBio();
            Scribe_Values.Look(ref minQuality,"darkQuality");
            if(Scribe.mode==LoadSaveMode.Saving)
            {
                evidence.RemoveAll(x=>x==null || x.Destroyed);
                subjects.RemoveAll(x=>x==null || x.Destroyed && !x.Dead);
            }
            Scribe_Collections.Look(ref subjects,"specimens",LookMode.Reference);
            Scribe_Collections.Look(ref evidence,"evidence",LookMode.Reference);
            Scribe_Collections.Look(ref steps,"darkSteps",LookMode.Value);
            Scribe_Values.Look(ref stageDue,"darkDue");
            Scribe_Values.Look(ref darkAmount,"darkTotal");
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                subjects??=new List<Pawn>();evidence??=new List<Thing>();
                steps??=new List<string>();
                evidence.RemoveAll(x=>x==null);
            }
        }
    }
}
