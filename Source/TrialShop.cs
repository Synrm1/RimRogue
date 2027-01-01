using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimRogue
{
    public sealed partial class RogueRun
    {
        internal static int TrialOfferPrice(TrialTier tier) => tier switch
        {
            TrialTier.Common => 25,
            TrialTier.Uncommon => 50,
            TrialTier.Rare => 100,
            TrialTier.Epic => 200,
            TrialTier.Legendary => 400,
            TrialTier.Mythical => 800,
            _ => 0
        };

        internal string TrialShopBlock()
        {
            if(Live!=this || openingPending || shipEnding)return "Trial purchases unavailable";
            if(GravshipInFlight)return "Wait for landing";
            if(!Here || !hero.Map.IsPlayerHome)return "Open the protagonist’s home map";
            if(ChallengeActive("offers"))return "Trial purchases disabled by Luck of the Draw";
            if(TrialShopLocked)return "Locked by "+ShopRestriction.title;
            return null;
        }

        // Use the board's current wealth-adjusted rarity and real requirements.
        // Previewing the shop must not advance the simulation's random sequence.
        internal List<Trial> PurchasableTrials(TrialTier? tier=null)
        {
            var pool=new List<Trial>();
            if(TrialShopBlock()!=null)return pool;
            double scale=TrialScale;
            Rand.PushState();
            try
            {
                foreach(var t in Trial.All)
                {
                    if(tier.HasValue && t.TierAt(scale)!=tier.Value)continue;
                    if(board.offers.Contains(t.id) || board.purchasedOffers.Contains(t.id))continue;
                    if(EligibleTrial(t,hero.Map) && TrialStartCondition(t)==null)pool.Add(t);
                }
            }
            finally { Rand.PopState(); }
            return pool;
        }

        internal Trial BuyTrialOffer(TrialTier tier)
        {
            int price=TrialOfferPrice(tier);
            if(price<=0 || TrialShopBlock()!=null || wallet.rp<price)return null;
            var pool=PurchasableTrials(tier);
            if(pool.Count==0)return null;
            var trial=pool.RandomElement();
            board.purchasedOffers.Insert(0,trial.id);
            wallet.rp-=price;
            return trial;
        }
    }

    public sealed partial class RogueTab
    {
        private sealed class TrialShop : Window
        {
            private readonly RogueRun run;
            private readonly Action<Trial> show;
            private readonly HashSet<TrialTier> available;
            private static readonly TrialTier[] tiers=(TrialTier[])Enum.GetValues(typeof(TrialTier));
            public override Vector2 InitialSize=>new Vector2(Math.Min(660,UI.screenWidth-24),Math.Min(494,UI.screenHeight-24));

            internal TrialShop(RogueRun run,Action<Trial> show)
            {
                this.run=run;
                this.show=show;
                forcePause=doCloseX=absorbInputAroundWindow=true;
                closeOnAccept=false;
                double scale=run.TrialScale;
                available=new HashSet<TrialTier>(run.PurchasableTrials().Select(t=>t.TierAt(scale)));
            }

            public override void DoWindowContents(Rect rect)
            {
                if(run.TrialShopBlock()!=null){Close(false);return;}
                float w=rect.width;
                RogueUI.Label(new Rect(0,0,w-188,32),"Buy a trial offer",RogueUI.Cyan,GameFont.Medium);
                RogueUI.Label(new Rect(w-186,0,146,32),run.RP.ToString("N0")+" RP",RogueUI.Cyan,GameFont.Small,TextAnchor.MiddleRight);
                RogueUI.Label(new Rect(0,38,w,48),"Choose a rarity for one random offer. It stays until accepted or this life ends. Only acceptance uses a quest slot.",RogueUI.Muted);
                float height=(rect.height-134)/tiers.Length;
                for(int i=0;i<tiers.Length;i++)
                {
                    var tier=tiers[i];
                    int price=RogueRun.TrialOfferPrice(tier);
                    var tint=tierColors[(int)tier];
                    var row=new Rect(0,88+i*height,w,height-4);
                    Widgets.DrawBoxSolid(row,i%2==0 ? RogueUI.Surface : RogueUI.Panel);
                    Widgets.DrawBoxSolid(new Rect(0,row.y,3,row.height),tint);
                    RogueUI.Label(new Rect(14,row.y,112,row.height),tier.ToString(),tint,GameFont.Small,TextAnchor.MiddleLeft);
                    string block=!available.Contains(tier) ? "No eligible trials left in this rarity" :
                        run.RP<price ? "Need "+(price-run.RP).ToString("N0")+" more RP" : null;
                    RogueUI.Label(new Rect(126,row.y,w-278,row.height),block ?? Trial.Impact(tier),RogueUI.Muted,GameFont.Small,TextAnchor.MiddleLeft);
                    if(!RogueUI.Button(new Rect(w-140,row.center.y-17,132,34),"Buy · "+price+" RP",block==null,
                        hint:block ?? "Draw one random "+tier+" offer. Review it on your board before accepting.",accent:tint))continue;
                    var offer=run.BuyTrialOffer(tier);
                    Close();
                    if(offer!=null)show(offer);
                    else Messages.Message("No offer available. No RP spent.",MessageTypeDefOf.RejectInput,false);
                    return;
                }
                RogueUI.Label(new Rect(0,rect.height-44,w,44),"Mythical offers stay hidden until acceptance. "+MythicalWarning,RogueUI.Gold);
            }
        }
    }
}
