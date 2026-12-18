SET search_path TO tracker, public;
SELECT setseed(0.42);

INSERT INTO roles (code, title, description) VALUES
 ('sysadmin', 'Системный администратор',  'Наблюдение за состоянием компьютеров, управление процессами, отчёты'),
 ('dbadmin',  'Администратор базы данных', 'Учётные записи, архив, политика хранения, служебная статистика БД');

INSERT INTO metric_types (code, title, unit, warn_threshold, crit_threshold) VALUES
 ('CPU_LOAD',      'Загрузка процессора',            '%',    80,    95),
 ('RAM_LOAD',      'Загрузка оперативной памяти',    '%',    85,    95),
 ('RAM_USED_MB',   'Занято оперативной памяти',      'МБ',   NULL,  NULL),
 ('DISK_ACTIVITY', 'Активность дисковой подсистемы', '%',    90,    98),
 ('DISK_READ',     'Скорость чтения с диска',        'КБ/с', NULL,  NULL),
 ('DISK_WRITE',    'Скорость записи на диск',        'КБ/с', NULL,  NULL),
 ('NET_RECV',      'Входящий сетевой трафик',        'КБ/с', 20000, 80000),
 ('NET_SENT',      'Исходящий сетевой трафик',       'КБ/с', 20000, 80000);

INSERT INTO administrators (role_id, login, password_hash, full_name, email)
SELECT role_id, 'dba', public.crypt('Dba#2026', public.gen_salt('bf', 11)),
       'Администратор БД (тестовая запись)', 'dba@example.local'
FROM roles WHERE code = 'dbadmin';

INSERT INTO administrators (role_id, login, password_hash, full_name, email)
SELECT role_id, 'sysadmin', public.crypt('Sys#2026', public.gen_salt('bf', 11)),
       'Качьянов Вадим Дмитриевич', 'sysadmin@example.local'
FROM roles WHERE code = 'sysadmin';

INSERT INTO computers (host_name, os_name, os_version, os_architecture, cpu_model, cpu_cores, cpu_max_mhz, ram_total_mb) VALUES
 ('WS-DEV-01', 'Microsoft Windows 11 Pro', '10.0.22631', '64-bit', 'Intel(R) Core(TM) i5-12400F', 6, 4400, 16384);

INSERT INTO disk_volumes (computer_id, mount_point, label, file_system, total_gb) VALUES
 (1, 'C:', 'Система', 'NTFS', 476.94), (1, 'D:', 'Данные', 'NTFS', 931.51);

INSERT INTO snapshots (computer_id, admin_id, taken_at, kind)
SELECT c.computer_id, NULL, g.ts, 'auto'
FROM computers c
CROSS JOIN LATERAL generate_series(date_trunc('minute', now()) - interval '744 hours',
                                   date_trunc('minute', now()),
                                   interval '15 minutes') AS g(ts);

WITH gen AS MATERIALIZED (
    SELECT s.snapshot_id,
           c.ram_total_mb,
           CASE WHEN extract(hour FROM s.taken_at) BETWEEN 9 AND 18 THEN 1.0 ELSE 0.25 END AS w,
           CASE WHEN c.computer_id = 2 THEN 0.6 ELSE 1.0 END AS k,
           random() AS r1, random() AS r2, random() AS r3, random() AS r4, random() AS r5
    FROM snapshots s
    JOIN computers c ON c.computer_id = s.computer_id
)
INSERT INTO metric_values (snapshot_id, metric_type_id, value)
SELECT g.snapshot_id, mt.metric_type_id,
       CASE mt.code
         WHEN 'CPU_LOAD'      THEN LEAST(100, round((6 + 48 * g.w * g.r1 * g.k + CASE WHEN g.r4 > 0.96 THEN 42 ELSE 0 END)::numeric, 2))
         WHEN 'RAM_LOAD'      THEN LEAST(100, round((38 + 30 * g.w + 14 * g.r2 + CASE WHEN g.r5 > 0.985 THEN 20 ELSE 0 END)::numeric, 2))
         WHEN 'RAM_USED_MB'   THEN round((g.ram_total_mb * (38 + 30 * g.w + 14 * g.r2) / 100.0)::numeric, 0)
         WHEN 'DISK_ACTIVITY' THEN LEAST(100, round((3 + 35 * g.w * g.r3 + CASE WHEN g.r4 > 0.99 THEN 60 ELSE 0 END)::numeric, 2))
         WHEN 'DISK_READ'     THEN round((200 + 9000 * g.w * g.r3)::numeric, 1)
         WHEN 'DISK_WRITE'    THEN round((120 + 6000 * g.w * g.r2)::numeric, 1)
         WHEN 'NET_RECV'      THEN round((50 + 3500 * g.w * g.r1 + CASE WHEN g.r5 > 0.995 THEN 30000 ELSE 0 END)::numeric, 1)
         WHEN 'NET_SENT'      THEN round((20 + 900 * g.w * g.r2)::numeric, 1)
       END
