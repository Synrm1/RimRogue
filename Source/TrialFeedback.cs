using RimWorld;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        // Record only the most recent relevant attempt on the accepted trial.
        // Never send a message for each product, poll or batch.
        internal void Rejected(TrialState state,string subject,string reason)
        {
            if(state==null || TrialTime(state)<=0 || state.goal>0 && state.progress>=state.goal)return;
            state.lastRejected=(string.IsNullOrEmpty(subject) ? "" : subject.CapitalizeFirst()+" — ")+reason;
        }

        // Only use for actions. Repeated polling of already-counted objects isn't an attempt.
        internal void MarkDistinct(string id,Def product,string duplicate)
        {
            if(product==null || Running(id) is not TrialState state)return;
            if(state.milestones.Contains(product.defName))Rejected(state,product.label,duplicate);
            else MarkTrial(id,product.defName);
        }

        private bool MeetsGrade(TrialState state,Thing item,QualityCategory minimum)
        {
            bool graded=item.TryGetQuality(out var grade);
            if(graded && grade>=minimum)return true;
            string actual=graded ? grade.ToString() : "No quality";
            Rejected(state,item.def.label,actual+". Requires "+minimum+(minimum==QualityCategory.Legendary ? "." : " or better."));
            return false;
        }

        private void GradedProduct(TrialState state,Trial order,Thing item)
        {
            var d=item.def;
            if(!OrderCategory(order,d))
            {
                if(d.IsApparel && order.ArmorOrder)
                    Rejected(state,d.label,"Requires armor or armored headgear.");
                else if(d.IsApparel && order.id=="tailor")
                    Rejected(state,d.label,"Requires clothing. Armor and utility gear are excluded.");
                return;
            }
            if(order.requiredTech!=TechLevel.Undefined && d.techLevel!=order.requiredTech)
            {
                Rejected(state,d.label,d.techLevel+" item. Requires exactly "+order.requiredTech+" technology.");
                return;
            }
            if(MeetsGrade(state,item,state.minQuality))TrialCount(state.id,item.stackCount);
        }
    }
}
