using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        internal const int MetabolicFloor = -5;
        internal int MetabolicBonus => wallet?.archonexusWins ?? 0;

        // Match RimWorld's calculation, including which genes a xenogene overrides.
        private int Efficiency(IEnumerable<GeneDef> endogenes, IEnumerable<GeneDef> xenogenes)
        {
            var genes = new List<GeneDefWithType>();
            if (xenogenes != null)
                foreach (var gene in xenogenes) genes.Add(new GeneDefWithType(gene,true));
            foreach (var gene in endogenes) genes.Add(new GeneDefWithType(gene,false));
            return MetabolicBonus + GeneUtility.NonOverriddenGenes(genes).Sum(g=>g.biostatMet);
        }

        internal int CurrentEfficiency => MetabolicBonus + (hero?.genes?.GenesListForReading
            .Where(g=>!g.Overridden).Sum(g=>g.def.biostatMet) ?? 0);

        // Only the resulting total after overrides matters. Exactly −5 is valid.
        private static string GenePurchaseLimit(int after) => after<MetabolicFloor ? "Below -5" : null;

        internal string XenogeneLimit(GeneDef gene)
        {
            if (hero?.genes == null) return "Unavailable";
            int after = Efficiency(hero.genes.Endogenes.Select(g=>g.def),
                hero.genes.Xenogenes.Select(g=>g.def).Append(gene));
            return GenePurchaseLimit(after);
        }

        // A new life loses all xenogenes. The initial setup may already include some.
        private int SetupEfficiency(IEnumerable<GeneDef> genes) =>
            Efficiency(genes, memory==null ? hero.genes.Xenogenes.Select(g=>g.def) : null);

        private string EndogeneLimit(GeneDef gene,bool refund)
        {
            var current = PermanentGenes().ToList();
            if (!refund) return GenePurchaseLimit(SetupEfficiency(current.Append(gene)));
            int before = SetupEfficiency(current);
            current.Remove(gene);
            int after = SetupEfficiency(current);
            return after<before ? GenePurchaseLimit(after) : null;
        }
    }
}
