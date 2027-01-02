using System;
using System.Collections.Generic;
using Verse;

namespace RimRogue
{
    // Isekai's character transfer object contains values and Defs only. Keeping it
    // inside LifeMemory avoids tying progression to a pawn ID in the previous world.
    internal sealed partial class IsekaiProgress : IExposable
    {
        private const string ComponentName="IsekaiLeveling.IsekaiComponent";
        private const string TransferName="IsekaiLeveling.Patches.IsekaiStackData";
        private IExposable transfer;
        private Dictionary<string,int> mastery;
        private int fragments, psycastTier=-1;
        private bool autoDistribute, forgeLocked, hasKilled, traitsRolled;
        private string aura, constellation;

        public IsekaiProgress() {}

        private static ThingComp Component(Pawn pawn) =>
            pawn.AllComps?.Find(c=>c.GetType().FullName==ComponentName);

        private static T Read<T>(object owner,string name,T fallback=default) =>
            owner?.GetType().GetField(name)?.GetValue(owner) is T value ? value : fallback;

        private static void Set(object owner,string name,object value) =>
            owner?.GetType().GetField(name)?.SetValue(owner,value);

        internal static IsekaiProgress Capture(Pawn pawn)
        {
            var comp=Component(pawn);
            if(comp==null)return null;
            try
            {
                // XP from small hits can still be waiting for the next rare tick.
                var type=comp.GetType();
                type.GetMethod("FlushPendingXP",Type.EmptyTypes)?.Invoke(comp,null);
                var snapshot=type.Assembly.GetType(TransferName,true);
                var data=(IExposable)Activator.CreateInstance(snapshot);
                snapshot.GetMethod("CopyFrom",new[]{type}).Invoke(data,new object[]{comp});
                var xp=Read<Dictionary<string,int>>(Read<object>(comp,"weaponMastery"),"masteryXP");
                return new IsekaiProgress {
                    transfer=data,
                    mastery=xp==null ? null : new Dictionary<string,int>(xp),
                    fragments=Read<int>(Read<object>(comp,"passiveTree"),"starFragmentsAbsorbed"),
                    psycastTier=Read(comp,"psycastBonusTier",-1),
                    autoDistribute=Read<bool>(comp,"autoDistributeStats"),
                    forgeLocked=Read<bool>(comp,"forgeLocked"),
                    traitsRolled=Read(comp,"traitsRolled",true),
                    hasKilled=Read<bool>(comp,"hasKilled"),
                    aura=Read<object>(comp,"auraDisplayMode")?.ToString(),
                    constellation=Read<string>(comp,"auraConstellation")
                };
            }
            catch(Exception ex){Warn("remember",ex);return null;}
        }

        // Isekai normally clears these caches during FinalizeInit, after the first
        // pawns have spawned. New worlds can reuse old IDs before that happens.
        internal void StartWorld()
        {
            if(transfer==null)return;
            try
            {
                var assembly=transfer.GetType().Assembly;
                assembly.GetType(ComponentName)?.GetMethod("ClearCompCache",Type.EmptyTypes)?.Invoke(null,null);
                assembly.GetType("IsekaiLeveling.Patches.ResurrectionPreserver")?.GetMethod("ClearAll",Type.EmptyTypes)?.Invoke(null,null);
            }
            catch(Exception ex){Warn("clear old world caches for",ex);}
        }

        internal void Apply(Pawn pawn)
        {
            var comp=Component(pawn);
            if(comp==null || transfer==null)return;
            try
            {
                // ApplyTo replaces the level, XP, all six stats, spare points, titles,
                // class, node IDs and respec count. It also updates rank and stat caches.
                // PostSpawnSetup will then refresh the class display on this pawn.
                transfer.GetType().GetMethod("ApplyTo",new[]{comp.GetType()}).Invoke(transfer,new object[]{comp});
                Set(Read<object>(comp,"passiveTree"),"starFragmentsAbsorbed",fragments);
                if(mastery!=null)Set(Read<object>(comp,"weaponMastery"),"masteryXP",new Dictionary<string,int>(mastery));
                Set(comp,"autoDistributeStats",autoDistribute);
                Set(comp,"forgeLocked",forgeLocked);
                Set(comp,"traitsRolled",traitsRolled);
                Set(comp,"psycastBonusTier",psycastTier);
                Set(comp,"hasKilled",hasKilled);
                Set(comp,"auraConstellation",constellation);
                var mode=comp.GetType().GetField("auraDisplayMode");
                if(aura!=null && mode?.FieldType.IsEnum==true && Enum.TryParse(mode.FieldType,aura,out var choice))
                    mode.SetValue(comp,choice);
            }
            catch(Exception ex){Warn("restore",ex);}
        }

        public void ExposeData()
        {
            // Scribe the optional mod's own fields inside our node. A checkpoint
            // still opens if the player has since disabled Isekai.
            if(Scribe.mode==LoadSaveMode.LoadingVars)
            {
                var type=GenTypes.GetTypeInAnyAssembly(TransferName);
                if(type!=null)transfer=Activator.CreateInstance(type) as IExposable;
            }
            transfer?.ExposeData();
            Scribe_Collections.Look(ref mastery,"mastery",LookMode.Value,LookMode.Value);
            Scribe_Values.Look(ref fragments,"fragments");
            Scribe_Values.Look(ref psycastTier,"psycastTier",-1);
            Scribe_Values.Look(ref autoDistribute,"autoDistribute");
            Scribe_Values.Look(ref forgeLocked,"forgeLocked");
            Scribe_Values.Look(ref traitsRolled,"traitsRolled");
            Scribe_Values.Look(ref hasKilled,"hasKilled");
            Scribe_Values.Look(ref aura,"aura");
            Scribe_Values.Look(ref constellation,"constellation");
        }

        private static void Warn(string action,Exception error) =>
            Log.Warning("[Rim Rogue] Could not "+action+" Isekai RPG Leveling progression. "+error.GetBaseException().Message);
    }
}
