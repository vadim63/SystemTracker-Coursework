using SystemTracker.Infrastructure;

namespace SystemTracker.Models;

public sealed class LookupItem
{
    public int Id { get; init; }
    public string Code { get; init; } = "";
    public string Title { get; init; } = "";
    public override string ToString() => Title;
}

public sealed class ExpiringRow
{
    public string Kind { get; init; } = "";
    public string ObjectName { get; init; } = "";
    public DateTime ExpiresOn { get; init; }
    public int DaysLeft { get; init; }
    public string ExpiresText => ExpiresOn.ToString("dd.MM.yyyy", Fmt.Ru);
    public string StateText => DaysLeft < 0 ? $"истекла {-DaysLeft} дн. назад" : $"осталось {DaysLeft} дн.";
}

public sealed class HardwareRow
{
    public int ComponentId { get; init; }
    public string TypeCode { get; init; } = "";
    public string TypeTitle { get; init; } = "";
    public string? VendorName { get; init; }
    public string Model { get; init; } = "";
    public string? SerialNumber { get; init; }
    public string Specification { get; init; } = "";
    public DateTime InstalledOn { get; init; }
    public DateTime? WarrantyUntil { get; init; }
    public string Status { get; init; } = "";
    public DateTime? RemovedOn { get; init; }
    public double? PriceRub { get; init; }
    public int? WarrantyDaysLeft { get; init; }
    public string? ReplacedByModel { get; init; }

    public string InstalledText => InstalledOn.ToString("dd.MM.yyyy", Fmt.Ru);
    public string WarrantyText => WarrantyUntil is null ? "—" : WarrantyUntil.Value.ToString("dd.MM.yyyy", Fmt.Ru);
    public string PriceText => PriceRub is null ? "—" : PriceRub.Value.ToString("N0", Fmt.Ru) + " ₽";
    public string StatusText => Status switch
    {
        "installed" => "установлено",
        "faulty" => "неисправно",
        "replaced" => "заменено",
        "removed" => "снято",
        _ => Status,
    };
    public bool IsOnComputer => Status is "installed" or "faulty";
}

public sealed class IncidentRow
{
    public int IncidentId { get; init; }
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string PriorityCode { get; init; } = "";
    public string PriorityTitle { get; init; } = "";
    public string StatusCode { get; init; } = "";
    public string StatusTitle { get; init; } = "";
    public bool IsFinal { get; init; }
    public long? AlertId { get; init; }
    public int? ComponentId { get; init; }
    public string CreatedByLogin { get; init; } = "";
    public string? AssignedLogin { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
    public string? Resolution { get; init; }
    public bool IsOverdue { get; init; }

    public string CreatedText => Fmt.Time(CreatedAt);
    public string ClosedText => ClosedAt is null ? "—" : Fmt.Time(ClosedAt.Value);
    public string SourceText => AlertId is not null ? "оповещение" : ComponentId is not null ? "оборудование" : "вручную";
    public string OverdueText => IsOverdue ? "просрочен" : "";
}

public sealed class IncidentSummaryRow
{
    public string PriorityTitle { get; init; } = "";
    public long Total { get; init; }
    public long Closed { get; init; }
    public long Open { get; init; }
    public long Overdue { get; init; }
    public double? AvgHoursToClose { get; init; }
    public string AvgText => AvgHoursToClose is null ? "—" : AvgHoursToClose.Value.ToString("0.0", Fmt.Ru) + " ч";
}

public sealed class MaintenanceRow
{
    public int RecordId { get; init; }
    public DateTime PerformedAt { get; init; }
    public string WorkTitle { get; init; } = "";
    public string AdminLogin { get; init; } = "";
    public string? ComponentModel { get; init; }
    public int DurationMin { get; init; }
    public string? Notes { get; init; }
    public string TimeText => Fmt.Time(PerformedAt);
}

public sealed class MaintenanceSummaryRow
{
    public string WorkTitle { get; init; } = "";
    public long Works { get; init; }
    public long TotalMinutes { get; init; }
    public DateTime? LastPerformed { get; init; }
    public string LastText => LastPerformed is null ? "—" : Fmt.Time(LastPerformed.Value);
}

public sealed class LoginAttemptRow
{
    public long AttemptId { get; init; }
    public string Login { get; init; } = "";
    public DateTime AttemptedAt { get; init; }
    public bool IsSuccess { get; init; }
    public string Reason { get; init; } = "";
    public string TimeText => Fmt.Time(AttemptedAt);
    public string ResultText => IsSuccess ? "успешно" : "отказ";
    public string ReasonText => Reason switch
    {
        "ok" => "вход выполнен",
        "unknown_login" => "неизвестный логин",
        "inactive" => "учётная запись отключена",
        "locked" => "учётная запись заблокирована",
        "wrong_password" => "неверный пароль",
        "wrong_password_locked" => "неверный пароль, блокировка",
        _ => Reason,
    };
}

public sealed class LoginSummaryRow
{
    public string Login { get; init; } = "";
    public long Success { get; init; }
    public long Failed { get; init; }
    public long Locks { get; init; }
    public DateTime LastAttempt { get; init; }
    public string LastText => Fmt.Time(LastAttempt);
}

public sealed class LockedAccountRow
{
    public int AdminId { get; init; }
    public string Login { get; init; } = "";
    public string FullName { get; init; } = "";
    public DateTime LockedUntil { get; init; }
    public string UntilText => Fmt.Time(LockedUntil);
}
