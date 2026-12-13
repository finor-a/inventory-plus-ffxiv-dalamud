# InventoryPlus

Select stacks in the standard FINAL FANTASY XIV inventory, sort each bag independently, and review a batch before you sell, move or discard it. InventoryPlus is an experimental third-party plugin for **Dalamud API 15** on **Windows x64**.

![Selected stacks and the actions available at a retainer](docs/images/Panel.png)

> [!WARNING]
> **Live actions** starts off. Leave it off until the preview matches your bags. Sales and discards have no undo. A game update can break inventory handling. [Square Enix prohibits third-party tools](https://na.finalfantasyxiv.com/lodestone/topics/detail/36c4d699763603fadd2e61482b0c5d56cb2e4547) and may take action against accounts that use them.

## Install from a release

1. Open **Releases** on this GitHub repository. Copy the full `repo.json` address from the latest release notes. The address becomes available after the first release.
2. Enter `/xlsettings` in FFXIV. Under **Experimental → Custom Plugin Repositories**, add the address, enable it and save.
3. Enter `/xlplugins`, search for **InventoryPlus** and install it. If you have a local development copy, disable it first.
4. Open your inventory and click **Select +** or enter `/invplus`. Start with one inexpensive stack in preview mode.

## What you can do

| Tab | Controls |
| --- | --- |
| **Selected** | Use **Ctrl + click** to toggle a stack, **Shift + click** to extend a selection, or drag a box in **Select mode**. Filter by name, category or item ID. |
| **Sort bags** | Use the game's Sort first. Choose **Each bag → Quantity → Descending** to keep the bags separate. **Separate blocks** also keeps groups separated by empty slots. |
| **Protection** | Set a base gil cap and choose which items to protect. Right-click a stack in the game to lock that item type in InventoryPlus. |

At a summoning bell, open **Entrust or withdraw items** to transfer stacks or use **Have Retainer Sell Items** at NPC prices. The plugin does not create Market Board listings. At a regular gil shop, select stacks to sell directly to the vendor. Discard is available in your own bags.

Enter `/invplus stop` to cancel remaining requests. Already issued requests may still complete. **Sort buttons act immediately when Live actions is on.**

[Read the usage guide](docs/GUIDE.md) for all shortcuts, safety checks and limitations. The screenshots use simulated inventories.

## Build and publish

The [maintainer guide](docs/RELEASING.md) covers local builds, tests, and publishing a custom repository through GitHub Releases. Pushes and pull requests run the checks. Publishing requires a manual workflow run on the default branch.

This project was developed with AI assistance. The automated checks use synthetic data and cannot verify live game callbacks. This is an independent project with no affiliation to Square Enix or the Dalamud team.
