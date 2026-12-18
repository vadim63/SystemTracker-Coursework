using System.IO;
using Npgsql;
using SystemTracker.Data;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using SystemTracker.Services;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

// Instantiate WPF resources without displaying windows or starting hardware monitoring.
Exception? uiError = null;
var ui = new Thread(() =>
{
    try
    {
        var app = new SystemTracker.App();
        app.InitializeComponent();
        var loginWindow = new SystemTracker.Views.LoginWindow();
        var mainWindow = new SystemTracker.Views.MainWindow();
        _ = new SystemTracker.Views.ProcessesView();
        _ = new SystemTracker.Views.SettingsView();
        loginWindow.Close();
        mainWindow.Close();
        app.Shutdown();
    }
    catch (Exception ex) { uiError = ex; }
});
ui.SetApartmentState(ApartmentState.STA);
ui.Start();
ui.Join();
if (uiError is not null) throw new InvalidOperationException("WPF loading", uiError);
Check(true, "WPF windows and resources");

var sys = new UserSession { AdminId = 2, RoleCode = "sysadmin" };
var dba = new UserSession { AdminId = 1, RoleCode = "dbadmin" };
var sample = new ProcessItem { Pid = 12345, Name = "example", Started = DateTime.Now };
Check(ProcessControlService.Check(dba, sample) != null, "deny dbadmin kill");
Check(ProcessControlService.Check(sys, new ProcessItem { Pid = 9, Name = "lsass", Started = DateTime.Now }) != null,
    "deny protected process");
Check(ProcessControlService.Check(sys, sample) == null, "allow sysadmin policy");
var folder = Directory.CreateTempSubdirectory("SystemTrackerSmoke");
try
{
    string path = Path.Combine(folder.FullName, "config.json");
    foreach (var json in new[] { null, "{", "{}", """{"Database":{"Host":"h","Name":"db","User":"u","Port":5432,"Password":"YOUR_PASSWORD"}}""" })
    {
        if (json != null) File.WriteAllText(path, json);
        try { AppSettings.Load(path, null); throw new Exception("invalid config accepted"); }
        catch (InvalidDataException) { Check(true, "reject invalid configuration"); }
    }
    var settings = AppSettings.Load(path, "a;b=1");
    Check(new NpgsqlConnectionStringBuilder(settings.ConnectionString).Password == "a;b=1", "escaped database password");
    var report = new ReportResult { Title = "Проверка", Subtitle = "Тест" };
    report.Table.Columns.Add("Имя");
    report.Table.Columns.Add("Значение");
    report.Table.Rows.Add("Имя,\"тест\"", "=1+2");
    report.Table.Rows.Add("Длинная строка", new string('Ж', 350));
    ExportService.WriteCsv(report, path, ',', false);
    Check(File.ReadAllLines(path)[1] == "\"Имя,\"\"тест\"\"\",'=1+2", "portable CSV");
    ExportService.ToCsv(report, path);
    Check(File.ReadAllBytes(path).Take(3).SequenceEqual(new byte[] { 239,187,191 }), "Excel BOM");
    ExportService.ToPdf(report, path);
    Check(File.ReadAllBytes(path).Take(4).SequenceEqual("%PDF"u8.ToArray()), "PDF");
}
finally { folder.Delete(true); }

// Optional integration checks against a dedicated test database only.
if (Environment.GetEnvironmentVariable("SYSTEMTRACKER_TEST_DB") is { } name && name.StartsWith("review"))
{
    Db.Init(new AppSettings { DbHost = "127.0.0.1", DbName = name, DbPort = int.Parse(Environment.GetEnvironmentVariable("PGPORT")!) });
    var auth = new AuthService();
    var login = await auth.LoginAsync("sysadmin", Environment.GetEnvironmentVariable("SYSTEMTRACKER_TEST_PASSWORD")!);
    Check(login?.CanKillProcesses == true, "login");
    await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
        Check(await Db.ScalarAsync<bool>("SELECT fn_actor_matches(@id)", new { id = login!.AdminId }), "pooled identity")));
    await DateLimits.LoadAsync();
    using var monitoring = new MonitoringService(new AppSettings());
    await monitoring.InitializeAsync();
    var state = Session.Current;
    var saved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    monitoring.StatusChanged += (_, failed) => saved.TrySetResult(!failed);
    monitoring.Start();
    await Task.Delay(250);
    monitoring.ApplyPolicy(new MonitoringPolicy
    {
        ComputerId = state.Computer.ComputerId, IntervalSec = 1,
        CollectProcesses = false, CollectNetwork = false
    });
    Check(await saved.Task.WaitAsync(TimeSpan.FromSeconds(6)), "reschedule running monitor");
    monitoring.Stop();
    var policy = await new ComputerRepository().GetPolicyAsync(1);
    Check(policy.IntervalSec > 0, "monitoring policy");
    Check(await new SnapshotRepository().SaveAsync(1, null, "auto",
        new SystemSnapshot { TakenUtc = DateTime.UtcNow, Sample = new(), Processes = Array.Empty<ProcessItem>(), Connections = Array.Empty<ConnectionItem>(), Disks = Array.Empty<DiskItem>() }, policy) > 0, "save snapshot");
}
