<p align="center">
  <img src="docs/images/banner.png" width="100%" alt="InventoryPlus — Your inventory, under control.">
</p>

<p align="center">
  <a href="https://github.com/finor-a/inventory-plus-ffxiv-dalamud/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/finor-a/inventory-plus-ffxiv-dalamud?label=release&amp;color=32cbbb&amp;labelColor=15283a"></a>
  <a href="https://github.com/finor-a/inventory-plus-ffxiv-dalamud/releases"><img alt="Plugin ZIP downloads" src="https://img.shields.io/github/downloads/finor-a/inventory-plus-ffxiv-dalamud/InventoryPlus.zip?displayAssetName=false&amp;label=downloads&amp;color=32cbbb&amp;labelColor=15283a"></a>
  <a href="https://github.com/finor-a/inventory-plus-ffxiv-dalamud/actions/workflows/release.yml"><img alt="Build and test" src="https://img.shields.io/github/actions/workflow/status/finor-a/inventory-plus-ffxiv-dalamud/release.yml?branch=master&amp;label=build&amp;labelColor=15283a"></a>
  <a href="https://dalamud.dev/"><img alt="Dalamud API 15" src="https://img.shields.io/badge/Dalamud-API%2015-80b9ff?labelColor=15283a"></a>
  <a href="https://github.com/finor-a/inventory-plus-ffxiv-dalamud/stargazers"><img alt="GitHub stars" src="https://img.shields.io/github/stars/finor-a/inventory-plus-ffxiv-dalamud?label=stars&amp;color=f3bf63&amp;labelColor=15283a"></a>
</p>

<p align="center">
  <a href="#install"><strong>Install</strong></a> ·
  <a href="#market-value">Market value</a> ·
  <a href="#inventory-tools">Inventory tools</a> ·
  <a href="#shortcuts">Shortcuts</a> ·
  <a href="#faq">FAQ</a> ·
  <a href="https://github.com/finor-a/inventory-plus-ffxiv-dalamud/releases">Releases</a>
</p>

**InventoryPlus** is a Dalamud plugin for FINAL FANTASY XIV on Windows x64. Find the most valuable stacks in your bags, click a price to highlight the exact stack in your inventory, and sort each bag without mixing its contents with the next one.

## Install

Copy this repository URL.

```text
https://raw.githubusercontent.com/finor-a/inventory-plus-ffxiv-dalamud/master/repo.json
```

1. In FFXIV, type `/xlsettings` and open **Experimental → Custom Plugin Repositories**.
2. Paste the URL, click **+**, enable the entry and save.
3. Type `/xlplugins`, search for **InventoryPlus** and click **Install**. Open your bags and type `/invplus`.

