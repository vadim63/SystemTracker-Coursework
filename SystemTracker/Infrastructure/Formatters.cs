using System.Globalization;

namespace SystemTracker.Infrastructure;

public static class Fmt
{
    public static readonly CultureInfo Ru = new("ru-RU");

    public static string Percent(double v) => v.ToString("0.0", Ru) + " %";

    public static string Mb(double mb) =>
        mb >= 1024 ? (mb / 1024).ToString("0.00", Ru) + " ГБ" : mb.ToString("0.0", Ru) + " МБ";

    public static string Gb(double gb) =>
        gb >= 1024 ? (gb / 1024).ToString("0.00", Ru) + " ТБ" : gb.ToString("0.0", Ru) + " ГБ";

    public static string Rate(double kbps) =>
        kbps >= 1024 ? (kbps / 1024).ToString("0.0", Ru) + " МБ/с" : kbps.ToString("0", Ru) + " КБ/с";

    public static string Time(DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Ru);

    public static string Duration(int seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours} ч {t.Minutes} мин" :
               t.TotalMinutes >= 1 ? $"{t.Minutes} мин {t.Seconds} с" : $"{t.Seconds} с";
    }

    public static DateTime ToUtc(DateTime local) =>
        DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
}
