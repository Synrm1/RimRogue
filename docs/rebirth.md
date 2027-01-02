# Reincarnation

[Rim Rogue](../README.md) · **Reincarnation** · [Shops](shops.md) · [Trials](trial-catalog.md) · [Rules](trial-rules.md) · [Story](story.md)

[Lives and points](#lives-and-points) · [Passions and traits](#passions-and-traits) · [What carries over](#what-carries-over) · [Ending a life](#ending-a-life) · [Portable backups](#portable-backups) · [Scenarios](#scenarios) · [Choosing a starting biome](#choosing-a-starting-biome) · [Choosing an ideology](#choosing-an-ideology) · [Colony Legacy](#colony-legacy)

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

The end-of-life report shows the world, time survived, cause of death or departure, companions recruited and lost, trial outcomes, [Colony Legacy](#colony-legacy) rank and payout, and total permanent MP earned. **Greatest trial** highlights the highest rarity you completed. The largest permanent MP payout breaks a tie. Press **Esc** or **Continue to setup** to dismiss the report immediately.

Between lives, **Review next life** beside **Begin life** opens an optional summary. Check starting RP, available MP, daily recovery, traits, passions, scenario, biome, cave preference and ideology. The review also shows applicable inherited powers, endogenes, challenges, contracts, mechanoids and vault contents. **Back to setup** lets you change your choices. Reviewing does not spend points.

To end a run early, open **Rim Rogue → Overview → Force reincarnate**. Confirming ends the current life and opens the usual between-lives menu. Change your traits, passions or other choices, then select **Begin life** when ready. Normal inheritance and vault storage apply. Unfinished trials expire without rewards. Cancel the confirmation to continue the current life unchanged.

If the vault has space and is accessible, the confirmation flags equipped or carried stacks worth at least 500 silver, unique weapons and masterwork or legendary gear. **Review vault** returns to the Vault tab with the life still running. You choose what to store.

### Reincarnation saves

The game saves a checkpoint before replacing the world. Load it to retry selection or generation. By default, each reincarnation creates a separate checkpoint.

To save disk space, enable **Options → Mod settings → Rim Rogue → Overwrite reincarnation saves**. The next reincarnation creates a **Rim Rogue - Reincarnation** checkpoint for that playthrough. Each later reincarnation replaces it, including forced reincarnations. Other playthroughs have their own checkpoints. Existing numbered saves, manual saves and autosaves stay untouched. Turn the setting off to resume separate saves. RimWorld may keep its usual backup in commitment mode.

### Portable backups

**Export before you change your mod list.** Open **Rim Rogue → Overview → Backups → Export backup** while your save still loads. The opening screen and between-lives screen also have a **Backups** button. Each export creates a separate timestamped XML file, reads it back to check the format and leaves your current game running.

Choose **Open folder** to find the files. The folder is `RimRogueBackups` inside the RimWorld save-data directory, beside `Saves`. Copy the XML file to the same folder on another computer or profile, then press **Refresh**. Keep the original export if you might reinstall missing mods later.

1. Start a new **Rim Rogue** game with the new mod list, or open an existing Rim Rogue save.
2. Open **Backups**, choose **Review** beside the file and select a restore mode.
3. Check the permanent MP total, available balance, supported vault slots and compatibility notes. Missing purchases release their reservations. Missing drawbacks also remove their temporary MP. The preview lists any further refunds needed for the new balance, trait slots or gene requirements.
4. Choose **Import backup…** and **Confirm replacement**. The mod writes and verifies a separate **Rim Rogue - Before import** recovery save first, even when checkpoint overwriting is enabled. Load that save with the destination mod list to undo the import.

| Restore mode | What happens |
| --- | --- |
| **Start next life** | Take the exported protagonist through between-lives setup and generate a new world. Supported skills, peak levels, appearance, inherited genes and powers travel with the character. Choose an ideology using the normal picker if you want one. Starting RP and Miracle Points follow the usual new-life rules. |
| **Keep this colony** | Available during play. Keep the destination world, pawn, skills, work settings and current trials. Replace Rim Rogue progression, history, lists and vault contents. Imported RP is limited to the available balance. Purchased character upgrades apply to the pawn on the next reincarnation. |

Both modes **replace** balances. They carry permanent MP, prestige progress, ending counts, unlocks, compatible purchases, Miracle Points, Shards and NanoMachine Points. The backup also includes history, trial records, favorites, shopping lists and gene lists. Missing IDs in saved lists stay available for later use.

Map data, companions, items outside the vault, active trials, ongoing contract timers and unfinished rewards stay in the source game. Exporting during play pays no Legacy or quest rewards. The vault can transfer ordinary stacks, compatible gear, persona weapon traits and supported genepacks. Quest items, books, unique weapons, filled containers and other items with unsupported state can be skipped. Custom artwork, colors and mod-specific item data may be lost. Check the export and import notes before switching mods.

A portable backup cannot repair a broken world save or make incompatible mods work together. If a save already fails to load and you have no export, restore the old mod list or a working checkpoint first.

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

Open **History** to see your colony’s rank and the **permanent MP** you would earn if this life ended now. Hover over a score to see its latest daily breakdown. The three scores have equal weight, and a solo colony can earn all three.

| Area | What improves the score | Weight within the area |
| --- | --- | --- |
| **Colonists** | Adults’ three strongest usable skills, population, health and implants, mood, and coverage of different professions | 35%, 20%, 15%, 15%, 15% |
| **Settlement** | Buildings and floors, room quality, production and power, beds and food, and defenses | 25%, 25%, 20%, 15%, 15% |
| **Science** | Research points invested in completed projects and technological advancement | 60%, 40% |

**Colonists.** Free colonists contribute even when traveling. Children count toward population, health and mood. Temporary guests do not count. Eight distinct specialties at level 12 give full professional coverage. Skills above 20 and populations above 20 keep contributing at a slower rate. The protagonist’s inherited skill levels and enhancements count at half weight from life two onward. Growth during the current life counts at full weight.

**Settlement.** Sleeping areas, dining rooms, recreation spaces and hospitals benefit from space, beauty, cleanliness and furnishings. A week of food, enough indoor beds, working equipment and defenses all help. A stockpile of silver adds no construction value. Home bases count together. At a visited Odyssey site, only the landed ship counts. Assessments pause in flight.

**Science.** Each completed project counts once. Starting research, free projects and unspent research points give no credit. The investment score reaches 100% at 100,000 research points and continues growing with diminishing returns. When a mod changes the player faction’s tech level, the score uses the current tier and progress from the starting tier. Otherwise it uses the four highest project tiers earned this life, with empty places counting as zero.

### How Legacy pays

The colony gets one assessment per day. Each score uses the available assessments from the **last 15 days**. Arrival gives a preview worth zero MP. The payout grows by one sixtieth per completed day and reaches full value on **day 60**. An older save starts with one assessment and builds its history from there.

Each area at 100% is worth **500 base permanent MP** at full payout. Scores can exceed 100%. Add the three percentages, multiply by five and apply the fraction of 60 days survived. The game rounds this total once, then applies prestige and challenge multipliers.

| Example colony | Development | Base permanent MP on day 60 |
| --- | ---: | ---: |
| Colonists | 78% | 390 |
| Settlement | 64% | 320 |
| Science | 52% | 260 |
| **Regional Power** | **64.7% average** | **970** |

The same colony would earn **485 base permanent MP** on day 30. On day 60, a 1.5× prestige multiplier and a 1.75× challenge multiplier bring 970 to **2,546 permanent MP**, before any fractional carry from earlier rewards.

Your rank follows average development. From 0% upward, each 10 percentage points advances the colony through Survivors, Encampment, Frontier Settlement, Established Colony, Prosperous Settlement, City-State, Regional Power, Advanced Civilization, Planetary Power and Golden Civilization. At 100% or higher the colony becomes a **Transcendent Civilization**.

Legacy pays once when the life ends. **Force reincarnate** shows your estimate before you confirm. If you prestige during play, the final payout joins the MP you sacrifice. Expand a past life in **History** to see its scores and the memorial of companions who stayed, left or died. Their deeds remain in the memorial. Only the protagonist returns.

[↑ Back to top](#reincarnation) · [Rim Rogue](../README.md)
