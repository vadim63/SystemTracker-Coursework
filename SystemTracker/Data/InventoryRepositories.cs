using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Data;

public sealed class LookupRepository
{
    private static Task<IReadOnlyList<LookupItem>> List(params (string Code, string Title)[] items) =>
        Task.FromResult<IReadOnlyList<LookupItem>>(
            items.Select((x, i) => new LookupItem { Id = i + 1, Code = x.Code, Title = x.Title }).ToList());

    public Task<IReadOnlyList<LookupItem>> ComponentTypesAsync() => List(
        ("MOTHERBOARD", "Системная плата"), ("CPU", "Процессор"), ("RAM", "Модуль памяти"),
        ("SSD", "Твердотельный накопитель"), ("HDD", "Жёсткий диск"), ("GPU", "Видеокарта"),
        ("PSU", "Блок питания"), ("COOLER", "Система охлаждения"), ("NIC", "Сетевой адаптер"), ("MONITOR", "Монитор"));

    public Task<IReadOnlyList<LookupItem>> IncidentStatusesAsync() => List(
        ("new", "Новый"), ("in_progress", "В работе"), ("waiting", "Ожидает запчасть"),
        ("resolved", "Решён"), ("closed", "Закрыт"));

    public Task<IReadOnlyList<LookupItem>> IncidentPrioritiesAsync() => List(
        ("critical", "Критический"), ("high", "Высокий"), ("normal", "Обычный"), ("low", "Низкий"));

    public Task<IReadOnlyList<LookupItem>> MaintenanceTypesAsync() => List(
        ("Очистка от пыли", "Очистка от пыли"), ("Замена термопасты", "Замена термопасты"),
        ("Обновление драйверов", "Обновление драйверов"), ("Проверка дисков", "Проверка дисков"),
        ("Резервное копирование", "Резервное копирование"), ("Установка обновлений ОС", "Установка обновлений ОС"),
        ("Замена комплектующего", "Замена комплектующего"));

    private static readonly Dictionary<string, string[]> TypicalVendors = new()
    {
        ["MOTHERBOARD"] = new[] { "ASUS", "MSI", "Gigabyte", "ASRock", "Biostar" },
        ["CPU"] = new[] { "Intel", "AMD" },
        ["RAM"] = new[] { "Kingston", "Corsair", "G.Skill", "Crucial", "Samsung", "Patriot", "ADATA" },
        ["SSD"] = new[] { "Samsung", "Kingston", "Crucial", "Western Digital", "ADATA", "Seagate" },
        ["HDD"] = new[] { "Western Digital", "Seagate", "Toshiba" },
        ["GPU"] = new[] { "MSI", "ASUS", "Gigabyte", "Palit", "Sapphire", "PowerColor", "Zotac" },
        ["PSU"] = new[] { "Be quiet!", "Corsair", "Seasonic", "Chieftec", "DeepCool", "Cooler Master" },
        ["COOLER"] = new[] { "DeepCool", "Noctua", "Arctic", "Be quiet!", "ID-Cooling", "Cooler Master" },
        ["NIC"] = new[] { "TP-Link", "Intel", "D-Link", "ASUS" },
        ["MONITOR"] = new[] { "AOC", "Samsung", "LG", "Dell", "ASUS", "Philips", "BenQ" },
    };

    public static bool VendorAllowed(string typeCode, string? vendor) =>
        typeCode != "CPU" || string.IsNullOrWhiteSpace(vendor) ||
        TypicalVendors["CPU"].Any(v => string.Equals(v, vendor.Trim(), StringComparison.OrdinalIgnoreCase));

    public async Task<IReadOnlyList<LookupItem>> VendorsAsync(string? typeCode = null)
    {
        var used = await Db.QueryAsync<string>(
            "SELECT DISTINCT vendor::text FROM hardware_components " +
            "WHERE vendor IS NOT NULL AND (@typeCode::varchar IS NULL OR type_code = @typeCode::varchar)",
            new { typeCode });
        var typical = typeCode is not null && TypicalVendors.TryGetValue(typeCode, out var t) ? t : Array.Empty<string>();
        var names = typical.Concat(typeCode == "CPU" ? Enumerable.Empty<string>() : used)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        return names.Select((n, i) => new LookupItem { Id = i + 1, Code = n, Title = n }).ToList();
    }

