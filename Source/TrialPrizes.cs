using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    // Resolve definitions without spawning things or rolling quality during GUI repaints.
    internal readonly struct TrialPrize
    {
        internal readonly ThingDef item;
        internal readonly int quantity;
        private readonly QualityCategory grade;

        private TrialPrize(ThingDef item,int quantity,TrialTier tier)
        {
            this.item=item;
            this.quantity=quantity;
            grade=tier==TrialTier.Mythical ? QualityCategory.Masterwork : QualityCategory.Excellent;
        }

        internal string Label => item==null ? "" : quantity+" × "+item.LabelCap+
            (item.HasComp<CompQuality>() ? " ("+grade.GetLabel()+")" : "");
        internal string Details => Label+"\n"+item.description;

        internal List<Thing> Create()
        {
            var result=new List<Thing>();
            for(int left=quantity;left>0;)
            {
                var stack=ShopCart.Make(item,item.MadeFromStuff ? GenStuff.DefaultStuffFor(item) : null,grade);
                stack.stackCount=Math.Min(left,Math.Max(1,stack.def.stackLimit));
                left-=stack.stackCount;
                result.Add(stack);
            }
            return result;
        }

        internal static TrialPrize For(string id,TrialTier tier)
        {
            if(tier<TrialTier.Legendary)return default;
            // Fixed physical rewards are separate from permanent MP and from the shop blacklist.
            (string name,int count)=id switch
            {
                // Odyssey
                "orbitalhome" => ("VacskinGland",1),  // A Home Without Ground
                "fumes" => ("InfiniteChemreactor",1),  // Running on Fumes
                "blockade" => ("OrbitalTargeterPowerBeam",1),  // Orbital Blockade
                "exodus" => ("VanometricPowerCell",2),  // The Exodus
                "leviathan" => ("Gravcore",3),  // The Leviathan
                "eater" => ("AlphaThrumboHorn",1),  // The World Eater
                "blackbox" => ("AIPersonaCore",1),  // The Black Box
                "harbor" => ("ShuttleEngine",1),  // No Safe Harbor

                // Core
                "sleeper" => ("PsychicEmanator",2),  // While the God Sleeps
                "hospital" => ("MechSerumHealer",3),  // The Last Hospital
                "sanctuary" => ("MedicineUltratech",60),  // The Sanctuary
                "usurper" => ("ArchotechEye",1),  // The Usurper
                "totalwar" => ("OrbitalTargeterBombardment",3),  // Total War
                "undying" => ("MechSerumResurrector",2),  // The Undying Army
                "eye" => ("TornadoGenerator",3),  // The Eye of the Storm
                "sun" => ("VanometricPowerCell",2),  // The Death of the Sun
                "silence" => ("AIPersonaCore",1),  // The Age of Silence
                "siegebattery" => ("Shell_AntigrainWarhead",1),  // Siege Masters
                "pandora" => ("TechprofSubpersonaCore",1),  // Pandora’s Box
                "horsemen" => ("MechSerumHealer",1),  // The Four Horsemen
                "perfectsoldier" => ("BionicEye",1),  // The Perfect Soldier
                "gauntlet" => ("Neurotrainer_Shooting",2),  // The Gauntlet
                "pricepower" => ("VanometricPowerCell",1),  // The Price of Power
                "promised" => ("PsychicEmanator",1),  // The Promised Land
                "bastion" => ("ReinforcedBarrel",2),  // The Final Bastion
                "masterall" => ("Neurotrainer_Crafting",2),  // Master of All
                "heavenswrath" => ("TornadoGenerator",2),  // Heaven’s Wrath
                "ragnarok" => ("OrbitalTargeterBombardment",1),  // Ragnarök
                "longwinter" => ("Leather_Thrumbo",100),  // The Long Winter
                "conquer" => ("OrbitalTargeterPowerBeam",3),  // World Conqueror
                "rebellion" => ("ArchotechArm",1),  // Mortal Rebellion
                "deathless" => ("MechSerumResurrector",2),  // A World Without Death
                "shepherd" => ("MechSerumHealer",1),  // The Shepherd
                "defense" => ("Neurotrainer_Shooting",2),  // Strength in Numbers
                "horde" => ("Gun_DoomsdayRocket",1),  // Endless Horde
                "apocalypse" => ("InfiniteChemreactor",1),  // Apocalypse
                "last" => ("Apparel_PowerArmor",1),  // The Last Man Standing
                "wrath" => ("Shell_AntigrainWarhead",1),  // Wrath of the System
                "migration" => ("ArchotechLeg",1),  // The Great Migration
                "mortal" => ("MechSerumHealer",3),  // True Mortal

                // Royalty
                "exile" => ("PsychicAmplifier",1),  // The Crown in Exile
                "rmTriad" => ("PsychicSensitizer",1),  // The Psychic Triumvirate
                "rmDynasty" => ("PsychicReader",1),  // The Imperial Dynasty
                "rmWanted" => ("Apparel_PackBroadshield",3),  // Wanted Criminal
                "rmEnemy" => ("OrbitalTargeterMechCluster",1),  // Public Enemy Number One
                "rcbanquet" => ("GastroAnalyzer",1),  // The Imperial Banquet
                "rctreasury" => ("Gold",175),  // The Royal Treasury
                "rcchosen" => ("Apparel_ArmorCataphractPrestige",1),  // The Divine Right
                "rbRansom" => ("Gold",150),  // The King's Ransom
                "rbSanctuary" => ("PsychicHarmonizer",2),  // The Last Sanctuary
                "rbInquisition" => ("PsychicAmplifier",1),  // The Inquisition
                "rbRebellion" => ("MeleeWeapon_ZeusHammerBladelink",1),  // The Long Rebellion
                "rpStorm" => ("PsychicSensitizer",1),  // The Psychic Storm
                "rpSuppress" => ("OrbitalTargeterPowerBeam",1),  // The Great Suppression
                "rpCrown" => ("MeleeWeapon_MonoSwordBladelink",1),  // The Crown of Madness
                "rpPlague" => ("MechSerumHealer",3),  // The Psychic Plague
                "rpEmperor" => ("PsychicAmplifier",3),  // The God Emperor
                "rpLinked" => ("PsychicAmplifier",2),  // The Fractured Mind

                // Anomaly
                "breach" => ("Shard",4),  // Containment Breach
                "nightterror" => ("Shard",3),  // Night of Terror
                "an014" => ("Shard",3),  // The Last Delivery
                "an043" => ("Apparel_ShardPsychicInsanityLance",3),  // War of the Occult
                "an044" => ("Shard",4),  // Communion
                "an057" => ("JuggernautSerum",8),  // The Ghoul King
                "an070" => ("RevenantVertebrae",1),  // The Unseen War
                "an073" => ("OrbitalTargeterPowerBeam",1),  // The Promised Death
                "an083" => ("MechSerumHealer",1),  // No Body Left Behind
                "an097" => ("Shard",5),  // Three Monuments
                "an101" => ("MechSerumHealer",3),  // The Last Uninfected
                "an104" => ("VanometricPowerCell",3),  // The Prison Is the Power Plant
                "an105" => ("MechSerumResurrector",2),  // The Funeral That Never Ends
                "an108" => ("HarbingerSeed",5),  // The Orchard of the Dead
                "an110" => ("Apparel_ShardPsychicShockLance",6),  // The Siege From Within
                "an112" => ("ArchotechArm",1),  // A City of Meat
                "an113" => ("MechSerumHealer",3),  // The Hollow Colony
                "an114" => ("ArchotechEye",1),  // The Thing That Remembers
                "an115" => ("Shard",10),  // The False Awakening

                // Ideology
                "ig26" => ("Neurotrainer_Plants",2),  // The World Tree
                "ig34" => ("BionicArm",1),  // The Flesh Is Weak
                "ic18" => ("Gold",150),  // The Grand Basilica
                "ic62" => ("Apparel_PsychicInsanityLance",2),  // War of Beliefs
                "ic68" => ("ArchotechLeg",1),  // The Wandering Faith
                "im66" => ("PsychicEmanator",2),  // The Age of Apostasy
                "im67" => ("TechprofSubpersonaCore",3),  // The Living Scripture
                "im71" => ("ArchotechEye",1),  // The False Prophet
                "im74" => ("Gold",400),  // A God Among Men

                // Biotech
                "bt11" => ("Apparel_PackBandwidth",1),  // The Machine Collective
                "bt12" => ("SubcoreHigh",2),  // Post-Scarcity
                "bt23" => ("NanostructuringChip",1),  // The Unholy Trinity
                "bt36" => ("ArchiteCapsule",3),  // The Perfect Organism
                "bt46" => ("DeathrestCapacitySerum",2),  // The Crimson Court
                "bt47" => ("DeathrestCapacitySerum",1),  // Children of the Night
                "bt57" => ("PoluxSeed",1),  // Environmental Disaster
                "bt66" => ("Neurotrainer_Intellectual",2),  // No Child Left Behind
                "bt73" => ("ArchiteCapsule",2),  // Apex Humanity
                "bt74" => ("DeathrestCapacitySerum",2),  // The Blood Legion
                "bt75" => ("ArchiteCapsule",5),  // The Great Mutation
                "bt76" => ("SubcoreHigh",4),  // The Machine Uprising
                "bt77" => ("MechSerumHealer",3),  // The Last Humans
                "bt78" => ("DetoxifierLung",4),  // The Red Sun
                "bt80" => ("DeathrestCapacitySerum",4),  // The Blood Moon
                "bt82" => ("ArchotechArm",1),  // The Perfect Replica
                "bt84" => ("PoluxSeed",3),  // The Poisoned World
                "bt85" => ("ArchiteCapsule",6),  // The Genesis Project
                "bt86" => ("NanostructuringChip",3),  // The Mechanical God
                _ => (null,0)
            };
            var def=name==null ? null : DefDatabase<ThingDef>.GetNamedSilentFail(name);
            if(def!=null && (def.category==ThingCategory.Item || def.minifiedDef!=null))
                return new TrialPrize(def,count,tier);
            // An overhaul may remove a vanilla item, or add trials without a dedicated prize.
            return Fallback(tier);
        }

        internal static TrialPrize Fallback(TrialTier tier) =>
            new TrialPrize(ThingDefOf.Gold,tier==TrialTier.Mythical?300:125,tier);
    }

    public sealed partial class RogueRun
    {
        // The board owns undelivered stacks until a map, pod or caravan takes ownership.
        // In particular, the hero can still be spawned on the old map during departure.
        private bool DeliverTrialPrize(List<Thing> stacks)
        {
            if(GravshipInFlight || changingWorld || hero==null || hero.Dead || stacks.Count==0)return false;
            try
            {
                var caravan=hero.GetCaravan();
                if(caravan is { Spawned:true, IsPlayerControlled:true } && caravan.ContainsPawn(hero) &&
                    caravan.PawnsListForReading.Sum(p=>MassUtility.Capacity(p)-MassUtility.GearAndInventoryMass(p))>=
                    stacks.Sum(t=>t.GetStatValue(StatDefOf.Mass)*t.stackCount) && ShopCart.TryPackStacks(caravan,stacks))
                    return true;
                var map=hero.Map;
                if(map?.IsPlayerHome!=true)map=Find.Maps.FirstOrDefault(m=>m.IsPlayerHome) ?? map;
                if(map==null)return false;
                var near=map==hero.Map ? hero.Position : DropCellFinder.TradeDropSpot(map);
                return TrialSupplies.Deliver(map,near,stacks);
            }
            catch(Exception ex)
            {
                Log.WarningOnce("[Rim Rogue] Retrying trial reward delivery. "+ex.GetBaseException().Message,26320951);
                return false;
            }
        }

        private void RetryTrialPrizes()
        {
            var pending=board.prizes;
            if(pending.Count==0 || GravshipInFlight)return;
            pending.RemoveAll(t=>t==null || t.Destroyed || t.Spawned || t.ParentHolder!=null);
            if(pending.Count==0)return;
            // Keep shipments together when possible. A tiny room or nearly full caravan
            // may only fit one stack, so don't let a large delivery block the queue.
            var batch=pending.Take(6).ToList();
            if(!DeliverTrialPrize(batch))
            {
                if(batch.Count==1)return;
                var item=pending[0];
                pending.RemoveAt(0);
                if(DeliverTrialPrize(new List<Thing>{item}))
                    Messages.Message("Trial reward delivered  ·  "+item.Label,item,MessageTypeDefOf.PositiveEvent,false);
                else pending.Add(item);
                return;
            }
            pending.RemoveRange(0,batch.Count);
            Messages.Message("Trial rewards delivered",batch[0],MessageTypeDefOf.PositiveEvent,false);
        }

        private void AnnounceTrialWin(Trial trial,TrialState state,int permanentMP)
        {
            string text=trial.title+" complete  ·  +"+permanentMP+" permanent MP";
            var prize=TrialPrize.For(trial.id,trial.TierAt(state.scale));
            if(prize.item==null)
            {
                LogTrial(state,TrialOutcome.Completed,mp:permanentMP);
                Messages.Message(text,MessageTypeDefOf.PositiveEvent,false);
                return;
            }
            List<Thing> items;
            try { items=prize.Create(); }
            catch(Exception ex)
            {
                // A third-party component may reject generation even with a valid definition.
                Log.WarningOnce("[Rim Rogue] Replacing unavailable "+prize.item.defName+" with gold. "+ex.GetBaseException().Message,8522114);
                prize=TrialPrize.Fallback(trial.TierAt(state.scale));
                items=prize.Create();
            }
            if(Running("wealth") is TrialState wealth)
                wealth.wealth+=items.Sum(t=>t.MarketValue*t.stackCount);
            LogTrial(state,TrialOutcome.Completed,prize.Label,permanentMP);
            text+="  ·  "+prize.Label;
            if(DeliverTrialPrize(items))
                Messages.Message(text,items[0],MessageTypeDefOf.PositiveEvent,false);
            else
            {
                board.prizes.AddRange(items);
                Messages.Message(text+"  ·  Delivery pending",MessageTypeDefOf.PositiveEvent,false);
            }
        }
    }
}
