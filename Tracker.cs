using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public sealed class Item
{
    public string id { get; set; }
    public string name { get; set; }
    public long? price { get; set; }
    public long? sellPrice { get; set; }
    public long? buy3 { get; set; }
    public long? sell3 { get; set; }
    public long? buy6 { get; set; }
    public long? sell6 { get; set; }
    public int npcSell { get; set; }
    public int enchantRank { get; set; }
    public string equipment { get; set; }
    public string grade { get; set; }
    public int tier { get; set; }
    public string[] parts { get; set; }
    public string[] partIds { get; set; }
    public string icon { get; set; }
    public string mapping { get; set; }
    public string wiki { get; set; }
    public string updated { get; set; }

    public Item Copy() { return (Item)MemberwiseClone(); }
}

internal static class Store
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    private static readonly Regex WikiLink = new Regex(@"\Ahttps://mw2\.wiki/lu4(?:-gamma)?/item/([0-9]+)(?:-[^/?#\s]+)?\z");

    public static List<Item> Read(string path, bool userData)
    {
        if (!File.Exists(path)) return new List<Item>();
        try
        {
            var document = Json.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            object payload;
            if (document == null || !document.TryGetValue("items", out payload))
                throw new InvalidDataException(Ui.T("Ожидается поле items."));

            var keyed = payload as Dictionary<string, object>;
            var array = payload as object[];
            if (keyed == null && array == null) throw new InvalidDataException(Ui.T("Поле items должно быть массивом или объектом."));

            var rows = new List<Item>();
            var ids = new HashSet<string>();
            var entries = keyed ?? array.Select((value, index) => new { value, index })
                .ToDictionary(row => row.index.ToString(CultureInfo.InvariantCulture), row => row.value);
            foreach (var entry in entries)
            {
                var fields = entry.Value as Dictionary<string, object>;
                if (fields == null) throw new InvalidDataException(Ui.T("Ожидается объект предмета."));
                foreach (string key in new[] { "price", "sellPrice", "buy3", "sell3", "buy6", "sell6" })
                    ValidateStoredPrice(fields, key);

                var item = Json.ConvertToType<Item>(fields);
                item.id = NormalizeId(keyed == null ? item.id : entry.Key, userData);
                if ((item.id.Length != 0 && !ids.Add(item.id)) ||
                    (userData && String.IsNullOrWhiteSpace(item.name)))
                    throw new InvalidDataException(Ui.T("Пустое название или повторяющийся Item ID ") + item.id);
                rows.Add(item);
            }
            return rows;
        }
        catch (Exception error)
        {
            throw new InvalidDataException(Ui.T("Ошибка чтения ") + path + Environment.NewLine + error.Message, error);
        }
    }

    private static void ValidateStoredPrice(Dictionary<string, object> fields, string key)
    {
        object value;
        if (fields.TryGetValue(key, out value) && value != null &&
            (!(value is int || value is long) || Convert.ToInt64(value) < 0))
            throw new InvalidDataException(Ui.T("Цена должна быть целым неотрицательным числом."));
    }

    public static string NormalizeId(string value, bool allowEmpty)
    {
        value = (value ?? "").Trim();
        if (allowEmpty && value.Length == 0) return "";
        if (Regex.IsMatch(value, @"\Aset-(ng|d|c|b|a|s|s80|s84)-(magic|light|heavy)-[a-z0-9-]+\z")) return value;
        long number;
        if (!Regex.IsMatch(value, @"\A[0-9]+\z") || !long.TryParse(value, out number) || number <= 0)
            throw new InvalidDataException(Ui.T("Item ID должен быть положительным целым числом."));
        return number.ToString(CultureInfo.InvariantCulture);
    }

    public static bool IsWiki(Item item)
    {
        if (String.IsNullOrWhiteSpace(item.name) || String.IsNullOrEmpty(item.id)) return false;
        if (item.id.StartsWith("set-", StringComparison.Ordinal))
            return item.equipment == "armor" && item.wiki == "https://mw2.wiki/lu4-gamma/posts/post/803-all-armor-and-sets";
        return WikiLink.Match(item.wiki ?? "").Groups[1].Value == item.id;
    }

    public static bool TryPrice(string value, out long? price)
    {
        price = null;
        value = Regex.Replace(value ?? "", @"[\s_]", "");
        if (value.Length == 0) return true;
        long amount;
        if (!Regex.IsMatch(value, @"\A[0-9]+\z") || !long.TryParse(value, out amount)) return false;
        price = amount;
        return true;
    }

    public static void Write(string path, IEnumerable<Item> items)
    {
        WriteAtomic(path, writer =>
        {
            writer.WriteLine("{");
            writer.WriteLine("  \"items\": [");
            writer.WriteLine(String.Join("," + Environment.NewLine, items.Select(item => "    " + Json.Serialize(item))));
            writer.WriteLine("  ]");
            writer.WriteLine("}");
        }, path + ".bak");
    }

    public static void WriteAtomic(string path, Action<TextWriter> write, string backup = null)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true))
                    write(writer);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, backup, true);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

