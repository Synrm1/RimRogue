using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        private const int Day=GenDate.TicksPerDay;
        private TrialBoard board=new TrialBoard();
        private const int OfferPeriod=5*Day;
        internal const int StartingQuestSlots=3;
        internal int QuestSlots => StartingQuestSlots+wallet.EndingSlots;
        internal int TrialOfferLimit => TrialBoard.StartingOffers+(QuestSlots-StartingQuestSlots);
        internal int ActiveCount => board.active.Count;
        internal TrialState PowerRestriction => board.PowerRestriction;
        internal IEnumerable<Trial> ActiveTrials => board.active.Select(a=>Trial.Get(a.id));
        internal IEnumerable<Trial> TrialOffers => board.offers.Select(Trial.Get).Where(t=>t!=null);
        internal IEnumerable<Trial> PurchasedOffers => board.purchasedOffers.Select(Trial.Get).Where(t=>t!=null);
        internal TrialState Running(string id) => board.Running(id);

        private int TrialPayout(Trial t,TrialState state,out int remainder)
        {
            double scale=state?.scale ?? TrialScale;
            int bonus=state?.qualityBonus ?? t.QualityBonus(scale);
            // Apply any forfeit reduction to the base, then both earning multipliers.
            decimal tenths=t.Earnings(scale,bonus)*(100-TrialCut)/100m;
            int scaled=Scaled(tenths,challengeRate,wallet.trialFraction,out remainder);
            return TrialWealth.Round(scaled/10d);
        }
        // Include all home maps so moving the protagonist to an outpost cannot lower the challenge.
        internal double TrialScale
        {
            get
            {
                float silver=0;
                foreach(var map in Find.Maps)
                    if(map.IsPlayerHome) silver+=map.PlayerWealthForStoryteller;
                return TrialWealth.Scale(silver);
            }
        }
        internal float TrialThreat() => Here ? TrialThreatAt(hero.Map) : 0;
        private static float TrialThreatAt(Map map)
        {
            if(map==null || !map.IsPlayerHome || !RaidsEnabled) return 0;
            // Previewing an offer must not advance the game's random sequence.
            Rand.PushState();
            try { return StorytellerUtility.DefaultThreatPointsNow(map); }
            finally { Rand.PopState(); }
        }
        internal int TrialReward(Trial t) => TrialPayout(t,Running(t.id),out _);
        internal int TrialTarget(Trial t) => Running(t.id)?.goal ?? t.Target(TrialScale);
        internal int TrialDays => Math.Max(0,(int)Math.Ceiling((board.next-Now)/(double)Day));
        internal int TrialTime(TrialState state) => Math.Max(0,state.start+state.duration*Day-Now);
        internal Trial ShopRestriction => Running("rebellion")!=null ? Trial.Get("rebellion") :
            Running("mortal")!=null ? Trial.Get("mortal") :
            Running("reject")!=null ? Trial.Get("reject") : Running("shop")!=null ? Trial.Get("shop") :
            Commanded("shop") ? Trial.Get("im67") : null;
        internal bool TrialShopLocked => ShopRestriction!=null;
        internal bool HasCalamity => ActiveTrials.Any(t=>t.Calamity || t.id is "eye" or "sun" or "silence");
        internal bool TrialPsyLocked => Running("psy")!=null || Running("mortal")!=null;
        private bool SuspendsPowers => Running("rebellion")!=null || Running("flesh")!=null || Running("mortal")!=null;
        private static Map TrialMap(TrialState state)
        {
            foreach(var map in Find.Maps)
                if(map.uniqueID==state.mapId) return map;
            return null;
        }
        private static float HomeWealth() => Find.Maps.Where(m=>m.IsPlayerHome).Sum(m=>m.wealthWatcher.WealthTotal);
        private static List<Pawn> People => PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists;
        private static bool Tech(string key) => DefDatabase<ResearchProjectDef>.GetNamedSilentFail(key)?.IsFinished==true;
        private static bool PoweredHome(Map m) => m.IsPlayerHome && m.powerNetManager.AllNetsListForReading
            .Any(net=>net.powerComps.Any(c=>c.PowerOn && c.PowerOutput<0 && c.parent.Faction==Faction.OfPlayer));
        private static bool UsingPower() => Find.Maps.Any(PoweredHome);
        private static bool RaidsEnabled => Find.Storyteller.difficulty.allowBigThreats && Find.Storyteller.difficulty.threatScale>0;
        private static bool CanRaid(Map map)
        {
            if(map==null || !RaidsEnabled) return false;
            Rand.PushState();
            try
            {
                var def=IncidentDefOf.RaidEnemy;
                var p=StorytellerUtility.DefaultParmsNow(def.category,map);
                p.forced=true;
                return def.TargetAllowed(map) && def.Worker.CanFireNow(p);
            }
            finally { Rand.PopState(); }
        }

        private static bool SkilledArtisan(Pawn p,bool legendary,SkillDef skill=null)
        {
            if(p.skills==null) return false;
            if(skill!=null && p.skills.GetSkill(skill).TotallyDisabled) return false;
            var crafting=p.skills.GetSkill(SkillDefOf.Crafting);
            var art=p.skills.GetSkill(SkillDefOf.Artistic);
            int level=Math.Max(crafting.TotallyDisabled ? -1 : crafting.Level,art.TotallyDisabled ? -1 : art.Level);
            if(level<0) return false;
            if(p.InspirationDef==InspirationDefOf.Inspired_Creativity) return true;
            if(!legendary) return level>=12;
            // Ordinary quality rolls stop at masterwork without a production bonus.
            return ModsConfig.IdeologyActive && p.Ideo?.GetRole(p)?.def.roleEffects?
                .OfType<RoleEffect_ProductionQualityOffset>().Any(e=>e.offset>0)==true;
        }

        // These restrictions enforce the same rule even when their timers or
        // other objectives differ. Never pay two trials for the same restriction.
        private static bool Overlap(string a,string b)
        {
            if(RoyalOverlap(a,b) || RoyalOverlap(b,a))return true;
            if(IdeologyOverlap(a,b) || IdeologyOverlap(b,a))return true;
            if(DarkOverlap(a,b) || DarkOverlap(b,a))return true;
            if(BioOverlap(a,b) || BioOverlap(b,a))return true;
            bool NeedsFlight(string id)=>id is "harbor" or "nomad" or "firstflight" or "pilot" or "haul" or "fumes" or "orbitalhome" or "exodus" or "leviathan" or "blackbox";
            if(a=="blockade" && NeedsFlight(b) || b=="blockade" && NeedsFlight(a))return true;
            if(a=="fumes" && b=="blackbox" || b=="fumes" && a=="blackbox")return true;
            if(a=="alphahunt" && b=="alphatame" || b=="alphahunt" && a=="alphatame")return true;
            if((a=="silence" && b is "machinesonly" or "power") ||
               (b=="silence" && a is "machinesonly" or "power"))return true;
            if((a=="sleeper" && b is "gladiator" or "solo" or "last") ||
               (b=="sleeper" && a is "gladiator" or "solo" or "last"))return true;
            if((a is "usurper" or "pricepower") && (b is "usurper" or "pricepower"))return true;
            bool Shops(string id) => id is "shop" or "reject" or "mortal" or "rebellion";
            bool Anomaly(string id) => id is "flesh" or "mortal" or "rebellion";
            bool Psychic(string id) => id is "psy" or "mortal";
            bool Solo(string id) => id is "last" or "solo";
            bool RequiresRecruitment(string id)=>id is "recruits" or "raider" or "refuge";
            if(Solo(a) && RequiresRecruitment(b) || Solo(b) && RequiresRecruitment(a))return true;
            bool ConflictsWithHorsemen(string id)=>id is "toxic" or "apocalypse" or "drone" or "heavenswrath";
            if(a=="horsemen" && ConflictsWithHorsemen(b) || b=="horsemen" && ConflictsWithHorsemen(a))return true;
            return Shops(a) && Shops(b) || Anomaly(a) && Anomaly(b) || Psychic(a) && Psychic(b) ||
                Solo(a) && Solo(b) || a=="defense" && b=="gladiator" || a=="gladiator" && b=="defense";
        }

        private bool EligibleTrial(Trial t,Map map) => TrialRequirement(t,map)==null;
        // The same check serves the offer pool, the disabled reason and the
        // final confirmation, including changes since the board was rolled.
        private string TrialRequirement(Trial t,Map map)
        {
            if(map==null || !map.IsPlayerHome)return "Requires a home map";
            if(Running(t.id)!=null)return "Already active";
            if(board.cooldowns.TryGetValue(t.id,out int until) && Now<until)
                return "Cooldown ends in "+TrialClock(until-Now);
            return TrialSetupRequirement(t,map);
        }

        private string TrialSetupRequirement(Trial t,Map map)
        {
            var overlap=board.active.FirstOrDefault(a=>Overlap(t.id,a.id));
            if(overlap!=null)return "Conflicts with "+Trial.Get(overlap.id).title;
            if(t.group==TrialGroup.Royalty && !ModsConfig.RoyaltyActive)return "Requires Royalty";
            if(t.group==TrialGroup.Anomaly && !DarkMode)return "Enable Anomaly or Ambient Horror";
            if(t.Dark)return DarkRequirement(t,map);
            if(t.Bio)return BioRequirement(t,map);
            if(t.RoyalOrder)return RoyalRequirement(t,map);
            if(t.IdeologyOrder)return IdeologyRequirement(t,map);
            if(t.group==TrialGroup.Odyssey && !ModsConfig.OdysseyActive)return "Requires Odyssey";
            if(t.OdysseyWork)
            {
                if(t.id=="gravrobber")return GravcoreRequirement(t,map);
                if(t.id=="blockade" && !RaidsEnabled)return "Raids are disabled";
                return t.Voyage ? TravelRequirement(t,map) : ResourceRequirement(t,map);
            }
            if(t.Encounter) return EncounterRequirement(t,map);
            if(t.Calamity && board.active.Any(s=>s.id is "eye" or "sun" or "silence"))return "Another disaster is active";
            if(t.Raid && !RaidsEnabled)return "Raids are disabled";
            if(t.StandardRaid)
            {
                if(!CanStartStandardRaid(t,map))return "No eligible raid at this strength and location";
            }
            else if(t.Raid && t.id!="breach" && !CanRaid(map))return "A raid cannot start here right now";
            if(t.Calamity && ConditionRequirement(t,map) is string conflict)return conflict;
            if(t.SpecialistRaid && SpecialistRequirement(t,map) is string problem)return problem;
            if(t.Milestone)return MilestoneRequirement(t,map);
            if(t.Workshop)return WorkshopRequirement(t,map);
            if(t.GradedOrder)return OrderRequirement(t,map);
            if(t.group==TrialGroup.Community)return CommunityRequirement(t);
            bool HasPowers() => ModsConfig.AnomalyActive && wallet.shardUpgrades.Keys.Any(k=>!SuspendsShard(k));
            bool HasPsy() => ModsConfig.RoyaltyActive && KnownPsycasts(hero).Any();
            string Need(bool met,string reason) => met ? null : reason;
            string Work(SkillDef skill) => Need(CanWork(skill),"No colonist can use "+skill.LabelCap);
            switch(t.id)
            {
                case "machinesonly":return Need(ModsConfig.BiotechActive && map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer)
                    .Any(p=>p.IsColonyMechPlayerControlled && !p.Downed && p.RaceProps.IsMechanoid &&
                    p.TryGetAttackVerb(null)!=null),"Requires a controlled combat mech here");
                case "mindover":return Need(ModsConfig.RoyaltyActive && map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed &&
                    KnownPsycasts(p).Any()),
                    "Requires a psycaster here");
                case "blackout":case "bastion":return Need(Tech("Electricity") && PoweredHome(map),"Requires power at this settlement");
                case "pricepower":return Need(MP>0,"Requires a positive MP capacity");
                case "livingdead":case "breach":case "nightterror":return EntityRequirement(t,map);
                case "promised":return Need(map.mapPawns.FreeColonistsSpawnedCount>=20,"Requires 20 colonists here");
                case "pandora":return Need(RaidsEnabled && DrawMisfortune(map,false),"No negative events available");
                case "horsemen":case "heavenswrath":
                    if(hero.gender==Gender.None || hero.GetStatValue(StatDefOf.PsychicSensitivity)<=0)return "Protagonist is immune to the drone";
                    return Need(t.id!="horsemen" || TrialOutbreak(map,false),"No colonists susceptible to an outbreak");
                case "rebellion": return Need(!secondChanceArmed,"Second Chance is armed");
                case "deathless": return Need(Colonists().Count>=10,"Requires 10 colonists");
                case "conquer": case "base":
                    int sites=Find.WorldObjects.Settlements.Count(s=>s.Faction?.HostileTo(Faction.OfPlayer)==true);
                    return Need(sites>=TrialTarget(t),"Hostile settlements available  "+sites+" / "+TrialTarget(t));
                case "predator": return Need(map.mapPawns.AllPawnsSpawned.Any(p=>p.RaceProps.Animal && p.RaceProps.predator && p.Faction==null),"No wild predators on this map");
                case "mine": return Work(SkillDefOf.Mining) ?? Need(map.listerThings.AllThings.Any(item=>item.def.building?.mineableThing!=null),"No mineable resources here");
                case "build": return Work(SkillDefOf.Construction);
                case "tame": return Work(SkillDefOf.Animals);
                case "feast": case "jack": case "components": case "medicine": case "master": case "legend":
                    return OrderRequirement(t,map);
                case "machines": return Need(ModsConfig.BiotechActive,"Requires Biotech") ??
                    Need(People.Any(p=>MechanitorUtility.IsMechanitor(p)),"Requires a mechanitor") ??
                    Need(map.listerBuildings.AllBuildingsColonistOfClass<Building_MechGestator>().Any(),"Requires a mech gestator here");
                case "convert": case "ritual": return Need(ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode && hero.Ideo!=null,"Requires an active ideology");
                case "honor": return Need(ModsConfig.RoyaltyActive && hero.royalty!=null,"Requires Royalty");
                case "link": return Need(ModsConfig.RoyaltyActive && LevelLimit-hero.GetPsylinkLevel()>=2,"Requires room for 2 more psylink levels");
                case "contain": return Need(ModsConfig.AnomalyActive && map.listerBuildings.AllBuildingsColonistOfClass<Building_HoldingPlatform>().Any(),"Requires a holding platform here");
                case "forbidden": return Need(ModsConfig.AnomalyActive && DefDatabase<ResearchProjectDef>.AllDefs.Count(d=>d.knowledgeCost>0 && !d.IsFinished)>=TrialTarget(t),"Requires "+TrialTarget(t)+" unfinished Anomaly projects");
                case "nomad": return Need(ModsConfig.OdysseyActive && map.listerBuildings.AllBuildingsColonistOfClass<Building_GravEngine>().Any(),"Requires a grav engine here");
                case "last": case "solo": return Need(People.Count==1 && People.Contains(hero),"Requires a solo protagonist");
                case "society": return Need(People.Count>=15,"Requires 15 colonists");
                case "mood": return Need(People.Count>0,"Requires a colonist");
                case "drugs": return Need(Find.Maps.Any(m=>m.IsPlayerHome && m.listerThings.ThingsInGroup(ThingRequestGroup.Drug)
                    .Any(d=>Recreational(d.def) && !d.IsForbidden(Faction.OfPlayer))),"Requires accessible recreational drugs");
                case "psy": return Need(HasPsy(),"Requires a known psycast");
                case "flesh": return Need(HasPowers(),"Requires a purchased Anomaly power");
                case "mortal": return Need(HasPsy(),"Requires a known psycast") ?? Need(HasPowers(),"Requires a purchased Anomaly power");
                case "shop": case "reject": return Need(MP>0,"Requires a positive MP capacity");
                case "power": return Need(Tech("Electricity"),"Requires Electricity research") ??
                    Need(map.powerNetManager.AllNetsListForReading.Any(n=>n.powerComps.Count>0),"Requires a power grid here");
                case "harvest": return Work(SkillDefOf.Plants);
                case "science": return Need(People.Any(p=>p.skills?.GetSkill(SkillDefOf.Intellectual).TotallyDisabled==false && !p.WorkTypeIsDisabled(WorkTypeDefOf.Research)),
                    "No colonist can research") ?? Need(Hooks.CanBankResearch || DefDatabase<ResearchProjectDef>.AllDefs.Where(p=>!p.IsFinished && p.knowledgeCost==0)
                    .Sum(p=>Math.Max(0,p.Cost-p.ProgressReal))>=TrialTarget(t),"Too few research points remain");
                case "scrap": return Need(Find.FactionManager.OfMechanoids!=null,"No mechanoid faction");
                case "migration": return Need(map.Tile.Layer==Find.WorldGrid.Surface && Find.WorldGrid.Surface.TilesCount>100,"Requires a surface map and room to migrate");
                case "drone": if(hero.gender==Gender.None || hero.GetStatValue(StatDefOf.PsychicSensitivity)<=0)return "Protagonist is immune to the drone";break;
                case "flare": if(!Tech("Electricity"))return "Requires Electricity research";break;
            }
            return null;
        }

        private void RollTrials(Map map,int next,bool extend)
        {
            var previous=board.offers.ToList();
            // Only grant the newly earned slots mid-cycle. Accepting an offer never refills it.
            int limit=TrialOfferLimit;
            int wanted=extend ? previous.Count+limit-board.offerLimit : limit;
            if(!extend) board.offers.Clear();
            board.offerLimit=limit;
            board.next=next;
            double scale=TrialScale;
            float development=Math.Min(1f,(float)scale+People.Count/30f+
                (Tech("MicroelectronicsBasics")?.15f:0)+(Tech("Fabrication")?.2f:0));
            var pool=Trial.All.Where(t=>!board.offers.Contains(t.id) && !board.purchasedOffers.Contains(t.id) && EligibleTrial(t,map)).ToList();
            void Pick(Func<Trial,bool> fits)
            {
                var candidates=pool.Where(fits).ToList();
                if(candidates.Count==0)return;
                var fresh=candidates.Where(t=>!previous.Contains(t.id)).ToList();
                if(fresh.Count>0)candidates=fresh;
                var tiers=candidates.GroupBy(t=>t.TierAt(scale)).ToList();
                var tier=tiers.RandomElementByWeight(g=>Trial.OfferWeight(g.Key,development));
                var pick=tier.RandomElement();
                board.offers.Add(pick.id);
                pool.Remove(pick);
            }
            if(!extend)
            {
                bool Production(Trial t) => t.group==TrialGroup.Production || t.id=="science";
                Pick(t=>t.group==TrialGroup.Combat);
                // Keep the first board practical while reserving a distinct colony goal.
                bool starter=Now-started<OfferPeriod && pool.Any(t=>t.id is "science" or "harvest" or "arms");
                Pick(t=>starter ? t.id is "science" or "harvest" or "arms" : Production(t));
                Pick(t=>t.group==TrialGroup.Colony && !Production(t));
                Pick(t=>t.group==TrialGroup.Restriction);
            }
            // Additional offers and any unavailable categories draw from the full eligible pool.
            while(pool.Count>0 && board.offers.Count<wanted)Pick(t=>true);
            if(board.offers.Count>(extend ? previous.Count : 0))
                Messages.Message("New Rogue Trials available. Find them in Quests → Rogue Trials.",MessageTypeDefOf.PositiveEvent,false);
        }

        internal string TrialBlock(Trial t)
        {
            if(GravshipInFlight)return "Wait for landing";
            if(t==null || (!board.purchasedOffers.Contains(t.id) && (!board.offers.Contains(t.id) || Now>=board.next))) return "Offer expired";
            int locked=LockedQuestSlots;
            if(ActiveCount+locked>=QuestSlots) return locked>0 ? "Slot opens in "+TrialClock(FirstUnlock) : "Slots full";
            if(!Here || !hero.Map.IsPlayerHome) return "Return home";
            return TrialRequirement(t,hero.Map) ?? TrialStartCondition(t);
        }

        private string TrialStartCondition(Trial t)
        {
            if(t.id=="power" && UsingPower()) return "Switch off power";
            if(t.id=="delegate" && hero.CurJob?.workGiverDef!=null) return "Stop working";
            return null;
        }

        internal void AcceptTrial(Trial t,int raidPoints)
        {
            if(TrialBlock(t)!=null || (t.Raid && raidPoints<=0)) return;
            if(t.id=="hunt" && raidPoints>t.FirstRaidPoints(TrialThreat(),TrialScale))
            {
                Messages.Message("Threat points changed. Review the pack again.",MessageTypeDefOf.RejectInput,false);
                return;
            }
            StartTrial(t,raidPoints);
        }

        private bool StartTrial(Trial t,int raidPoints)
        {
            Map map=hero.Map;
            double scale=TrialScale;
            var trials=new TrialState { id=t.id,start=Now,scale=scale,goal=t.Target(scale),duration=t.Days(scale),
                minQuality=t.MinimumQuality(scale),qualityBonus=t.QualityBonus(scale),moodPercent=t.MoodPercent(scale),
                mapId=map.uniqueID,origin=map.Tile.tileId,
                wealth=t.id=="wealth" ? HomeWealth() : 0,threat=Find.Storyteller.difficulty.threatScale,
                raidPoints=t.Dark ? DarkBudget(map,scale) : t.Encounter || t.RoyalOrder || t.IdeologyCombat || t.BioCombat || t.id is "blockade" or "gravrobber" or "orbitalhome" ? Math.Max(350,TrialThreat())*(1f+.3f*(float)scale) : t.Raid ? raidPoints : 0 };
            if(t.id=="migration") trials.oldHomes=Find.Maps.Where(m=>m.IsPlayerHome).Select(m=>m.Tile.tileId).ToList();
            if(t.id=="recruits") trials.recruits=People.Select(p=>p.thingIDNumber).ToList();
            StartActivity(t,trials);
            if(t.Milestone)StartMilestone(t,trials);
            if(t.group==TrialGroup.Community) StartCommunity(t,trials);
            if(t.Bio)
            {
                if(!BeginBio(trials,map))return false;
            }
            else if(t.Dark)
            {
                if(!BeginDark(trials,map))return false;
            }
            else if(t.RoyalOrder)
            {
                if(!BeginRoyal(trials,map))return false;
            }
            else if(t.IdeologyOrder)
            {
                if(!BeginIdeologyOrder(trials,map))return false;
            }
            else if(t.Encounter && !BeginEncounter(trials,map))return false;
            if(t.OdysseyWork && !BeginOdyssey(t,trials,map))return false;
            if((t.Calamity && !StartConditions(t,map,trials)) ||
                !BeginTrialThreat(t,map,trials))
            {
                EndConditions(trials);
                Messages.Message("The trial could not start. Your offers are unchanged.",MessageTypeDefOf.RejectInput,false);
                return false;
            }
            bool wasSuppressed=SuspendsPowers;
            board.active.Add(trials);
            board.IndexActive();
            board.offers.Remove(t.id);
            board.purchasedOffers.Remove(t.id);
            if(!wasSuppressed && SuspendsPowers) SuspendAnomaly();
            Messages.Message("Rogue Trial accepted  ·  "+t.title,MessageTypeDefOf.NeutralEvent,false);
            CheckTrial(trials);
            return true;
        }

        internal void AbandonTrial(Trial t)
        {
            if(t==null || Running(t.id) is not TrialState state)return;
            int before=wallet.rp;
            ApplyForfeit(t,state);
            LogForfeit(state,before-wallet.rp);
            FinishTrial(state,false,"abandoned");
        }

        private void FinishTrial(TrialState last,bool success,string why)
        {
            bool suppressed=SuspendsPowers;
            if(!board.active.Remove(last)) return;
            board.IndexActive();
            Trial t=Trial.Get(last.id);
            if(t?.Dark==true)EndDark(last);
            else if(t?.Bio==true)EndBio(last);
            else if(t?.RoyalOrder==true)EndRoyal(last);
            else if(t?.IdeologyOrder==true)EndIdeologyOrder(last);
            else if(t?.Encounter==true)EndEncounter(last);
            else if(t?.OdysseyWork==true)EndOdyssey(t,last);
            else EndConditions(last);
            if(suppressed && !SuspendsPowers && !hero.Dead && memory==null) ApplyUpgrades(hero,wallet,true);
            if(!success)
            {
                if(why!="abandoned") LogTrial(last,TrialOutcome.Failed,why);
                Messages.Message(t.title+" failed  ·  "+why+".",MessageTypeDefOf.NegativeEvent,false);
                return;
            }
            board.cooldowns[t.id]=Now+30*Day;
            int bonus=TrialPayout(t,last,out wallet.trialFraction);
            bonus=CreditMP(bonus);
            AnnounceTrialWin(t,last,bonus);
        }

        private void EnsureTrials()
        {
            if(GravshipInFlight)return;
            bool current=board.next>Now && board.next<=Now+OfferPeriod;
            if(current && board.offerLimit>=TrialOfferLimit) return;
            var map=hero.MapHeld;
            if(map==null || !map.IsPlayerHome)map=Find.Maps.FirstOrDefault(m=>m.IsPlayerHome);
            if(map==null)return;
            int cycle=Math.Max(0,Now-started)/OfferPeriod;
            RollTrials(map,current ? board.next : started+(cycle+1)*OfferPeriod,current);
        }

        private void TickTrials()
        {
            RetryTrialPrizes();
            if(board.forfeits.Count>0)board.forfeits.RemoveAll(f=>f.until<=Now);
            if(ActiveCount>0)
                foreach(var state in board.active.ToArray()) CheckTrial(state);
            EnsureTrials();
        }

        private void CheckTrial(TrialState trials)
        {
            var t=Trial.Get(trials.id);
            if(t==null || !board.active.Contains(trials))return;
            if(Find.Storyteller.difficulty.threatScale+.0001f<trials.threat ||
                ((t.Raid || t.id=="blockade" || (t.Dark ? t.DarkCombat : t.Bio ? t.BioCombat : t.RoyalOrder ? RoyalCombat(t) : t.IdeologyOrder ? t.IdeologyCombat : t.Encounter && EncounterCombat(t.id))) && !RaidsEnabled))
            { FinishTrial(trials,false,"difficulty reduced");return; }
            if(t.Raid && trials.hurt)
            { FinishTrial(trials,false,t.id=="flawless" ? "a colonist took damage" : t.id=="defense" ? "the protagonist fought" : "the protagonist took damage");return; }
            if(GravshipInFlight && WaitForLanding(t,trials))
            {
                // Refresh elapsed survival time even when a flight crosses the deadline.
                if(t.BioTimed && t.id!="bt46")trials.progress=Math.Min(trials.goal,(Now-trials.start)/(float)Day);
                EvaluateTrial(t,trials);
                return;
            }
            var map=TrialMap(trials);
            if(t.Bio)
            {
                TickBio(t,trials,map);
                return;
            }
            if(t.Dark)
            {
                TickDark(t,trials,map);
                return;
            }
            if(t.IdeologyOrder)
            {
                TickIdeologyOrder(t,trials,map);
                return;
            }
            if(t.RoyalOrder)
            {
                TickRoyal(t,trials,map);
                return;
            }
            if(t.OdysseyWork)
            {
                if(t.id=="gravrobber")TickGravcores(trials);
                else if(t.Voyage)TickTravelTrial(trials,map);
                if(board.active.Contains(trials))EvaluateTrial(t,trials);
                return;
            }
            if(t.Encounter)
            {
                CheckEncounter(t,trials,map);
                return;
            }
            if(t.Calamity && !TrialConditionsIntact(map,trials))
            { FinishTrial(trials,false,"condition ended early");return; }
            if(t.Milestone) UpdateMilestone(t,trials);
            if(t.id=="promised")CheckPromisedLand(trials);
            if(t.id=="pandora" || t.id=="horsemen")
                if(!CheckSequence(t,map,trials))return;
            if(t.id=="solo" || t.id=="last")
                if(People.Count!=1 || !People.Contains(hero)){FinishTrial(trials,false,"another colonist joined");return;}
            if(t.id=="power" && UsingPower()){FinishTrial(trials,false,"electricity used");return;}
            if(t.id=="wealth") trials.progress=Math.Max(0,HomeWealth()-trials.wealth);
            if(t.id=="migration")
            {
                trials.progress=0;
                if(map==null && !Find.WorldObjects.Settlements.Any(s=>s.Faction==Faction.OfPlayer && s.Tile.Layer==Find.WorldGrid.Surface && s.Tile.tileId==trials.origin))
                    foreach(var m in Find.Maps.Where(m=>m.IsPlayerHome && m.Tile.Layer==Find.WorldGrid.Surface && !trials.oldHomes.Contains(m.Tile.tileId)))
                        if(m.Tile.Layer.ApproxDistanceInTiles(trials.origin,m.Tile.tileId)>=100)
                            trials.progress=Math.Max(trials.progress,m.wealthWatcher.WealthTotal);
            }
            if(t.id=="mood" || t.id=="society")
            {
                var people=People;
                double total=0;
                int count=0;
                foreach(var pawn in people)
                    if(pawn.needs?.mood is Need_Mood mood) { total+=mood.CurLevel; count++; }
                float threshold=t.id=="mood" ? trials.moodPercent/100f : .75f;
                // Match Average(IEnumerable<float>) including rounding at the strict threshold.
                bool good=count>0 && (float)(total/count)>threshold && (t.id!="society" || people.Count>=15);
                if(!good) trials.holdSince=-1;
                else if(trials.holdSince<0)trials.holdSince=Now;
                trials.progress=trials.holdSince<0?0:(Now-trials.holdSince)/(float)Day;
            }
            if(!CheckActivity(trials))return;
            if(t.group==TrialGroup.Community && !CheckCommunity(t,trials)) return;
            if(t.Raid)
            {
                if(map==null || !map.IsPlayerHome){FinishTrial(trials,false,"home lost");return;}
                TrackRaids(map,t,trials);
            }
            EvaluateTrial(t,trials);
        }

        private void EvaluateTrial(Trial t,TrialState trials)
        {
            bool met=trials.progress>=trials.goal;
            if(t.id=="machinesonly" && met && !trials.fought)
            { FinishTrial(trials,false,"no controlled mech fought");return; }
            if(t.id=="gladiator" && met && !trials.fought)
            { FinishTrial(trials,false,"the protagonist did not fight");return; }
            if(TrialTime(trials)==0)FinishTrial(trials,met,"time expired");
            else if(!t.survival && met)FinishTrial(trials,true,null);
            else if(!trials.warned && TrialTime(trials)<=Day)
            {
                trials.warned=true;
                Messages.Message(t.title+"  ·  One day remaining. "+TrialProgress(trials),MessageTypeDefOf.CautionInput,false);
            }
        }
    }
}
