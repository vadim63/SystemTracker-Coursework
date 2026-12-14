using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SystemTracker.Infrastructure;

public sealed class Input
{
    public static readonly Regex LoginPattern = new(@"^[A-Za-z0-9_.-]{3,40}$", RegexOptions.Compiled);
    public static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    public static readonly Regex NamePattern = new(@"^[A-Za-zА-Яа-яЁё][A-Za-zА-Яа-яЁё .'-]*$", RegexOptions.Compiled);
    public static readonly Regex SerialPattern = new(@"^[A-Za-z0-9][A-Za-z0-9./_ -]*$", RegexOptions.Compiled);

    public string? Error { get; private set; }
    public bool Ok => Error is null;

    public void Fail(string message) => Error ??= message;

    public string Text(string? value, string field, int max, int min = 1, bool multiline = false)
    {
        var s = Clean(value, multiline);
        if (s.Length == 0) Fail($"Заполните поле «{field}».");
        else if (s.Length < min) Fail($"Поле «{field}» должно содержать не менее {min} символов.");
        else if (s.Length > max) Fail($"Поле «{field}» должно содержать не более {max} символов.");
        return s;
    }

    public string? Optional(string? value, string field, int max, bool multiline = false)
    {
        var s = Clean(value, multiline);
        if (s.Length == 0) return null;
        if (s.Length > max) Fail($"Поле «{field}» должно содержать не более {max} символов.");
        return s;
    }

    public string Pattern(string? value, string field, int max, Regex pattern, string hint)
    {
        var s = Text(value, field, max);
        if (s.Length > 0 && s.Length <= max && !pattern.IsMatch(s)) Fail($"Поле «{field}»: {hint}.");
        return s;
    }

    public string? OptionalPattern(string? value, string field, int max, Regex pattern, string hint)
    {
        var s = Optional(value, field, max);
        if (s is not null && s.Length <= max && !pattern.IsMatch(s)) Fail($"Поле «{field}»: {hint}.");
        return s;
    }

    public string OneOf(string? value, string field, params string[] allowed)
    {
        if (value is null || Array.IndexOf(allowed, value) < 0) Fail($"Выберите значение в поле «{field}» из списка.");
        return value ?? "";
    }

    public int Int(int value, string field, int min, int max)
    {
        if (value < min || value > max) Fail($"Поле «{field}»: целое число от {min} до {max}.");
        return value;
    }

    public decimal? Money(string? value, string field, decimal max)
    {
        var s = Clean(value, false).Replace(" ", "").Replace(',', '.');
        if (s.Length == 0) return null;
        if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)
            || d < 0 || d > max || decimal.Round(d, 2) != d)
        {
            Fail($"Поле «{field}»: число от 0 до {max.ToString("N0", Fmt.Ru)} не более чем с двумя знаками после запятой.");
            return null;
        }
        return d;
    }

    public double? Number(string? value, string field, double min, double max)
    {
        var s = Clean(value, false).Replace(" ", "").Replace(',', '.');
        if (s.Length == 0) return null;
        if (!double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)
            || double.IsNaN(d) || d < min || d > max)
        {
            Fail($"Поле «{field}»: число от {min} до {max}.");
            return null;
        }
        return d;
    }

    public DateTime? Date(DateTime? value, string field, DateTime min, DateTime max, bool required)
    {
        if (value is null)
        {
            if (required) Fail($"Укажите дату в поле «{field}».");
            return null;
        }
        var d = value.Value.Date;
        if (d < min.Date || d > max.Date)
            Fail($"Поле «{field}»: дата должна быть в пределах с {min:dd.MM.yyyy} по {max:dd.MM.yyyy}.");
        return d;
    }

    public static string Clean(string? value, bool multiline)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch == '\n' && multiline) sb.Append('\n');
            else if (ch is '\t' or '\r' or '\n') sb.Append(' ');
            else if (!char.IsControl(ch) && !char.IsSurrogate(ch) && ch != '�') sb.Append(ch);
        }
        var s = Regex.Replace(sb.ToString(), "[ ]{2,}", " ");
        if (multiline) s = Regex.Replace(s, "\n{3,}", "\n\n");
        return s.Trim();
    }
}
