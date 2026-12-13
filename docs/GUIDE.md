# Using InventoryPlus

Open your bags and choose **Select +** or enter `/invplus`. Use `/invplus stop` to stop pending actions. [Return to installation](../README.md).

## First use

**Preview** is the default for every action, including sorting. Mark one inexpensive stack and check its name, quantity, HQ indicator and source in the review. Repeat on the last page, after a sort, and in your retainer window. If any mismatch appears, stop and leave live actions disabled. Check `/xllog` for errors.

To test a live action, start with a single transfer of an inexpensive material. Enable **Live actions**, choose **Entrust**, check the list, tick the review checkbox and confirm. Verify the destination before trying another action. This switch resets when you close the panel or change inventory session. Sort buttons apply directly when Live actions is enabled.

## Select in the original game grid

- **Ctrl + click** toggles a stack. **Shift + click** adds a range following the game's display order. **Select mode** allows a normal click or a drag rectangle. Turn it off to use normal inventory clicks.
- **Ctrl + A** while pointing at a verified grid adds matches across every page of that bag. **Add matches** works on the source chosen in the toolbar. A filter matches a name, category or numeric item ID. Changing the filter keeps existing marks.
- Teal indicates selected stacks. A gold outline shows a filter match. A gold dot means the item type is locked. The list shows **B** for player bags and **R** for retainer bags. Labels such as R3.05 represent underlying container and slot numbers, which can differ from the displayed position.
- A grid needs a unique match between its visible icons and the current game order. Ambiguous pages, unusual layouts, loading and some UI replacements can prevent matching. Turn off **Select mode** and right-click individual stacks for **Mark stack** or **Unmark stack**. The context menu also supports locking an item type across both qualities.
- The list on **Selected** can be sorted for review by name, count, NPC value, item level or category. It never moves the corresponding game items. Use **Sort bags** to change the game inventory.

## Keep the game’s groups

1. Use **Sort** in FFXIV. Wait for the game to finish. Open **Sort bags** and choose the intended source if a retainer is present.
2. Select **Each bag → Quantity → Descending**. The preview shows the beginning of each bag. Hover over the values to see all stacks and their intended positions. The filter and selection do not restrict sorting.
3. Check that the preview matches your bags, enable **Live actions**, then press **Sort each bag**. This changes in-game slots and clears marks. Stay in the same inventory and do not move other stacks during the run. Use **Stop sorting** or `/invplus stop` to cancel future swaps.

| Sort mode | Boundaries |
|---|---|
| Each bag | Sort occupied positions within each displayed bag. All empty slots stay empty. Equal keys keep the order established by the game. |
| Separate blocks | Treat each run of occupied cells as its own group. An empty cell or a bag boundary ends a run. |
| All bags together | Run a separate native /itemsort preset on the entire source. This can mix groups, fill gaps and replace the previous command conditions. |

Grouped keys include quantity, name, item level, category, NPC stack value, HQ and item ID. Each player bag has 35 positions. The retainer view uses 35 by default and switches to 25 if a matching 25-cell grid is detected. If the preview differs from the game, do not proceed. Locks protect against item loss and transfer, while still allowing sorting.

Grouped sorting uses one exchange at a time between different item IDs. To avoid combining identical stacks, a third item from the same group can serve as an intermediate position. Groups requiring an exchange with no different item type are skipped. The plugin checks the new order after every exchange. A missing response after four seconds or an unexpected change stops the run, without retry. Stopping cannot undo completed exchanges, including a partial sequence involving a third stack.

![Quantity sorting by bag](images/Sort.png)

## Actions

| Open game window | Available action |
| --- | --- |
| Standard player inventory | Discard full stacks after review |
| Regular gil shop and player inventory | Sell to NPC |
| Retainer inventory | Have Retainer Sell Items at NPC prices from either side, Entrust from your bags or Retrieve from the retainer |

The retainer action does not list items on the Market Board. Base gil is the item data price times quantity. It excludes HQ adjustments, condition effects and market data. A cheap NPC item may be valuable to other players. The default 10,000 gil protection applies to the whole stack at its base NPC price.

The review includes eligible stacks only and explains exclusions. Locks block sales, discard and transfers. Sale and discard always exclude indisposable, gear-set, melded, dyed, glamoured and special-flagged items. HQ, equipment and higher rarity protection are enabled by default. Selling also excludes unique and zero-price items. Restrict destructive actions to stacks you are certain you want to lose. This plugin provides no undo.

Leave the windows open and avoid moving items during a batch. InventoryPlus checks the source again before every request. It waits for the source slot to empty, allows 15 seconds and never retries automatically. A changed slot, session or missing bag stops the queue. An empty source is an observable change. It does not confirm the server result. Inspect your actual inventory and gil afterward. Game confirmations, if any, are for you to handle. **Stop queue** cancels future requests. It cannot retract a request already issued or cancel a game dialog.

![Discard review with simulated test data](images/Discard.png)

## Discarding unique items

**Protection → Allow discarding unique items** is off by default. Upgrades preserve your previous choice. Enabling it lets eligible unique items in your own bags enter the discard review. The list marks them with **[Unique]** and the review shows how many unique stacks are included. Check the preview before enabling **Live actions**. The checkbox alone never sends an action.

Unique items remain blocked from both NPC and retainer sales. Other protections work independently. For example, a unique item of higher rarity is still excluded as **Rare** when **Uncommon and rare items** is enabled. Game restrictions still apply.

![Protection settings](images/Protection.png)

## Troubleshooting

If the selected item or source is wrong, leave **Live actions** off and close the panel. Wait for the game to finish sorting or loading, reopen your bags and check one stack. If the problem persists, disable the plugin and check `/xllog`. Remove personal information from screenshots and log excerpts before sharing them.

The filter and **Base gil cap** use the normal mouse arrow on hover to avoid rapid cursor changes. A text caret appears when the field has focus.