internal sealed class IconLibrary : IDisposable
{
    private readonly string folder;
    private readonly Dictionary<string, Image> cache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
    public readonly Bitmap Empty = new Bitmap(32, 32);
    public readonly string[] Names;

    public IconLibrary(string folder)
    {
        this.folder = folder;
        Names = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png")
            .Select(Path.GetFileName).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0];
    }

    public Image Load(string file)
    {
        if (String.IsNullOrEmpty(file) || !Regex.IsMatch(file, @"\A[\w.-]+\.png\z", RegexOptions.IgnoreCase)) return Empty;
        Image image;
        if (cache.TryGetValue(file, out image)) return image;
        try
        {
            using (var original = Image.FromFile(Path.Combine(folder, file), true))
                image = new Bitmap(original, 32, 32);
        }
        catch (ArgumentException) { image = Empty; }
        // GDI+ also reports invalid image data as OutOfMemoryException.
        catch (OutOfMemoryException) { image = Empty; }
        catch (IOException) { image = Empty; }
        catch (UnauthorizedAccessException) { image = Empty; }
        catch (System.Runtime.InteropServices.ExternalException) { image = Empty; }
        return cache[file] = image;
    }

    public void Dispose()
    {
        foreach (var image in cache.Values) if (image != Empty) image.Dispose();
        Empty.Dispose();
    }
}

internal sealed class PriceGrid : DataGridView
{
    public Action EnterPressed { get; set; }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData != Keys.Enter || EnterPressed == null) return base.ProcessDialogKey(keyData);
        EnterPressed();
        return true;
    }

    protected override bool ProcessDataGridViewKey(KeyEventArgs e)
    {
        if (e.KeyData != Keys.Enter || EnterPressed == null) return base.ProcessDataGridViewKey(e);
        EnterPressed();
        return true;
    }
}

internal sealed class Tracker : Form
{
    private enum Category { Resources, Crystals, Enhancements, Weapons, Armor, CraftItems }
    private const int FirstPriceColumn = 2;
    private const int GradeColumn = 8;
    private const int TierColumn = 9;
    private const int CraftSection = 0;
    private const int TradingSection = 1;
    private static readonly string[] Grades = { "NG", "D", "C", "B", "A", "S", "S80", "S84" };
    private static readonly NumberFormatInfo PriceFormat = new NumberFormatInfo { NumberGroupSeparator = " ", NumberGroupSizes = new[] { 3 } };

