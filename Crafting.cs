using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public sealed class CraftIngredient
{
    public string id { get; set; }
    public string name { get; set; }
    public string wiki { get; set; }
    public int count { get; set; }
}

public sealed class CraftRecipe
{
    public string id { get; set; }
    public string recipeId { get; set; }
    public string name { get; set; }
    public string wiki { get; set; }
    public string resultWiki { get; set; }
    public string category { get; set; }
    public string grade { get; set; }
    public string icon { get; set; }
    public int output { get; set; }
    public int chance { get; set; }
    public CraftIngredient[] ingredients { get; set; }

    public long Batches(long quantity) { return (quantity + output - 1) / output; }
    public string Key { get { return recipeId ?? id; } }
    public string DisplayName { get { return recipeId == null ? name : name + " · " + chance + "%"; } }
}

public sealed class CraftCatalog
{
    public CraftRecipe[] recipes { get; set; }
}

public sealed class CraftState
{
    public string recipeId { get; set; }
    public int quantity { get; set; }

    public static CraftState Read(string path)
    {
        try
        {
            if (File.Exists(path))
                return new JavaScriptSerializer().Deserialize<CraftState>(File.ReadAllText(path)) ?? new CraftState();
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return new CraftState();
    }
}

internal sealed class CraftBook
{
    public readonly CraftRecipe[] Recipes;
    private readonly Dictionary<string, CraftRecipe> byId;
    private readonly Dictionary<string, CraftRecipe> byKey;
    private readonly Dictionary<string, string> ingredientNames;

    public CraftBook(string path)
    {
        Recipes = File.Exists(path)
            ? new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue }.Deserialize<CraftCatalog>(File.ReadAllText(path)).recipes
            : new CraftRecipe[0];
        if (Recipes == null || Recipes.Any(recipe => recipe.output < 1 || recipe.chance < 1 || recipe.chance > 100 ||
            recipe.ingredients == null || recipe.ingredients.Length == 0 ||
            recipe.ingredients.Any(item => item.count < 1)))
            throw new InvalidDataException(Ui.T("Некорректные рецепты в ") + path);

        byId = Recipes.Where(recipe => recipe.recipeId == null && recipe.chance == 100).ToDictionary(recipe => recipe.id);
        byKey = Recipes.ToDictionary(recipe => recipe.Key);
        ingredientNames = Recipes.SelectMany(recipe => recipe.ingredients).GroupBy(item => item.id)
            .ToDictionary(group => group.Key, group => group.First().name);
        foreach (var recipe in byId.Values) CheckDependencies(recipe, new HashSet<string>());
    }

    public IEnumerable<Item> TradeItems()
    {
        return Recipes.Select(recipe => new Item { id = recipe.id, name = recipe.name, wiki = recipe.resultWiki })
            .Concat(Recipes.SelectMany(recipe => recipe.ingredients)
                .Select(item => new Item { id = item.id, name = item.name, wiki = item.wiki }))
            .Where(item => item.id != "57" && Store.IsWiki(item));
    }

    public CraftRecipe FindVariant(string key)
    {
        CraftRecipe recipe;
        return byKey.TryGetValue(key, out recipe) ? recipe : null;
    }

    private void CheckDependencies(CraftRecipe recipe, HashSet<string> path)
    {
        if (!path.Add(recipe.id)) throw new InvalidDataException(Ui.T("Циклический рецепт: ") + recipe.name);
        foreach (var ingredient in recipe.ingredients)
        {
            var child = Find(ingredient.id);
            if (child != null) CheckDependencies(child, path);
        }
        path.Remove(recipe.id);
    }

    public CraftRecipe Find(string id)
    {
        CraftRecipe recipe;
        return byId.TryGetValue(id, out recipe) ? recipe : null;
    }

    public string IngredientName(string id) { return ingredientNames[id]; }

    public bool Matches(CraftRecipe recipe, string query)
    {
        return recipe.recipeId == query || MatchesItem(recipe.id, recipe.name, query) || recipe.ingredients.Any(item =>
            MatchesItem(item.id, item.name, query) || (Find(item.id) != null && Matches(Find(item.id), query)));
    }

    private static bool MatchesItem(string id, string name, string query)
    {
        return id == query || name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }

