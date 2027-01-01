# Reincarnation

[Rim Rogue](../README.md) · **Reincarnation** · [Shops](shops.md) · [Trials](trial-catalog.md) · [Rules](trial-rules.md) · [Story](story.md)

[Lives and points](#lives-and-points) · [Passions and traits](#passions-and-traits) · [What carries over](#what-carries-over) · [Ending a life](#ending-a-life) · [Scenarios](#scenarios) · [Choosing a starting biome](#choosing-a-starting-biome) · [Choosing an ideology](#choosing-an-ideology) · [Colony Legacy](#colony-legacy)

## Lives and points

Your first life starts with **0 MP**. Earn **permanent MP** from Rogue Trials, Colony Legacy, story quests, Corruption Contracts and supported Vanilla Quests Expanded campaigns. It carries across lives until prestige. [Prestige](story.md#prestige) sacrifices **all permanent MP** and returns you to **0 MP and 0 RP** before new selections. Drawbacks grant **temporary MP** only while selected and contribute nothing to prestige.

By default, each life starts with **RP equal to available MP** after reservations. [Prestige Challenges](story.md#prestige-challenges) can halve starting RP, reduce it to zero or halve daily recovery. With no drawbacks selected, you begin your first life with **0 RP**. Daily RP recovery starts at **1% of available MP** and increases permanently with prestige. You recover RP after each full day. Fractional points carry over. At the starting rate, 150 available MP restores 3 RP every two days. Recovery stops at full RP and unspent RP expires at reincarnation.

Hover over the **RP / MP** balance to see permanent MP, temporary drawback MP, reservations, the scenario deposit and your RP limit. During a life it also shows daily recovery and the time until your next RP when you are below the limit.

## Passions and traits

Spend MP between lives to choose your starting passions, traits and [endogenes](shops.md#genes). The first life opens with a guide to survival, rebirth and point limits.

| Passion | Total MP reserved | Upgrade cost |
| --- | --- | --- |
| Minor | 25 | 25 MP from none |
| Major | 100 | 75 MP from Minor |

Trait prices use rarity, degree and strength. Drawbacks grant temporary MP that must be available to give back when refunded. The initial trait limit follows the game's generation range. The first victory in each required story ending adds one permanent trait slot and one permanent quest slot. With all expansions enabled, you can earn five extra slots. Repeat victories keep paying permanent MP and advancing their own rewards. Trait slots cannot be purchased. Mods that replace trait generation independently may use different limits.

**Event traits last one life.** A trait granted to the protagonist by a mod event stays active through saves and reloads during that life. It grants no temporary or permanent MP, uses no permanent trait slot and disappears on death or forced reincarnation. Only drawbacks selected in Rim Rogue grant temporary MP. This also applies when a mod grants a vanilla trait.

Rim Rogue tracks starting traits, Biotech growth moments, inherited endogenes and MP or Shard selections separately. Other traits added directly during play are treated as temporary because RimWorld does not record which event added them. Earlier saves have no record of starting or growth traits, so those untracked traits may also disappear on the next rebirth. Companion traits are unchanged.

## What carries over

| Carries over | Resets with each life |
| --- | --- |
| Peak skills, passions and selected traits | Companions, relationships, Royalty titles and honor |
| Endogenes, Anomaly abilities and Void touched | Xenogenes, temporary psylinks and temporary psycasts |
| Stored vault items and [story milestones](story.md) | Health conditions and possessions outside the vault |
| Work priorities, self-tend and hostility response | Current needs refill on arrival |

The new world generates a fresh protagonist at their original age. For saves created before age tracking, the first load sets the baseline. History records the previous planet, time, outcome and points gained.

### Health and work

From life 2 onward, the protagonist skips random starting health conditions such as addictions, tolerance, scars and disease. Companions still roll their own health conditions. Scenario effects and inherited upgrades still apply, including required implants such as the Mechanitor’s mechlink.

Every reincarnation fills the protagonist’s visible needs once, including mood, food and rest. Companions keep their usual starting needs. Loading a save does not refill them.

The protagonist keeps work priorities, self-tend and hostility response across lives. RimWorld’s manual priorities checkbox applies to the whole colony. Each companion keeps their own assignments. Switching to checkbox mode preserves the underlying numbers for when you turn manual priorities back on. Work the new pawn cannot perform stays disabled.

### Skill levels

Rim Rogue remembers the highest base level your protagonist has reached in each skill. A skill that falls from 16 to 13 still plays at 13 for the rest of the life unless you train it again. On reincarnation it returns to 16 with zero progress toward 17. If you finish at your peak, you keep your current progress toward the next level. Gene aptitude bonuses do not raise the recorded peak.

Peaks survive saving, forced reincarnation and prestige. [Skill challenges](story.md#prestige-challenges) start selected groups at zero for one life. You can still set new records. Companions are unaffected. For existing saves, tracking begins with the skill levels available when the save loads.

**Overview** and the **Passions** picker use RimWorld’s skill order, including the display positions set by mods. Read down the left column of Overview, then the right. The order stays the same as skills level up. Between lives, **Passions** shows the inherited peak beside each skill, before temporary modifiers. Gold ticks on the Overview bars mark peak base levels. Hover over a skill for its current level, base level, aptitude, peak and XP. Above 20 the bar stays full and the tooltip gives exact numbers.

### Isekai RPG Leveling

With [ISEKAI RPG LEVELING](https://steamcommunity.com/sharedfiles/filedetails/?id=3657580708) enabled, the protagonist keeps their level, XP, all six attributes and unspent stat points. Their primary class, unlocked nodes across all constellations, unspent constellation points, absorbed star fragments and respec count carry over too.

Weapon mastery, earned and equipped Isekai titles, automatic stat distribution and aura preferences follow the protagonist. Temporary combat effects and cooldowns reset. Companions start with their own progression. Royalty titles and honor still reset.

Keep Isekai enabled when ending a life and starting the next one. The transfer works on death and forced reincarnation, including when you reload a between-lives checkpoint made with this version.

### Appearance

With the optional [[NL] Facial Animation - WIP](https://steamcommunity.com/sharedfiles/filedetails/?id=1635901197) mod, the protagonist keeps their current head shape, eyes, eyelids, eyebrows, mouth, skin details and colors across death and forced reincarnation. Each eye can keep a different color. Keep any face packs you used enabled so their features remain available.

### Menu banners

Every Rim Rogue tab has a celestial banner, including the subtabs under Items, Quests and Legacy. Overview keeps the blue planet, Traits keeps the purple planet and Prestige keeps the golden eclipse. Xenogenes and Endogenes share the Biotech helix, which gains an archotech core when you unlock archogenes. The ideology controls, Anomaly event filter and official expansion scenarios also show their [DLC artwork](../Textures/RimRogue/ExpansionSkies.png).

## Ending a life

The end-of-life report shows the world, time survived, cause of death or departure, companions recruited and lost, trial outcomes and total permanent MP earned. **Greatest trial** highlights the highest rarity you completed. The largest permanent MP payout breaks a tie. Press **Esc** or **Continue to setup** to dismiss the report immediately.

Between lives, **Review next life** beside **Begin life** opens an optional summary. Check starting RP, available MP, daily recovery, traits, passions, scenario, biome, cave preference and ideology. The review also shows applicable inherited powers, endogenes, challenges, contracts, mechanoids and vault contents. **Back to setup** lets you change your choices. Reviewing does not spend points.

To end a run early, open **Rim Rogue → Overview → Force reincarnate**. Confirming ends the current life and opens the usual between-lives menu. Change your traits, passions or other choices, then select **Begin life** when ready. Normal inheritance and vault storage apply. Unfinished trials expire without rewards. Cancel the confirmation to continue the current life unchanged.

If the vault has space and is accessible, the confirmation flags equipped or carried stacks worth at least 500 silver, unique weapons and masterwork or legendary gear. **Review vault** returns to the Vault tab with the life still running. You choose what to store.

### Reincarnation saves

The game saves a checkpoint before replacing the world. Load it to retry selection or generation. By default, each reincarnation creates a separate checkpoint.

To save disk space, enable **Options → Mod settings → Rim Rogue → Overwrite reincarnation saves**. The next reincarnation creates a **Rim Rogue - Reincarnation** checkpoint for that playthrough. Each later reincarnation replaces it, including forced reincarnations. Other playthroughs have their own checkpoints. Existing numbered saves, manual saves and autosaves stay untouched. Turn the setting off to resume separate saves. RimWorld may keep its usual backup in commitment mode.

## Scenarios

Between lives, keep the free **Solo start** or preview a scenario and its price breakdown. Solo start already gives you the naked, lone-survivor start, so Rim Rogue hides Naked Brutality in its picker and settings. The vanilla new-game menu is unchanged. A scenario temporarily reserves MP for one life. Switching choices releases the previous reservation, and the full reservation returns when the life ends.

| Starting advantage or drawback | Effect on the temporary MP reservation |
| --- | --- |
| Starting pawns | The protagonist is free. Each extra starting pawn adds 100 MP. Candidates left behind cost nothing. |
| Silver and supplies | Add starting and scattered silver to the market value of defined goods, fixed animals and mechs. Use the specified material and quality. Divide the total by 10 and round up. |
| Faction technology | Each tech level above Solo adds 50 MP. Each level below Solo subtracts 50 MP. |
| Starting research | Compare the total research points with Solo. Each 25 points above or below Solo adds or subtracts 1 MP, rounded to the nearest whole MP. Faction projects, scenario grants and prerequisites count once each. |
| Scenario modifiers | Benefits increase the reservation and drawbacks reduce it. For example, a starting gravship adds 250 MP and pursuing mechanoids subtract 150 MP. Required implants use their market value divided by 10. |

The minimum price is **0 MP**. Modifiers include forced health conditions, companion traits and needs, common stat changes, building restrictions, recognized incidents and game conditions. Pawn effects scale with their chance and the number of affected starters. For example, Crashlanded with three pawns, 800 silver and 8,561.4 silver worth of supplies costs **1,128 MP** after adding 200 MP for companions and deducting 9 MP for possible cryptosleep sickness.

Modded scenarios using standard scenario parts follow the same rules. Random pets, effects with unclear benefits and custom scripts have no fixed price. Scenarios that require custom setup pages may need separate compatibility work.

**Starting structures.** On reincarnation, scenarios with a required landing site take priority over your biome selection. Vanilla Expanded Framework scenarios such as Cargo Cult use the framework's own starting structure selection. Vanilla Gravship Expanded uses the first compatible layout from its ship picker when the scenario has no ship selected.

## Choosing a starting biome

After your first ship launch, open **Biome** between lives. Rim Rogue lists settleable surface biomes from the base game, enabled DLC and active mods. Modded biomes show their source mod. All landing choices are free. Scenario reservations still use MP.

Turn on **Caves** with a specific biome or **Random location**. Rim Rogue looks for mountainous tiles with caves first, then other cave sites. It recognizes RimWorld’s cave marker, modded caves that use it, and the cavern biomes from **Biomes! Caverns**. With **Geological Landforms**, the same settlement rules apply as when you pick a starting tile by hand.

Your chosen biome takes priority. If it has valid sites but none have caves, you land in that biome without caves. If the biome has no valid sites on the new world, Rim Rogue looks for caves in any biome when requested, then falls back to a random landing. Scenarios with a required starting site take priority over both choices.

Both choices apply to the next life only. The defaults are **Random location** and **Caves off**.

## Choosing an ideology

With Ideology enabled, **the protagonist keeps their current ideology by default** after death or forced reincarnation. The new player faction adopts that ideology, even if the previous colony followed a different one. Fluid ideologies retain their development points and reform count.

To change beliefs, select **Load ideology** at the bottom of the between-lives menu. RimWorld’s saved ideology browser opens above the menu. If the saved mod list differs, the game shows its mismatch warning in front. Going back leaves your selection unchanged.

Use **Change ideology** to choose a different file or **Reset** to keep the protagonist’s current beliefs. Keep the selected file available until the next world starts. The new ideology becomes the default for future lives unless the protagonist converts or you choose another file.

## Colony Legacy

Open **History** to see the permanent MP you would earn by ending this life, who qualifies next and how each companion contributes. **Force reincarnate** shows the estimate again before you confirm, along with unfinished trials, contracts and vault usage. Reincarnation pays Legacy once. Expand a past life in History to read its memorial, including companions who died or left. Only the protagonist returns.

A free companion must still be alive and in the colony after at least **60 continuous days** of membership. Each milestone pays once per eligible companion per life unless the table specifies otherwise. These are base permanent MP amounts before earnings bonuses.

| Milestone | Permanent MP |
| --- | ---: |
| Remain a member for 60 days | 15 |
| Remain a member for three years | 30 more |
| Reach level 20 in a skill | 25 |
| Have mutual opinion of at least +75 with the protagonist | 30 |
| Be married to another eligible companion | 25 per couple |
| Raise a biological child to adulthood | 50 per qualifying parent |
| Be born and raised to adulthood in the colony | 100 per qualifying child |
| Become a mechanitor | 25 |
| Reach psylink level 6 | 50 |
| Rescue the downed protagonist | 15 |
| Reach 50 hostile kills | 25 |

If eligible companions average **above 80% mood over the last ten days**, the colony earns another **100 permanent MP**. The calculation uses hourly samples and requires a full ten days of readings.

Solo and group runs can both earn **100 permanent MP** for finishing with 60 consecutive days without a companion death and **250 permanent MP** for surviving at least five years. The protagonist’s death ends the evaluation without counting as a casualty.

[↑ Back to top](#reincarnation) · [Rim Rogue](../README.md)
