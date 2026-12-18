CREATE EXTENSION IF NOT EXISTS pgcrypto SCHEMA public;

DROP SCHEMA IF EXISTS tracker CASCADE;
CREATE SCHEMA tracker;
SET search_path TO tracker, public;

CREATE TABLE roles (
    role_id      smallint    GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code         varchar(20) NOT NULL UNIQUE,
    title        varchar(60) NOT NULL,
    description  text
);
COMMENT ON TABLE roles IS 'Справочник ролей пользователей АИС';

CREATE TABLE administrators (
    admin_id       int          GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    role_id        smallint     NOT NULL REFERENCES roles (role_id),
    login          varchar(40)  NOT NULL UNIQUE
                   CHECK (login ~ '^[A-Za-z0-9_.-]{3,40}$'),
    password_hash  text         NOT NULL,
    full_name      varchar(120) NOT NULL CHECK (btrim(full_name) <> ''),
    email          varchar(120)
                   CHECK (email IS NULL OR email ~ '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'),
    is_active      boolean      NOT NULL DEFAULT true,
    created_at     timestamptz  NOT NULL DEFAULT now(),
    last_login_at  timestamptz,
    failed_logins  smallint     NOT NULL DEFAULT 0 CHECK (failed_logins >= 0),
    locked_until   timestamptz
);
COMMENT ON TABLE administrators IS 'Учётные записи системных администраторов и администраторов БД';
COMMENT ON COLUMN administrators.password_hash IS 'bcrypt-хеш пароля (pgcrypto, crypt/gen_salt)';
COMMENT ON COLUMN administrators.failed_logins IS 'Число неудачных попыток входа подряд';
COMMENT ON COLUMN administrators.locked_until IS 'Время, до которого вход заблокирован после серии неудачных попыток';

CREATE TABLE computers (
    computer_id      int          GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    host_name        varchar(100) NOT NULL UNIQUE,
    os_name          varchar(120) NOT NULL,
    os_version       varchar(40)  NOT NULL,
    os_architecture  varchar(10)  NOT NULL,
    cpu_model        varchar(150) NOT NULL,
    cpu_cores        smallint     NOT NULL CHECK (cpu_cores > 0),
    cpu_max_mhz      int          NOT NULL CHECK (cpu_max_mhz > 0),
    ram_total_mb     int          NOT NULL CHECK (ram_total_mb > 0),
    registered_at    timestamptz  NOT NULL DEFAULT now(),
    is_active        boolean      NOT NULL DEFAULT true
);
COMMENT ON TABLE computers IS 'Компьютеры, за которыми ведётся наблюдение, и их паспортные параметры';

CREATE TABLE monitoring_policies (
    computer_id        int         PRIMARY KEY REFERENCES computers (computer_id) ON DELETE CASCADE,
    interval_sec       int         NOT NULL DEFAULT 10   CHECK (interval_sec BETWEEN 1 AND 3600),
    retention_days     int         NOT NULL DEFAULT 30   CHECK (retention_days BETWEEN 1 AND 3650),
    collect_processes  boolean     NOT NULL DEFAULT true,
    collect_network    boolean     NOT NULL DEFAULT true,
    updated_at         timestamptz NOT NULL DEFAULT now(),
    updated_by         int         REFERENCES administrators (admin_id)
);
COMMENT ON TABLE monitoring_policies IS 'Параметры сбора данных и срок хранения детальных снимков для компьютера (связь 1:1)';

CREATE TABLE disk_volumes (
    volume_id    int           GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    computer_id  int           NOT NULL REFERENCES computers (computer_id) ON DELETE CASCADE,
    mount_point  varchar(10)   NOT NULL,
    label        varchar(60)   NOT NULL DEFAULT '',
    file_system  varchar(20)   NOT NULL DEFAULT '',
    total_gb     numeric(10,2) NOT NULL CHECK (total_gb > 0),
    UNIQUE (computer_id, mount_point)
);
COMMENT ON TABLE disk_volumes IS 'Логические тома (диски) компьютера';

CREATE TABLE metric_types (
    metric_type_id  smallint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code            varchar(30)   NOT NULL UNIQUE,
    title           varchar(80)   NOT NULL,
    unit            varchar(15)   NOT NULL,
    warn_threshold  numeric(12,2) CHECK (warn_threshold IS NULL OR warn_threshold >= 0),
    crit_threshold  numeric(12,2) CHECK (crit_threshold IS NULL OR crit_threshold >= 0),
    CHECK (warn_threshold IS NULL OR crit_threshold IS NULL OR crit_threshold >= warn_threshold)
);
COMMENT ON TABLE metric_types IS 'Справочник показателей производительности и их пороговых значений';

