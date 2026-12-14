using System.Collections.ObjectModel;
using Npgsql;

namespace SystemTracker.Infrastructure;

public static class Ui
{
    private static readonly Dictionary<string, string> Constraints = new()
    {
        ["hw_installed_range"] = "Дата установки не может быть раньше 01.01.2000.",
        ["hw_warranty_range"] = "Срок гарантии слишком большой (не более 30 лет).",
        ["hw_price_range"] = "Цена должна быть не больше 10 000 000 руб.",
        ["hw_text_clean"] = "Модель, серийный номер или характеристики содержат недопустимые символы.",
        ["hw_vendor_clean"] = "Наименование производителя содержит недопустимые символы.",
        ["inc_text_range"] = "Текст инцидента слишком длинный или содержит недопустимые символы.",
        ["mr_notes_range"] = "Примечание слишком длинное (не более 1000 символов).",
        ["admin_name_clean"] = "ФИО содержит недопустимые символы.",
    };

    public static string Error(Exception ex)
    {
        if (ex is not PostgresException pg) return ex.Message.Replace("\r", "").Split('\n')[0];
        if (pg.ConstraintName is not null && Constraints.TryGetValue(pg.ConstraintName, out var text)) return text;
        return pg.SqlState switch
        {
            "23505" when pg.ConstraintName is not null => "Такая запись уже существует.",
            "23503" when pg.ConstraintName is not null => "Запись связана с другими данными: операция невозможна.",
            "23502" when pg.ColumnName is not null => "Не заполнено обязательное поле.",
            "22001" => "Слишком длинное значение в одном из полей.",
            "22003" => "Число вне допустимого диапазона.",
            "22007" or "22008" => "Неверная дата.",
            "22P02" => "Значение имеет неверный формат.",
            "23514" when pg.ConstraintName is not null => "Введённые данные не прошли проверку базы данных.",
            "42501" => "Недостаточно прав для этой операции.",
            _ => pg.MessageText,
        };
    }

    public static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> src)
    {
        target.Clear();
        foreach (var i in src) target.Add(i);
    }
}