    public Dictionary<string, long> ShoppingList(CraftRecipe recipe, long quantity)
    {
        var shopping = new Dictionary<string, long>();
        var spare = new Dictionary<string, long>();
        Collect(recipe, recipe.Batches(quantity), spare, shopping);
        return shopping;
    }

    private void Collect(CraftRecipe recipe, long crafts,
        Dictionary<string, long> spare, Dictionary<string, long> shopping)
    {
        foreach (var ingredient in recipe.ingredients)
        {
            long needed = checked(crafts * ingredient.count);
            var child = Find(ingredient.id);
            if (child == null)
            {
                long current;
                shopping.TryGetValue(ingredient.id, out current);
                shopping[ingredient.id] = checked(current + needed);
                continue;
            }
            long stock;
            spare.TryGetValue(ingredient.id, out stock);
            long fromStock = Math.Min(stock, needed);
            needed -= fromStock;
            long batches = child.Batches(needed);
            spare[ingredient.id] = checked(stock - fromStock + batches * child.output - needed);
            if (batches != 0) Collect(child, batches, spare, shopping);
        }
    }
}

internal sealed class CraftingPanel : UserControl
{
    private sealed class RecipeListRow
    {
        public CraftRecipe Recipe;
        public string Heading;
        public bool IsFamilyHeading;
    }

    private sealed class IngredientLine
    {
        public CraftIngredient Ingredient;
        public long Quantity;
    }

    private const int RecipeIconSize = 28;
    private const int MaterialIconSize = 22;
    private const int TableIconLeft = 4;
    private const int TableIconTextGap = 3;
    private const int ArmorItemIndent = 2;
    private static readonly NumberFormatInfo CountFormat = new NumberFormatInfo { NumberGroupSeparator = " " };
    private static readonly string[] GradeOrder = { "S84", "S80", "S", "A", "B", "C", "D", "NG" };
    private readonly CraftBook book;
    private readonly CraftRecipe[] availableRecipes;
    private readonly bool groupByGrade;
    private readonly Dictionary<string, string> armorFamilies;
    private readonly Func<string, Image> itemIcon;
    private readonly CheckBox showFullChance = new CheckBox { Text = Ui.T("Показывать рецепты 100%"), AutoSize = true, Dock = DockStyle.Top };
    private string currentQuery = "";
    private readonly Func<string, long?> buyPrice;
    private readonly Func<string, decimal?> sellPrice;
    private readonly Func<string, long?, bool> saveBuyPrice;
    private readonly Func<CraftRecipe, long?, bool> saveSellPrice;
    private readonly string statePath;
    private CraftState state;
    private bool fillingRecipes;
    private List<KeyValuePair<string, long>> materials = new List<KeyValuePair<string, long>>();
    private Dictionary<string, long> perCraft = new Dictionary<string, long>();
    private RecipeListRow[] shownRecipes = new RecipeListRow[0];
    private CraftRecipe displayedRecipe;
    private readonly PriceGrid recipes = NewPriceGrid(Ui.T("Результат крафта"), RecipeIconSize);
    private readonly TreeView tree = new TreeView
    {
        Dock = DockStyle.Fill, ShowNodeToolTips = true, AccessibleName = Ui.T("Ингредиенты рецепта")
    };
    private readonly TextBox ingredientPrice = new TextBox
    {
        Visible = false, TabStop = false, AccessibleName = Ui.T("Цена покупки ингредиента за штуку")
    };
    private TreeNode editingIngredient;
    private readonly PriceGrid shopping = NewPriceGrid(Ui.T("Список покупок"), MaterialIconSize);
    private readonly Label shoppingTotal = new Label
    {
        Name = "ShoppingTotal", Dock = DockStyle.Bottom, Height = 36, Padding = new Padding(6, 0, 6, 0),
        TextAlign = ContentAlignment.MiddleLeft, BackColor = SystemColors.ControlLight,
        Text = Ui.T("Итого: ") + "—"
    };
    private readonly NumericUpDown quantity = new NumericUpDown
    {
        Minimum = 1, Maximum = 1000000, Value = 1, ThousandsSeparator = true, Width = 112,
        AccessibleName = Ui.T("Сколько нужно получить")
    };
    private readonly Label summary = new Label { AutoSize = true, Margin = new Padding(8, 5, 0, 0) };
    private readonly Button copy = new Button { Text = Ui.T("Копировать"), AutoSize = true };
    private string shoppingText = "";