FROM gen g
CROSS JOIN metric_types mt;

INSERT INTO programs (name, exe_path) VALUES
 ('chrome.exe',            'C:\Program Files\Google\Chrome\Application\chrome.exe'),
 ('Code.exe',              'C:\Users\Public\AppData\Local\Programs\Microsoft VS Code\Code.exe'),
 ('devenv.exe',            'C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\devenv.exe'),
 ('svchost.exe',           'C:\Windows\System32\svchost.exe'),
 ('MsMpEng.exe',           'C:\ProgramData\Microsoft\Windows Defender\Platform\MsMpEng.exe'),
 ('explorer.exe',          'C:\Windows\explorer.exe'),
 ('postgres.exe',          'C:\Program Files\PostgreSQL\16\bin\postgres.exe'),
 ('SystemTracker.exe',     'C:\Program Files\SystemTracker\SystemTracker.exe'),
 ('Teams.exe',             'C:\Users\Public\AppData\Local\Microsoft\Teams\current\Teams.exe'),
 ('OneDrive.exe',          'C:\Program Files\Microsoft OneDrive\OneDrive.exe'),
 ('node.exe',              'C:\Program Files\nodejs\node.exe'),
 ('WindowsTerminal.exe',   'C:\Program Files\WindowsApps\WindowsTerminal\WindowsTerminal.exe'),
 ('dwm.exe',               'C:\Windows\System32\dwm.exe'),
 ('System',                '');

INSERT INTO process_records (snapshot_id, program_id, pid, owner_name, cpu_percent, ram_mb,
                             disk_read_kbps, disk_write_kbps, thread_count)
SELECT s.snapshot_id, p.program_id, 400 + p.program_id * 37,
       CASE WHEN p.name IN ('System', 'svchost.exe', 'MsMpEng.exe', 'dwm.exe')
            THEN 'NT AUTHORITY\SYSTEM' ELSE 'WORKGROUP\user' END,
       round((random() * random() * CASE WHEN p.name IN ('chrome.exe', 'devenv.exe', 'MsMpEng.exe') THEN 40 ELSE 8 END)::numeric, 2),
       round((40 + random() * CASE WHEN p.name IN ('chrome.exe', 'devenv.exe', 'postgres.exe') THEN 1400 ELSE 300 END)::numeric, 1),
       round((random() * random() * 4000)::numeric, 1),
       round((random() * random() * 2500)::numeric, 1),
       4 + (random() * 70)::int
FROM snapshots s
CROSS JOIN programs p
WHERE s.snapshot_id % 4 = 0;

INSERT INTO net_connections (snapshot_id, record_id, protocol, local_address, local_port,
                             remote_address, remote_port, state)
SELECT pr.snapshot_id, pr.record_id, 'TCP',
       ('192.168.1.' || (10 + pr.snapshot_id % 40))::inet,
       49152 + ((pr.record_id * 7 + k.n) % 16000)::int,
       ('93.184.216.' || (1 + ((pr.record_id + k.n * 13) % 250)))::inet,
       CASE WHEN k.n = 1 THEN 443 ELSE 80 END,
       'Established'
FROM process_records pr
JOIN programs pg ON pg.program_id = pr.program_id
CROSS JOIN generate_series(1, 2) AS k(n)
WHERE pg.name IN ('chrome.exe', 'Teams.exe', 'OneDrive.exe', 'postgres.exe');

INSERT INTO disk_states (snapshot_id, volume_id, free_gb)
SELECT s.snapshot_id, v.volume_id,
       round((v.total_gb * (0.30 + 0.25 * random()))::numeric, 2)
FROM snapshots s
JOIN disk_volumes v ON v.computer_id = s.computer_id;

UPDATE load_alerts
SET acknowledged_by = 2, acknowledged_at = detected_at + interval '20 minutes'
WHERE alert_id % 3 = 0 AND detected_at <= now() - interval '20 minutes';

INSERT INTO admin_actions (admin_id, computer_id, action_type, target_pid, target_name, details) VALUES
 (2, 1, 'kill_process',    7712, 'node.exe', 'Процесс завершён вручную из-за зависания'),
 (2, 1, 'manual_snapshot', NULL, NULL,       'Снимок перед обновлением драйверов'),
 (1, NULL, 'user_management', NULL, NULL,    'Создана тестовая учётная запись sysadmin');

ANALYZE;

