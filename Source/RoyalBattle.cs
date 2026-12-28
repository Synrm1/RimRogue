using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace RimRogue
{
    internal sealed partial class Trial
    {
        internal static IEnumerable<Trial> BattleTrials()
        {
            const TrialGroup group=TrialGroup.Royalty;
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Epic,"rbWarfare","Psychic Warfare","Win the attack using only psycasts. Conventional damage to the attackers fails the trial.",90,1,10);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Epic,"rbShuttle","The Broken Shuttle","Stabilize the wounded imperial delegation. Repel the pursuit and escort the guests to their shuttle.",70,1,15);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Epic,"rbHunters","The Witch Hunters","Repel psychic foil and shield belt troops armed for close combat.",75,1,10);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Epic,"rbDuel","The Psychic Duel","Choose one champion to defeat a hostile psycaster without help.",85,1,10);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Legendary,"rbRansom","The King's Ransom","Clear the stronghold, rescue the noble and survive a counterattack before shuttle extraction.",150,1,30);
            yield return new Trial(group,TrialRule.Deadline,TrialTier.Legendary,"rbSanctuary","The Last Sanctuary","Protect the new anima tree for {1} days. Grow {0} grass near it and complete a linking ritual there.",150,40,30,65);
            yield return new Trial(group,TrialRule.Encounter,TrialTier.Mythical,"rbInquisition","The Inquisition","Endure {1} days of patrols. Each psycast increases suspicion and brings stronger imperial pursuers.",325,0,45);
            yield return new Trial(group,TrialRule.Encounter,TrialTier.Mythical,"rbRebellion","The Long Rebellion","Destroy three imperial forward bases and defeat the expeditionary force. Imperial trade and aid are suspended.",350,4,60);
        }
    }

    internal sealed partial class TrialState
    {
        internal int rbChampion=-1, rbShip=-1, rbTree=-1, rbPressure, rbThreshold, rbAttack, rbGrass, rbRefuge;
        internal void ExposeBattle()
        {
            if(id is "rbShuttle" or "rbRansom" or "rbRebellion")ExposeGuests();
            if(id is "rbRansom" or "rbRebellion")ExposeWar();
            Scribe_Values.Look(ref rbChampion,"royalChampion",-1);
            Scribe_Values.Look(ref rbShip,"extractionShip",-1);
            Scribe_Values.Look(ref rbTree,"ancientTree",-1);
            Scribe_Values.Look(ref rbPressure,"inquisition");
            Scribe_Values.Look(ref rbThreshold,"suspicionTier");
            Scribe_Values.Look(ref rbAttack,"nextAttack");
            Scribe_Values.Look(ref rbGrass,"grassGrown");
            Scribe_Values.Look(ref rbRefuge,"refugeesDue");
        }
    }

    internal static partial class Hooks
    {
        internal static void InstallRoyalBattle(Harmony h)
        {
            if(!ModsConfig.RoyaltyActive)return;
            void Post(Type type,string method,string hook)
            {
                try {h.Patch(AccessTools.Method(type,method),postfix:new HarmonyMethod(typeof(Hooks),hook));}
                catch(Exception e){Log.Warning("[Rim Rogue] Could not observe "+type.Name+"."+method+" "+e);}
            }
            Post(typeof(Pawn),"PostApplyDamage",nameof(BattleWound));
            Post(typeof(CompPsylinkable),"FinishLinkingRitual",nameof(BattleLink));
            Post(typeof(Settlement),"get_CanTradeNow",nameof(ImperialTrade));
            Post(typeof(TradeShip),"get_CanTradeNow",nameof(ImperialTrade));
            Post(typeof(Pawn),"get_CanTradeNow",nameof(ImperialTrade));
            Post(typeof(RoyalTitlePermitWorker),"AidDisabled_NewTemp",nameof(ImperialAid));
            Post(typeof(RoyalTitlePermitWorker),"FillAidOption",nameof(ImperialPermit));
            Post(typeof(RoyalTitlePermitWorker),"FillCaravanAidOption",nameof(ImperialPermit));
            Post(typeof(FactionDialogMaker),"RequestMilitaryAidOption",nameof(ImperialRequest));
            Post(typeof(FactionDialogMaker),"RequestTraderOption",nameof(ImperialRequest));
            Post(typeof(FactionDialogMaker),"RequestOrbitalTraderOption",nameof(ImperialRequest));
            Post(typeof(IncidentWorker_RaidFriendly),"FactionCanBeGroupSource",nameof(ImperialSupport));
            Post(typeof(IncidentWorker_TraderCaravanArrival),"FactionCanBeGroupSource",nameof(ImperialSupport));
        }

        private static void BattleWound(Pawn __instance,DamageInfo __0,float __1)
        {
            if(__1>0 && __0.Instigator!=null)RogueRun.Live?.BattleDamage(__instance,__0);
        }
        private static void BattleLink(CompPsylinkable __instance,Pawn __0)
        {
            if(__0?.Faction==Faction.OfPlayer && RogueRun.Live?.Running("rbSanctuary") is TrialState state &&
                __instance.parent.thingIDNumber==state.rbTree)state.fought=true;
        }
        // Only deny imperial services while the rebellion is active. Keep faction goodwill intact.
        private static bool EmpireBoycott(Faction faction)=>faction!=null && RogueRun.Live?.Running("rbRebellion")!=null &&
            faction==Faction.OfEmpire;
        private static void ImperialSupport(Faction __0,ref bool __result)
        {
            if(__result && EmpireBoycott(__0))__result=false;
        }
        private static void ImperialTrade(ITrader __instance,ref bool __result)
        {
            if(__result && EmpireBoycott(__instance.Faction))__result=false;
        }
        private static void ImperialAid(Faction __2,ref string __3,ref bool __result)
        {
            if(EmpireBoycott(__2)){__result=true;__3="The Long Rebellion";}
        }
        private static void ImperialPermit(Faction __1,ref string __2,ref bool __result)
        {
            if(EmpireBoycott(__1)){__result=false;__2="The Long Rebellion";}
        }
        private static void ImperialRequest(Faction __1,DiaOption __result)
        {
            if(__result!=null && EmpireBoycott(__1))__result.Disable("The Long Rebellion");
        }
    }

    public sealed partial class RogueRun
    {
        private static bool RebelForceAvailable=>Faction.OfEmpire!=null && !Faction.OfEmpire.defeated &&
            PawnKindDefOf.Empire_Fighter_Trooper!=null && PawnKindDefOf.Empire_Fighter_Cataphract!=null &&
            PawnKindDefOf.Empire_Fighter_Janissary!=null;

        private static IEnumerable<Pawn> Champions(Map map)=>map.mapPawns.FreeColonistsSpawned.Where(p=>
            !p.IsQuestLodger() && !p.Downed && p.IsColonistPlayerControlled && !p.WorkTagIsDisabled(WorkTags.Violent));

        private static bool BattlePsycast(Def power)
        {
            // Vanilla stun and burden cannot win a battle alone. Mind control, area attacks
            // and hostile abilities supplied by other psycast systems can.
            if(power.defName is "Berserk" or "BerserkPulse" or "Neuroquake" or "Flashstorm")return true;
            return power.modContentPack?.PackageId!=ModContentPack.RoyaltyModPackageId && HostilePsycast(power);
        }

        private string BattleRequirement(Trial t,Map map)
        {
            if(map==null || !map.IsPlayerHome || map.Tile.Layer!=Find.WorldGrid.Surface || map.Biome.inVacuum)
                return "Requires a habitable surface settlement";
            if(!RaidsEnabled || Faction.OfAncientsHostile?.HostileTo(Faction.OfPlayer)!=true)
                return "Requires active hostile threats";
            if(!Champions(map).Any() && t.id!="rbWarfare")return "Requires a capable defender";
            if(t.id is "rbShuttle" or "rbRansom" or "rbRebellion" or "rbInquisition" or "rbDuel")
                if(!RebelForceAvailable)return "Requires the Empire";
            if(t.id is "rbShuttle" or "rbRansom")
            {
                if(Faction.OfEmpire.HostileTo(Faction.OfPlayer) || Running("rbRebellion")!=null)
                    return "Requires a non-hostile Empire";
                if(PawnKindDefOf.Empire_Royal_NobleWimp==null || PawnKindDefOf.Empire_Common_Lodger==null ||
                    TransportShipDefOf.Ship_Shuttle==null || Faction.OfAncients==null)
                    return "Requires imperial evacuees and shuttles";
                if(t.id=="rbShuttle" && (!WorkshopWorkers(map).Any(p=>!p.WorkTypeIsDisabled(WorkTypeDefOf.Doctor)) ||
                    ThingDefOf.ShuttleCrashed==null))return "Requires a doctor and a shuttle wreck";
            }
            if(t.id=="rbRebellion" && (Running("rbShuttle")!=null || Running("rbRansom")!=null))
                return "An imperial rescue is in progress";
            Rand.PushState();
            try
            {
                if(!RCellFinder.TryFindRandomPawnEntryCell(out _,map,0))return "No accessible approach";
                if(t.id is "rbShuttle" or "rbRansom" && !BattleLanding(map).IsValid)return "No open shuttle landing area";
                if(t.id is "rbRansom" or "rbRebellion")
                {
                    int need=t.id=="rbRansom" ? 1 : 3;
                    if(WarCampDef==null || SitePartDefOf.BanditCamp==null || !WarForces(map).Any(WarCampFaction) ||
                        RecoveryTiles(map,need).Count<need)return "Requires reachable enemy strongholds";
                }
                if(t.id=="rbWarfare" && !map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed &&
                    KnownPsycasts(p).Any(BattlePsycast)))return "Requires a damaging or mind-control psycast";
                if(t.id=="rbInquisition" && !map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed && KnownPsycasts(p).Any()))
                    return "Requires a psycaster";
                if(t.id=="rbDuel" && (CombatCast("Stun")==null || CombatCast("Burden")==null))return "Requires combat psycasts";
                if(t.id is "rbHunters" or "rbSanctuary" or "rbWarfare" && SpecialistKind("shieldwall")==null)
                    return "Requires hostile melee fighters";
                if(t.id is "rbHunters" or "rbSanctuary" or "rbDuel" && DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_LongSword")==null)
                    return "Missing melee equipment";
                if(t.id=="rbHunters" && (ThingDefOf.Apparel_ShieldBelt==null ||
                    DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_PsychicFoilHelmet")==null))return "Missing psychic protection";
                if(t.id is "rbShuttle" or "rbRansom" && SpecialistKind("industrial")==null)return "Requires armed pursuers";
                if(t.id=="rbSanctuary")
                {
                    if(!map.mapPawns.FreeColonistsSpawned.Any(p=>!p.Downed && !p.IsQuestLodger() &&
                        p.GetPsylinkLevel()<LevelLimit && MeditationFocusTypeAvailabilityCache.PawnCanUse(p,MeditationFocusDefOf.Natural)))
                        return "Requires a natural meditator able to gain a psylink level";
                    if(!SanctuarySpot(map).IsValid)return "No suitable ground for a new anima tree";
                }
                return null;
            }
            finally {Rand.PopState();}
        }

        private bool StartBattle(TrialState s,Map map)
        {
            s.nextWave=Now;
            switch(s.id)
            {
                case "rbShuttle":return StartCrash(s,map);
                case "rbRansom":case "rbRebellion":return StartRoyalCamps(s,map);
                case "rbSanctuary":return StartSanctuary(s,map);
                case "rbInquisition":
                    s.nextWave=Now+3*Day;
                    Find.LetterStack.ReceiveLetter("The Inquisition","Each psycast anywhere in the colony raises suspicion by one. At 3, 6, 9 and 12 casts, increasingly dangerous imperial squads will arrive. The count restarts after the final assault. Patrols arrive regularly even in silence. Survive "+s.duration+" days.",LetterDefOf.ThreatBig);
                    break;
            }
            return true;
        }

        private void TickBattle(TrialState s,Map map)
        {
            if(map==null || !map.IsPlayerHome || !RaidsEnabled)
            {FinishTrial(s,false,"home lost or threats disabled");return;}
            switch(s.id)
            {
                case "rbShuttle":TickExtraction(s,map);break;
                case "rbRansom":case "rbRebellion":TickRoyalCamps(s,map);break;
                case "rbSanctuary":TickSanctuary(s,map);break;
                case "rbInquisition":TickInquisition(s,map);break;
                default:TickChallenge(s,map);break;
            }
        }

        private void EndBattle(TrialState s)
        {
            if(s.id is "rbShuttle" or "rbRansom" or "rbRebellion")
            {
                RecallExtraction(s);
                EndGuests(s);
                EndWar(s);
            }
            if(s.id=="rbSanctuary")EndSanctuary(s);
        }

        private string BattleDetail(TrialState s)
        {
            if(s.id=="rbInquisition")return "Suspicion "+s.rbPressure+"/12 · patrols every "+PatrolDays(s)+" days · "+s.wave+" attacks";
            if(s.id=="rbSanctuary")return "Grass "+s.rbGrass+"/"+s.goal+" · "+(s.fought?"Linked":"Link at the marked tree")+" · "+s.wave+"/3 attacks";
            if(s.id=="rbRebellion")return s.warSites.Count>0 ? s.warSites.Count+" outposts left · Imperial services suspended" : "Defeat the expeditionary force";
            if(s.id is "rbRansom" or "rbShuttle")
            {
                if(s.rbShip>=0)return "Bring all survivors within six tiles of the rescue shuttle";
                if(s.id=="rbRansom" && s.warSites.Count>0)return "Clear the stronghold and defend the rescued noble";
                return "Stabilize all guests and repel the attackers";
            }
            if(s.id=="rbDuel")
                return "Champion · "+(TrialMap(s)?.mapPawns.FreeColonistsSpawned.FirstOrDefault(p=>p.thingIDNumber==s.rbChampion)?.LabelShort ?? "Choose a defender");
            return s.wave==0 ? "Attack approaching" : s.id=="rbWarfare" ? "Only psycasts against this squad" : "Break the shielded attack";
        }
    }
}
