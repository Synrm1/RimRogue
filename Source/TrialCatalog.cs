using System;
using System.Linq;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal enum TrialGroup { Combat, Production, Colony, Restriction, Calamity, Ordeal, Community, Exploration, Biotech, Ideology, Royalty, Anomaly, Odyssey }
    internal enum TrialTier { Common, Uncommon, Rare, Epic, Legendary, Mythical }
    internal enum TrialRule { Raid, Quantity, Hold, Survive, Deadline, Encounter }

    // Use the wealth portion of the storyteller calculation for stable offers.
    // Difficulty, adaptation and the incident roll belong to raids only.
    internal static class TrialWealth
    {
        internal const double MaxPoints=4200;
        private static readonly SimpleCurve PointsPerWealth =
            HarmonyLib.AccessTools.Field(typeof(StorytellerUtility),"PointsPerWealthCurve")?.GetValue(null) as SimpleCurve
            // RimWorld 1.7 fallback if the private field changes.
            ?? new SimpleCurve { new CurvePoint(0,0), new CurvePoint(14000,0), new CurvePoint(400000,2400),
                new CurvePoint(700000,3600), new CurvePoint(1000000,4200) };

        // A scale of 0 is the starting workload. At 1 the old maximums apply.
        internal static double Scale(float wealth) =>
            Math.Sqrt(Math.Max(0,Math.Min(1,PointsPerWealth.Evaluate(wealth)/MaxPoints)));
        internal static double Percent(double scale) => 100+150*scale;
        internal static string Bonus(double scale) => (150*scale).ToString("0.#");
        internal static int Round(double value) => (int)Math.Round(value,MidpointRounding.AwayFromZero);
    }

    internal sealed partial class Trial
    {
        internal readonly string id, title, objective, conditionIncident;
        internal readonly TrialGroup group;
        private readonly TrialTier startingTier;
        internal readonly TrialRule rule;
        internal readonly int days, target;
        private readonly int baseMP;
        internal readonly bool survival;
        private readonly int maximum;
        internal readonly TechLevel requiredTech;
        internal bool WeaponOrder => id is "arms" or "industrialArms" or "spacerArms";
        internal bool ArmorOrder => id is "armor" or "industrialArmor" or "spacerArmor";
        internal bool GradedOrder => WeaponOrder || ArmorOrder || id is "art" or "tailor";
        internal bool SpecialistRaid => id is "marksmen" or "mindstorm" or "vanguard" or "shieldwall" or
            "demolition" or "blackout" or "ghosts" or "firestorm" or "juggernauts" or "swarm" or "bloodlust" or
            "droppods" or "hunt" or "siegebattery" or "immortals" or "civilwar" or "horsemen" or
            "perfectsoldier" or "gauntlet" or "bastion" or "heavenswrath" or "ragnarok";
        internal bool Milestone => id is "surgeon" or "augment" or "ally" or "peace" or "extract" or
            "designer" or "heavymech" or "brotherhood" or "darkscience";
        internal bool Workshop => id is "wararms" or "powersuit" or "bionics" or "treasure" or "brew" or "golden" or "masterall";
        internal bool Raid => rule==TrialRule.Raid;
        internal bool StandardRaid => Raid && !SpecialistRaid && id is not ("breach" or "livingdead" or "nightterror" or "scrap");
        internal bool Encounter => rule==TrialRule.Encounter;
        internal bool OdysseyWork => group==TrialGroup.Odyssey && !Encounter && id!="nomad";
        internal bool Voyage => id is "firstflight" or "pilot" or "haul" or "landmarks" or "orbitalhome" or "fumes" or "blockade";
        internal bool Fleet => id is "leviathan" or "eater" or "blackbox";
        internal bool Calamity => group==TrialGroup.Calamity || id is "longwinter" or "blackout" or
            "nightterror" or "horsemen" or "bastion" or "heavenswrath";
        internal bool Simultaneous => id is "siegebattery" or "ragnarok";
        internal int WaveDays => id=="rebellion" ? 6 : id=="last" ? 10 :
            Simultaneous || id is "horde" or "gauntlet" ? 0 : id=="nightterror" ? 3 : 5;
        internal int FirstRaidPoints(float threat,double scale)
        {
            // A manhunter pack spends the map's actual storyteller budget, already scaled for wealth.
            if(id=="hunt")return threat>0 && float.IsFinite(threat) ? (int)Math.Floor(threat) : 0;
            // Multi-wave trials already use the full storyteller budget. Single raids
            // blend its growth with the stable wealth points of all player homes.
            if(id=="odds") return Math.Max(1,TrialWealth.Round(1.5*threat));
            if(id=="swarm") return Math.Max(1,TrialWealth.Round(2.5*threat));
            if(id=="siegebattery") return TrialWealth.Round(Math.Max(850,threat)*(1+.3*scale));
            if(target>1) return TrialWealth.Round(Math.Max(id is "gauntlet" or "bastion" or "heavenswrath" or
                "pricepower" or "ragnarok" ? 500 : id=="nightterror" ? 300 : 100,threat)*(1+.3*scale));
            int baseline=id=="blood" ? 150 : id=="untouched" ? 200 : id=="scrap" ? 350 :
                id=="army" ? 600 : id=="melee" ? 180 : id=="flawless" ? 200 :
                id switch {
                    "marksmen"=>330, "mindstorm"=>360, "vanguard" or "shieldwall" or "bloodlust"=>440,
                    "demolition"=>450, "blackout" or "mindover"=>400, "firestorm"=>350,
                    "ghosts" or "droppods" or "immortals" or "civilwar" or "machinesonly"=>500,
                    "juggernauts" or "livingdead"=>600, "horsemen"=>700,
                    "perfectsoldier"=>1200, _=>250
                };
            double growth=(scale*scale+Math.Max(0,threat-100)/TrialWealth.MaxPoints)/2;
            return TrialWealth.Round(Math.Min(StorytellerUtility.GlobalPointsMax,baseline*(1+12*growth)));
        }
        private int Workload(int start,double scale)
        {
            // Large orders grow a little more slowly in a new colony.
            double fraction=rule==TrialRule.Quantity && maximum>=50 ? Math.Pow(scale,2.5) : scale*scale;
            return TrialWealth.Round(start+(maximum-start)*fraction);
        }
        internal int Target(double scale)
        {
            if(GradedOrder)
            {
                var quality=MinimumQuality(scale);
                if(quality==QualityCategory.Legendary) return 1;
                if(quality==QualityCategory.Masterwork)
                    return Math.Max(2,TrialWealth.Round(Workload(target,scale)/5d));
            }
            if(maximum>0 && rule!=TrialRule.Survive) return Workload(target,scale);
            if(rule==TrialRule.Quantity) return Reward(target,TrialWealth.Percent(scale));
            return target;
        }
        internal int Days(double scale)
        {
            if(Dark)return DarkDays(scale);
            if(Bio)return BioDays(scale);
            if(IdeologyOrder)
            {
                if(id=="im67")return days;
                if(id=="im74")return Reward(days,100-10*scale*scale);
                if(rule==TrialRule.Quantity)return Reward(days,100+25*scale*scale);
                if(rule is TrialRule.Deadline or TrialRule.Encounter)return Reward(days,100-20*scale*scale);
            }
            if(RoyalOrder)
            {
                if(id=="rbSanctuary" || id=="rbInquisition")
                    return days+TrialWealth.Round((id=="rbSanctuary"?10:15)*scale*scale);
                if(id=="rcchosen")return days;
                if(rule==TrialRule.Encounter)return Reward(days,100-20*scale*scale);
                if(rule==TrialRule.Quantity)return Reward(days,100+25*scale*scale);
            }
            if(id is "exodus" or "fumes" or "blockade")
                return days+TrialWealth.Round((id=="blockade" ? 5 : 15)*scale*scale);
            if(id is "firstflight" or "alphahunt" or "alphatame")return Reward(days,100-30*scale);
            int steps=QualitySteps(scale);
            if(steps>0) return TrialWealth.Round(days*(6+steps)/6d);
            // Keep the same recovery window if a consecutive-day objective resets.
            if(rule==TrialRule.Hold) return days+Target(scale)-target;
            if(rule==TrialRule.Survive) return maximum>0 ? Workload(days,scale) : Reward(days,100+60*scale);
            if(rule==TrialRule.Deadline || id=="odds") return Math.Max(1,Reward(days,100-30*scale));
            return days;
        }
        // One step per item grade. Fine and Lavish meals use the midpoint and top step.
        private int QualitySteps(double scale) => id switch {
            _ when GradedOrder => (int)MinimumQuality(scale),
            "feast" => MealTier(MinimumQuality(scale)) switch {
                FoodPreferability.MealSimple => 0,
                FoodPreferability.MealFine => 3,
                _ => 6
            },
            _ => 0
        };
        internal int QualityBonus(double scale) => QualitySteps(scale)*25;

        internal QualityCategory MinimumQuality(double scale) =>
            id is "an018" or "an021" ? (QualityCategory)TrialWealth.Round(2+3*scale) :
            id=="if16" || id=="if14" && scale>=.85 ? QualityCategory.Masterwork :
            id=="if14" ? QualityCategory.Excellent :
            id is "rcattire" or "rcmusic" ? CourtQuality(scale) :
            (QualityCategory)TrialWealth.Round((int)QualityCategory.Legendary*scale);

        // Meals use the recipe's food preference, including when a mod adds CompQuality.
        internal static FoodPreferability MealTier(QualityCategory quality) =>
            quality<=QualityCategory.Poor ? FoodPreferability.MealSimple :
            quality<=QualityCategory.Excellent ? FoodPreferability.MealFine : FoodPreferability.MealLavish;

        // Paradise uses the same wealth fraction as its consecutive-day target.
        internal int MoodPercent(double scale) => id=="mood" ? TrialWealth.Round(65+25*scale*scale) : 0;

        internal string Objective(int goal,int duration,QualityCategory minQuality,int moodPercent)
        {
            if(id=="fuelstock" && ExpandedGravships.Active)return $"Produce {goal:N0} units of chemfuel or astrofuel.";
            string quality=minQuality==QualityCategory.Legendary ? "Legendary" : minQuality+" or better";
            if(id=="feast")
                quality=MealTier(minQuality) switch {
                    FoodPreferability.MealSimple => "Simple or better",
                    FoodPreferability.MealFine => "Fine or better",
                    _ => "Lavish"
                };
            return string.Format(objective,goal,duration,quality,goal==1?"":"s",goal==1?"child":"children",moodPercent);
        }
        // Deadlines belong to the objective. Changing its rarity never changes a wave schedule.
        private Trial(TrialGroup group,TrialRule rule,TrialTier tier,string id,string title,string objective,
            int baseMP,int target,int days,int maximum=0,string conditionIncident=null,TechLevel requiredTech=TechLevel.Undefined)
        {
            this.group=group; this.rule=rule; this.id=id; this.title=title; this.objective=objective;
            this.conditionIncident=conditionIncident;
            this.requiredTech=requiredTech;
            startingTier=tier; this.target=target; this.maximum=maximum;
            this.baseMP=baseMP;
            this.days=days;
            survival=target==0 || id is "bt77" or "last" or "wrath" or "rebellion" or "nightterror" or "pandora" or
                "pricepower" or "bastion" or "heavenswrath" or "sanctuary" or "silence" or "blockade";
        }
        internal static readonly Trial[] All=new Trial[]{
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Common,"fishcatch","Gone Fishing","Catch {0:N0} fish.",8,50,15,500),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Common,"fuelstock","Fuel Reserves","Produce {0:N0} chemfuel.",10,250,15,2500),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Common,"firstflight","Maiden Voyage","Launch a gravship and land it safely.",10,1,15,1),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Uncommon,"pilot","Experienced Pilot","Complete {0} consecutive gravship flights without an accident.",20,3,45,8),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Uncommon,"fishspecies","Master Angler","Catch {0} different species of fish.",18,3,15,6),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Uncommon,"shipwright","Shipwright","Build {0} new gravship substructure tiles.",20,25,15,200),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Uncommon,"haul","Long Haul","Travel {0:N0} world tiles by gravship.",18,150,60,1000),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Uncommon,"landmarks","Uncharted Territory","Visit {0} different natural landmarks.",22,2,45,5),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Rare,"vacstone","Asteroid Miner","Mine vacstone chunks worth {0:N0} blocks in orbit.",40,200,30,2000),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Rare,"gravrobber","Grav-e Robber","Recover {0} gravcore{3} from exploration sites.",45,1,30,3),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Rare,"panelforge","Aerospace Industry","Manufacture {0} gravlite panels.",35,50,30,400),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Epic,"alphahunt","The Great Hunt","Hunt an alpha thrumbo and recover its horn.",75,1,30,1),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Epic,"alphatame","Apex Predator","Tame an alpha thrumbo.",90,1,30,1),
            new Trial(TrialGroup.Odyssey,TrialRule.Hold,TrialTier.Legendary,"orbitalhome","A Home Without Ground","Survive in orbit for {0} consecutive days.",150,30,45,45),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Legendary,"fumes","Running on Fumes","Complete {0} gravship flights at triple fuel cost.",125,8,30,12),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Legendary,"blockade","Orbital Blockade","Break four mechanoid assaults and survive {1} days without gravship launches.",175,4,15,4),
            new Trial(TrialGroup.Odyssey,TrialRule.Encounter,TrialTier.Mythical,"exodus","The Exodus","Evacuate into orbit within seven days. Survive the planetary freeze until day {1}.",350,0,60,0),
            new Trial(TrialGroup.Odyssey,TrialRule.Encounter,TrialTier.Mythical,"leviathan","The Leviathan","Destroy three orbital weapons platforms, then board the Leviathan and destroy its reactor.",350,4,60,0),
            new Trial(TrialGroup.Odyssey,TrialRule.Encounter,TrialTier.Mythical,"eater","The World Eater","Destroy three infestation controllers. Every seven days another region falls to the machines.",350,3,45,0),
            new Trial(TrialGroup.Odyssey,TrialRule.Encounter,TrialTier.Mythical,"blackbox","The Black Box","Recover three fragments from ancient ruins. Defeat your doubles in orbit and recover the recording.",300,4,45,0),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"sleeper","While the God Sleeps","Recover two artifacts from guarded camps and defend the sleeping protagonist during the awakening.",325,3,45),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"hospital","The Last Hospital","Receive 30 wounded patients. Heal and evacuate at least 25.",275,25,45),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"sanctuary","The Sanctuary","Shelter six refugee groups and repel their pursuers. Keep at least 80% alive until departure and survive the full 60 days.",275,6,60),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"usurper","The Usurper","Destroy a rival settlement and defeat your double. The rival siphons half your daily RP recovery.",350,1,45),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"totalwar","Total War","Destroy three forward bases to stop a coordinated invasion by hostile factions.",325,3,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"undying","The Undying Army","Defeat six waves. Slain enemies return stronger in the next wave. Spare or capture them to break the cycle.",300,6,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"eye","The Eye of the Storm","Survive 30 days inside a shrinking safe zone. Every five days the storm closes in.",325,0,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"sun","The Death of the Sun","Survive 60 days without sunlight as temperatures fall by up to 60°C.",300,0,60),
            new Trial(TrialGroup.Ordeal,TrialRule.Encounter,TrialTier.Mythical,"silence","The Age of Silence","Survive 45 days and repel four raids without electricity, powered implants or colony mechanoids.",300,4,45),
            new Trial(TrialGroup.Royalty,TrialRule.Encounter,TrialTier.Mythical,"exile","The Crown in Exile","Protect a deposed noble and three retainers. Survive two attacks and escort all four to extraction.",300,4,30),
            new Trial(TrialGroup.Odyssey,TrialRule.Encounter,TrialTier.Mythical,"harbor","No Safe Harbor","Land at three marked camps, recover their navigation fragments and destroy the hunter flagship’s tracking core in orbit.",350,4,45),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"shieldwall","Shield Wall","Defeat heavily armored melee raiders equipped with shield belts.",35,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"demolition","Demolition Crew","Defeat a squad armed with explosives and grenades.",40,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"blackout","The Blackout","Defeat an industrial raid during a solar flare.",65,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"ghosts","Ghost Division","Defeat elite raiders who arrive with two hours of invisibility.",60,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"firestorm","Scorched Earth","Defeat a raid armed with incendiary weapons.",35,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"juggernauts","Juggernauts","Defeat heavily armored minigunners with enhanced durability.",65,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"swarm","The Swarm","Defeat a tribal horde at 250% of normal threat points.",65,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"bloodlust","Bloodlust","Defeat swift melee raiders with reduced pain and increased damage.",50,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"droppods","Behind Enemy Lines","Repel a drop-pod raid targeting the heart of your colony.",65,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Uncommon,"hunt","The Hunt","Defeat a pack of manhunting predators.",20,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Legendary,"siegebattery","Siege Masters","Break two simultaneous siege camps with mortars and ammunition.",110,2,15),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"immortals","The Immortals","Defeat robust, fast-healing raiders with reduced pain.",60,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"civilwar","Civil War","Defeat a force mirroring your colonists’ combat skills and gear quality.",75,1,10),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Uncommon,"tailor","Master Tailor","Sew {0} piece{3} of clothing ({2}).",13,5,15,25),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"wararms","Weapons of War","Craft {0} different Industrial or higher ranged weapon types.",35,3,25,6),
            new Trial(TrialGroup.Production,TrialRule.Deadline,TrialTier.Epic,"powersuit","Walking Fortress","Make a matching powered armor suit and helmet.",55,2,30),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"bionics","Bionic Revolution","Make {0} bionic body parts.",35,2,30,6),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"treasure","Golden Touch","Produce one item worth at least {0:N0} silver.",30,2500,25,5000),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"brew","Master Distiller","Produce {0} alcoholic drinks.",25,50,20,150),
            new Trial(TrialGroup.Production,TrialRule.Deadline,TrialTier.Epic,"golden","The Golden Age","Make a weapon, armor, artwork and furniture of Masterwork quality or better.",90,4,45),
            new Trial(TrialGroup.Colony,TrialRule.Quantity,TrialTier.Rare,"surgeon","Field Surgeon","Perform {0} successful surgeries without any failures.",35,3,20,8),
            new Trial(TrialGroup.Colony,TrialRule.Deadline,TrialTier.Epic,"augment","Transhumanism","Install 3 beneficial artificial parts in the same companion.",55,3,30),
            new Trial(TrialGroup.Exploration,TrialRule.Deadline,TrialTier.Rare,"ally","Diplomatic Mission","Turn a neutral faction into an ally.",25,1,30),
            new Trial(TrialGroup.Exploration,TrialRule.Deadline,TrialTier.Rare,"peace","Peace Treaty","Make peace with a hostile faction.",35,1,30),
            new Trial(TrialGroup.Biotech,TrialRule.Quantity,TrialTier.Rare,"extract","Gene Collector","Extract {0} distinct genes in a gene extractor.",35,10,45,20),
            new Trial(TrialGroup.Biotech,TrialRule.Quantity,TrialTier.Rare,"designer","Designer Life","Assemble and implant a xenogerm with at least {0} genes.",40,8,30,12),
            new Trial(TrialGroup.Biotech,TrialRule.Raid,TrialTier.Epic,"machinesonly","Machine Supremacy","Defeat the raid using only your controlled mechanoids.",55,1,10),
            new Trial(TrialGroup.Biotech,TrialRule.Quantity,TrialTier.Rare,"heavymech","Heavy Industry","Gestate {0} High or Ultra Mechtech mechanoid{3}.",40,1,30,3),
            new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Epic,"brotherhood","Psychic Brotherhood","Have 3 companions with psylinks of level 3 or higher.",70,3,45),
            new Trial(TrialGroup.Royalty,TrialRule.Raid,TrialTier.Epic,"mindover","Mind Over Matter","Win the raid using only melee attacks and psycasts.",55,1,10),
            new Trial(TrialGroup.Anomaly,TrialRule.Raid,TrialTier.Epic,"livingdead","The Living Dead","Defeat a massive horde of shamblers.",50,1,10),
            new Trial(TrialGroup.Anomaly,TrialRule.Raid,TrialTier.Legendary,"breach","Containment Breach","Stop all mobile hostile entities as they escape from your holding platforms.",100,1,10),
            new Trial(TrialGroup.Anomaly,TrialRule.Deadline,TrialTier.Rare,"darkscience","Dark Sciences","Complete 3 different psychic rituals successfully.",40,3,30),
            new Trial(TrialGroup.Anomaly,TrialRule.Raid,TrialTier.Legendary,"nightterror","Night of Terror","Survive 10 days of unnatural darkness and defeat 3 sightstealer waves.",125,3,10),
            new Trial(TrialGroup.Ordeal,TrialRule.Quantity,TrialTier.Legendary,"pandora","Pandora’s Box","Survive 15 days of random negative events, one every 3 days.",125,5,15,5),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"horsemen","The Four Horsemen","Survive a disease outbreak, toxic fallout, a psychic drone and an elite raid.",160,1,15),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"perfectsoldier","The Perfect Soldier","Defeat augmented, genetically enhanced combat psycasters.",125,1,15),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"gauntlet","The Gauntlet","Defeat 5 specialist squads in succession. Each victory triggers the next attack.",180,5,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"pricepower","The Price of Power","Survive 30 days without RP recovery and repel 6 increasingly strong raids.",175,6,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Hold,TrialTier.Legendary,"promised","The Promised Land","Maintain 20 colonists, 85% average mood, impressive bedrooms and 30 days of food for {0} days.",185,20,45,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"bastion","The Final Bastion","Survive a 15-day solar flare and repel 3 industrial raids.",175,3,15),
            new Trial(TrialGroup.Ordeal,TrialRule.Quantity,TrialTier.Legendary,"masterall","Master of All","Make a Legendary weapon, armor, artwork and furniture within 60 days.",200,4,60,4),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"heavenswrath","Heaven’s Wrath","Survive toxic fallout, volcanic winter and a psychic drone for 15 days. Defeat 2 elite raids.",190,2,15),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"ragnarok","Ragnarök","Repel simultaneous mechanoid, industrial and genetically enhanced armies.",200,3,20),

            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Common,"feast","Feast of Kings","Cook {0} meals ({2}).",8,50,15,500),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Uncommon,"armor","Blacksmith","Craft {0} piece{3} of armor ({2}).",13,5,20,35),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Uncommon,"sales","Merchant Prince","Sell goods for {0:N0} silver.",15,1500,30,35000),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Common,"mine","Gold Rush","Mine {0:N0} units of raw resources.",6,500,15,5000),
            new Trial(TrialGroup.Production,TrialRule.Deadline,TrialTier.Rare,"jack","Jack of All Trades","Make a weapon, apparel, a meal, furniture and art.",25,5,15),
            new Trial(TrialGroup.Colony,TrialRule.Quantity,TrialTier.Common,"build","Architect","Construct {0} buildings, structures or floor tiles.",6,50,15,350),
            new Trial(TrialGroup.Colony,TrialRule.Quantity,TrialTier.Uncommon,"tame","Animal Kingdom","Tame {0} wild animals.",15,3,20,12),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Uncommon,"art","Cultural Renaissance","Create {0} work{3} of art ({2}).",13,5,20,25),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"odds","Against the Odds","Defeat a raid at 150% of storyteller threat.",35,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"melee","Trial by Fire","Win the raid without firing ranged weapons.",35,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"flawless","Flawless Victory","Win the raid without any colonist taking damage.",70,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"gladiator","Gladiator","Defeat the raid with only the protagonist fighting.",40,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"marksmen","Longshot","Defeat a raid armed exclusively with sniper rifles.",30,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"mindstorm","Mindstorm","Defeat combat psycasters who use Stun and Burden.",40,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Epic,"vanguard","Steel Vanguard","Defeat elite soldiers on go-juice with at least 16 Shooting and Melee.",55,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Quantity,TrialTier.Uncommon,"predator","Monster Hunter","Hunt and kill {0} wild predators.",15,3,20,8),
            new Trial(TrialGroup.Community,TrialRule.Quantity,TrialTier.Rare,"raider","A Second Chance","Recruit {0} former enemy raiders.",35,2,45,6),
            new Trial(TrialGroup.Community,TrialRule.Deadline,TrialTier.Rare,"lovers","Matchmaker","Form a new couple between two unrelated colonists.",30,1,60),
            new Trial(TrialGroup.Exploration,TrialRule.Quantity,TrialTier.Uncommon,"travel","Wanderlust","Travel {0} world tiles by caravan.",12,50,20,200),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"pacifism","Pacifism","No colonist may kill a humanlike pawn.",35,0,15),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Uncommon,"embargo","Isolationism","Do not trade with any faction.",18,0,30),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Uncommon,"vegetarian","Vegetarian","No colonist may eat meat or food containing meat.",15,0,20),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"carnivore","Carnivore","No colonist may eat vegetables or food containing vegetables.",25,0,20),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"nomeds","Natural Selection","Use no medicine, including herbal medicine.",40,0,20),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Uncommon,"ironman","Ironman","Only the protagonist may treat their own wounds and illnesses.",15,0,20),
            new Trial(TrialGroup.Biotech,TrialRule.Quantity,TrialTier.Rare,"machines","Machine Lord","Construct {0} new mechanoids. Resurrections do not count.",35,5,60,15),
            new Trial(TrialGroup.Ideology,TrialRule.Quantity,TrialTier.Rare,"convert","Holy Dominion","Convert {0} different pawns to the protagonist’s ideology.",25,3,60,10),
            new Trial(TrialGroup.Ideology,TrialRule.Quantity,TrialTier.Uncommon,"ritual","Divine Celebration","Complete {0} rituals with positive outcomes.",18,3,60,8),
            new Trial(TrialGroup.Royalty,TrialRule.Quantity,TrialTier.Rare,"honor","Imperial Tribute","Earn {0} honor from quests or tribute.",35,10,60,40),
            new Trial(TrialGroup.Royalty,TrialRule.Deadline,TrialTier.Epic,"link","Psychic Ascension","Gain 2 psylink levels on the protagonist without buying them.",60,2,60),
            new Trial(TrialGroup.Anomaly,TrialRule.Quantity,TrialTier.Epic,"contain","Containment Specialist","Capture and contain {0} different entity types.",55,3,60,6),
            new Trial(TrialGroup.Anomaly,TrialRule.Quantity,TrialTier.Rare,"forbidden","Forbidden Knowledge","Complete {0} Anomaly research projects.",35,3,60,6),
            new Trial(TrialGroup.Odyssey,TrialRule.Quantity,TrialTier.Epic,"nomad","Sky Nomad","Land a gravship in {0} different biomes.",55,3,60,8),
            new Trial(TrialGroup.Ordeal,TrialRule.Survive,TrialTier.Legendary,"longwinter","The Long Winter","Survive volcanic winter, a cold snap and an eclipse together.",150,0,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Quantity,TrialTier.Mythical,"conquer","World Conqueror","Destroy {0} hostile settlements.",300,5,90,10),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Mythical,"rebellion","Mortal Rebellion","Survive 5 raids, 6 days apart. No shops or purchased powers. Miracles remain available.",275,5,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Survive,TrialTier.Mythical,"deathless","A World Without Death","Keep 10+ colonists. No colonist or prisoner may die.",350,0,120),

            new Trial(TrialGroup.Community,TrialRule.Survive,TrialTier.Legendary,"shepherd","The Shepherd","Keep at least 5 of your current colonists for {1} days without any colonist deaths.",150,0,60),
            new Trial(TrialGroup.Community,TrialRule.Survive,TrialTier.Epic,"delegate","The Delegator","Leave all work assignments to companions for {1} days. Stay in a group.",65,0,30),
            new Trial(TrialGroup.Community,TrialRule.Raid,TrialTier.Legendary,"defense","Strength in Numbers","Defeat 3 raids, 5 days apart. Keep the protagonist out of combat.",110,3,60),
            new Trial(TrialGroup.Community,TrialRule.Quantity,TrialTier.Epic,"school","School of Excellence","Have {0} colonists newly reach level 20, each in a different skill.",85,2,120,5),
            new Trial(TrialGroup.Community,TrialRule.Hold,TrialTier.Epic,"home","A Place Called Home","Keep at least 10 colonists above 80% mood for {0} consecutive days.",75,5,35,30),
            new Trial(TrialGroup.Community,TrialRule.Quantity,TrialTier.Epic,"refuge","No One Left Behind","Rescue and recruit {0} downed outsider{3} unrelated to the colony.",65,1,120,5),
            new Trial(TrialGroup.Community,TrialRule.Quantity,TrialTier.Epic,"generation","The Next Generation","Raise {0} {4} to adulthood in the colony.",90,1,300,3),
            new Trial(TrialGroup.Community,TrialRule.Hold,TrialTier.Epic,"civilization","Civilization","Keep at least 30 colonists for {0} consecutive days.",90,15,45,60),

            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Uncommon,"blood","Blood Tribute","Defeat the raiders sent to your home.",12,1,10),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"scrap","Scrapyard","Defeat a mechanoid raid at home.",25,1,15),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Uncommon,"untouched","Untouchable","Defeat the raid without the protagonist taking damage.",18,1,15),
            new Trial(TrialGroup.Combat,TrialRule.Deadline,TrialTier.Rare,"base","Extermination","Defeat a hostile settlement.",35,1,20),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Rare,"army","One Man Army","Defeat a large raid at home.",30,1,20),
            new Trial(TrialGroup.Combat,TrialRule.Raid,TrialTier.Legendary,"horde","Endless Horde","Defeat 3 raids. Each victory immediately triggers the next wave.",110,3,30),

            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Common,"harvest","Stockpiler","Harvest {0:N0} units of edible crops.",5,100,15,5000),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"components","Industrialist","Manufacture {0:N0} components.",25,3,15,75),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Uncommon,"arms","Arms Dealer","Craft {0} weapon{3} ({2}).",12,2,15,10),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"industrialArms","Factory Order","Craft {0} Industrial weapon{3} ({2}).",25,2,15,8,requiredTech:TechLevel.Industrial),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"industrialArmor","Flak Detail","Craft {0} piece{3} of Industrial armor ({2}).",27,2,20,8,requiredTech:TechLevel.Industrial),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"spacerArms","Orbital Arsenal","Craft {0} Spacer weapon{3} ({2}).",30,1,20,6,requiredTech:TechLevel.Spacer),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"spacerArmor","Vacuum Rated","Craft {0} piece{3} of Spacer armor ({2}).",32,1,20,6,requiredTech:TechLevel.Spacer),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"medicine","Pharmaceutical Empire","Produce {0:N0} units of medicine.",25,5,20,200),
            new Trial(TrialGroup.Production,TrialRule.Quantity,TrialTier.Rare,"master","Master Craftsman","Craft {0} masterwork or better item{3}.",35,1,30,5),
            new Trial(TrialGroup.Production,TrialRule.Deadline,TrialTier.Epic,"legend","Divine Inspiration","Craft a legendary item.",60,1,45),

            new Trial(TrialGroup.Colony,TrialRule.Quantity,TrialTier.Common,"wealth","Prosperity","Increase total wealth across all home maps by {0:N0} silver.",5,1000,15,60000),
            new Trial(TrialGroup.Colony,TrialRule.Hold,TrialTier.Uncommon,"mood","Paradise","Keep average colonist mood above {5}% for {0} consecutive days.",12,2,15,12),
            new Trial(TrialGroup.Colony,TrialRule.Quantity,TrialTier.Uncommon,"recruits","Sanctuary","Recruit {0} new colonist{3}.",15,1,30,5),
            new Trial(TrialGroup.Colony,TrialRule.Quantity,TrialTier.Common,"science","Scholarly Pursuits","Generate {0:N0} research points.",10,250,15,10000),
            new Trial(TrialGroup.Colony,TrialRule.Survive,TrialTier.Epic,"breaks","Utopia","Avoid all colonist mental breaks for {1} days.",50,0,10,40),
            new Trial(TrialGroup.Colony,TrialRule.Hold,TrialTier.Epic,"society","Perfect Society","Keep at least 15 colonists and average mood above 75% for {0} days.",65,5,20,30),

            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Common,"drugs","Abstinence","No colonist may consume recreational drugs.",6,0,15),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Uncommon,"shop","Self-Reliance","All Rogue purchases are disabled.",15,0,15),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"power","Primitive","Use no powered devices. Switch them off before accepting.",35,0,15),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"solo","Isolation","Remain the only colonist.",35,0,30),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"psy","Severed Connection","The protagonist cannot cast psycasts.",30,0,30),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"flesh","Mortal Flesh","Suspend all purchased Anomaly powers and beneficial traits.",35,0,30),
            new Trial(TrialGroup.Restriction,TrialRule.Survive,TrialTier.Rare,"reject","Rejection of the System","Keep all Rogue purchases disabled for {1} days.",40,0,30),

            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Uncommon,"night","Eternal Night","Survive an immediate eclipse.",12,0,10),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Epic,"winter","Nuclear Winter","Survive an immediate volcanic winter.",55,0,30),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Epic,"toxic","Contamination","Survive immediate toxic fallout.",55,0,15),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Rare,"drone","Psychic Torment","Survive a severe psychic drone targeting the protagonist’s gender.",35,0,10),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Epic,"flare","Technological Collapse","Survive an immediate solar flare.",65,0,15),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Legendary,"apocalypse","Apocalypse","Survive an eclipse, toxic fallout and a solar flare at once.",135,0,15),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Rare,"veeDrought","Dust Bowl","Survive a drought for {1} days. Outdoor crops suffer and fires spread quickly.",30,0,10,conditionIncident:"VEE_Drought"),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Uncommon,"leoDry","Parched Earth","Survive a dry spell for {1} days with clear skies and slower plant growth.",15,0,10,conditionIncident:"LE_DrySpell"),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Rare,"leoJitter","Unstable Ground","Survive dimensional jitter for {1} days. Pawns can teleport without warning.",30,0,4,conditionIncident:"LE_DimensionalJitter"),
            new Trial(TrialGroup.Calamity,TrialRule.Survive,TrialTier.Epic,"leoEmbers","Rain of Fire","Survive ember fallout for {1} days. Shelter pawns, crops and flammable supplies.",55,0,5,conditionIncident:"LE_EmberFallout"),

            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Mythical,"last","The Last Man Standing","Remain solo for 60 days and defeat 5 raids, 10 days apart.",275,5,60),
            new Trial(TrialGroup.Ordeal,TrialRule.Raid,TrialTier.Legendary,"wrath","Wrath of the System","Defeat 6 increasingly strong raids, 5 days apart.",150,6,30),
            new Trial(TrialGroup.Ordeal,TrialRule.Quantity,TrialTier.Mythical,"migration","The Great Migration","Abandon this settlement. Found a new one at least 100 tiles away and reach {0:N0} wealth there.",300,100000,60),
            new Trial(TrialGroup.Ordeal,TrialRule.Survive,TrialTier.Mythical,"mortal","True Mortal","Disable Rogue purchases, psycasts and purchased Anomaly powers for {1} days.",225,0,60)
        }.Concat(MindTrials()).Concat(CourtTrials()).Concat(BattleTrials()).Concat(PsychicEncounters())
            .Concat(BeliefTrials()).Concat(GroveTrials()).Concat(CrusadeTrials()).Concat(DoctrineTrials()).Concat(BiotechTrials()).Concat(DarkTrials())
            .Where(t=>t.conditionIncident==null || EventOffer.ExpansionIncident(t.conditionIncident)?.gameCondition?.defName==t.conditionIncident).ToArray();
        // Keep All in its original draw order. Hooks and trackers only need identity.
        private static readonly Dictionary<string,Trial> ById=All.ToDictionary(t=>t.id,StringComparer.Ordinal);
        internal static Trial Get(string id) => id!=null && ById.TryGetValue(id,out var trial) ? trial : null;
        internal static int Reward(int amount,double percent) => (int)Math.Round(amount*percent/100d,MidpointRounding.AwayFromZero);
    }

    // Stored in this world's game component, never copied into the next life's wallet.
    internal sealed class TrialBoard : IExposable
    {
        internal const int StartingOffers=5;
        internal int offerLimit=StartingOffers;
        internal int next;
        internal int flightStart=-1, flightFrom=-1;
        internal List<string> offers=new List<string>();
        internal List<string> purchasedOffers=new List<string>();
        internal Dictionary<string,int> cooldowns=new Dictionary<string,int>();
        internal List<TrialForfeit> forfeits=new List<TrialForfeit>();
        internal List<TrialState> active=new List<TrialState>();
        internal List<Thing> prizes=new List<Thing>();
        // A separate, per-board lookup leaves save order and trial evaluation order intact.
        private readonly Dictionary<string,TrialState> byId=new Dictionary<string,TrialState>(StringComparer.Ordinal);

        // Each generator may report its output several times per tick. Cache
        // only the rule, never the building, its current map, or its output.
        internal TrialState PowerRestriction { get; private set; }

        internal void IndexActive()
        {
            byId.Clear();
            foreach(var state in active) byId.TryAdd(state.id,state);
            PowerRestriction=Running("an104");
        }

        internal TrialState Running(string id) =>
            id!=null && byId.TryGetValue(id,out var state) ? state : null;

        public TrialBoard() {}
        public void ExposeData()
        {
            Scribe_Values.Look(ref next,"nextOffer");
            Scribe_Values.Look(ref offerLimit,"trialOfferLimit",StartingOffers);
            Scribe_Values.Look(ref flightStart,"gravshipDepartureTick",-1);
            Scribe_Values.Look(ref flightFrom,"gravshipDepartureMap",-1);
            Scribe_Collections.Look(ref offers,"offers",LookMode.Value);
            Scribe_Collections.Look(ref purchasedOffers,"purchasedOffers",LookMode.Value);
            Scribe_Collections.Look(ref cooldowns,"cooldowns",LookMode.Value,LookMode.Value);
            Scribe_Collections.Look(ref forfeits,"forfeitLocks",LookMode.Deep);
            Scribe_Collections.Look(ref active,"acceptedTrials",LookMode.Deep);
            Scribe_Collections.Look(ref prizes,"pendingTrialPrizes",LookMode.Deep);
            if(Scribe.mode!=LoadSaveMode.PostLoadInit) return;
            prizes??=new List<Thing>();
            active??=new List<TrialState>();
            active.RemoveAll(a=>a==null || Trial.Get(a.id)==null);
            IndexActive();
            purchasedOffers??=new List<string>();
            purchasedOffers.RemoveAll(id=>Trial.Get(id)==null || active.Any(a=>a.id==id));
            offers??=new List<string>();
            offers.RemoveAll(id=>Trial.Get(id)==null || active.Any(a=>a.id==id) || purchasedOffers.Contains(id));
            cooldowns??=new Dictionary<string,int>();
            forfeits??=new List<TrialForfeit>();
            forfeits.RemoveAll(f=>f==null);
        }
    }

    internal sealed partial class TrialState : IExposable
    {
        internal int start, mapId, origin, wave, nextWave, holdSince=-1, goal=-1, duration;
        internal double scale;
        internal string id;
        internal string lastRejected;
        internal float progress, wealth, threat, raidPoints;
        internal bool hurt, fought, pinned, warned;
        internal int linkBaseline, lastRiskNotice, emperorStart=-1;
        internal List<string> milestones=new List<string>();
        internal QualityCategory minQuality=QualityCategory.Excellent;
        internal int qualityBonus, moodPercent;
        internal List<string> priorMastery=new List<string>();
        internal List<string> newMastery=new List<string>();
        internal List<int> rescued=new List<int>();
        internal List<int> conditions=new List<int>(), recruits=new List<int>(), oldHomes=new List<int>();
        internal List<Pawn> raiders=new List<Pawn>();
        public TrialState(){}
        public void ExposeData()
        {
            Scribe_Values.Look(ref id,"active");
            Scribe_Values.Look(ref lastRejected,"lastRejected");
            if(Trial.Get(id)?.Dark==true)ExposeDark();
            if(Trial.Get(id)?.Bio==true)ExposeBio();
            if(Trial.Get(id)?.IdeologyOrder==true)ExposeIdeologyOrder();
            if(Trial.Get(id)?.RoyalOrder==true)ExposeRoyal();
            if(id is "hospital" or "sanctuary" or "exile") ExposeGuests();
            if(id is "usurper" or "totalwar" or "undying") ExposeWar();
            if(id is "eye" or "sun" or "silence") ExposeDisasters();
            if(id is "sleeper" or "harbor" or "exodus" or "orbitalhome" or "gravrobber" or "leviathan" or "eater" or "blackbox") ExposeExpedition();
            if(id is "leviathan" or "eater" or "blackbox") ExposeFleet();
            if(Trial.Get(id) is Trial trial && trial.OdysseyWork && id!="gravrobber")
            {
                if(trial.Voyage)ExposeTravel();
                else ExposeResources();
            }
            Scribe_Values.Look(ref start,"accepted");
            if(id=="rpEmperor")Scribe_Values.Look(ref emperorStart,"emperorFightStart",-1);
            Scribe_Values.Look(ref mapId,"map");
            Scribe_Values.Look(ref origin,"origin");
            Scribe_Values.Look(ref scale,"wealthScale",-1d);
            if(Scribe.mode==LoadSaveMode.LoadingVars && scale<0)
            {
                // Keep already accepted offers at their original reward multiplier.
                int prior=0;
                Scribe_Values.Look(ref prior,"wealthStep");
                scale=prior/6d;
            }
            Scribe_Values.Look(ref goal,"lockedGoal",-1);
            Scribe_Values.Look(ref duration,"lockedDays");
            // Previously accepted Paradise trials had a fixed 80% requirement.
            if(id=="mood") Scribe_Values.Look(ref moodPercent,"lockedMoodPercent",80);
            // A missing bonus preserves the original payout of an older accepted trial.
            Scribe_Values.Look(ref qualityBonus,"qualityBonus");
            if(Trial.Get(id)?.GradedOrder==true) Scribe_Values.Look(ref minQuality,"weaponQuality",QualityCategory.Excellent);
            if(id is "rcattire" or "rcmusic")Scribe_Values.Look(ref minQuality,"courtQuality",QualityCategory.Normal);
            if(id is "if14" or "if16")Scribe_Values.Look(ref minQuality,"templeQuality",QualityCategory.Excellent);
            // Feast of Kings always required Fine meals before tiered orders.
            if(id=="feast") Scribe_Values.Look(ref minQuality,"mealQuality",QualityCategory.Normal);
            if(Scribe.mode==LoadSaveMode.LoadingVars && goal<0 && Trial.Get(id) is Trial old)
            {
                // Previously accepted offers only scaled six quantity targets.
                int percent=100;
                Scribe_Values.Look(ref percent,"targetPercent",100);
                goal=old.rule==TrialRule.Quantity && id!="migration" ? Trial.Reward(old.target,percent) : old.target;
                duration=old.days;
            }
            Scribe_Values.Look(ref wave,"wave");
            Scribe_Values.Look(ref nextWave,"nextRaid");
            Scribe_Values.Look(ref holdSince,"holdSince",-1);
            Scribe_Values.Look(ref progress,"progress");
            Scribe_Values.Look(ref wealth,"baseline");
            Scribe_Values.Look(ref threat,"threatScale");
            Scribe_Values.Look(ref raidPoints,"raidPoints");
            Scribe_Values.Look(ref pinned,"pinned");
            Scribe_Values.Look(ref warned,"lastDayNotice");
            Scribe_Values.Look(ref hurt,"hurt");
            Scribe_Values.Look(ref fought,"heroFought");
            Scribe_Values.Look(ref linkBaseline,"linkBaseline");
            Scribe_Collections.Look(ref milestones,"trialMilestones",LookMode.Value);
            Scribe_Collections.Look(ref priorMastery,"priorMastery",LookMode.Value);
            Scribe_Collections.Look(ref newMastery,"newMastery",LookMode.Value);
            Scribe_Collections.Look(ref rescued,"rescued",LookMode.Value);
            Scribe_Collections.Look(ref conditions,"conditions",LookMode.Value);
            Scribe_Collections.Look(ref recruits,"recruits",LookMode.Value);
            Scribe_Collections.Look(ref oldHomes,"previousSites",LookMode.Value);
            Scribe_Collections.Look(ref raiders,"raiders",LookMode.Reference);
            if(Scribe.mode==LoadSaveMode.PostLoadInit)
            {
                milestones??=new List<string>();
                priorMastery=priorMastery??new List<string>();
                newMastery=newMastery??new List<string>();
                rescued=rescued??new List<int>();
                conditions=conditions??new List<int>(); recruits=recruits??new List<int>();
                oldHomes=oldHomes??new List<int>(); raiders=raiders??new List<Pawn>();
            }
        }
    }
}
