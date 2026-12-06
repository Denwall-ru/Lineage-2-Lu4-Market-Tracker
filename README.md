# LU4 Market Tracker

**English** · [Русский](README_RU.md)

Is it cheaper to buy an item on the market or craft it yourself? What do you need to make an armor set? How much was Steel going for yesterday? When prices keep changing and recipes pile up, it's easy to lose track and buy more than you need.

**LU4 Market Tracker** is a trading and crafting companion. It was built specifically for LU4, but it can also be used on other Lineage 2 servers.

![LU4 Market Tracker demo showing the language switch, shared prices between Trading and Crafting, and live updates to the recipe tree and batch costs](docs/demo/market-tracker.gif)

## Contents

- [Quick start](#quick-start)
- [Features](#features)
- [How to use it](#how-to-use-it)
  - [Trading](#trading)
  - [Crafting](#crafting)
  - [Sharing data](#sharing-data)
- [Compatibility](#compatibility)
- [Local data](#local-data)
- [Building from source](#building-from-source)
- [Support the author](#support-the-author)
- [Useful links](#useful-links)

## Quick start

1. Download the latest release from this page. [Download link release v1.0.0.](https://github.com/Denwall-ru/Lineage-2-Lu4-Market-Tracker/releases/tag/v1.0.0)
2. Extract the entire archive and open `LU4MarketTracker.exe`.
3. On Windows 10 and 11, you're ready to go.

## Features

- **Item catalog.** Track resources, crystals, enchant scrolls and crafting materials, plus 418 weapon listings and 65 armor sets. The crafting catalog includes 100% success recipes for weapons and armor up to and including A-grade.
- **Trading.** Keep separate buy and sell prices. Track equipment prices at **+0**, **+3** and **+6**, with prices for full armor sets and individual pieces.
- **Crafting.** Separate tabs for resources, armor and weapons. Each shows a recipe tree, a shopping list of base materials, and estimated costs and revenue based on your trading prices.
- **Autosave.** Prices, selected recipes and quantities are restored the next time you open the app.
- **English and Russian, with window controls.** Switch languages from the top bar. The window is opaque by default. You can enable 25% transparency and keep the tracker on top of the game in borderless windowed mode.
- **LLM context.** Share the technical overview with an AI coding assistant to give it the source layout, data formats and build commands. [Technical overview in Russian](LLM_CONTEXT.md).

## How to use it

### Trading

Record buy and sell prices so you can check what an item goes for and estimate your resale margin. Double-click a cell, enter the price per item and press Enter. The tracker suggests a sale price with a **10% markup**, rounded up. For example, a buy price of 41,900 adena gives a suggested sale price of 46,090.

A manually entered sell price stays in place when you change the buy price. Clear the **Sell** cell to restore automatic pricing. Use **Crafting Items** to price recipes and parts that aren't listed in the other trading tabs.

### Crafting

Choose a recipe and enter the quantity you want. To craft equipment from scratch, start with the base materials list on the right. If some resources are easier to buy, expand the tree and compare their market prices with the cost of making them. To estimate profit on a batch, compare the sale revenue with your material costs.

| Where to look | What you'll find |
| --- | --- |
| Left | Crafted item, success chance and sell price per item. Armor is grouped by grade and set family, and weapons by grade. |
| Center | The recipe tree with quantities, unit buy prices and totals. Hover over a craftable resource to compare buying it with making it from base materials. |
| Right | A combined shopping list for crafting everything from base materials. The total stays visible below the table as you scroll. |
| Top | Number of attempts, output, sale revenue and the cost of base materials for the batch. If some prices are missing, the cost is marked as a partial total. |

Trading and crafting share prices by Item ID. Crafting uses the **+0** price for weapons and armor. Change buy prices in the recipe tree or shopping list and sell prices in the table on the left. The calculation updates immediately.

For equipment, the tracker shows the **60%** recipe by default when one is available. Enable **Show 100% Recipes** to display the guaranteed variants. When the success chance is below 100%, costs cover every attempt, while the displayed output and revenue assume all attempts succeed.

### Sharing data

Send another player your `prices.json` to share your market prices. To import a price file, close the tracker and place the file next to the EXE. You can share your crafting tab state using the same method. [Local file reference](#local-data).

## Compatibility

| System | How to run |
| --- | --- |
| **Windows 10 / 11** | Extract the release and open `LU4MarketTracker.exe`. |
| **Linux** | Install a tool for running Windows apps, such as PortProton or Bottles. Extract the entire release and open `LU4MarketTracker.exe` through that tool. Keep the catalogs and the `icons` folder next to the EXE. |
| **macOS** | Unsupported. |

## Local data

The tracker stores prices and settings next to the EXE, in `build` when you build from source.

| File | Contents |
| --- | --- |
| `prices.json`, `prices.json.bak` | Current prices and the previous version of the price file. |
| `craft_state.json`, `craft_armor_state.json`, `craft_weapon_state.json` | The last selected recipe and quantity for each crafting tab. |
| `interface_language.txt` | The selected interface language. |

To carry your prices over to another build, close the tracker and copy `prices.json` next to the new EXE.

## Building from source

- Run [build.bat](build.bat), then [start.bat](start.bat). The build uses the Windows .NET Framework compiler and puts the app in `build`. Python and Node.js are only used by the catalog scripts.
- Trading and the main window are in [Tracker.cs](Tracker.cs). The crafting calculations and interface are in [Crafting.cs](Crafting.cs), and the translations are in [Ui.cs](Ui.cs).
- Run `start.bat --self-test` to execute the built-in checks in [SelfTest.cs](SelfTest.cs).
- [build_resources.py](build_resources.py) builds the resource catalog from a wiki export. [import_crafting.cjs](import_crafting.cjs) updates the recipe catalog.

## Support the author

## Useful links

- **Server.** [Official LU4 website](https://lu4.org/).
- **LU4 Wiki catalogs.** [Items](https://mw2.wiki/lu4-gamma/search/result?Search%5Bsearch_type%5D=0&per_page=100) · [Recipes](https://mw2.wiki/lu4-gamma/search/result?Search%5Bsearch_type%5D=3&per_page=100) · [Weapons](https://mw2.wiki/lu4-gamma/posts/post/793-all-weapon-types) · [Armor](https://mw2.wiki/lu4-gamma/posts/post/803-all-armor-and-sets).
- **Icons from the LU4 Wiki.** [Trading icon mappings](icon_mapping.json) · [Crafting icon mappings](craft_icons.json).
- **Tools and technologies.** [Windows Forms](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/overview/) · [Python](https://www.python.org/) · [Node.js](https://nodejs.org/) · [OpenAI Codex](https://openai.com/codex/).
- **Running Windows apps on Linux.** [PortProton](https://github.com/Castro-Fidel/PortWINE) · [Bottles](https://usebottles.com/).

---

*Engineered by Denwall, implemented by OpenAI*