    public CraftingPanel(CraftBook book, string category, string statePath, Func<string, long?> buyPrice,
        Func<string, decimal?> sellPrice, Func<string, long?, bool> saveBuyPrice, Func<CraftRecipe, long?, bool> saveSellPrice,
        Func<string, Image> itemIcon, Dictionary<string, string> armorFamilies = null)
    {
        this.book = book;
        this.itemIcon = itemIcon;
        this.armorFamilies = armorFamilies;
        groupByGrade = category != null;
        availableRecipes = book.Recipes.Where(recipe => recipe.category == category).ToArray();
        this.statePath = statePath;
        this.buyPrice = buyPrice;
        this.sellPrice = sellPrice;
        this.saveBuyPrice = saveBuyPrice;
        this.saveSellPrice = saveSellPrice;
        state = CraftState.Read(statePath);
        quantity.Value = Math.Max(quantity.Minimum, Math.Min(quantity.Maximum, state.quantity));
        Dock = DockStyle.Fill;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, category == null ? 25 : 31));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, category == null ? 44 : 38));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 31));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var batch = new FlowLayoutPanel { Dock = DockStyle.Fill };
        batch.Controls.Add(new Label { Text = Ui.T("Нужно получить"), AutoSize = true, Margin = new Padding(3, 5, 5, 0) });
        batch.Controls.Add(quantity);
        batch.Controls.Add(summary);
        layout.Controls.Add(batch, 0, 0);
        layout.SetColumnSpan(batch, 3);

        var recipeGroup = Group(Ui.T("Предмет"), recipes);
        AddNameColumn(recipes, Ui.T("Результат"));
        AddPriceColumn(recipes, Ui.T("Продажа/шт."), 105, false);
        if (category != null)
        {
            recipeGroup.Controls.Add(showFullChance);
            showFullChance.CheckedChanged += (sender, e) => Search(currentQuery);
            recipes.Columns[0].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            recipes.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
            AddPriceColumn(recipes, Ui.T("Шанс"), 61, true);
            recipes.Columns[2].DisplayIndex = 1;
            recipes.CellToolTipTextNeeded += (sender, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < shownRecipes.Length)
                {
                    var row = shownRecipes[e.RowIndex];
                    e.ToolTipText = row.Recipe == null ? HeadingText(row) : row.Recipe.DisplayName;
                }
            };
        }
        recipes.CellFormatting += FormatRecipeRow;
        recipes.CellPainting += PaintRecipeIcon;
        recipes.CellValueNeeded += ShowRecipe;
        ConfigureEditor(recipes, 1, CommitSalePrice);
        var treeGroup = Group(Ui.T("Рецепт"), tree);
        ConfigureIngredientEditor();
        var shoppingGroup = Group(Ui.T("Купить, если всё крафтить"), shopping);
        var copyBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 35 };
        copyBar.Controls.Add(copy);
        shoppingGroup.Controls.Add(shoppingTotal);
        shoppingGroup.Controls.Add(copyBar);
        AddNameColumn(shopping, Ui.T("Материал"));
        shopping.Columns[0].DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        shopping.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
        AddPriceColumn(shopping, Ui.T("На партию"), 88, true);
        AddPriceColumn(shopping, Ui.T("Цена/шт."), 105, false);
        shopping.CellValueNeeded += ShowMaterial;
        shopping.CellFormatting += (sender, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < materials.Count)
                e.CellStyle.Padding = new Padding(TableIconLeft + MaterialIconSize + TableIconTextGap, 0, 0, 0);
        };
        shopping.CellPainting += (sender, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < materials.Count)
                PaintTableIcon(e, materials[e.RowIndex].Key, MaterialIconSize);
        };
        shopping.CellToolTipTextNeeded += ShowMaterialCalculation;
        ConfigureEditor(shopping, 2, CommitPrice);
        layout.Controls.Add(recipeGroup, 0, 1);
        layout.Controls.Add(treeGroup, 1, 1);
        layout.Controls.Add(shoppingGroup, 2, 1);
        Controls.Add(layout);

        recipes.CurrentCellChanged += (sender, e) =>
        {
            if (!fillingRecipes && SelectedRecipe() != displayedRecipe && FinishEdit()) RenderRecipe();
        };
        quantity.ValueChanged += (sender, e) => { if (FinishEdit()) RenderRecipe(); };
        copy.Click += (sender, e) =>
        {
            if (shoppingText.Length == 0) return;
            try { Clipboard.SetText(shoppingText); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(this, Ui.T("Буфер обмена занят. Попробуйте ещё раз."), Ui.T("Крафт"));
            }
        };
    }

    private void ConfigureIngredientEditor()
    {
        tree.Controls.Add(ingredientPrice);
        Tracker.AttachPriceEditor(ingredientPrice);
        tree.NodeMouseDoubleClick += (sender, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node.Bounds.Contains(e.Location)) BeginIngredientEdit(e.Node);
        };
        tree.KeyDown += (sender, e) =>
        {
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.F2) && BeginIngredientEdit(tree.SelectedNode))
                e.SuppressKeyPress = true;
        };
        tree.BeforeSelect += (sender, e) => e.Cancel = !FinishIngredientEdit();
        ingredientPrice.Validating += (sender, e) => e.Cancel = !CommitIngredientPrice();
        ingredientPrice.Validated += (sender, e) => CloseIngredientEditor();
        ingredientPrice.KeyDown += (sender, e) =>
        {
            if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape) return;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape) CloseIngredientEditor();
            else if (!FinishIngredientEdit()) return;
            tree.Focus();
        };
    }

    internal bool BeginIngredientEdit(TreeNode node)
    {
        var line = node == null ? null : node.Tag as IngredientLine;
        if (line == null || line.Ingredient.id == "57" || !FinishEdit()) return false;
        node.EnsureVisible();
        Rectangle bounds = node.Bounds;
        int start = bounds.Left + TextRenderer.MeasureText(IngredientPrefix(line), tree.Font).Width;
        int width = Math.Min(126, tree.ClientSize.Width);
        ingredientPrice.SetBounds(Math.Max(0, Math.Min(start, tree.ClientSize.Width - width)),
            Math.Max(0, bounds.Top - 2), width, ingredientPrice.Height);
        var price = buyPrice(line.Ingredient.id);
        ingredientPrice.Text = price.HasValue ? Count(price.Value) : "";
        editingIngredient = node;
        ingredientPrice.BackColor = SystemColors.Window;
        ingredientPrice.Show();
        ingredientPrice.BringToFront();
        ingredientPrice.Focus();
        ingredientPrice.SelectAll();
        return true;
    }

    private bool CommitIngredientPrice()
    {
        if (editingIngredient == null) return true;
        long? price;
        if (!Store.TryPrice(ingredientPrice.Text, out price))
        {
            ingredientPrice.BackColor = Color.MistyRose;
            return false;
        }
        var line = (IngredientLine)editingIngredient.Tag;
        return ChangePurchasePrice(line.Ingredient.id, price);
    }

    private bool FinishIngredientEdit()
    {
        if (!CommitIngredientPrice()) return false;
        if (editingIngredient != null) CloseIngredientEditor();
        return true;
    }

    private void CloseIngredientEditor()
    {
        editingIngredient = null;
        ingredientPrice.Hide();
    }

    private static PriceGrid NewPriceGrid(string name, int iconSize)
    {
        var grid = new PriceGrid
        {
            Dock = DockStyle.Fill, VirtualMode = true, AccessibleName = name,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            RowHeadersVisible = false, MultiSelect = false, BackgroundColor = SystemColors.Window
        };
        grid.RowTemplate.MinimumHeight = iconSize + 4;
        return grid;
    }

    private static void AddNameColumn(DataGridView grid, string title)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 80, ReadOnly = true
        });
    }

    private static void AddPriceColumn(DataGridView grid, string title, int width, bool readOnly)
    {
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, Width = width, ReadOnly = readOnly,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
        });
    }

    private static void ConfigureEditor(PriceGrid grid, int column, Func<int, string, bool> commit)
    {
        grid.EditingControlShowing += Tracker.AttachPriceEditor;
        grid.CellValidating += (sender, e) =>
        {
            if (e.ColumnIndex == column && grid.IsCurrentCellInEditMode)
                e.Cancel = !commit(e.RowIndex, Convert.ToString(e.FormattedValue));
        };
        grid.CellEndEdit += (sender, e) => grid.Rows[e.RowIndex].Cells[e.ColumnIndex].ErrorText = "";
        grid.EnterPressed = () =>
        {
            if (grid.CurrentRow == null) return;
            if (grid.IsCurrentCellInEditMode) { FinishGridEdit(grid, commit); return; }
            if (grid.CurrentRow.Cells[column].ReadOnly) return;
            grid.CurrentCell = grid.CurrentRow.Cells[column];
            grid.BeginEdit(true);
        };
    }

    private static GroupBox Group(string title, Control child)
    {
        var group = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(6) };
        group.Controls.Add(child);
        return group;
    }

    public void Search(string query)
    {
        if (!FinishEdit()) return;
        currentQuery = query;
        var selected = SelectedRecipe() ?? book.FindVariant(state.recipeId ?? "");
        fillingRecipes = true;
        try
        {
            recipes.RowCount = 0;
            shownRecipes = RecipeRows(query.Trim()).ToArray();
            recipes.RowCount = shownRecipes.Length;
            for (int index = 0; index < shownRecipes.Length; index++)
                if (shownRecipes[index].Recipe == null) recipes.Rows[index].ReadOnly = true;
            int row = Array.FindIndex(shownRecipes, entry => entry.Recipe != null && entry.Recipe == selected);
            if (row < 0 && selected != null)
                row = Array.FindIndex(shownRecipes, entry => entry.Recipe != null && entry.Recipe.id == selected.id);
            if (row < 0) row = Array.FindIndex(shownRecipes, entry => entry.Recipe != null);
            if (row >= 0) recipes.CurrentCell = recipes.Rows[row].Cells[0];
        }
        finally { fillingRecipes = false; }
        RenderRecipe();
    }

    private IEnumerable<RecipeListRow> RecipeRows(string query)
    {
        var visibleRecipes = !groupByGrade || showFullChance.Checked ? availableRecipes :
            availableRecipes.GroupBy(recipe => recipe.id).SelectMany(group =>
                group.Any(recipe => recipe.chance == 60) ? group.Where(recipe => recipe.chance == 60) : group).ToArray();
        var matches = visibleRecipes.Where(recipe => book.Matches(recipe, query) ||
            (ArmorFamily(recipe) ?? "").IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)
            .OrderBy(recipe => recipe.name).ThenByDescending(recipe => recipe.chance);
        if (!groupByGrade)
        {
            foreach (var recipe in matches) yield return new RecipeListRow { Recipe = recipe };
            yield break;
        }
        foreach (var grade in matches.GroupBy(recipe => recipe.grade).OrderBy(group =>
        {
            int index = Array.IndexOf(GradeOrder, group.Key);
            return index < 0 ? GradeOrder.Length : index;
        }))
        {
            yield return new RecipeListRow { Heading = grade.Key ?? "—" };
            if (armorFamilies == null)
            {
                foreach (var recipe in grade) yield return new RecipeListRow { Recipe = recipe };
                continue;
            }
            foreach (var family in grade.GroupBy(ArmorFamily).OrderBy(group => group.Key == null)
                .ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                yield return new RecipeListRow { Heading = family.Key, IsFamilyHeading = true };
                foreach (var recipe in family) yield return new RecipeListRow { Recipe = recipe };
            }
        }
    }

    private string ArmorFamily(CraftRecipe recipe)
    {
        string family;
        return armorFamilies != null && armorFamilies.TryGetValue(recipe.id, out family) ? family : null;
    }

    private static string HeadingText(RecipeListRow row)
    {
        return row.IsFamilyHeading ? row.Heading ?? Ui.T("Без комплекта") : Ui.T("Грейд ") + row.Heading;
    }

    public void RefreshLanguage()
    {
        recipes.Invalidate();
        shopping.Invalidate();
        if (displayedRecipe == null)
        {
            shoppingTotal.Text = Ui.T("Итого: ") + "—";
            return;
        }
        tree.BeginUpdate();
        try
        {
            foreach (TreeNode root in tree.Nodes) RefreshIngredientPrices(root);
            UpdateSummary(displayedRecipe);
        }
        finally { tree.EndUpdate(); }
    }

    private CraftRecipe SelectedRecipe()
    {
        return recipes.CurrentRow == null ? null : shownRecipes[recipes.CurrentRow.Index].Recipe ?? displayedRecipe;
    }

    private void RenderRecipe()
    {
        var recipe = SelectedRecipe();
        bool newTree = recipe != displayedRecipe || tree.Nodes.Count == 0;
        if (newTree) tree.Nodes.Clear();
        shopping.RowCount = 0;
        materials.Clear();
        summary.Text = "";
        shoppingTotal.Text = Ui.T("Итого: ") + "—";
        copy.Enabled = false;
        shoppingText = "";
        displayedRecipe = recipe;
        RememberState(recipe);
        if (recipe == null) return;

        long crafts = recipe.Batches((long)quantity.Value);
        var root = newTree ? tree.Nodes.Add("") : tree.Nodes[0];
        tree.BeginUpdate();
        try
        {
            UpdateIngredients(root, recipe, crafts);
            if (newTree) root.Expand();
        }
        finally { tree.EndUpdate(); }

        materials = book.ShoppingList(recipe, (long)quantity.Value)
            .OrderBy(item => book.IngredientName(item.Key)).ToList();
        perCraft = book.ShoppingList(recipe, recipe.output);
        shopping.RowCount = materials.Count;
        for (int row = 0; row < materials.Count; row++)
            if (materials[row].Key == "57") shopping.Rows[row].ReadOnly = true;
        UpdateSummary(recipe);
        shoppingText = String.Join(Environment.NewLine, materials.Select(item => book.IngredientName(item.Key) + " × " + Count(item.Value)));
        copy.Enabled = materials.Count != 0;
    }

    private void ShowRecipe(object sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= shownRecipes.Length) return;
        var row = shownRecipes[e.RowIndex];
        var recipe = row.Recipe;
        if (recipe == null)
        {
            if (e.ColumnIndex == 0) e.Value = HeadingText(row);
            return;
        }
        if (e.ColumnIndex == 0) e.Value = recipe.name;
        else if (e.ColumnIndex == 2) e.Value = recipe.chance + "%";
        else
        {
            var price = sellPrice(recipe.id);
            e.Value = price.HasValue ? Count(price.Value) : "";
        }
    }

    private void FormatRecipeRow(object sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= shownRecipes.Length) return;
        var row = shownRecipes[e.RowIndex];
        if (row.Recipe == null)
        {
            e.CellStyle.BackColor = row.IsFamilyHeading ? SystemColors.Control : SystemColors.ControlLight;
            e.CellStyle.ForeColor = SystemColors.ControlText;
            if (row.IsFamilyHeading && e.ColumnIndex == 0) e.CellStyle.Padding = new Padding(9, 0, 0, 0);
        }
        else if (e.ColumnIndex == 0)
            e.CellStyle.Padding = new Padding(RecipeIconLeft + RecipeIconSize + TableIconTextGap, 0, 0, 0);
    }

    private int RecipeIconLeft { get { return TableIconLeft + (armorFamilies == null ? 0 : ArmorItemIndent); } }

    private void PaintRecipeIcon(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex != 0 || e.RowIndex < 0 || e.RowIndex >= shownRecipes.Length) return;
        var recipe = shownRecipes[e.RowIndex].Recipe;
        if (recipe != null) PaintTableIcon(e, recipe.id, RecipeIconSize, RecipeIconLeft);
    }

    private void PaintTableIcon(DataGridViewCellPaintingEventArgs e, string id, int size, int left = TableIconLeft)
    {
        var icon = itemIcon(id);
        if (icon == null) return;
        e.Paint(e.ClipBounds, e.PaintParts);
        int top = e.CellBounds.Top + (e.CellBounds.Height - size) / 2;
        var clip = e.Graphics.Save();
        try
        {
            e.Graphics.SetClip(e.CellBounds, System.Drawing.Drawing2D.CombineMode.Intersect);
            e.Graphics.DrawImage(icon, new Rectangle(e.CellBounds.Left + left, top, size, size));
        }
        finally { e.Graphics.Restore(clip); }
        e.Handled = true;
    }

    private void ShowMaterialCalculation(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
    {
        if (e.ColumnIndex != 1 || e.RowIndex < 0 || e.RowIndex >= materials.Count || displayedRecipe == null) return;
        var item = materials[e.RowIndex];
        long units;
        long crafts = displayedRecipe.Batches((long)quantity.Value);
        if (perCraft.TryGetValue(item.Key, out units) && (decimal)units * crafts == item.Value)
            e.ToolTipText = Count(units) + Ui.T(" на 1 крафт × ") + Count(crafts) + " = " + Count(item.Value);
    }

    private void UpdateSummary(CraftRecipe recipe)
    {
        long crafts = recipe.Batches((long)quantity.Value);
        long result = crafts * recipe.output;
        decimal? unitSale = sellPrice(recipe.id);
        string revenue = unitSale.HasValue ? Count(unitSale.Value * result) + Ui.T(" аден") : "—";
        tree.Nodes[0].Text = recipe.DisplayName + " × " + Count(result) + Ui.T("  │  Продажа: ") +
            (unitSale.HasValue ? Count(unitSale.Value) + Ui.T(" аден/шт.") : "—");
        bool partial;
        var total = CalculatePurchaseCost(materials, out partial);
        string cost = FormatPurchaseCost(total, partial);
        shoppingTotal.Text = Ui.T("Итого: ") + cost;
        string chance = recipe.chance == 100 ? "" : Ui.T("   •   Шанс: ") + recipe.chance + "%";
        string outputLabel = recipe.chance == 100 ? Ui.T("Выход: ") : Ui.T("Макс. выход: ");
        string revenueLabel = recipe.chance == 100 ? Ui.T("Выручка: ") : Ui.T("Макс. выручка: ");
        summary.Text = Ui.T("Крафтов: ") + Count(crafts) + chance + "   •   " + outputLabel + Count(result) +
            "   •   " + revenueLabel + revenue +
            Ui.T("   •   Затраты: ") + cost;
    }

    private decimal? CalculatePurchaseCost(ICollection<KeyValuePair<string, long>> rows, out bool partial)
    {
        int known = 0;
        decimal total = 0;
        foreach (var row in rows)
        {
            var price = buyPrice(row.Key);
            if (!price.HasValue) continue;
            known++;
            total += (decimal)price.Value * row.Value;
        }
        partial = known > 0 && known < rows.Count;
        return known == 0 ? (decimal?)null : total;
    }

    private static string FormatPurchaseCost(decimal? total, bool partial)
    {
        if (!total.HasValue) return "—";
        return Count(total.Value) + Ui.T(" аден") + (partial ? Ui.T(" (неполная сумма)") : "");
    }

    private void ShowMaterial(object sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= materials.Count) return;
        var item = materials[e.RowIndex];
        if (e.ColumnIndex == 0) e.Value = book.IngredientName(item.Key);
        else if (e.ColumnIndex == 1) e.Value = Count(item.Value);
        else
        {
            var price = buyPrice(item.Key);
            e.Value = price.HasValue ? Count(price.Value) : "";
        }
    }

    public bool FinishEdit()
    {
        return FinishIngredientEdit() && FinishGridEdit(recipes, CommitSalePrice) && FinishGridEdit(shopping, CommitPrice);
    }

    private static bool FinishGridEdit(PriceGrid grid, Func<int, string, bool> commit)
    {
        var editor = grid.EditingControl as TextBox;
        if (grid.IsCurrentCellInEditMode && editor != null &&
            !commit(grid.CurrentCell.RowIndex, editor.Text)) return false;
        return grid.EndEdit();
    }

    private bool CommitSalePrice(int row, string text)
    {
        var recipe = shownRecipes[row].Recipe;
        if (recipe == null) return true;
        var cell = recipes.Rows[row].Cells[1];
        var displayed = sellPrice(recipe.id);
        cell.ErrorText = "";
        if (displayed.HasValue && text == Count(displayed.Value)) return true;
        long? price;
        if (!Store.TryPrice(text, out price))
        {
            cell.ErrorText = Ui.T("Введите целое неотрицательное число или оставьте поле пустым.");
            return false;
        }
        if (!saveSellPrice(recipe, price)) return false;
        recipes.InvalidateCell(1, row);
        if (displayedRecipe == recipe) UpdateSummary(recipe);
        return true;
    }

    private bool CommitPrice(int row, string text)
    {
        var cell = shopping.Rows[row].Cells[2];
        long? price;
        if (!Store.TryPrice(text, out price))
        {
            cell.ErrorText = Ui.T("Введите целое неотрицательное число или оставьте поле пустым.");
            return false;
        }
        cell.ErrorText = "";
        return ChangePurchasePrice(materials[row].Key, price);
    }

    private bool ChangePurchasePrice(string id, long? price)
    {
        if (buyPrice(id) == price) return true;
        if (!saveBuyPrice(id, price)) return false;
        int shoppingRow = materials.FindIndex(item => item.Key == id);
        if (shoppingRow >= 0) shopping.InvalidateCell(2, shoppingRow);
        foreach (TreeNode root in tree.Nodes) RefreshIngredientPrices(root);
        var recipe = SelectedRecipe();
        if (recipe != null) UpdateSummary(recipe);
        return true;
    }

    private void RememberState(CraftRecipe recipe)
    {
        string id = recipe == null ? state.recipeId : recipe.Key;
        int count = (int)quantity.Value;
        if (state.recipeId == id && state.quantity == count) return;
        var next = new CraftState { recipeId = id, quantity = count };
        try
        {
            Store.WriteAtomic(statePath, writer => writer.WriteLine(new JavaScriptSerializer().Serialize(next)));
            state = next;
        }
        catch (IOException error) { ShowStateError(error); }
        catch (UnauthorizedAccessException error) { ShowStateError(error); }
    }

    private void ShowStateError(Exception error)
    {
        MessageBox.Show(this, Ui.T("Не удалось сохранить состояние крафта.") + Environment.NewLine + error.Message, Ui.T("Крафт"));
    }

    private void UpdateIngredients(TreeNode parent, CraftRecipe recipe, long crafts)
    {
        for (int index = 0; index < recipe.ingredients.Length; index++)
        {
            var ingredient = recipe.ingredients[index];
            long needed = checked(ingredient.count * crafts);
            var node = index < parent.Nodes.Count ? parent.Nodes[index] : parent.Nodes.Add("");
            node.Tag = new IngredientLine { Ingredient = ingredient, Quantity = needed };
            ShowIngredientPrice(node);
            var child = book.Find(ingredient.id);
            if (child != null) UpdateIngredients(node, child, child.Batches(needed));
        }
    }

    private void RefreshIngredientPrices(TreeNode node)
    {
        if (node.Tag is IngredientLine) ShowIngredientPrice(node);
        foreach (TreeNode child in node.Nodes) RefreshIngredientPrices(child);
    }

    private void ShowIngredientPrice(TreeNode node)
    {
        var line = (IngredientLine)node.Tag;
        var price = buyPrice(line.Ingredient.id);
        string total = price.HasValue ? Count((decimal)price.Value * line.Quantity) + Ui.T(" аден") : "—";
        node.Text = IngredientPrefix(line) + (price.HasValue
            ? Count(price.Value) + Ui.T(" аден/шт.  │  Итого: ") + total
            : Ui.T("Цена за шт. —"));
        string details = Ui.T("Купить ") + Count(line.Quantity) + Ui.T(" шт.: ") + total;
        var recipe = book.Find(line.Ingredient.id);
        if (recipe != null)
        {
            bool partial;
            var cost = CalculatePurchaseCost(book.ShoppingList(recipe, line.Quantity), out partial);
            details += Environment.NewLine + Ui.T("Скрафтить из базовых материалов: ") + FormatPurchaseCost(cost, partial);
        }
        node.ToolTipText = details;
    }

    private static string IngredientPrefix(IngredientLine line)
    {
        return line.Ingredient.name + Ui.T("  ·  Нужно ") + Count(line.Quantity) + Ui.T(" шт.  │  ");
    }

    private static string Count(decimal value) { return value.ToString("N0", CountFormat); }
}