    public Task<IReadOnlyList<LookupItem>> ActiveAdminsAsync() =>
        Db.QueryAsync<LookupItem>("SELECT admin_id AS id, login::text AS code, full_name::text AS title FROM administrators WHERE is_active ORDER BY full_name");

    public Task<IReadOnlyList<LookupItem>> InstalledComponentsAsync(int computerId) =>
        Db.QueryAsync<LookupItem>(
            "SELECT component_id AS id, type_code::text AS code, (type_title || ': ' || model)::text AS title " +
            "FROM v_hardware WHERE computer_id = @computerId AND status IN ('installed', 'faulty') ORDER BY type_title, model",
            new { computerId });
}

public sealed class HardwareRepository
{
    public Task<IReadOnlyList<HardwareRow>> ListAsync(int computerId, bool includeRemoved) =>
        Db.QueryAsync<HardwareRow>(
            "SELECT h.component_id, h.type_code::text AS type_code, h.type_title::text AS type_title, " +
            "h.vendor_name::text AS vendor_name, h.model::text AS model, h.serial_number::text AS serial_number, " +
            "h.specification::text AS specification, h.installed_on, h.warranty_until, h.status::text AS status, " +
            "h.removed_on, h.price_rub::float8 AS price_rub, h.warranty_days_left, n.model::text AS replaced_by_model " +
            "FROM v_hardware h LEFT JOIN hardware_components n ON n.component_id = h.replaced_by " +
            "WHERE h.computer_id = @computerId AND (@includeRemoved OR h.status IN ('installed', 'faulty')) " +
            "ORDER BY (h.status IN ('installed', 'faulty')) DESC, h.type_title, h.installed_on DESC",
            new { computerId, includeRemoved });

    public Task<int> AddAsync(int actor, int computerId, string typeCode, string? vendor, string model, string? serial,
                              string? spec, DateTime? installedOn, DateTime? warranty, decimal? price) =>
        Db.ScalarAsync<int>(
            "SELECT fn_add_component(@actor, @computerId, @typeCode, @vendor::varchar, @model, @serial::varchar, " +
            "@spec::varchar, @installedOn::date, @warranty::date, @price::numeric)",
            new { actor, computerId, typeCode, vendor, model, serial, spec, installedOn, warranty, price });

    public Task<int> ReplaceAsync(int actor, int oldId, string? vendor, string model, string? serial, string? spec,
                                  DateTime? warranty, decimal? price, string? reason) =>
        Db.ScalarAsync<int>(
            "CALL sp_replace_component(@actor, @oldId, @vendor::varchar, @model, @serial::varchar, @spec::varchar, " +
            "@warranty::date, @price::numeric, @reason::text, NULL::int)",
            new { actor, oldId, vendor, model, serial, spec, warranty, price, reason });

    public Task SetStatusAsync(int actor, int componentId, string status) =>
        Db.ExecuteAsync("CALL sp_set_component_status(@actor, @componentId, @status)", new { actor, componentId, status });

    public Task<IReadOnlyList<ExpiringRow>> ExpiringAsync(int computerId, int days) =>
        Db.QueryAsync<ExpiringRow>(
            "SELECT kind, object_name, expires_on, days_left FROM fn_report_expiring(@computerId, @days)",
            new { computerId, days });
}

public sealed class IncidentRepository
{
    private const string Columns =
        "incident_id, title::text AS title, description, priority_code::text AS priority_code, " +
        "priority_title::text AS priority_title, status_code::text AS status_code, status_title::text AS status_title, " +
        "is_final, alert_id, component_id, created_by_login::text AS created_by_login, assigned_login::text AS assigned_login, " +
        "created_at, closed_at, resolution, is_overdue";

    public Task<IReadOnlyList<IncidentRow>> ListAsync(int computerId, string filter) =>
        Db.QueryAsync<IncidentRow>(
            $"SELECT {Columns} FROM v_incidents WHERE computer_id = @computerId " +
            "AND (@filter = 'all' OR (@filter = 'open' AND NOT is_final) OR (@filter = 'closed' AND is_final) " +
            "     OR (@filter = 'overdue' AND is_overdue)) " +
            "ORDER BY is_final, is_overdue DESC, created_at DESC",
            new { computerId, filter });

