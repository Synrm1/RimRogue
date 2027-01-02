using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // Progress-only imports leave the actual pawn alone. Remember which
        // perks belonged to that pawn so they don't become free inherited perks.
        private HashSet<string> appliedBeforeImport;
        private HashSet<string> shardsBeforeImport;
        private IEnumerable<string> CurrentShardPowers => shardsBeforeImport!=null ? shardsBeforeImport : wallet.shardUpgrades.Keys;
        private Dictionary<string,Passion> passionsBeforeImport;
        private void SaveImportedLife()
        {
            Scribe_Collections.Look(ref appliedBeforeImport,"preImportUpgrades",LookMode.Value);
            Scribe_Collections.Look(ref shardsBeforeImport,"preImportShards",LookMode.Value);
            Scribe_Collections.Look(ref passionsBeforeImport,"preImportPassions",LookMode.Value,LookMode.Value);
        }

        private LifeMemory CaptureInheritance(Pawn pawn,Wallet snapshot)
        {
            var result=new LifeMemory(pawn);
            result.Prepare(snapshot,appliedBeforeImport);
            result.RestoreSuppressed(protectedMemory,this);
            result.RestorePeakLevels(snapshot);
            foreach(var kv in priorPassions)
            {
                if(kv.Key==null)continue;
                var applied=passionsBeforeImport!=null && passionsBeforeImport.TryGetValue(kv.Key.defName,out var saved)
                    ? saved : AppliedPassion(kv.Key,kv.Value);
                result.RemoveImprint(kv.Key,kv.Value,applied);
            }
            return result;
        }

        internal static string BackupFolder => Path.Combine(GenFilePaths.SaveDataFolderPath,"RimRogueBackups");
        internal bool CanKeepColony => CanForceReincarnate && !changingWorld;
        private bool CanUseBackups => CurrentRun==this && wallet!=null && !changingWorld && !shipEnding &&
            (memory!=null || (hero!=null && !hero.Dead)) && Scribe.mode==LoadSaveMode.Inactive;

        // External files never pass through Scribe, which is allowed to construct
        // classes and resolve world objects. Read only the fields of this format.
        private const int BackupVersion=1, MaxBackupBytes=32*1024*1024;

        internal string ExportBackup(List<string> warnings)
        {
            if(!CanUseBackups)throw new InvalidOperationException("Wait until the game finishes loading or saving.");
            var snapshot=wallet.BackupSnapshot(memory==null ? hero : null);
            var pawn=memory??CaptureInheritance(hero,snapshot);
            var now=DateTime.UtcNow;
            var root=new XElement("RimRogueBackup",
                new XAttribute("format",BackupVersion),new XAttribute("created",now),
                new XAttribute("life",life),new XAttribute("setup",memory!=null),
                new XElement("mods",LoadedModManager.RunningModsListForReading.Select(m=>
                    new XElement("mod",new XAttribute("id",m.PackageId),m.Name))),
                snapshot.ExportProgress(memory!=null),pawn.ExportPawn(warnings),
                snapshot.ExportRecords(),BackupVault.Export(snapshot,warnings));
            Directory.CreateDirectory(BackupFolder);
            string label=new string(ProtagonistName.Where(c=>char.IsLetterOrDigit(c) || c=='-').Take(36).ToArray());
            string file=Path.Combine(BackupFolder,now.ToString("yyyy-MM-dd HH-mm-ss",CultureInfo.InvariantCulture)+
                " UTC - "+label+" - Life "+life+" - "+Guid.NewGuid().ToString("N").Substring(0,8)+".xml");
            string temp=file+".tmp";
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    root.Save(stream);
                    stream.Flush(true);
                }
                // Read it back using the importer. Never publish a truncated or
                // unusable export, and never overwrite another backup.
                var check=ReadBackup(temp,false);
                foreach(var warning in check.warnings)if(!warnings.Contains(warning))warnings.Add(warning);
                File.Move(temp,file);
                return file;
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }

        internal sealed class BackupPlan
        {
            internal Wallet target,previous;
            internal LifeMemory identity;
            internal int sourceLife,available;
            internal string filename,name;
            internal bool keep,setup;
            internal readonly List<string> warnings=new List<string>();
        }

        internal BackupPlan ReadBackup(string path,bool keep)
        {
            if(!CanUseBackups || (keep && !CanKeepColony))throw new InvalidOperationException("No active colony to keep.");
            using var stream=File.OpenRead(path);
            if(stream.Length==0 || stream.Length>MaxBackupBytes)throw new InvalidDataException("Empty backup or file over 32 MB.");
            var options=new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxBackupBytes};
            using var reader=XmlReader.Create(stream,options);
            var root=XDocument.Load(reader,LoadOptions.None).Root;
            if(root?.Name!="RimRogueBackup" || (int?)root.Attribute("format")!=BackupVersion)
                throw new InvalidDataException("This file is not a supported Rim Rogue backup.");
            XElement Section(string key)=>root.Element(key)??throw new InvalidDataException("Missing backup section · "+key);
            var plan=new BackupPlan{previous=wallet,keep=keep,sourceLife=(int)root.Attribute("life"),
                setup=(bool)root.Attribute("setup"),filename=Path.GetFileName(path)};
            if(plan.sourceLife<1 || plan.sourceLife>=int.MaxValue)throw new InvalidDataException("Invalid life number.");
            var loaded=new HashSet<string>(LoadedModManager.RunningModsListForReading.Select(m=>m.PackageId),StringComparer.OrdinalIgnoreCase);
            var removed=Section("mods").Elements("mod").Where(m=>!loaded.Contains((string)m.Attribute("id"))).Select(m=>m.Value).ToList();
            if(removed.Count>0)plan.warnings.Add("Inactive mods ("+removed.Count+") · "+string.Join(", ",removed));
            var w=plan.target=Wallet.ImportProgress(Section("progress"),plan.warnings);
            w.ImportRecords(Section("records"),plan.warnings);
            plan.identity=LifeMemory.ImportPawn(Section("pawn"),w,plan.warnings);
            plan.name=plan.identity.name.ToStringShort;
            if(plan.name.NullOrEmpty())throw new InvalidDataException("Backup has no protagonist name.");
            BackupVault.Import(Section("vault"),w,plan.warnings);
            if(!plan.setup)
            {
                // Close out the backup's trial log without settling any unfinished
                // trials or giving an export a death, Legacy or contract payout.
                w.history.Add("Life "+plan.sourceLife+"  ·  "+plan.name+"\nExported during play\nProgress at backup time.");
            }
            if(keep)
            {
                w.KeepLocalCharacter(wallet);
                // Preserve the destination's ongoing trial log under its own entry.
                foreach(var t in wallet.trialRecords.Where(t=>t.entry==wallet.history.Count))
                    w.trialRecords.Add(new TrialRecord{entry=w.history.Count,day=t.day,mp=t.mp,
                        title=t.title,detail=t.detail,tier=t.tier,result=t.result});
            }
            ResolveImportConflicts(plan);
            return plan;
        }

        private void ResolveImportConflicts(BackupPlan plan)
        {
            var w=plan.target;
            var genes=new List<GeneDef>();
            if(plan.keep && hero.genes!=null)
            {
                var paid=appliedBeforeImport??new HashSet<string>(wallet.UpgradeKeys);
                genes.AddRange(hero.genes.Endogenes.Select(g=>g.def).Where(d=>!paid.Contains("g/"+d.defName)));
            }
            else if(!plan.keep)genes.AddRange(plan.identity.Genes);
            int slots=TraitSlotsFor(w);
            var traits=w.innateTraits.Select(t=>t.Def).ToList();
            foreach(var ledger in new[]{w.upgrades,w.shardUpgrades})
            {
                foreach(var key in ledger.Keys.ToList())
                {
                    var id=key.Split('/')[1];
                    if(key.StartsWith("t/"))
                    {
                        var d=DefDatabase<TraitDef>.GetNamedSilentFail(id);
                        if(traits.Any(t=>t==d || d.ConflictsWith(t) || t.ConflictsWith(d)))
                            Release(ledger,key,"Conflicting trait");
                        else if(UsesSlot(d) && traits.Count(UsesSlot)>=slots)
                            Release(ledger,key,"No free trait slot");
                        else traits.Add(d);
                    }
                    if(key.StartsWith("g/"))
                    {
                        var d=DefDatabase<GeneDef>.GetNamedSilentFail(id);
                        if(genes.Any(g=>g==d || d.ConflictsWith(g)))Release(ledger,key,"Conflicting gene");
                        else genes.Add(d);
                    }
                }
            }
            // Losing a modded trait can remove temporary MP, causing a refund
            // of a gene that other genes depend on. Recheck after every removal.
            long RefundInvalidGenes()
            {
                if(!ModsConfig.BiotechActive)return 0;
                long refunded=0;
                while(true)
                {
                    bool Purchased(GeneDef g)=>w.upgrades.ContainsKey("g/"+g.defName);
                    var d=genes.FirstOrDefault(g=>Purchased(g) && g.prerequisite!=null && !genes.Contains(g.prerequisite));
                    string reason="Missing prerequisite";
                    if(d==null)
                    {
                        if(Efficiency(genes,null)-MetabolicBonus+w.archonexusWins>=MetabolicFloor)break;
                        d=genes.LastOrDefault(g=>Purchased(g) && g.biostatMet<0);
                        if(d==null)break;
                        reason="Below -5 metabolism";
                    }
                    string key="g/"+d.defName;
                    refunded+=w.upgrades[key];
                    Release(w.upgrades,key,reason);
                    genes.Remove(d);
                }
                return refunded;
            }
            RefundInvalidGenes();

            // A missing drawback also removes its temporary MP. Preview any
            // further refunds needed to prevent spending more than the balance.
            long balance=(long)w.mp-w.deposit-w.upgrades.Values.Sum(v=>(long)v)-
                (long)LegacyPassionCost*w.passions.Count-w.purchased.Values.Sum(v=>(long)PassionPrice(v));
            if(balance<0 && !plan.keep && w.deposit>0)
            {
                plan.warnings.Add("Unaffordable scenario · released "+w.deposit+" reserved MP");
                balance+=w.deposit;w.deposit=0;w.scenario=null;
            }
            foreach(var key in w.upgrades.Where(p=>p.Value>0).OrderByDescending(p=>p.Value).Select(p=>p.Key).ToList())
            {
                if(balance>=0)break;
                if(!w.upgrades.ContainsKey(key))continue;
                balance+=w.upgrades[key];
                Release(w.upgrades,key,"Insufficient MP");
                if(key.StartsWith("g/"))
                {
                    genes.RemoveAll(g=>g.defName==key.Substring(2));
                    balance+=RefundInvalidGenes();
                }
            }
            foreach(var skill in w.purchased.Keys.Concat(w.passions).ToList())
            {
                if(balance>=0)break;
                int refund=w.passions.Remove(skill)?LegacyPassionCost:PassionPrice(w.purchased[skill]);
                w.purchased.Remove(skill);balance+=refund;
                plan.warnings.Add("Insufficient MP · "+skill.defName+" passion · released "+refund+" reserved MP");
            }
            if(balance<0)throw new InvalidDataException("Insufficient MP for this colony's scenario. Choose a new life instead.");
            plan.available=(int)balance;
            w.rp=Math.Min(w.rp,plan.available);

            void Release(Dictionary<string,int> ledger,string key,string reason)
            {
                int cost=ledger[key];ledger.Remove(key);
                plan.warnings.Add(reason+" · "+key+" · "+(ledger==w.shardUpgrades ? "released "+cost+" Shards" :
                    cost<0 ? "removed "+(-cost)+" temporary MP" : "released "+cost+" reserved MP"));
            }
        }

        internal string RestoreBackup(BackupPlan plan)
        {
            if(plan==null || !CanUseBackups || plan.previous!=wallet || (plan.keep && !CanKeepColony))
                throw new InvalidOperationException("The destination changed. Preview the backup again.");
            var imported=plan.target;
            if(!SaveCheckpoint(out var recovery,beforeImport:true))
                throw new IOException("Could not verify the recovery save. No progression was replaced.");
            if(!BackupVault.Restore(imported,plan.warnings))
                throw new InvalidOperationException("Could not recreate a vault item. No progression was replaced.");
            if(plan.keep)
            {
                appliedBeforeImport??=new HashSet<string>(wallet.UpgradeKeys);
                shardsBeforeImport??=new HashSet<string>(wallet.shardUpgrades.Keys);
                passionsBeforeImport??=priorPassions.Where(k=>k.Key!=null)
                    .ToDictionary(k=>k.Key.defName,k=>AppliedPassion(k.Key,k.Value));
                wallet=imported;
                rpFractionUnits=0;
                lastRPDay=Math.Max(0,(Now-started)/Day);
            }
            else
            {
                // Enter normal setup without simulating a death in the destination
                // colony or paying any of its pending rewards.
                wallet=imported;
                life=plan.sourceLife;
                memory=plan.identity;
                hero=null;
                departingIdeo=null;
                nextIdeoFile=nextIdeoName=null;
                outcome="Backup restored";
                openingPending=lifeReportPending=startingMechsPending=false;
                firstVictories.Clear();
                priorPassions.Clear();
                appliedBeforeImport=shardsBeforeImport=null;
                passionsBeforeImport=null;
                protectedMemory=null;
                board=new TrialBoard();
                if(boundary!=null && Find.WindowStack.IsOpen(boundary))boundary.Close(false);
                boundary=null;
            }
            return recovery;
        }
    }
}