    private readonly string pricePath;
    private readonly IconLibrary icons;
    private readonly Dictionary<string, Item> catalog;
    private readonly Dictionary<string, Item> mappings;
    private List<Item> tracked;
    private List<Item> visible = new List<Item>();
    private readonly PriceGrid grid = NewGrid();
    private readonly TabControl sections = new TabControl { Dock = DockStyle.Fill };
    private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
    private readonly TextBox search = new TextBox { Width = 260, AccessibleName = Ui.T("Название или Item ID") };
    private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 28, Padding = new Padding(10, 5, 0, 0) };
    private int sort = -1;
    private bool descending;
    private int shownMarketCount;
    private int totalMarketCount;

    public Tracker(string root, IconLibrary icons)
    {
        Ui.Load(root);
        this.icons = icons;
        pricePath = Path.Combine(root, "prices.json");
        var book = new CraftBook(Path.Combine(root, "crafting.json"));
        catalog = Store.Read(Path.Combine(root, "catalog.json"), false)
            .Concat(Store.Read(Path.Combine(root, "equipment.json"), false))
            .Where(Store.IsWiki).ToDictionary(item => item.id);
        foreach (var item in book.TradeItems())
        {
            if (catalog.ContainsKey(item.id)) continue;
            item.equipment = "craft-item";
            catalog.Add(item.id, item);
        }
        mappings = Store.Read(Path.Combine(root, "icon_mapping.json"), false).ToDictionary(item => item.id);
        foreach (var item in Store.Read(Path.Combine(root, "craft_icons.json"), false))
        {
            Item previous;
            if (!mappings.TryGetValue(item.id, out previous) || previous.mapping == "missing")
                mappings[item.id] = item;
        }
        tracked = Store.Read(pricePath, true);

        Text = "LU4 Market Tracker";
        Font = new Font("Segoe UI", 10);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1150, 665);
        MinimumSize = new Size(620, 420);
        var toolbar = new Panel { Name = "Toolbar", Dock = DockStyle.Top, Height = 46, Padding = new Padding(0, 0, 9, 0) };
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(9, 7, 0, 0) };
        filters.Controls.Add(new Label
        {
            Text = Ui.T("Название или Item ID"), Width = Ui.MaxTextWidth("Название или Item ID", Font),
            Height = 23, Margin = new Padding(3, 6, 7, 0)
        });
        search.Margin = new Padding(3, 3, 14, 3);
        filters.Controls.Add(search);
        var stayOnTop = new CheckBox
        {
            Text = Ui.T("Поверх окон"), Width = Ui.MaxTextWidth("Поверх окон", Font) + 22,
            Checked = true, Margin = new Padding(3, 3, 3, 3)
        };
        TopMost = stayOnTop.Checked;
        stayOnTop.CheckedChanged += (sender, e) => TopMost = stayOnTop.Checked;
        filters.Controls.Add(stayOnTop);
        var transparent = new CheckBox
        {
            Text = Ui.T("Прозрачность 25%"), Width = Ui.MaxTextWidth("Прозрачность 25%", Font) + 22,
            Margin = new Padding(8, 3, 3, 3)
        };
        transparent.CheckedChanged += (sender, e) => Opacity = transparent.Checked ? 0.75 : 1.0;
        filters.Controls.Add(transparent);
        var language = new ComboBox
        {
            AccessibleName = Ui.T("Язык интерфейса"), DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 96, Location = new Point(10, 10)
        };
        language.Items.AddRange(new[] { "Русский", "English" });
        language.SelectedIndex = Ui.IsEnglish ? 1 : 0;
        var languageSlot = new Panel { Dock = DockStyle.Right, Width = 106 };
        languageSlot.Controls.Add(language);
        toolbar.Controls.Add(filters);
        toolbar.Controls.Add(languageSlot);
        Action fitFilters = () =>
        {
            int labelWidth = filters.Controls.Cast<Control>().Where(control => control != search)
                .Sum(control => control.Width + control.Margin.Horizontal);
            int available = filters.ClientSize.Width - filters.Padding.Horizontal - labelWidth - search.Margin.Horizontal;
            toolbar.Height = available < 100 ? 75 : 46;
            search.Width = Math.Max(100, Math.Min(260, available));
        };
        filters.ClientSizeChanged += (sender, e) => fitFilters();
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(9, 3, 0, 0) };
        AddButton(actions, Ui.T("Иконки"), SelectIcon);
        AddButton(actions, "Wiki", OpenWiki);

        AddColumn(grid, "ID", 82);
        var name = AddColumn(grid, Ui.T("Название"), 280);
        name.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        name.DefaultCellStyle.Padding = new Padding(43, 0, 0, 0);
        AddColumn(grid, Ui.T("Покупаю"), 155).ReadOnly = false;
        AddColumn(grid, Ui.T("Продаю"), 155).ReadOnly = false;
        AddColumn(grid, Ui.T("Покупаю +3"), 110).ReadOnly = false;
        AddColumn(grid, Ui.T("Продаю +3"), 110).ReadOnly = false;
        AddColumn(grid, Ui.T("Покупаю +6"), 110).ReadOnly = false;
        AddColumn(grid, Ui.T("Продаю +6"), 110).ReadOnly = false;
        var gradeColumn = AddColumn(grid, Ui.T("Грейд"), 67);
        var tierColumn = AddColumn(grid, Ui.T("Тир"), 50);
        gradeColumn.DisplayIndex = FirstPriceColumn;
        tierColumn.DisplayIndex = FirstPriceColumn + 1;
        for (int index = FirstPriceColumn; index < GradeColumn; index++)
            grid.Columns[index].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        grid.CellPainting += PaintIcon;
        grid.CellFormatting += FormatArmorRow;
        grid.CellToolTipTextNeeded += (sender, e) =>
        {
            if (e.ColumnIndex != 1 || e.RowIndex < 0 || e.RowIndex >= visible.Count) return;
            var parts = catalog[visible[e.RowIndex].id].parts;
            if (parts != null) e.ToolTipText = String.Join(Environment.NewLine, parts);
        };
        grid.RowTemplate.Height = 38;
        grid.CellValueNeeded += ShowCell;
        grid.EditingControlShowing += AttachPriceEditor;
        grid.CellValidating += ValidatePrice;
        grid.CellEndEdit += (sender, e) => grid.Rows[e.RowIndex].Cells[e.ColumnIndex].ErrorText = "";
        grid.ColumnHeaderMouseClick += (sender, e) =>
        {
            if (!FinishEdit()) return;
            descending = sort == e.ColumnIndex ? !descending : e.ColumnIndex >= GradeColumn;
            sort = e.ColumnIndex;
            RefreshRows();
        };
        grid.EnterPressed = () =>
        {
            if (grid.CurrentRow == null) return;
            if (grid.IsCurrentCellInEditMode) { FinishEdit(); return; }
            if (grid.CurrentCell.ReadOnly) grid.CurrentCell = grid.CurrentRow.Cells[2];
            grid.BeginEdit(true);
        };
        tabs.TabPages.Add(Ui.T("Ресурсы"));
        tabs.TabPages.Add(Ui.T("Кристаллы"));
        tabs.TabPages.Add(Ui.T("Улучшения"));
        tabs.TabPages.Add(Ui.T("Оружие"));
        tabs.TabPages.Add(Ui.T("Броня"));
        tabs.TabPages.Add(Ui.T("Предметы крафта"));
        var craftTabs = new TabControl { Dock = DockStyle.Fill };
        var craftPanels = new[]
        {
            new CraftingPanel(book, null, Path.Combine(root, "craft_state.json"),
                CraftPurchasePrice, CraftSalePrice, SaveCraftPurchasePrice, SaveCraftSalePrice, CraftIcon),
            new CraftingPanel(book, "armor", Path.Combine(root, "craft_armor_state.json"),
                CraftPurchasePrice, CraftSalePrice, SaveCraftPurchasePrice, SaveCraftSalePrice, CraftIcon,
                BuildArmorFamilies(book, catalog)),
            new CraftingPanel(book, "weapon", Path.Combine(root, "craft_weapon_state.json"),
                CraftPurchasePrice, CraftSalePrice, SaveCraftPurchasePrice, SaveCraftSalePrice, CraftIcon)
        };
        craftTabs.TabPages.Add(Ui.T("Ресурсы"));
        craftTabs.TabPages.Add(Ui.T("Броня"));
        craftTabs.TabPages.Add(Ui.T("Оружие"));
        for (int index = 0; index < craftPanels.Length; index++) craftTabs.TabPages[index].Controls.Add(craftPanels[index]);
        craftTabs.SelectedIndex = 0;
        sections.TabPages.Add(Ui.T("Крафт"));
        sections.TabPages.Add(Ui.T("Трейдинг"));
        sections.TabPages[CraftSection].Controls.Add(craftTabs);
        sections.TabPages[TradingSection].Controls.Add(tabs);
        FixTabWidths(sections);
        FixTabWidths(craftTabs);
        FixTabWidths(tabs);
        sections.SelectedIndex = TradingSection;
        Func<CraftingPanel> activeCraft = () => craftPanels[craftTabs.SelectedIndex];
        Func<bool> finishCurrent = () => sections.SelectedIndex == CraftSection ? activeCraft().FinishEdit() : FinishEdit();
        FormClosing += (sender, e) => e.Cancel = !finishCurrent();
        search.TextChanged += (sender, e) =>
        {
            if (sections.SelectedIndex == CraftSection) activeCraft().Search(search.Text);
            else if (FinishEdit()) RefreshRows();
        };
        Action<TabPage> showMarket = page =>
        {
            page.Controls.Add(grid);
            page.Controls.Add(status);
            page.Controls.Add(actions);
        };
        tabs.SelectedIndex = 0;
        showMarket(tabs.TabPages[0]);
        tabs.Selecting += (sender, e) => e.Cancel = !FinishEdit();
        tabs.SelectedIndexChanged += (sender, e) =>
        {
            if (tabs.SelectedTab == null) return;
            sort = -1;
            descending = false;
            showMarket(tabs.SelectedTab);
            ConfigureColumns();
            RefreshRows();
        };
        sections.Selecting += (sender, e) => e.Cancel = !finishCurrent();
        sections.SelectedIndexChanged += (sender, e) =>
        {
            if (sections.SelectedIndex == CraftSection) activeCraft().Search(search.Text);
            else if (sections.SelectedIndex == TradingSection) RefreshRows();
        };
        craftTabs.Selecting += (sender, e) => e.Cancel = !activeCraft().FinishEdit();
        craftTabs.SelectedIndexChanged += (sender, e) =>
        {
            if (craftTabs.SelectedIndex >= 0) activeCraft().Search(search.Text);
        };
        language.SelectedIndexChanged += (sender, e) =>
        {
            bool english = language.SelectedIndex == 1;
            if (english == Ui.IsEnglish) return;
            if (!finishCurrent())
            {
                language.SelectedIndex = Ui.IsEnglish ? 1 : 0;
                return;
            }
            try { Ui.Save(root, english); }
            catch (Exception error)
            {
                language.SelectedIndex = Ui.IsEnglish ? 1 : 0;
                ShowError(Ui.T("Не удалось сохранить язык интерфейса.") + Environment.NewLine + error.Message);
                return;
            }
            Ui.Apply(this);
            ConfigureColumns();
            if (sections.SelectedIndex == CraftSection) activeCraft().RefreshLanguage();
            else
            {
                UpdateMarketStatus();
                grid.Invalidate();
            }
        };
        Controls.Add(sections);
        Controls.Add(toolbar);
        Ui.Apply(this);
        fitFilters();
        ConfigureColumns();
        RefreshRows();
    }

    private void FixTabWidths(TabControl control)
    {
        control.SizeMode = TabSizeMode.Fixed;
        int width = control.TabPages.Cast<TabPage>().Max(page => Ui.MaxTextWidth(page.Text, Font)) + 16;
        control.ItemSize = new Size(width, control.ItemSize.Height);
    }

    internal static Dictionary<string, string> BuildArmorFamilies(CraftBook book, Dictionary<string, Item> catalog)
    {
        var membership = catalog.Values.Where(set => set.equipment == "armor" && set.partIds != null)
            .SelectMany(set => set.partIds.Select(id => new
            {
                Id = id,
                Family = Regex.Replace(set.name, @" Set \((Robe|Light|Heavy)\)$", "")
            }))
            .GroupBy(part => part.Id).ToDictionary(group => group.Key, group => group.Select(part => part.Family).Distinct().ToArray());
        var partsBySlug = catalog.Values.Where(item => item.equipment == "armor-part" && membership.ContainsKey(item.id))
            .GroupBy(item => item.grade + ":" + ArmorPartSlug(item.wiki))
            .ToDictionary(group => group.Key, group => group.SelectMany(item => membership[item.id]).Distinct().ToArray());
        var families = new Dictionary<string, string>();
        foreach (var recipe in book.Recipes.Where(row => row.category == "armor"))
        {
            string[] candidates;
            if (!membership.TryGetValue(recipe.id, out candidates))
                partsBySlug.TryGetValue(recipe.grade + ":" + ArmorPartSlug(recipe.resultWiki), out candidates);
            if (candidates != null && candidates.Length == 1) families[recipe.id] = candidates[0];
        }
        return families;
    }

    private static string ArmorPartSlug(string wiki)
    {
        if (String.IsNullOrEmpty(wiki)) return "";
        var slug = wiki.Substring(wiki.LastIndexOf('/') + 1);
        return Regex.Replace(slug, @"^[0-9]+-(sealed-)?", "");
    }


    private void ConfigureColumns()
    {
        bool equipment = tabs.SelectedIndex == (int)Category.Weapons || tabs.SelectedIndex == (int)Category.Armor;
        grid.Columns[FirstPriceColumn].HeaderText = equipment ? Ui.T("Покупаю +0") : Ui.T("Покупаю");
        grid.Columns[FirstPriceColumn + 1].HeaderText = equipment ? Ui.T("Продаю +0") : Ui.T("Продаю");
        for (int index = FirstPriceColumn + 2; index <= TierColumn; index++)
            grid.Columns[index].Visible = equipment;
        grid.Columns[FirstPriceColumn].Width = equipment ? 110 : 155;
        grid.Columns[FirstPriceColumn + 1].Width = equipment ? 110 : 155;
    }

    private long? CraftPurchasePrice(string id)
    {
        if (id == "57") return 1;
        var item = tracked.FirstOrDefault(row => row.id == id);
        return item == null ? null : item.price;
    }

    private bool SaveCraftPurchasePrice(string id, long? price)
    {
        return SaveCraftPrice(id, price, false, null);
    }

    private bool SaveCraftSalePrice(CraftRecipe recipe, long? price)
    {
        return SaveCraftPrice(recipe.id, price, true, recipe.name);
    }

    private bool SaveCraftPrice(string id, long? price, bool sale, string name)
    {
        var current = tracked.FirstOrDefault(row => row.id == id);
        if (current == null && !catalog.TryGetValue(id, out current))
            current = new Item { id = id, name = name };
        if ((sale ? current.sellPrice : current.price) == price) return true;
        var edited = current.Copy();
        if (sale) edited.sellPrice = price;
        else edited.price = price;
        edited.updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        return Save(current, edited);
    }

    private decimal? CraftSalePrice(string id)
    {
        var item = tracked.FirstOrDefault(row => row.id == id);
        return item == null ? null : DisplayedPrice(item, FirstPriceColumn + 1);
    }

    private static PriceGrid NewGrid()
    {
        return new PriceGrid
        {
            Dock = DockStyle.Fill, VirtualMode = true, MultiSelect = false, RowHeadersVisible = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None
        };
    }

    private static DataGridViewColumn AddColumn(DataGridView target, string title, int width)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = title, Width = width, ReadOnly = true, SortMode = DataGridViewColumnSortMode.Programmatic
        };
        target.Columns.Add(column);
        return column;
    }

    private static void AddButton(Control container, string title, Action action)
    {
        var button = new Button { Text = title, AutoSize = true, Height = 29 };
        button.Click += (sender, e) => action();
        container.Controls.Add(button);
    }

    private Item Selected { get { return grid.CurrentRow == null ? null : visible[grid.CurrentRow.Index]; } }

    private static Category CategoryOf(Item item)
    {
        if (item.equipment == "weapon") return Category.Weapons;
        if (item.equipment == "armor" || item.equipment == "armor-part") return Category.Armor;
        if (item.equipment == "craft-item") return Category.CraftItems;
        long id = long.Parse(item.id, CultureInfo.InvariantCulture);
        if (id >= 1458 && id <= 1462) return Category.Crystals;
        if (item.enchantRank > 0 || (id >= 2130 && id <= 2134)) return Category.Enhancements;
        return Category.Resources;
    }

    private static long DefaultRank(Item item)
    {
        if (item.id == "4037") return long.MaxValue;
        if (item.enchantRank > 0) return item.enchantRank;
        var category = CategoryOf(item);
        if (category == Category.Weapons || category == Category.Armor) return GradeRank(item);
        if (category == Category.CraftItems) return 0;
        if (category == Category.Resources) return item.npcSell;
        long id = long.Parse(item.id, CultureInfo.InvariantCulture);
        // Reserve the lowest rank in each grade for the gemstone.
        return category == Category.Crystals ? id : (id - 2129) * 10;
    }

    private static int GradeRank(Item item) { return Array.IndexOf(Grades, item.grade); }

    private Item SavedOrCatalog(string id, Dictionary<string, Item> saved)
    {
        Item entry;
        return saved.TryGetValue(id, out entry) ? entry : catalog[id];
    }

    private static bool Matches(Item item, string query)
    {
        return item.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            item.name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }

    private void RefreshRows(Item selected = null)
    {
        if (sections.SelectedIndex != TradingSection) return;
        selected = selected ?? Selected;
        var category = (Category)tabs.SelectedIndex;
        var items = catalog.Values.Where(item => CategoryOf(item) == category && item.equipment != "armor-part").ToList();
        var saved = tracked.Where(item => item.id.Length != 0).ToDictionary(item => item.id);
        IEnumerable<Item> rows = items.Select(item => SavedOrCatalog(item.id, saved));
        string query = search.Text.Trim();
        rows = rows.Where(item => Matches(item, query) ||
            (catalog[item.id].partIds != null &&
                catalog[item.id].partIds.Any(id => Matches(SavedOrCatalog(id, saved), query))));
        switch (sort)
        {
            case 0: rows = rows.OrderBy(item => item.id.Length).ThenBy(item => item.id, StringComparer.Ordinal); break;
            case 1: rows = rows.OrderBy(item => item.name, StringComparer.CurrentCultureIgnoreCase); break;
            case GradeColumn: rows = rows.OrderBy(item => GradeRank(catalog[item.id]))
                .ThenBy(item => catalog[item.id].tier).ThenBy(item => item.name); break;
            case TierColumn: rows = rows.OrderBy(item => catalog[item.id].tier)
                .ThenBy(item => GradeRank(catalog[item.id])).ThenBy(item => item.name); break;
            case 2: case 3: case 4: case 5: case 6: case 7:
                rows = rows.OrderBy(item => DisplayedPrice(item, sort)).ThenBy(item => item.name); break;
            default: rows = rows.OrderByDescending(item => DefaultRank(catalog[item.id]))
                .ThenByDescending(item => catalog[item.id].tier)
                .ThenBy(item => item.name, StringComparer.CurrentCultureIgnoreCase); break;
        }
        if (descending) rows = rows.Reverse();
        var roots = rows.ToList();
        var next = new List<Item>();
        foreach (Item root in roots)
        {
            next.Add(root);
            if (catalog[root.id].partIds != null)
                next.AddRange(catalog[root.id].partIds.Select(id => SavedOrCatalog(id, saved)));
        }
        grid.RowCount = 0;
        visible = next;
        grid.RowCount = visible.Count;
        foreach (DataGridViewColumn column in grid.Columns)
            column.HeaderCell.SortGlyphDirection = column.Index == sort
                ? (descending ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
        if (selected != null)
        {
            int index = visible.FindIndex(item => item == selected || (item.id.Length != 0 && item.id == selected.id));
            if (index >= 0) grid.CurrentCell = grid.Rows[index].Cells[1];
        }
        shownMarketCount = roots.Count;
        totalMarketCount = items.Count;
        UpdateMarketStatus();
    }

    private void UpdateMarketStatus()
    {
        string countLabel = tabs.SelectedIndex == (int)Category.Armor ? Ui.T("Комплекты") : Ui.T("Предметы");
        status.Text = String.Format(Ui.T("{0}: {1} из {2}     •     Адены     •     Наценка по умолчанию: 10%"),
            countLabel, shownMarketCount, totalMarketCount);
    }

    private Item Mapping(Item item)
    {
        if (item.mapping == "user-confirmed" && icons.Load(item.icon) != icons.Empty) return item;
        Item match;
        if (mappings.TryGetValue(item.id, out match)) return match;
        return item;
    }

    private Image CraftIcon(string id)
    {
        var item = tracked.FirstOrDefault(row => row.id == id);
        if (item == null && !catalog.TryGetValue(id, out item)) mappings.TryGetValue(id, out item);
        if (item == null) return null;
        var image = icons.Load(Mapping(item).icon);
        return image == icons.Empty ? null : image;
    }

    private void PaintIcon(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 1 || e.RowIndex >= visible.Count) return;
        e.Paint(e.ClipBounds, e.PaintParts);
        Item item = visible[e.RowIndex];
        string kind = catalog[item.id].equipment;
        Image icon = icons.Load(Mapping(item).icon);
        int indent = kind == "armor-part" ? 20 : 0;
        int size = kind == "craft-item" ? 18 : 32;
        var bounds = new Rectangle(e.CellBounds.Left + 5 + indent, e.CellBounds.Top + (e.CellBounds.Height - size) / 2, size, size);
        if (size == 32) e.Graphics.DrawImageUnscaled(icon, bounds.Location);
        else e.Graphics.DrawImage(icon, bounds);
        e.Handled = true;
    }

    private void FormatArmorRow(object sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= visible.Count) return;
        string kind = catalog[visible[e.RowIndex].id].equipment;
        if (kind == "armor") e.CellStyle.BackColor = SystemColors.ControlLight;
        if (kind == "armor-part" && e.ColumnIndex == 1) e.CellStyle.Padding = new Padding(63, 0, 0, 0);
        if (kind == "craft-item" && e.ColumnIndex == 1) e.CellStyle.Padding = new Padding(25, 0, 0, 0);
    }

    private static long? StoredPrice(Item item, int column)
    {
        switch (column)
        {
            case 2: return item.price;
            case 3: return item.sellPrice;
            case 4: return item.buy3;
            case 5: return item.sell3;
            case 6: return item.buy6;
            case 7: return item.sell6;
            default: throw new ArgumentOutOfRangeException("column");
        }
    }

    private static decimal? DisplayedPrice(Item item, int column)
    {
        long? price = StoredPrice(item, column);
        if (price.HasValue || column % 2 == 0) return price;
        long? purchase = StoredPrice(item, column - 1);
        return purchase.HasValue ? (decimal?)Decimal.Ceiling(purchase.Value * 1.10m) : null;
    }

    private static string FormatPrice(decimal? price)
    {
        return price.HasValue ? price.Value.ToString("N0", PriceFormat) : "";
    }

    internal static void AttachPriceEditor(object sender, DataGridViewEditingControlShowingEventArgs e)
    {
        AttachPriceEditor(e.Control as TextBox);
    }

    internal static void AttachPriceEditor(TextBox editor)
    {
        if (editor == null) return;
        editor.TextChanged -= FormatPriceInput;
        editor.TextChanged += FormatPriceInput;
        editor.KeyDown -= SkipPriceSeparator;
        editor.KeyDown += SkipPriceSeparator;
    }

    private static void FormatPriceInput(object sender, EventArgs e)
    {
        var editor = (TextBox)sender;
        string text = editor.Text;
        string digits = Regex.Replace(text, @"[\s_]", "");
        if (!Regex.IsMatch(digits, @"\A[0-9]*\z")) return;

        var grouped = new StringBuilder();
        for (int index = 0; index < digits.Length; index++)
        {
            if (index > 0 && (digits.Length - index) % 3 == 0) grouped.Append(' ');
            grouped.Append(digits[index]);
        }
        string formatted = grouped.ToString();
        if (formatted == text) return;

        int selectionStart = editor.SelectionStart;
        int selectionEnd = selectionStart + editor.SelectionLength;
        int leftDigits = text.Take(selectionStart).Count(Char.IsDigit);
        int rightDigits = leftDigits + text.Skip(selectionStart).Take(selectionEnd - selectionStart).Count(Char.IsDigit);
        int start = PositionAfterDigits(formatted, leftDigits);
        int end = PositionAfterDigits(formatted, rightDigits);
        editor.Text = formatted;
        editor.Select(start, end - start);
    }

    private static int PositionAfterDigits(string formatted, int digits)
    {
        int position = 0;
        while (digits > 0 && position < formatted.Length)
            if (Char.IsDigit(formatted[position++])) digits--;
        return position;
    }

    private static void SkipPriceSeparator(object sender, KeyEventArgs e)
    {
        var editor = (TextBox)sender;
        if (editor.SelectionLength != 0 || e.Modifiers != Keys.None) return;
        int caret = editor.SelectionStart;
        if (e.KeyCode == Keys.Back && caret > 0 && editor.Text[caret - 1] == ' ')
            editor.SelectionStart = caret - 1;
        if (e.KeyCode == Keys.Delete && caret < editor.TextLength && editor.Text[caret] == ' ')
            editor.SelectionStart = caret + 1;
    }

    private void ShowCell(object sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex >= visible.Count) return;
        Item item = visible[e.RowIndex];
        switch (e.ColumnIndex)
        {
            case 0: e.Value = catalog[item.id].equipment == "armor" ? "—" : item.id; break;
            case 1: e.Value = catalog[item.id].equipment == "armor" ? Ui.T("СЕТ · ") + item.name : item.name; break;
            case GradeColumn: e.Value = catalog[item.id].grade; break;
            case TierColumn:
                int tier = catalog[item.id].tier;
                e.Value = tier > 0 ? "T" + tier : "";
                break;
            default: e.Value = FormatPrice(DisplayedPrice(item, e.ColumnIndex)); break;
        }
    }

    internal bool FinishEdit()
    {
        var editor = grid.EditingControl as TextBox;
        if (grid.IsCurrentCellInEditMode && editor != null &&
            !CommitPrice(grid.CurrentCell.RowIndex, grid.CurrentCell.ColumnIndex, editor.Text))
            return false;
        return grid.EndEdit();
    }

    private void ValidatePrice(object sender, DataGridViewCellValidatingEventArgs e)
    {
        if (e.ColumnIndex >= FirstPriceColumn && e.ColumnIndex < GradeColumn && grid.IsCurrentCellInEditMode)
            e.Cancel = !CommitPrice(e.RowIndex, e.ColumnIndex, Convert.ToString(e.FormattedValue));
    }

    private bool CommitPrice(int index, int column, string text)
    {
        Item item = visible[index];
        var cell = grid.Rows[index].Cells[column];
        cell.ErrorText = "";
        long? previous = StoredPrice(item, column);
        if (column % 2 == 1 && !previous.HasValue && text == FormatPrice(DisplayedPrice(item, column))) return true;

        long? price;
        if (!Store.TryPrice(text, out price))
        {
            cell.ErrorText = Ui.T("Введите целое неотрицательное число или оставьте поле пустым.");
            return false;
        }
        if (previous == price) return true;
        Item edited = item.Copy();
        switch (column)
        {
            case 2: edited.price = price; break;
            case 3: edited.sellPrice = price; break;
            case 4: edited.buy3 = price; break;
            case 5: edited.sell3 = price; break;
            case 6: edited.buy6 = price; break;
            case 7: edited.sell6 = price; break;
        }
        edited.updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        if (!Save(item, edited)) return false;
        int saleColumn = column % 2 == 0 ? column + 1 : column;
        for (int row = 0; row < visible.Count; row++)
        {
            if (visible[row].id != edited.id) continue;
            visible[row] = edited;
            grid.InvalidateCell(column, row);
            if (saleColumn != column) grid.InvalidateCell(saleColumn, row);
        }
        if (sort >= FirstPriceColumn && sort < GradeColumn)
            BeginInvoke(new Action(() => { if (!IsDisposed && !grid.IsCurrentCellInEditMode) RefreshRows(edited); }));
        return true;
    }

    private bool Save(Item previous, Item edited)
    {
        var next = new List<Item>(tracked);
        int index = next.IndexOf(previous);
        if (edited == null) next.RemoveAt(index);
        else if (index >= 0) next[index] = edited;
        else next.Add(edited);
        try { Store.Write(pricePath, next); }
        catch (Exception error) { ShowError(error.Message); return false; }
        tracked = next;
        return true;
    }

    private void ShowError(string message)
    {
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void OpenWiki()
    {
        Item item = Selected;
        Item wikiItem;
        if (item == null || (!catalog.TryGetValue(item.id, out wikiItem) && !Store.IsWiki(wikiItem = item))) return;
        try { Process.Start(new ProcessStartInfo(wikiItem.wiki) { UseShellExecute = true }); }
        catch (Exception error) { ShowError(error.Message); }
    }

    private void SelectIcon()
    {
        if (!FinishEdit()) return;
        Item item = Selected;
        using (var dialog = new Form { Text = item == null ? Ui.T("Каталог иконок") : Ui.T("Иконка · ") + item.name, Font = Font,
            StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(630, 550) })
        {
            var filter = new TextBox { Dock = DockStyle.Top, AccessibleName = Ui.T("Имя текстуры") };
            var gallery = NewGrid();
            gallery.ReadOnly = true;
            gallery.RowTemplate.Height = 38;
            gallery.Columns.Add(new DataGridViewImageColumn { Width = 50 });
            AddColumn(gallery, Ui.T("Имя текстуры"), 400).AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            string[] files = icons.Names;
            gallery.RowCount = files.Length;
            gallery.CellValueNeeded += (sender, e) =>
            {
                if (e.RowIndex < files.Length)
                    e.Value = e.ColumnIndex == 0 ? (object)icons.Load(files[e.RowIndex]) : files[e.RowIndex];
            };
            filter.TextChanged += (sender, e) =>
            {
                gallery.RowCount = 0;
                files = icons.Names.Where(file => file.IndexOf(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                gallery.RowCount = files.Length;
            };
            Action accept = () =>
            {
                if (item == null || gallery.CurrentRow == null) return;
                string file = files[gallery.CurrentRow.Index];
                if (icons.Load(file) == icons.Empty) { ShowError(Ui.T("Файл иконки отсутствует или повреждён.")); return; }
                Item edited = item.Copy();
                edited.icon = file;
                edited.mapping = "user-confirmed";
                if (Save(item, edited)) { dialog.Close(); RefreshRows(edited); }
            };
            var button = new Button { Text = Ui.T("Привязать вручную"), Dock = DockStyle.Bottom, Height = 32, Enabled = item != null };
            button.Click += (sender, e) => accept();
            gallery.CellDoubleClick += (sender, e) => { if (e.RowIndex >= 0) accept(); };
            dialog.Controls.Add(gallery);
            dialog.Controls.Add(button);
            dialog.Controls.Add(filter);
            dialog.ActiveControl = filter;
            dialog.ShowDialog(this);
        }
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        Ui.Load(root);
        try
        {
            if (args.Contains("--self-test")) { SelfTest.Run(root); return 0; }
            string lockName = "LU4MarketTracker-" + Convert.ToBase64String(
                System.Security.Cryptography.SHA256.Create().ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant())));
            using (var mutex = new Mutex(false, lockName.Replace('/', '_')))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired) { MessageBox.Show(Ui.T("Трекер уже запущен из этой папки.")); return 0; }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    using (var icons = new IconLibrary(Path.Combine(root, "icons")))
                    using (var iconStream = typeof(Program).Assembly.GetManifestResourceStream("LU4MarketTracker.AppIcon"))
                    using (var appIcon = new Icon(iconStream))
                    using (var window = new Tracker(root, icons))
                    {
                        window.Icon = appIcon;
                        if (args.Contains("--smoke-test"))
                            window.Shown += (sender, e) => window.BeginInvoke(new Action(window.Close));
                        Application.Run(window);
                    }
                    return 0;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
        catch (Exception error)
        {
            string log = Path.Combine(root, "startup-error.log");
            try { File.WriteAllText(log, error.ToString(), Encoding.UTF8); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (!args.Contains("--self-test") && !args.Contains("--smoke-test"))
                MessageBox.Show(error.Message + Environment.NewLine + Ui.T("Диагностика: startup-error.log"),
                    "LU4 Market Tracker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}