    public Task<int> CreateAsync(int actor, int computerId, string title, string description, string priorityCode) =>
        Db.ScalarAsync<int>("SELECT fn_create_incident(@actor, @computerId, @title, @description, @priorityCode)",
            new { actor, computerId, title, description, priorityCode });

    public Task ChangeStatusAsync(int actor, int incidentId, string statusCode, string? resolution) =>
        Db.ExecuteAsync("CALL sp_change_incident_status(@actor, @incidentId, @statusCode, @resolution::text)",
            new { actor, incidentId, statusCode, resolution });

    public Task AssignAsync(int actor, int incidentId, int assignee) =>
        Db.ExecuteAsync("CALL sp_assign_incident(@actor, @incidentId, @assignee)", new { actor, incidentId, assignee });

    public Task<IReadOnlyList<IncidentSummaryRow>> SummaryAsync(int computerId, DateTime fromUtc, DateTime toUtc) =>
        Db.QueryAsync<IncidentSummaryRow>(
            "SELECT priority_title::text AS priority_title, total, closed, open, overdue, avg_hours_to_close::float8 AS avg_hours_to_close " +
            "FROM fn_report_incidents(@computerId, @fromUtc, @toUtc)",
            new { computerId, fromUtc, toUtc });
}

public sealed class MaintenanceRepository
{
    public Task<IReadOnlyList<MaintenanceRow>> ListAsync(int computerId, int limit = 300) =>
        Db.QueryAsync<MaintenanceRow>(
            "SELECT m.record_id, m.performed_at, m.work_type::text AS work_title, a.login::text AS admin_login, " +
            "h.model::text AS component_model, m.duration_min::int AS duration_min, m.notes " +
            "FROM maintenance_records m " +
            "JOIN administrators a ON a.admin_id = m.admin_id " +
            "LEFT JOIN hardware_components h ON h.component_id = m.component_id " +
            "WHERE m.computer_id = @computerId ORDER BY m.performed_at DESC LIMIT @limit",
            new { computerId, limit });

    public Task<int> LogAsync(int actor, int computerId, string workType, int? componentId, int duration, string? notes) =>
        Db.ScalarAsync<int>(
            "SELECT fn_log_maintenance(@actor, @computerId, @workType, @componentId::int, @duration, @notes::text)",
            new { actor, computerId, workType, componentId, duration, notes });

    public Task<IReadOnlyList<MaintenanceSummaryRow>> SummaryAsync(int computerId, DateTime fromUtc, DateTime toUtc) =>
        Db.QueryAsync<MaintenanceSummaryRow>(
            "SELECT work_title::text AS work_title, works, total_minutes, last_performed " +
            "FROM fn_report_maintenance(@computerId, @fromUtc, @toUtc)",
            new { computerId, fromUtc, toUtc });
}

public sealed class SecurityRepository
{
    public Task<IReadOnlyList<LoginAttemptRow>> AttemptsAsync(bool onlyFailed, string? login, int limit = 500) =>
        Db.QueryAsync<LoginAttemptRow>(
            "SELECT attempt_id, login::text AS login, attempted_at, is_success, reason::text AS reason " +
            "FROM login_attempts WHERE (NOT @onlyFailed OR NOT is_success) " +
            "AND (@login::text IS NULL OR login ILIKE '%' || @login::text || '%' ESCAPE '\\') " +
            "ORDER BY attempted_at DESC LIMIT @limit",
            new { onlyFailed, login = Like(login), limit });

    private static string? Like(string? s) => string.IsNullOrWhiteSpace(s) ? null :
        s.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    public Task<IReadOnlyList<LoginSummaryRow>> SummaryAsync(DateTime fromUtc, DateTime toUtc) =>
        Db.QueryAsync<LoginSummaryRow>(
            "SELECT login::text AS login, success, failed, locks, last_attempt FROM fn_report_logins(@fromUtc, @toUtc)",
            new { fromUtc, toUtc });

    public Task<IReadOnlyList<LockedAccountRow>> LockedAsync() =>
        Db.QueryAsync<LockedAccountRow>(
            "SELECT admin_id, login::text AS login, full_name::text AS full_name, locked_until " +
            "FROM administrators WHERE locked_until > now() ORDER BY locked_until DESC");

    public Task UnlockAsync(int actor, int adminId) =>
        Db.ScalarAsync<object>("SELECT fn_unlock_admin(@actor, @adminId)", new { actor, adminId });
}