CREATE TABLE snapshots (
    snapshot_id  bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    computer_id  int         NOT NULL REFERENCES computers (computer_id),
    admin_id     int         REFERENCES administrators (admin_id),
    taken_at     timestamptz NOT NULL DEFAULT now(),
    kind         varchar(10) NOT NULL DEFAULT 'auto' CHECK (kind IN ('auto', 'manual')),
    UNIQUE (computer_id, taken_at)
);
COMMENT ON TABLE snapshots IS 'Снимки состояния компьютера на момент времени';

CREATE TABLE metric_values (
    snapshot_id     bigint        NOT NULL REFERENCES snapshots (snapshot_id) ON DELETE CASCADE,
    metric_type_id  smallint      NOT NULL REFERENCES metric_types (metric_type_id),
    value           numeric(14,2) NOT NULL CHECK (value >= 0),
    PRIMARY KEY (snapshot_id, metric_type_id)
);
COMMENT ON TABLE metric_values IS 'Значения показателей в составе снимка';

CREATE TABLE programs (
    program_id     int          GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name           varchar(260) NOT NULL,
    exe_path       varchar(500) NOT NULL DEFAULT '',
    first_seen_at  timestamptz  NOT NULL DEFAULT now(),
    UNIQUE (name, exe_path)
);
COMMENT ON TABLE programs IS 'Каталог исполняемых программ (имя и путь), общий для всех снимков';

CREATE TABLE process_records (
    record_id        bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    snapshot_id      bigint        NOT NULL REFERENCES snapshots (snapshot_id) ON DELETE CASCADE,
    program_id       int           NOT NULL REFERENCES programs (program_id),
    pid              int           NOT NULL CHECK (pid >= 0),
    owner_name       varchar(120)  NOT NULL DEFAULT '',
    cpu_percent      numeric(6,2)  NOT NULL DEFAULT 0 CHECK (cpu_percent >= 0),
    ram_mb           numeric(10,1) NOT NULL DEFAULT 0 CHECK (ram_mb >= 0),
    disk_read_kbps   numeric(12,1) NOT NULL DEFAULT 0 CHECK (disk_read_kbps >= 0),
    disk_write_kbps  numeric(12,1) NOT NULL DEFAULT 0 CHECK (disk_write_kbps >= 0),
    thread_count     int           NOT NULL DEFAULT 0 CHECK (thread_count >= 0),
    UNIQUE (snapshot_id, pid)
);
COMMENT ON TABLE process_records IS 'Записи о запущенных процессах в составе снимка';

CREATE TABLE disk_states (
    snapshot_id  bigint        NOT NULL REFERENCES snapshots (snapshot_id) ON DELETE CASCADE,
    volume_id    int           NOT NULL REFERENCES disk_volumes (volume_id) ON DELETE CASCADE,
    free_gb      numeric(10,2) NOT NULL CHECK (free_gb >= 0),
    PRIMARY KEY (snapshot_id, volume_id)
);
COMMENT ON TABLE disk_states IS 'Свободное место на томах на момент снимка';

CREATE TABLE net_connections (
    connection_id   bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    snapshot_id     bigint      NOT NULL REFERENCES snapshots (snapshot_id) ON DELETE CASCADE,
    record_id       bigint      REFERENCES process_records (record_id) ON DELETE SET NULL,
    protocol        varchar(3)  NOT NULL CHECK (protocol IN ('TCP', 'UDP')),
    local_address   inet        NOT NULL,
    local_port      int         NOT NULL CHECK (local_port BETWEEN 0 AND 65535),
    remote_address  inet,
    remote_port     int         CHECK (remote_port IS NULL OR remote_port BETWEEN 0 AND 65535),
    state           varchar(20)
);
COMMENT ON TABLE net_connections IS 'Сетевые соединения, открытые на момент снимка';

CREATE TABLE load_alerts (
    alert_id         bigint        GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    snapshot_id      bigint        NOT NULL REFERENCES snapshots (snapshot_id) ON DELETE CASCADE,
    metric_type_id   smallint      NOT NULL REFERENCES metric_types (metric_type_id),
    severity         varchar(10)   NOT NULL CHECK (severity IN ('warning', 'critical')),
    metric_value     numeric(14,2) NOT NULL,
    threshold        numeric(12,2) NOT NULL,
    detected_at      timestamptz   NOT NULL DEFAULT now(),
    acknowledged_by  int           REFERENCES administrators (admin_id),
    acknowledged_at  timestamptz,
    UNIQUE (snapshot_id, metric_type_id),
    CHECK ((acknowledged_by IS NULL) = (acknowledged_at IS NULL))
);
COMMENT ON TABLE load_alerts IS 'Оповещения о превышении порогов нагрузки (создаются триггером)';

