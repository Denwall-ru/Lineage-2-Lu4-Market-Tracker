using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

internal static class SelfTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    public static void Run(string root)
    {
        string testRoot = Path.Combine(Path.GetTempPath(), "LU4 тест " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testRoot);
        try
        {
            long? price;
            Check(Store.TryPrice("1 234_567", out price) && price == 1234567, "Price separators");
            Check(Store.TryPrice("", out price) && price == null, "Empty price");
            Check(Store.TryPrice("0", out price) && price == 0, "Zero price");
            Check(!Store.TryPrice("-1", out price) && !Store.TryPrice("1.01", out price) &&
                !Store.TryPrice("9223372036854775808", out price), "Invalid prices");

            var prices = Path.Combine(testRoot, "prices.json");
            var catalog = Path.Combine(testRoot, "catalog.json");
            File.WriteAllText(prices, @"{""items"":[{""id"":""01866"",""name"":""Замша"",""price"":123,""mapping"":""user-confirmed""},{""id"":"""",""name"":""Своя запись"",""price"":0}]}", Encoding.UTF8);
            var legacy = Store.Read(prices, true);
            Check(legacy.Count == 2 && legacy[0].id == "1866" && legacy[0].name == "Замша" && legacy[0].price == 123 &&
                legacy[1].price == 0, "Legacy list");
            var mapped = Path.Combine(testRoot, "keyed.json");
            File.WriteAllText(mapped, @"{""items"":{""1873"":{""name"":""Silver Nugget"",""price"":3000000000}}}");
            Check(Store.Read(mapped, true).Single().price == 3000000000L, "Object keyed by Item ID");
            Store.Write(prices, legacy);
            Check(Store.Read(prices + ".bak", true).First().price == 123, "Previous copy");
            var corrupt = Path.Combine(testRoot, "bad.json");
            File.WriteAllText(corrupt, "{");
            bool rejected = false;
            try { Store.Read(corrupt, true); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(corrupt) == "{", "Malformed JSON preserved");

            var bundled = Store.Read(Path.Combine(root, "catalog.json"), false);
            Check(bundled.Any(item => item.id == "4037" && item.name == "Master Coin" && Store.IsWiki(item)),
                "Master Coin Wiki record");
            File.Copy(Path.Combine(root, "catalog.json"), catalog);
            File.Copy(Path.Combine(root, "icon_mapping.json"), Path.Combine(testRoot, "icon_mapping.json"));
            var craftIconPath = Path.Combine(root, "craft_icons.json");
            File.Copy(craftIconPath, Path.Combine(testRoot, "craft_icons.json"));
            var equipment = Store.Read(Path.Combine(root, "equipment.json"), false);
            File.Copy(Path.Combine(root, "equipment.json"), Path.Combine(testRoot, "equipment.json"));
            var craftingPath = Path.Combine(testRoot, "crafting.json");
            File.Copy(Path.Combine(root, "crafting.json"), craftingPath);
            var book = new CraftBook(craftingPath);
            var alloy = book.Find("1890");
            Check(book.Recipes.Count(recipe => recipe.category == null) == 20 && alloy != null, "Verified resource recipes");
            Check(book.Recipes.Count(recipe => recipe.category == "weapon") == 241 &&
                book.Recipes.Count(recipe => recipe.category == "armor") == 206, "Imported equipment recipes");
            var armorFamilies = Tracker.BuildArmorFamilies(book, equipment.ToDictionary(item => item.id));
            Check(armorFamilies.Count == 144 && armorFamilies["2391"] == "Blue Wolf" &&
                armorFamilies["2439"] == "Blue Wolf" && armorFamilies["5311"] == "Nightmare",
                "Armor families cover the catalog including sealed parts");
            Check(book.Find("1884").output == 20 && book.Find("1895").output == 20 &&
                book.Find("1884").Batches(21) == 2, "Wiki output used when rounding batches");
            Check(book.FindVariant("4984").chance == 60 &&
                book.ShoppingList(book.FindVariant("4984"), 2)["57"] == 200000,
                "Recipe variant keeps its chance and Adena fees");
            Check(alloy.ingredients.Select(item => item.id + ":" + item.count)
                .SequenceEqual(new[] { "1887:1", "1880:2", "1876:1" }), "Mithril Alloy direct ingredients");
            var purchases = book.ShoppingList(alloy, 2);
            Check(purchases.Count == 5 && purchases["1872"] == 60 && purchases["1865"] == 26 &&
                purchases["1869"] == 20 && purchases["1875"] == 2 && purchases["1876"] == 2,
                "Mithril Alloy nested requirements are scaled and combined");
            Check(book.Matches(alloy, "Animal Bone"), "Recipe searchable by nested ingredient");
            Check(book.ShoppingList(alloy, 250)["1872"] == 7500, "Mithril Alloy base materials for 250 crafts");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var icons = new IconLibrary(Path.Combine(root, "icons")))
            using (var window = new Tracker(testRoot, icons))
            {
                Check(icons.Load("absent.png") == icons.Empty, "Missing icon placeholder");
                var mapping = Store.Read(Path.Combine(root, "icon_mapping.json"), false);
                var ids = new System.Collections.Generic.HashSet<string>(bundled.Select(item => item.id));
                Check(mapping.All(row => ids.Contains(row.id)), "Icon mapping IDs exist in the catalog");
                foreach (string file in mapping.Where(row => row.mapping == "wiki" || row.mapping == "wiki-image")
                    .Select(row => row.icon).Distinct())
                    Check(icons.Load(file) != icons.Empty, "Bundled image: " + file);
                foreach (string file in equipment.Select(row => row.icon).Where(file => !String.IsNullOrEmpty(file)).Distinct())
                    Check(icons.Load(file) != icons.Empty, "Equipment image: " + file);
                var armorResults = book.Recipes.Where(recipe => recipe.category == "armor").GroupBy(recipe => recipe.id).ToArray();
                Check(armorResults.Length == 144 && armorResults.Select(group => group.First().icon)
                    .All(file => !String.IsNullOrEmpty(file) && icons.Load(file) != icons.Empty),
                    "Every armor crafting result has a valid image");
                Check(book.Recipes.Where(recipe => recipe.category != "armor").All(recipe => String.IsNullOrEmpty(recipe.icon)),
                    "Legacy armor icons stay in the armor recipes");
                var craftMapping = Store.Read(craftIconPath, false).ToDictionary(item => item.id);
                var craftIds = book.Recipes.Select(recipe => recipe.id)
                    .Concat(book.Recipes.SelectMany(recipe => recipe.ingredients).Select(item => item.id)).Distinct();
                Check(craftIds.All(id => craftMapping.ContainsKey(id) && icons.Load(craftMapping[id].icon) != icons.Empty),
                    "All craft results and ingredients have a local icon");
                window.Show();
                Application.DoEvents();
                var sections = window.Controls.OfType<TabControl>().Single();
                Check(sections.TabPages.Cast<TabPage>().Select(page => page.Text)
                    .SequenceEqual(new[] { "Крафт", "Трейдинг" }), "Top-level sections");
                var tabs = sections.TabPages[1].Controls.OfType<TabControl>().Single();
                var craftTabs = sections.TabPages[0].Controls.OfType<TabControl>().Single();
                Check(craftTabs.TabPages.Cast<TabPage>().Select(page => page.Text)
                    .SequenceEqual(new[] { "Ресурсы", "Броня", "Оружие" }), "Craft sections");
                var grid = tabs.SelectedTab.Controls.OfType<DataGridView>().Single();
                var toolbar = window.Controls["Toolbar"];
                var filters = toolbar.Controls.OfType<FlowLayoutPanel>().Single();
                var stayOnTop = filters.Controls.OfType<CheckBox>().Single(box => box.Text == "Поверх окон");
                var transparent = filters.Controls.OfType<CheckBox>().Single(box => box.Text == "Прозрачность 25%");
                Check(!transparent.Checked && window.Opacity == 1, "Window starts opaque");
                transparent.Checked = true;
                Check(Math.Abs(window.Opacity - 0.75) < 0.01, "Transparency can be enabled");
                transparent.Checked = false;
                Check(window.Opacity == 1, "Opacity can be restored");
                Check(window.TopMost && stayOnTop.Checked, "Tracker stays above other windows by default");
                stayOnTop.Checked = false;
                Check(!window.TopMost, "Always on top can be disabled");
                stayOnTop.Checked = true;
                Check(window.TopMost, "Always on top can be re-enabled");
                Check(tabs.TabPages.Cast<TabPage>().Select(page => page.Text)
                    .SequenceEqual(new[] { "Ресурсы", "Кристаллы", "Улучшения", "Оружие", "Броня", "Предметы крафта" }),
                    "Trading tabs");
                var resourceIds = DisplayedIds(grid);
                Check(resourceIds.Length == 37 && resourceIds[0] == "4037", "Master Coin first among resources");
                var npcPrices = resourceIds.Skip(1).Select(id => bundled.Single(item => item.id == id).npcSell).ToArray();
                Check(npcPrices.All(amount => amount > 0) && npcPrices.SequenceEqual(npcPrices.OrderByDescending(amount => amount)),
                    "Resource rarity order follows NPC prices");
                tabs.SelectedIndex = 1;
                var crystalIds = DisplayedIds(grid);
                Check(crystalIds.SequenceEqual(new[] { "1462", "1461", "1460", "1459", "1458" }), "Crystal grades S to D");
                tabs.SelectedIndex = 2;
                var enhancementIds = DisplayedIds(grid);
                Check(enhancementIds.SequenceEqual(new[] {
                    "6577", "6578", "961", "962", "959", "960", "2134",
                    "6569", "6570", "731", "732", "729", "730", "2133",
                    "6571", "6572", "949", "950", "947", "948", "2132",
                    "6573", "6574", "953", "954", "951", "952", "2131",
                    "6575", "6576", "957", "958", "955", "956", "2130"
                }), "Enhancements ordered by grade, then scroll type");
                Check(new System.Collections.Generic.HashSet<string>(resourceIds.Concat(crystalIds).Concat(enhancementIds))
                    .SetEquals(ids), "Every catalog item belongs to a tab");
                tabs.SelectedIndex = 0;
                Check(grid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible).Select(column => column.HeaderText)
                    .SequenceEqual(new[] { "ID", "Название", "Покупаю", "Продаю" }), "Four columns");
                Check(!grid.Columns[2].ReadOnly && !grid.Columns[3].ReadOnly, "Both prices are editable");
                var query = filters.Controls.OfType<TextBox>().Single();
                query.Text = "1873";
                Check(grid.RowCount == 1 && Convert.ToString(grid.Rows[0].Cells[0].Value) == "1873", "Catalog search");
                grid.CurrentCell = grid.Rows[0].Cells[2];
                ((PriceGrid)grid).EnterPressed();
                Check(grid.IsCurrentCellInEditMode, "Enter opens inline editor");
                var editor = (TextBox)grid.EditingControl;
                editor.Text = "50000000";
                Check(editor.Text == "50 000 000", "Live thousands separator");
                editor.Select(1, 0);
                editor.SelectedText = "1";
                Check(editor.Text == "510 000 000" && editor.SelectionStart == 2, "Live grouping preserves caret by digit");
                editor.Text = "-7";
                Check(!window.FinishEdit(), "Inline invalid price rejected");
                ((TextBox)grid.EditingControl).Text = "12 345";
                ((PriceGrid)grid).EnterPressed();
                Check(!grid.IsCurrentCellInEditMode, "Enter commits inline edit");
                Check(Store.Read(prices, true).Single(row => row.id == "1873").price == 12345, "Inline price persisted");
                Check(Convert.ToString(grid.Rows[0].Cells[3].Value).Replace("\u00a0", "").Replace(" ", "") == "13580",
                    "Selling price adds 10 percent and rounds up");
                ((PriceGrid)grid).EnterPressed();
                ((TextBox)grid.EditingControl).Text = "";
                ((PriceGrid)grid).EnterPressed();
                Check(Convert.ToString(grid.Rows[0].Cells[3].Value) == "" &&
                    Store.Read(prices, true).Single(row => row.id == "1873").price == null,
                    "Clearing purchase clears selling price");
                ((PriceGrid)grid).EnterPressed();
                ((TextBox)grid.EditingControl).Text = "1000";
                ((PriceGrid)grid).EnterPressed();
                query.Text = "Master Coin";
                Check(grid.RowCount == 1 && Convert.ToString(grid.Rows[0].Cells[0].Value) == "4037", "Find Master Coin");
                Edit(grid, 2, "41900");
                Check(DisplayedPrice(grid, 3) == "46090", "Default sale for 41900");
                Edit(grid, 3, "45000");
                Check(DisplayedPrice(grid, 3) == "45000", "Manual sale");
                Edit(grid, 2, "42000");
                Check(DisplayedPrice(grid, 3) == "45000", "Manual sale survives purchase changes");
                Edit(grid, 3, "");
                Check(DisplayedPrice(grid, 3) == "46200", "Blank sale restores automatic pricing");
                Edit(grid, 3, "45000");
                tabs.SelectedIndex = 1;
                Check(grid.RowCount == 0, "Search is scoped to the selected tab");
                tabs.SelectedIndex = 0;
                Check(DisplayedPrice(grid, 3) == "45000", "Switching tabs preserves sale price");
                Check(Store.Read(prices, true).Any(row => row.name == "Своя запись"), "Legacy data preserved");
                query.Text = "замша";
                Check(grid.RowCount == 1 && Convert.ToString(grid.Rows[0].Cells[1].Value) == "Замша", "Case-insensitive Unicode search");
                query.Clear();
                tabs.SelectedIndex = 3;
                Check(grid.RowCount == 418, "Wiki weapons");
                Check(grid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible).OrderBy(column => column.DisplayIndex)
                    .Select(column => column.HeaderText).SequenceEqual(new[] {
                        "ID", "Название", "Грейд", "Тир", "Покупаю +0", "Продаю +0", "Покупаю +3", "Продаю +3", "Покупаю +6", "Продаю +6"
                    }), "Equipment price columns and grade");
                CheckGradeOrder(grid);
                string weaponId = Convert.ToString(grid.Rows[0].Cells[0].Value);
                Edit(grid, 2, "1000");
                Edit(grid, 4, "2000");
                Edit(grid, 6, "3000");
                Check(DisplayedPrice(grid, 3) == "1100" && DisplayedPrice(grid, 5) == "2200" &&
                    DisplayedPrice(grid, 7) == "3300", "Independent suggested prices for weapon tiers");
                Edit(grid, 5, "2900");
                var savedWeapon = Store.Read(prices, true).Single(row => row.id == weaponId);
                Check(savedWeapon.price == 1000 && savedWeapon.buy3 == 2000 && savedWeapon.buy6 == 3000 &&
                    savedWeapon.sell3 == 2900, "Weapon tier prices persisted");
                tabs.SelectedIndex = 4;
                Check(DisplayedIds(grid).Count(id => id == "—") == 65, "One parent row per armor set");
                CheckGradeOrder(grid);
                query.Text = "Blue Wolf Set";
                var blueWolf = equipment.Where(row => row.equipment == "armor" && row.name.StartsWith("Blue Wolf Set"))
                    .OrderBy(row => row.name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                Check(blueWolf.Length == 3 && blueWolf.All(row => row.tier == 2), "Blue Wolf sets and tier");
                Check(DisplayedIds(grid).SequenceEqual(blueWolf.SelectMany(row => new[] { "—" }.Concat(row.partIds))),
                    "Each set is immediately followed by its parts");
                Check(Convert.ToString(grid.Rows[0].Cells[1].Value).StartsWith("СЕТ ·"), "Set row label");
                Edit(grid, 6, "9500");
                Edit(grid, 7, "12000");
                int[] helmetRows = DisplayedIds(grid).Select((id, index) => new { id, index })
                    .Where(row => row.id == "2416").Select(row => row.index).ToArray();
                Check(helmetRows.Length == 3, "Shared helmet shown under all three sets");
                Edit(grid, 6, "1700", helmetRows[0]);
                Edit(grid, 7, "2500", helmetRows[0]);
                Check(helmetRows.All(index => DisplayedPrice(grid, 7, index) == "2500"), "Shared piece prices update together");
                Check(DisplayedPrice(grid, 7) == "12000", "Set and part prices remain independent");
                query.Text = "2416";
                Check(DisplayedIds(grid).Count(id => id == "—") == 3, "Part ID search shows all matching groups");
                query.Text = "1872";
                tabs.SelectedIndex = 0;
                Edit(grid, 2, "1250");
                Edit(grid, 3, "1800");
                query.Text = "1890";
                Edit(grid, 2, "11000");
                Edit(grid, 3, "12500");
                query.Text = "Mithril Alloy";
                Rectangle windowBounds = window.Bounds;
                Rectangle tabBounds = sections.Bounds;
                sections.SelectedIndex = 0;
                var crafting = craftTabs.SelectedTab.Controls.OfType<CraftingPanel>().Single();
                var layout = crafting.Controls.OfType<TableLayoutPanel>().Single();
                var batch = layout.Controls.OfType<FlowLayoutPanel>().Single();
                Check(window.Bounds == windowBounds && sections.Bounds == tabBounds, "Opening craft keeps window and tabs stable");
                var lists = layout.Controls.OfType<GroupBox>().SelectMany(group => group.Controls.OfType<DataGridView>()).ToArray();
                var recipeList = lists.Single(list => list.AccessibleName == "Результат крафта");
                var alloyRow = MaterialRow(recipeList, "Mithril Alloy");
                recipeList.CurrentCell = alloyRow.Cells[0];
                var quantity = batch.Controls.OfType<NumericUpDown>().Single();
                quantity.Value = 2;
                var summary = batch.Controls.OfType<Label>()
                    .Single(label => label.Text.Contains("Выручка"));
                Check(Convert.ToString(alloyRow.Cells[1].Value) == "12 500" && summary.Text.Contains("Выручка: 25 000 аден"),
                    "Revenue uses the saved sale price and the batch output");
                Edit(recipeList, 1, "13500", alloyRow.Index);
                Check(summary.Text.Contains("Выручка: 27 000 аден") &&
                    Store.Read(prices, true).Single(row => row.id == "1890").sellPrice == 13500,
                    "Editable sale price updates revenue and the shared sale price");
                Check(summary.Text.Contains("Затраты: 75 000 аден (неполная сумма)"),
                    "Cost uses the purchase price and quantity of known base materials");
                var recipeTree = layout.Controls.OfType<GroupBox>().SelectMany(group => group.Controls.OfType<TreeView>()).Single();
                var shoppingList = lists.Single(list => list.AccessibleName == "Список покупок");
                Check(shoppingList.Visible && layout.GetColumn(shoppingList.Parent) == 2,
                    "Shopping list is always visible on the right");
                var expandedVarnish = recipeTree.Nodes[0].Nodes[0];
                expandedVarnish.Expand();
                expandedVarnish.Nodes[0].Expand();
                recipeTree.SelectedNode = expandedVarnish.Nodes[0];
                quantity.Value = 3;
                Check(expandedVarnish == recipeTree.Nodes[0].Nodes[0] && expandedVarnish.IsExpanded &&
                    expandedVarnish.Nodes[0].IsExpanded && recipeTree.SelectedNode == expandedVarnish.Nodes[0] &&
                    expandedVarnish.Text.StartsWith("Varnish of Purity  ·  Нужно 3 шт."),
                    "Changing quantity updates the existing nodes and preserves expansion and selection");
                quantity.Value = 2;
                Check(recipeTree.Nodes[0].Text == "Mithril Alloy × 2  │  Продажа: 13 500 аден/шт.",
                    "Recipe root mirrors the edited sale price");
                var shoppingTotal = shoppingList.Parent.Controls["ShoppingTotal"];
                var copyBar = shoppingList.Parent.Controls.OfType<FlowLayoutPanel>().Single();
                Check(shoppingList.RowCount == 5 && shoppingTotal.Text == "Итого: 75 000 аден (неполная сумма)" &&
                    shoppingList.Bottom <= shoppingTotal.Top && shoppingTotal.Bottom <= copyBar.Top,
                    "Shopping total is pinned below the table and above the copy button");
                int boneRow = MaterialRow(shoppingList, "Animal Bone").Index;
                Check(recipeTree.Nodes[0].Nodes[0].Text.StartsWith("Varnish of Purity  ·  Нужно 2 шт.") &&
                    Convert.ToString(shoppingList.Rows[boneRow].Cells[1].Value) == "60",
                    "Craft tab updates ingredients and shopping list when batch changes");
                Check(Convert.ToString(shoppingList.Rows[boneRow].Cells[2].Value) == "1 250" &&
                    Convert.ToString(MaterialRow(shoppingList, "Mithril Ore").Cells[2].Value) == "",
                    "Craft tab shows saved unit purchase prices and leaves missing prices blank");
                query.Text = "Metal Hardener";
                Check(Convert.ToString(recipeList.Rows[0].Cells[1].Value) == "" && summary.Text.Contains("Выручка: —") &&
                    summary.Text.Contains("Затраты: —"),
                    "Unknown finished resource price has no revenue figure");
                sections.SelectedIndex = 1;
                Check(window.Bounds == windowBounds && sections.Bounds == tabBounds, "Leaving craft keeps window and tabs stable");
                foreach (string material in new[] { "1865", "1869", "1875", "1876" })
                {
                    query.Text = material;
                    Edit(grid, 2, "100");
                }
                query.Text = "Mithril Alloy";
                sections.SelectedIndex = 0;
                Check(summary.Text.Contains("Затраты: 80 000 аден") && !summary.Text.Contains("неполная"),
                    "Complete cost sums all base materials for the batch");
                boneRow = MaterialRow(shoppingList, "Animal Bone").Index;
                Edit(shoppingList, 2, "1300", boneRow);
                var bone = Store.Read(prices, true).Single(row => row.id == "1872");
                Check(summary.Text.Contains("Затраты: 83 000 аден") && bone.price == 1300 && bone.sellPrice == 1800,
                    "Craft purchase updates the shared price and total while preserving the sale price");
                sections.SelectedIndex = 1;
                query.Text = "1872";
                Check(DisplayedPrice(grid, 2) == "1300", "Resource table shows the edited purchase price");
                query.Text = "1881";
                Edit(grid, 2, "2000");
                query.Text = "Mithril Alloy";
                sections.SelectedIndex = 0;
                var powder = recipeTree.Nodes[0].Nodes[0].Nodes.Cast<TreeNode>()
                    .Single(node => node.Text.StartsWith("Coarse Bone Powder"));
                Check(powder.Text.Contains("Нужно 6 шт.  │  2 000 аден/шт.  │  Итого: 12 000 аден") &&
                    powder.ToolTipText.Contains("Скрафтить из базовых материалов: 78 000 аден"),
                    "Tree compares buying a component to crafting it from base materials");
                Check(crafting.BeginIngredientEdit(powder), "Inline editor opens for a component");
                var ingredientPrice = recipeTree.Controls.OfType<TextBox>().Single();
                ingredientPrice.Text = "2500";
                Check(crafting.FinishEdit() && powder.Text.Contains("2 500 аден/шт.") &&
                    Store.Read(prices, true).Single(row => row.id == "1881").price == 2500 &&
                    summary.Text.Contains("Затраты: 83 000 аден"), "Component price changes only its branch total");
                Check(crafting.BeginIngredientEdit(powder.Nodes[0]), "Inline editor opens for a base ingredient");
                ingredientPrice.Text = "-5";
                Check(!crafting.FinishEdit(), "Inline editor rejects an invalid ingredient price");
                ingredientPrice.Text = "1400";
                Check(crafting.FinishEdit() && Convert.ToString(MaterialRow(shoppingList, "Animal Bone").Cells[2].Value) == "1 400",
                    "Ingredient edit synchronizes with the shopping table");
                Check(powder.ToolTipText.Contains("84 000 аден") && powder.Nodes[0].Text.Contains("1 400 аден/шт.") &&
                    summary.Text.Contains("Затраты: 89 000 аден"),
                    "Editing a base price updates tree prices and the base shopping total");
                Check(shoppingTotal.Text == "Итого: 89 000 аден",
                    "Shopping total updates after editing a material price");
                sections.SelectedIndex = 1;
                tabs.SelectedIndex = 5;
                query.Text = "4984";
                Check(grid.RowCount == 1, "Recipe scroll can be priced in Trading");
                Edit(grid, 2, "25000");
                query.Text = "4984";
                craftTabs.SelectedIndex = 1;
                sections.SelectedIndex = 0;
                var armorLayout = craftTabs.SelectedTab.Controls.OfType<CraftingPanel>().Single()
                    .Controls.OfType<TableLayoutPanel>().Single();
                var armorLists = armorLayout.Controls.OfType<GroupBox>()
                    .SelectMany(group => group.Controls.OfType<DataGridView>()).ToArray();
                var armorRecipes = armorLists.Single(list => list.AccessibleName == "Результат крафта");
                var armorShopping = armorLists.Single(list => list.AccessibleName == "Список покупок");
                var armorTotal = armorShopping.Parent.Controls["ShoppingTotal"];
                query.Clear();
                CheckGradeHeadings(armorRecipes);
                var familyHeaders = armorRecipes.Rows.Cast<DataGridViewRow>().Where(row => row.ReadOnly)
                    .Select(row => Convert.ToString(row.Cells[0].Value)).ToArray();
                int gradeB = Array.IndexOf(familyHeaders, "Грейд B");
                Check(familyHeaders.Skip(gradeB + 1).TakeWhile(value => !value.StartsWith("Грейд "))
                    .SequenceEqual(new[] { "Avadon", "Blue Wolf", "Doom", "Zubei" }),
                    "Armor sets are grouped within B grade");
                var showFullChance = armorRecipes.Parent.Controls.OfType<CheckBox>().Single();
                Check(!showFullChance.Checked && armorRecipes.Parent.Text == "Предмет", "Recipe filter starts unchecked");
                query.Text = "Blue Wolf Leather Armor";
                Check(RecipeChances(armorRecipes, "Blue Wolf Leather Armor").SequenceEqual(new[] { "60%" }),
                    "Default armor list prefers the 60 percent variant");
                showFullChance.Checked = true;
                Check(RecipeChances(armorRecipes, "Blue Wolf Leather Armor").SequenceEqual(new[] { "100%", "60%" }),
                    "Checking the filter adds 100 percent variants");
                showFullChance.Checked = false;
                query.Text = "4984";
                var blueWolfCraftRow = MaterialRow(armorRecipes, "Blue Wolf Leather Armor");
                Check(armorRecipes.Rows[0].ReadOnly && Convert.ToString(armorRecipes.Rows[0].Cells[0].Value) == "Грейд B" &&
                    armorRecipes.Rows[1].ReadOnly && Convert.ToString(armorRecipes.Rows[1].Cells[0].Value) == "Blue Wolf" &&
                    Convert.ToString(blueWolfCraftRow.Cells[2].Value) == "60%" &&
                    Convert.ToString(MaterialRow(armorShopping, "Adena").Cells[1].Value) == "100 000" &&
                    MaterialRow(armorShopping, "Adena").ReadOnly &&
                    Convert.ToString(MaterialRow(armorShopping, "Recipe: Blue Wolf Leather Armor (60%)").Cells[2].Value) == "25 000",
                    "Armor craft shows variant chance, fixed fee and a shared component price");
                int fullHeight = window.Height;
                window.Height = window.MinimumSize.Height;
                Rectangle totalBounds = armorTotal.Bounds;
                armorShopping.FirstDisplayedScrollingRowIndex = 4;
                Check(armorShopping.FirstDisplayedScrollingRowIndex == 4 && armorTotal.Visible &&
                    armorTotal.Bounds == totalBounds, "Shopping total stays visible while scrolling");
                window.Height = fullHeight;
                Edit(armorRecipes, 1, "950000", blueWolfCraftRow.Index);
                sections.SelectedIndex = 1;
                tabs.SelectedIndex = 4;
                query.Text = "2391";
                int armorPartRow = Array.IndexOf(DisplayedIds(grid), "2391");
                Check(armorPartRow >= 0 && DisplayedPrice(grid, 3, armorPartRow) == "950000",
                    "Armor craft sale updates Trading at +0");
                tabs.SelectedIndex = 3;
                query.Text = "Tsurugi";
                int tsurugiRow = Array.IndexOf(DisplayedIds(grid), "77");
                Check(tsurugiRow >= 0, "Trading lists Tsurugi");
                Edit(grid, 3, "880000", tsurugiRow);
                query.Text = "2329";
                craftTabs.SelectedIndex = 2;
                sections.SelectedIndex = 0;
                var weaponRecipes = craftTabs.SelectedTab.Controls.OfType<CraftingPanel>().Single()
                    .Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<GroupBox>()
                    .SelectMany(group => group.Controls.OfType<DataGridView>())
                    .Single(list => list.AccessibleName == "Результат крафта");
                query.Clear();
                CheckGradeHeadings(weaponRecipes);
                query.Text = "2329";
                Check(Convert.ToString(weaponRecipes.Rows[0].Cells[0].Value) == "Грейд C" &&
                    RecipeChances(weaponRecipes, "Tsurugi").SequenceEqual(new[] { "100%" }) &&
                    Convert.ToString(MaterialRow(weaponRecipes, "Tsurugi").Cells[1].Value) == "880 000",
                    "Weapon craft uses the shared Trading sale price");
                var language = toolbar.Controls.OfType<Panel>()
                    .SelectMany(panel => panel.Controls.OfType<ComboBox>()).Single();
                Rectangle queryBounds = query.Bounds;
                Rectangle craftTabBounds = sections.GetTabRect(0);
                Rectangle languageBounds = language.Bounds;
                var currentCraftCell = weaponRecipes.CurrentCell;
                language.SelectedIndex = 1;
                Check(sections.TabPages[0].Text == "Crafting" && craftTabs.SelectedTab.Text == "Weapons" &&
                    weaponRecipes.Columns[1].HeaderText == "Sell / Unit" &&
                    Convert.ToString(weaponRecipes.Rows[0].Cells[0].Value) == "Grade C",
                    "Changing language translates the visible crafting screen");
                Check(language.Parent.Dock == DockStyle.Right && languageBounds == language.Bounds &&
                    queryBounds == query.Bounds && craftTabBounds == sections.GetTabRect(0) &&
                    currentCraftCell == weaponRecipes.CurrentCell, "Language change keeps the toolbar, tabs and selection stable");
                sections.SelectedIndex = 1;
                Check(sections.SelectedTab.Text == "Trading" && grid.Columns[2].HeaderText == "Buy +0",
                    "Trading columns switch to English");
                query.Clear();
                grid.CurrentCell = grid.Rows[38].Cells[3];
                grid.FirstDisplayedScrollingRowIndex = 31;
                language.SelectedIndex = 0;
                Check(grid.CurrentCell.RowIndex == 38 && grid.CurrentCell.ColumnIndex == 3 &&
                    grid.FirstDisplayedScrollingRowIndex == 31, "Trading language change preserves the current cell and scroll");
                language.SelectedIndex = 1;
                window.Close();
            }
            using (var icons = new IconLibrary(Path.Combine(root, "icons")))
            using (var restarted = new Tracker(testRoot, icons))
            {
                var sections = restarted.Controls.OfType<TabControl>().Single();
                Check(sections.TabPages[1].Text == "Trading", "English selection survives restart");
                var grid = sections.TabPages[1].Controls.OfType<TabControl>().Single()
                    .SelectedTab.Controls.OfType<DataGridView>().Single();
                var coin = Store.Read(prices, true).Single(row => row.id == "4037");
                Check(grid.RowCount == 37 && coin.price == 42000 && coin.sellPrice == 45000, "Both prices survive restart");
                var set = Store.Read(prices, true).Single(row => row.id.StartsWith("set-"));
                Check(set.buy6 == 9500 && set.sell6 == 12000, "Armor set tier prices survive restart");
                var part = Store.Read(prices, true).Single(row => row.id == "2416");
                Check(part.buy6 == 1700 && part.sell6 == 2500, "Armor part prices survive restart");
                var craftState = CraftState.Read(Path.Combine(testRoot, "craft_state.json"));
                Check(craftState.recipeId == "1890" && craftState.quantity == 2,
                    "Craft settings persisted");
                restarted.Show();
                Application.DoEvents();
                sections.SelectedIndex = 0;
                var craftTabs = sections.TabPages[0].Controls.OfType<TabControl>().Single();
                var layout = craftTabs.SelectedTab.Controls.OfType<CraftingPanel>().Single()
                    .Controls.OfType<TableLayoutPanel>().Single();
                var recipes = layout.Controls.OfType<GroupBox>().SelectMany(group => group.Controls.OfType<DataGridView>())
                    .Single(gridControl => gridControl.AccessibleName == "Crafting Result");
                var quantity = layout.Controls.OfType<FlowLayoutPanel>().Single()
                    .Controls.OfType<NumericUpDown>().Single();
                Check(Convert.ToString(recipes.CurrentRow.Cells[0].Value) == "Mithril Alloy" &&
                    quantity.Value == 2, "Craft restores selected recipe and quantity after restart");
                var language = restarted.Controls["Toolbar"].Controls.OfType<Panel>()
                    .SelectMany(panel => panel.Controls.OfType<ComboBox>()).Single();
                Check(language.SelectedIndex == 1, "The switch shows the restored language");
                language.SelectedIndex = 0;
                Check(sections.SelectedTab.Text == "Крафт" && recipes.Columns[1].HeaderText == "Продажа/шт." &&
                    quantity.Value == 2, "Switching back to Russian preserves the session");
                restarted.Close();
            }

            File.WriteAllText(corrupt, "broken image");
            File.Move(corrupt, Path.Combine(testRoot, "bad.png"));
            using (var icons = new IconLibrary(testRoot))
                Check(icons.Load("bad.png") == icons.Empty, "Corrupt image placeholder");
        }
        finally { Directory.Delete(testRoot, true); }
    }

    private static DataGridViewRow MaterialRow(DataGridView grid, string name)
    {
        return grid.Rows.Cast<DataGridViewRow>().Single(row => Convert.ToString(row.Cells[0].Value) == name);
    }

    private static void CheckGradeHeadings(DataGridView grid)
    {
        var headers = grid.Rows.Cast<DataGridViewRow>().Where(row => row.ReadOnly)
            .Select(row => Convert.ToString(row.Cells[0].Value)).Where(label => label.StartsWith("Грейд "));
        Check(headers.SequenceEqual(new[] { "Грейд A", "Грейд B", "Грейд C", "Грейд D", "Грейд NG" }),
            "Craft recipes are grouped by descending grade");
    }

    private static string[] RecipeChances(DataGridView grid, string name)
    {
        return grid.Rows.Cast<DataGridViewRow>().Where(row => Convert.ToString(row.Cells[0].Value) == name)
            .Select(row => Convert.ToString(row.Cells[2].Value)).ToArray();
    }

    private static void Edit(DataGridView grid, int column, string text, int row = 0)
    {
        grid.CurrentCell = grid.Rows[row].Cells[column];
        ((PriceGrid)grid).EnterPressed();
        ((TextBox)grid.EditingControl).Text = text;
        ((PriceGrid)grid).EnterPressed();
        Check(!grid.IsCurrentCellInEditMode, "Edit committed");
    }

    private static string DisplayedPrice(DataGridView grid, int column, int row = 0)
    {
        return new string(Convert.ToString(grid.Rows[row].Cells[column].Value).Where(Char.IsDigit).ToArray());
    }

    private static string[] DisplayedIds(DataGridView grid)
    {
        return grid.Rows.Cast<DataGridViewRow>().Select(row => Convert.ToString(row.Cells[0].Value)).ToArray();
    }

    private static void CheckGradeOrder(DataGridView grid)
    {
        var grades = new[] { "NG", "D", "C", "B", "A", "S", "S80", "S84" };
        var rows = grid.Rows.Cast<DataGridViewRow>().ToArray();
        var sets = rows.Where(row => Convert.ToString(row.Cells[0].Value) == "—").ToArray();
        var roots = sets.Length > 0 ? sets : rows;
        var actual = roots.Select(row =>
            Array.IndexOf(grades, Convert.ToString(row.Cells[8].Value)) * 10 +
            Int32.Parse(Convert.ToString(row.Cells[9].Value).Substring(1))).ToArray();
        Check(actual.First() / 10 == 4 && actual.Last() / 10 == 0 && actual.SequenceEqual(actual.OrderByDescending(rank => rank)),
            "Equipment sorted by grade and tier");
    }
}





