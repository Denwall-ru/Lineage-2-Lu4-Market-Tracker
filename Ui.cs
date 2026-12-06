using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class Ui
{
    private const string LanguageFile = "interface_language.txt";
    private static readonly Dictionary<string, string> English = new Dictionary<string, string>
    {
        { "Крафт", "Crafting" },
        { "Трейдинг", "Trading" },
        { "Ресурсы", "Resources" },
        { "Кристаллы", "Crystals" },
        { "Улучшения", "Upgrades" },
        { "Оружие", "Weapons" },
        { "Броня", "Armor" },
        { "Предметы крафта", "Crafting Items" },
        { "Название или Item ID", "Name or Item ID" },
        { "Поверх окон", "Always on Top" },
        { "Прозрачность 25%", "25% Transparency" },
        { "Язык интерфейса", "Interface language" },
        { "Иконки", "Icons" },
        { "Название", "Name" },
        { "Покупаю", "Buy" },
        { "Продаю", "Sell" },
        { "Покупаю +0", "Buy +0" },
        { "Продаю +0", "Sell +0" },
        { "Покупаю +3", "Buy +3" },
        { "Продаю +3", "Sell +3" },
        { "Покупаю +6", "Buy +6" },
        { "Продаю +6", "Sell +6" },
        { "Грейд", "Grade" },
        { "Тир", "Tier" },
        { "Комплекты", "Sets" },
        { "Предметы", "Items" },
        { "СЕТ · ", "SET · " },
        { "{0}: {1} из {2}     •     Адены     •     Наценка по умолчанию: 10%", "{0}: {1} of {2}     •     Adena     •     Default markup: 10%" },
        { "Каталог иконок", "Icon Catalog" },
        { "Иконка · ", "Icon · " },
        { "Имя текстуры", "Texture Name" },
        { "Файл иконки отсутствует или повреждён.", "The icon file is missing or damaged." },
        { "Привязать вручную", "Assign Icon" },
        { "Трекер уже запущен из этой папки.", "The tracker is already running from this folder." },
        { "Диагностика: startup-error.log", "Error log: startup-error.log" },
        { "Показывать рецепты 100%", "Show 100% Recipes" },
        { "Результат крафта", "Crafting Result" },
        { "Ингредиенты рецепта", "Recipe Ingredients" },
        { "Цена покупки ингредиента за штуку", "Ingredient buy price per unit" },
        { "Список покупок", "Shopping List" },
        { "Сколько нужно получить", "Target quantity" },
        { "Копировать", "Copy" },
        { "Нужно получить", "Target Quantity" },
        { "Предмет", "Item" },
        { "Результат", "Result" },
        { "Продажа/шт.", "Sell / Unit" },
        { "Шанс", "Chance" },
        { "Рецепт", "Recipe" },
        { "Купить, если всё крафтить", "Buy for Crafting from Base Materials" },
        { "Материал", "Material" },
        { "На партию", "Per Batch" },
        { "Цена/шт.", "Price / Unit" },
        { "Грейд ", "Grade " },
        { "Без комплекта", "No Set" },
        { "Итого: ", "Total: " },
        { " на 1 крафт × ", " per craft × " },
        { " аден", " adena" },
        { "  │  Продажа: ", "  │  Sell: " },
        { " аден/шт.", " adena/unit" },
        { "   •   Шанс: ", "   •   Chance: " },
        { "Выход: ", "Output: " },
        { "Макс. выход: ", "Max Output: " },
        { "Выручка: ", "Revenue: " },
        { "Макс. выручка: ", "Max Revenue: " },
        { "Крафтов: ", "Crafts: " },
        { "   •   Затраты: ", "   •   Cost: " },
        { " (неполная сумма)", " (partial total)" },
        { " аден/шт.  │  Итого: ", " adena/unit  │  Total: " },
        { "Цена за шт. —", "Unit price —" },
        { "Купить ", "Buy " },
        { " шт.: ", " units: " },
        { "Скрафтить из базовых материалов: ", "Craft from base materials: " },
        { "  ·  Нужно ", "  ·  Need " },
        { " шт.  │  ", " units  │  " },
        { "Буфер обмена занят. Попробуйте ещё раз.", "The clipboard is busy. Please try again." },
        { "Введите целое неотрицательное число или оставьте поле пустым.", "Enter a nonnegative whole number or leave the field blank." },
        { "Не удалось сохранить состояние крафта.", "Could not save crafting settings." },
        { "Не удалось сохранить язык интерфейса.", "Could not save the interface language." },
        { "Некорректные рецепты в ", "Invalid recipes in " },
        { "Циклический рецепт: ", "Circular recipe: " },
        { "Ожидается поле items.", "Expected the items field." },
        { "Поле items должно быть массивом или объектом.", "The items field must be an array or an object." },
        { "Ожидается объект предмета.", "Expected an item object." },
        { "Пустое название или повторяющийся Item ID ", "Empty name or duplicate Item ID " },
        { "Ошибка чтения ", "Could not read " },
        { "Цена должна быть целым неотрицательным числом.", "The price must be a nonnegative whole number." },
        { "Item ID должен быть положительным целым числом.", "Item ID must be a positive whole number." },
    };

    private static readonly Dictionary<string, string> Russian =
        English.ToDictionary(pair => pair.Value, pair => pair.Key);

    public static bool IsEnglish { get; private set; }

    public static void Load(string root)
    {
        IsEnglish = false;
        try
        {
            string path = Path.Combine(root, LanguageFile);
            if (File.Exists(path)) IsEnglish = File.ReadAllText(path).Trim() == "en";
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Save(string root, bool english)
    {
        Store.WriteAtomic(Path.Combine(root, LanguageFile), writer => writer.WriteLine(english ? "en" : "ru"));
        IsEnglish = english;
    }

    public static string T(string text)
    {
        string translation;
        return (IsEnglish ? English : Russian).TryGetValue(text, out translation) ? translation : text;
    }

    public static int MaxTextWidth(string text, Font font)
    {
        string other;
        if (!English.TryGetValue(text, out other) && !Russian.TryGetValue(text, out other)) other = text;
        return Math.Max(TextRenderer.MeasureText(text, font).Width, TextRenderer.MeasureText(other, font).Width);
    }

    public static void Apply(Control control)
    {
        if (!(control is TextBoxBase) && !(control is UpDownBase) && !(control is ComboBox))
        {
            string text = T(control.Text);
            if (text != control.Text) control.Text = text;
        }
        if (control.AccessibleName != null) control.AccessibleName = T(control.AccessibleName);
        var grid = control as DataGridView;
        if (grid != null)
            foreach (DataGridViewColumn column in grid.Columns) column.HeaderText = T(column.HeaderText);
        foreach (Control child in control.Controls) Apply(child);
    }
}