CREATE TABLE admin_actions (
    action_id     bigint       GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    admin_id      int          NOT NULL REFERENCES administrators (admin_id),
    computer_id   int          REFERENCES computers (computer_id),
    action_type   varchar(30)  NOT NULL
                  CHECK (action_type IN ('kill_process', 'change_policy', 'archive',
                                         'manual_snapshot', 'acknowledge', 'user_management',
                                         'hardware', 'incident', 'maintenance',
                                         'unlock_account')),
    target_pid    int,
    target_name   varchar(260),
    performed_at  timestamptz  NOT NULL DEFAULT now(),
    is_success    boolean      NOT NULL DEFAULT true,
    details       text
);
COMMENT ON TABLE admin_actions IS 'Неизменяемый журнал действий администраторов (аудит)';

CREATE TABLE metric_daily_stats (
    computer_id     int           NOT NULL REFERENCES computers (computer_id) ON DELETE CASCADE,
    metric_type_id  smallint      NOT NULL REFERENCES metric_types (metric_type_id),
    stat_date       date          NOT NULL,
    avg_value       numeric(14,2) NOT NULL,
    min_value       numeric(14,2) NOT NULL,
    max_value       numeric(14,2) NOT NULL,
    samples_count   int           NOT NULL CHECK (samples_count > 0),
    PRIMARY KEY (computer_id, metric_type_id, stat_date),
    CHECK (min_value <= avg_value AND avg_value <= max_value)
);
COMMENT ON TABLE metric_daily_stats IS 'Суточные агрегаты метрик: архив, заменяющий удалённые детальные снимки';

CREATE INDEX ix_snapshots_taken_at        ON snapshots (taken_at);
CREATE INDEX ix_snapshots_admin           ON snapshots (admin_id) WHERE admin_id IS NOT NULL;
CREATE INDEX ix_metric_values_type        ON metric_values (metric_type_id);
CREATE INDEX ix_process_records_program   ON process_records (program_id);
CREATE INDEX ix_process_records_snapshot  ON process_records (snapshot_id);
CREATE INDEX ix_net_connections_snapshot  ON net_connections (snapshot_id);
CREATE INDEX ix_net_connections_record    ON net_connections (record_id);
CREATE INDEX ix_alerts_open               ON load_alerts (detected_at DESC) WHERE acknowledged_at IS NULL;
CREATE INDEX ix_alerts_metric             ON load_alerts (metric_type_id);
CREATE INDEX ix_actions_performed         ON admin_actions (performed_at DESC);
CREATE INDEX ix_actions_admin             ON admin_actions (admin_id);
CREATE INDEX ix_disk_states_volume        ON disk_states (volume_id);

CREATE VIEW v_snapshot_metrics AS
SELECT s.snapshot_id,
       s.computer_id,
       s.taken_at,
       max(mv.value) FILTER (WHERE mt.code = 'CPU_LOAD')      AS cpu_load,
       max(mv.value) FILTER (WHERE mt.code = 'RAM_LOAD')      AS ram_load,
       max(mv.value) FILTER (WHERE mt.code = 'RAM_USED_MB')   AS ram_used_mb,
       max(mv.value) FILTER (WHERE mt.code = 'DISK_ACTIVITY') AS disk_activity,
       max(mv.value) FILTER (WHERE mt.code = 'DISK_READ')     AS disk_read_kbps,
       max(mv.value) FILTER (WHERE mt.code = 'DISK_WRITE')    AS disk_write_kbps,
       max(mv.value) FILTER (WHERE mt.code = 'NET_RECV')      AS net_recv_kbps,
       max(mv.value) FILTER (WHERE mt.code = 'NET_SENT')      AS net_sent_kbps
FROM snapshots s
JOIN metric_values mv ON mv.snapshot_id = s.snapshot_id
JOIN metric_types  mt ON mt.metric_type_id = mv.metric_type_id
GROUP BY s.snapshot_id, s.computer_id, s.taken_at;

CREATE VIEW v_open_alerts AS
SELECT a.alert_id,
       c.computer_id,
       c.host_name,
       s.taken_at,
       mt.code  AS metric_code,
       mt.title AS metric_title,
       mt.unit,
       a.severity,
       a.metric_value,
       a.threshold
FROM load_alerts a
JOIN snapshots    s  ON s.snapshot_id = a.snapshot_id
JOIN computers    c  ON c.computer_id = s.computer_id
JOIN metric_types mt ON mt.metric_type_id = a.metric_type_id
WHERE a.acknowledged_at IS NULL;

CREATE VIEW v_latest_snapshot AS
SELECT DISTINCT ON (s.computer_id)
       s.computer_id, s.snapshot_id, s.taken_at
FROM snapshots s
ORDER BY s.computer_id, s.taken_at DESC;