> [!IMPORTANT]
> **Live actions** starts off. Keep it off while you check your first selection. Sales and discards have no undo. This is an independent third-party plugin. [Square Enix prohibits third-party tools](https://na.finalfantasyxiv.com/lodestone/topics/detail/36c4d699763603fadd2e61482b0c5d56cb2e4547) and may take action against accounts that use them.

## Market value

**How much gil is in your bags?** Open `/invplus market` and sort by stack value. A pile of common materials can be worth more than a single rare item.

![Market value sorted by stack total, with selected rows highlighted in teal](docs/images/Market.png)

*The screenshots on this page show the plugin running with simulated inventories and prices.*

- **Read the price.** In the first row above, 12 HQ Black Stars at 19,300 gil each give a stack estimate of **231,600 gil**. The number in parentheses is the stack total.
- **Find the stack.** Click anywhere on a row to mark it. Hover over the item name for its page and position. Click again to unmark it.
- **Compare inventories.** At a summoning bell, choose **My bags**, **Retainer** or **Both**. In the combined list, **B** marks your bags and **R** marks the open retainer.
- **Narrow the list.** Search by item name, category or ID. The search subtotal appears alongside the full estimate.

[Universalis](https://universalis.app/) supplies the lowest reported home-world listing for each quality. Estimates are before tax. Only eligible stacks with a known price count. Prices can be stale, and a listing does not guarantee a sale.

## Inventory tools

### Armoury Chest

Open the Armoury Chest and use **Select +** or `/invplus`. Close shops and retainer storage first. When both your regular inventory and the chest are open, the chest takes priority.

- **Select gear.** Ctrl-click items, Shift-click a range, or drag in **Select mode**. **Browse tab** lets you mark pieces by name and item level, even when the native grid cannot be verified. **Add matches** affects only the current tab. Marks stay selected across tabs.
- **Sort gear.** Choose **Current tab** or **Entire Armoury Chest**. The default is **Item level** descending. You can also sort by equipment level, HQ, materia or spiritbond and add a second condition. With **Live actions** enabled, sorting immediately clears marks and replaces the game's sort rules for that target.
- **Review discards.** Equipment protection is on by default. Review **Protection**, then use **Discard gear** to see eligible pieces across all marked tabs. Gear sets, locked types, melded gear, dyed gear and glamoured items stay protected. Worn equipment and soul crystals cannot be marked. Check each name and item level before confirming. Discards cannot be undone.

Close the chest to return to regular bags and Market value.

### Select stacks and manage retainers

Use **Ctrl + click** to pick individual stacks, **Shift + click** to extend a range, or drag a rectangle in **Select mode**. Marks stay in place when you change the search. Check **Selected** for the complete list before confirming anything.

![Selected stacks from both inventories, with transfer and NPC sale controls in preview mode](docs/images/Panel.png)

| Where you are | What you can do |
| --- | --- |
| Your inventory | Review full stacks for discard |
| Armoury Chest | Sort gear or review marked pieces for discard |
| Regular gil shop | Sell selected stacks to the vendor |
| Summoning bell → Entrust or withdraw items | Entrust, retrieve or use **Have Retainer Sell Items** at NPC prices |

**Retainer sales pay NPC prices.** InventoryPlus does not create Market Board listings.

### Sort without mixing bags

Run the game's **Sort** first. Then choose **Sort bags → Each bag → Quantity → Descending** to put the largest stacks first within each bag. Empty slots stay where they are. **Separate blocks** also keeps groups divided by gaps.

<details>
<summary><strong>See the four-bag sort preview</strong></summary>

![Quantity sort preview for four separate bags](docs/images/Sort.png)

Hover over a preview row to inspect the proposed order. **All bags together** uses the game's native sort and can mix groups. With **Live actions** on, the sort button starts immediately.

</details>

### Protect items and review batches

Right-click an item to lock every copy of that type, including HQ and NQ. Locks block sales, discards and transfers in InventoryPlus. You can still sort locked items.

<details>
<summary><strong>See protection settings and discard confirmation</strong></summary>

![Protection tab with HQ, equipment and rarity protections enabled](docs/images/Protection.png)

The default 10,000 gil cap uses the **whole stack's base NPC value**. A low NPC value can still hide an expensive Market Board item.

![Discard review showing a unique item and the required confirmation checkbox](docs/images/Discard.png)

Unique items are protected from sale. Discarding eligible unique items requires a separate opt-in. Confirm the item names, quantities and source before proceeding.

</details>

## Shortcuts

| Command or gesture | Action |
| --- | --- |
| `/invplus` or **Select +** | Open the toolbar with your bags or Armoury Chest open |
| `/invplus market` | Open the price list |
| `/invplus stop` | Cancel pending requests. Anything already sent can still complete |
| **Ctrl + click** | Toggle one stack |
| **Shift + click** | Add a range in display order |
| **Ctrl + A** | Add matching stacks across pages of the inventory under the pointer |
| **Click or drag** in Select mode | Mark a stack or a rectangle of stacks |
| **Right-click** with Select mode off | Mark a stack or lock an item type |

## FAQ

<details>
<summary><strong>Is InventoryPlus free? How do I update it?</strong></summary>

Yes. Leave the custom repository enabled and use the update option in `/xlplugins`. The repository address stays the same across releases. Disable any development copy before installing a release.

</details>

<details>
<summary><strong>Why is a stack missing from Market value?</strong></summary>

Bound items, prohibited items and stacks without a listing price for their quality are excluded. The estimate covers your four regular bags and optionally the currently open retainer. It excludes other retainers, saddlebags, the Armoury Chest and separate crystal storage.

</details>

<details>
<summary><strong>What does Universalis receive?</strong></summary>

Opening Market value sends the home world ID and distinct eligible item IDs to Universalis. Requests omit character and retainer names, character IDs, stack quantities and quality. Universalis can see your IP address. Prices are cached in memory for five minutes. Hover over a price to see the last world upload time when available.

</details>

<details>
<summary><strong>Why is an item missing its highlight?</strong></summary>

The plugin needs to match the visible grid to the current inventory order. Open the correct page and wait for sorting to finish. If two pages look identical or the grid cannot be matched, turn off **Select mode** and right-click a stack to mark it. Keep live actions off if any item differs from the preview.

</details>

<details>
<summary><strong>Does it change game files?</strong></summary>

Dalamud loads the plugin separately from the game files. Live actions can change your actual inventory. Read the [usage and protection guide](docs/GUIDE.md) before enabling them.

</details>

## Feedback and roadmap

[Report a bug](https://github.com/finor-a/inventory-plus-ffxiv-dalamud/issues/new?title=%5BBug%5D%20) · [Suggest a feature](https://github.com/finor-a/inventory-plus-ffxiv-dalamud/issues/new?title=%5BIdea%5D%20) · [Browse issues](https://github.com/finor-a/inventory-plus-ffxiv-dalamud/issues)

For a bug report, include your plugin version, inventory layout, steps to reproduce and what you expected. Remove names and personal details from screenshots or logs.

Ideas under consideration include duplicate detection across retainers, saved sort presets, inventory value history and a warning before selling a stack with a high market value. Tell us which would help you most and how you would use it.

<details>
<summary><strong>Building and testing locally</strong></summary>

Use Windows x64, PowerShell 7.2+, the .NET 10 SDK and Dalamud API 15. Set `DALAMUD_HOME` to the folder containing `Dalamud.dll` and `cimgui.dll` if you use a custom SDK location.

```powershell
./scripts/Build.ps1 -Repository finor-a/inventory-plus-ffxiv-dalamud
```

The script runs the logic and offscreen UI tests and builds the release files in `dist/`. These tests use simulated data and cannot verify live game callbacks. Pushes and pull requests run the checks. Publishing requires a manual workflow run on the default branch.

</details>

Built with [Dalamud](https://github.com/goatcorp/Dalamud), [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs) and [Universalis](https://universalis.app/). Developed with AI assistance. InventoryPlus is independent of Square Enix and the Dalamud team.
