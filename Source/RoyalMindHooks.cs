using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace RimRogue
{
    internal static partial class Hooks
    {
        internal static void InstallRoyalMind(Harmony h)
        {
            if(!ModsConfig.RoyaltyActive)return;
            void Watch(MethodInfo target,string after,string before=null)
            {
                try
                {
                    if(target==null)throw new MissingMethodException(after);
                    h.Patch(target,before==null ? null : new HarmonyMethod(typeof(MindObserver),before),
                        new HarmonyMethod(typeof(MindObserver),after));
                }
                catch(Exception ex){Log.Warning("[Rim Rogue] Royalty trial observer "+after+" unavailable. "+ex.Message);}
            }
            foreach(var method in AccessTools.GetDeclaredMethods(typeof(Psycast)).Where(m=>m.Name=="Activate" && m.ReturnType==typeof(bool)))
                Watch(method,nameof(MindObserver.Cast),nameof(MindObserver.BeforeCast));
            Watch(AccessTools.Method(typeof(CompSpawnSubplant),"DoGrowSubplant"),nameof(MindObserver.Grown),nameof(MindObserver.BeforeGrass));
            Watch(AccessTools.Method(typeof(FactionPermit),"Notify_Used"),nameof(MindObserver.Permit));
            Watch(AccessTools.Method(typeof(RitualOutcomeEffectWorker_FromQuality),"GetOutcome"),nameof(MindObserver.Speech));
            if(RogueRun.Expanded)
            {
                var ability=AccessTools.TypeByName("VEF.Abilities.Ability");
                if(ability!=null)
                {
                    foreach(var method in AccessTools.GetDeclaredMethods(ability))
                    {
                        if(method.Name=="IsEnabledForPawn" && method.ReturnType==typeof(bool) &&
                            method.GetParameters().FirstOrDefault()?.ParameterType==typeof(string).MakeByRefType())
                            Watch(method,nameof(MindObserver.ExpandedEnabled));
                        if(method.ReturnType==typeof(void) && method.Name is "StartAbilityJob" or "Cast")
                            try { h.Patch(method,prefix:new HarmonyMethod(typeof(MindObserver),nameof(MindObserver.AllowExpandedCast))); }
                            catch(Exception e){Log.Warning("[Rim Rogue] Cannot check expanded psycast. "+e.Message);}
                    }
                }
                var ext=AccessTools.TypeByName("VanillaPsycastsExpanded.AbilityExtension_Psycast");
                var implant=AccessTools.TypeByName("VanillaPsycastsExpanded.Hediff_PsycastAbilities");
                var comp=AccessTools.TypeByName("VEF.Abilities.CompAbilities");
                if(ext!=null)Watch(AccessTools.GetDeclaredMethods(ext).FirstOrDefault(m=>m.Name=="Cast" &&
                    m.GetParameters().Length==2 && m.GetParameters()[0].ParameterType==typeof(RimWorld.Planet.GlobalTargetInfo[])),
                    nameof(MindObserver.ExpandedCast),nameof(MindObserver.BeforeExpandedCast));
                if(implant!=null && comp!=null)
                {
                    Watch(AccessTools.Method(implant,"SpentPoints"),nameof(MindObserver.Spent));
                    Watch(AccessTools.Method(comp,"GiveAbility"),nameof(MindObserver.Learned));
                }
            }
            if(ModsConfig.IsActive("OskarPotocki.VFE.Deserters"))
            {
                Watch(AccessTools.Method(typeof(Quest),"End"),nameof(MindObserver.Operation));
                var component=AccessTools.TypeByName("VFED.WorldComponent_Deserters");
                if(component!=null)Watch(AccessTools.Method(component,"Notify_VisibilityChanged"),nameof(MindObserver.Visibility));
            }
        }

        private static class MindObserver
        {
            internal static void BeforeCast(Psycast __instance,out float __state)=>__state=__instance.pawn?.psychicEntropy?.EntropyValue??0;
            internal static void Cast(Psycast __instance,bool __result,float __state,object[] __args)
            {
                if(!__result)return;
                var aim=__args.FirstOrDefault();
                var target=aim is LocalTargetInfo local ? local : aim is RimWorld.Planet.GlobalTargetInfo global ?
                    global.Thing!=null ? new LocalTargetInfo(global.Thing) : new LocalTargetInfo(global.Cell) : LocalTargetInfo.Invalid;
                RogueRun.Live?.MindCast(__instance.pawn,__instance.def,__state,target);
            }

            internal static bool AllowExpandedCast(object __instance)=>
                RogueRun.Live is not RogueRun run || !run.TrialPsyLocked ||
                RoyalMindMods.Read(__instance,"pawn") as Pawn!=run.Hero ||
                RoyalMindMods.Read(__instance,"def") is not Def power || RoyalMindMods.Extension(power)==null;
            internal static void ExpandedEnabled(object __instance,ref bool __result,ref string __0)
            {
                if(!__result || AllowExpandedCast(__instance))return;
                __result=false;
                __0="Psycasts suspended by Rogue Trial";
            }
            internal static void BeforeExpandedCast(object __1,out float __state)
            {
                var pawn=RoyalMindMods.Read(__1,"pawn") as Pawn;
                __state=pawn?.psychicEntropy?.EntropyValue??0;
            }

            internal static void ExpandedCast(RimWorld.Planet.GlobalTargetInfo[] __0,object __1,float __state)
            {
                if(RogueRun.Live is RogueRun run && RoyalMindMods.Read(__1,"pawn") is Pawn p &&
                    RoyalMindMods.Read(__1,"def") is Def d && AllowExpandedCast(__1))
                {
                    var target=__0?.FirstOrDefault()??RimWorld.Planet.GlobalTargetInfo.Invalid;
                    run.MindCast(p,d,__state,target.Thing!=null ? new LocalTargetInfo(target.Thing) : new LocalTargetInfo(target.Cell));
                }
            }

            internal static void Spent(Hediff __instance)
            {
                if(RogueRun.Live?.Running("rmScholar") is TrialState s && __instance.pawn!=null)
                    s.initialRanks[__instance.pawn.thingIDNumber]=Find.TickManager.TicksGame;
            }
            internal static void Learned(ThingComp __instance,Def __0)
            {
                if(RogueRun.Live is not RogueRun run || run.Running("rmScholar") is not TrialState s ||
                    __instance.parent is not Pawn p || !p.IsFreeColonist || p.IsQuestLodger() || __0==null ||
                    !s.initialRanks.TryGetValue(p.thingIDNumber,out int tick) || tick!=Find.TickManager.TicksGame ||
                    !RoyalMindMods.Known(p).Contains(__0))return;
                s.initialRanks.Remove(p.thingIDNumber);
                string key=p.thingIDNumber+"/"+__0.defName;
                if(!s.priorMastery.Contains(key))run.MarkTrial("rmScholar",key);
            }

            internal static void BeforeGrass(CompSpawnSubplant __instance,out int __state)=>
                __state=__instance.Props.subplant==ThingDefOf.Plant_GrassAnima ? __instance.SubplantsForReading.Count : -1;
            internal static void Grown(CompSpawnSubplant __instance,int __state)
            {
                if(__state<0 || __instance.SubplantsForReading.Count<=__state ||
                    __instance.parent?.Map is not Map map || !map.IsPlayerHome || RogueRun.Live is not RogueRun run)return;
                run.TrialCount("rmGrowing",1);
                run.TrialCount("rmCultivate",1);
                run.BattleGrass(__instance.parent);
            }
            internal static void Permit(FactionPermit __instance)
            {
                if(RogueRun.Live is RogueRun run && run.Running("rmPermit")!=null && __instance.Faction==Faction.OfEmpire &&
                    RogueRun.PermitHolder(__instance))run.MarkTrial("rmPermit",__instance.Permit.defName);
            }
            internal static void Speech(RitualOutcomeEffectWorker_FromQuality __instance,LordJob_Ritual __1,RitualOutcomePossibility __result)
            {
                if(__instance is RitualOutcomeEffectWorker_Speech && __1?.Ritual?.def==PreceptDefOf.ThroneSpeech &&
                    __1.Organizer?.IsFreeColonist==true && !__1.Organizer.IsQuestLodger() &&
                    (__result?.memory==ThoughtDefOf.EncouragingSpeech || __result?.memory==ThoughtDefOf.InspirationalSpeech))
                    RogueRun.Live?.TrialCount("rmSpeech",1);
            }
            internal static void Operation(Quest __instance)
            {
                if(RogueRun.Live is RogueRun run && run.Running("rmOperations")!=null &&
                    __instance.State==QuestState.EndedSuccess && __instance.EverAccepted && RoyalMindMods.Operation(__instance.root))
                    run.MarkTrial("rmOperations",__instance.id.ToString());
            }
            internal static void Visibility(object __instance)
            {
                if(RogueRun.Live is RogueRun run && RoyalMindMods.Read(__instance,"Active") is true &&
                    RoyalMindMods.Read(__instance,"Visibility") is int value)run.MindVisibility(value);
            }
        }
    }

    public sealed partial class RogueRun
    {
        internal static bool PermitHolder(FactionPermit permit)=>People.Any(p=>MindPawn(p) && p.royalty?.AllFactionPermits.Contains(permit)==true);

        internal static IEnumerable<Def> KnownPsycasts(Pawn p)
        {
            if(p?.abilities!=null)
                foreach(var a in p.abilities.AllAbilitiesForReading)
                    if(a.def.IsPsycast && !(Live is RogueRun run && run.Hero==p && run.CastRestricted(a.def)))yield return a.def;
            if(Expanded && p!=null && !(Live is RogueRun live && live.Hero==p && live.TrialPsyLocked))
                foreach(var d in RoyalMindMods.Known(p))yield return d;
        }

        internal static bool HostilePsycast(Def d)
        {
            string name=d.defName.StartsWith("VPE_",StringComparison.Ordinal) ? d.defName.Substring(4) : d.defName;
            if(name is "WordofFear" or "WordofPain" or "Neuroquake")return true;
            if(name.StartsWith("WordOf",StringComparison.OrdinalIgnoreCase) || name is "Painblock" or "Waterskip" or
                "SolarPinhole" or "Farskip" or "Chunkskip" or "Skip" or "Focus" or "EntropyLink")return false;
            if(d is AbilityDef vanilla)return vanilla.hostile || vanilla.verbProperties?.violent==true;
            // VPE generates generic verbs for utility and combat alike. Distinguish
            // its noncombat abilities before falling back to third-party verb flags.
            if(d.modContentPack?.PackageId=="vanillaexpanded.vpsycastse")
                return name is not ("GroupLink" or "NeuralHeatDump" or "PlantTimeskip" or "TimeskipMeditation"
                    or "CraftTimeskip" or "SeasonTimeskip" or "TimeReversal" or "QuenchFlames" or "SootheMale"
                    or "SootheFemale" or "Bliss" or "EnergyDump" or "ReunionFarskip" or "PsychicGuidance"
                    or "TransmuteStone" or "HeatFocus" or "LuckTransfer" or "BendProbability" or "Transmutation"
                    or "SkillRoll" or "Corpsetalk" or "Resurrect" or "Darkvision" or "Stabilize" or "RegrowLimbs"
                    or "Skipdoor" or "Recharge" or "EnchantQuality" or "Mend" or "ConjureHeatPearls" or "Power"
                    or "RockConstruct" or "SteelConstruct" or "CraftPsyRing" or "ReverseEngineer" or "SpeedBoost"
                    or "CropBurst" or "TreeSprout" or "EssenceTransfer");
            return RoyalMindMods.Read(d,"verbProperties") is VerbProperties v && v.violent ||
                RoyalMindMods.Read(d,"goodwillImpact") is int impact && impact<0;
        }

        private static bool MindHeatSource(Def d)=>d is AbilityDef vanilla ? vanilla.EntropyGain>0 :
            RoyalMindMods.Read(RoyalMindMods.Extension(d),"entropyGain") is float heat && heat>0;

        internal void MindCast(Pawn pawn,Def d,float before,LocalTargetInfo aim)
        {
            if(!MindPawn(pawn) || d==null)return;
            TrialCount("rmExercise",1);
            if(Running("rmWords") is TrialState words)
            {
                if(HostilePsycast(d))Rejected(words,d.label,"Requires noncombat psycasts.");
                else MarkDistinct(words.id,d,"This psycast already counted.");
            }
            TrialCount("rmHeat",(pawn.psychicEntropy?.EntropyValue??0)-before);
            BattleCast(pawn,d,aim);
            OnRoyalPsycast(pawn,d.defName);
        }
    }
}
