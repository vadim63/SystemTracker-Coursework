SET search_path TO tracker, public;

CREATE OR REPLACE FUNCTION fn_is_dbadmin(p_admin_id int) RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
    SELECT EXISTS (SELECT 1
                   FROM administrators a
                   JOIN roles r ON r.role_id = a.role_id
                   WHERE a.admin_id = p_admin_id AND fn_actor_matches(p_admin_id) AND a.is_active AND r.code = 'dbadmin');
$$;

CREATE OR REPLACE FUNCTION fn_authenticate(p_login varchar, p_password text)
RETURNS TABLE (o_admin_id int, o_full_name varchar, o_role_code varchar)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
DECLARE
    a        administrators%ROWTYPE;
    v_role   varchar(20);
    v_token text;
    c_max    constant smallint := 5;
    c_lock   constant interval := interval '15 minutes';
BEGIN
    PERFORM set_config('tracker.token', '', false);
    SELECT * INTO a FROM administrators WHERE login = p_login FOR UPDATE;

    IF NOT FOUND THEN
        INSERT INTO login_attempts (login, admin_id, is_success, reason)
        VALUES (left(p_login, 40), NULL, false, 'unknown_login');
        RETURN;
    END IF;

    IF NOT a.is_active THEN
        INSERT INTO login_attempts (login, admin_id, is_success, reason)
        VALUES (a.login, a.admin_id, false, 'inactive');
        RETURN;
    END IF;

    IF a.locked_until IS NOT NULL AND a.locked_until > now() THEN
        INSERT INTO login_attempts (login, admin_id, is_success, reason)
        VALUES (a.login, a.admin_id, false, 'locked');
        RETURN;
    END IF;

    IF octet_length(p_password) <= 72 AND a.password_hash = public.crypt(p_password, a.password_hash) THEN
        UPDATE administrators
        SET last_login_at = now(), failed_logins = 0, locked_until = NULL
        WHERE admin_id = a.admin_id;
        INSERT INTO login_attempts (login, admin_id, is_success, reason)
        VALUES (a.login, a.admin_id, true, 'ok');
        SELECT r.code INTO v_role FROM roles r WHERE r.role_id = a.role_id;
        DELETE FROM app_sessions WHERE expires_at <= clock_timestamp();
        v_token := encode(public.gen_random_bytes(32), 'hex');
        INSERT INTO app_sessions(token_hash, admin_id)
        VALUES (public.digest(v_token, 'sha256'), a.admin_id);
        PERFORM set_config('tracker.token', v_token, false);
        o_admin_id := a.admin_id; o_full_name := a.full_name; o_role_code := v_role;
        RETURN NEXT;
        RETURN;
    END IF;

    IF a.failed_logins + 1 >= c_max THEN
        UPDATE administrators SET failed_logins = 0, locked_until = now() + c_lock
        WHERE admin_id = a.admin_id;
        INSERT INTO login_attempts (login, admin_id, is_success, reason)
        VALUES (a.login, a.admin_id, false, 'wrong_password_locked');
    ELSE
        UPDATE administrators SET failed_logins = a.failed_logins + 1
        WHERE admin_id = a.admin_id;
        INSERT INTO login_attempts (login, admin_id, is_success, reason)
        VALUES (a.login, a.admin_id, false, 'wrong_password');
    END IF;
END $$;

CREATE OR REPLACE FUNCTION fn_login_state(p_login varchar)
RETURNS TABLE (o_locked_until timestamptz, o_failed_logins smallint)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
    SELECT locked_until, failed_logins FROM administrators
    WHERE login = p_login AND locked_until > now();
$$;

CREATE OR REPLACE FUNCTION fn_unlock_admin(p_actor int, p_admin_id int)
RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
BEGIN
    IF NOT fn_is_dbadmin(p_actor) THEN
        RAISE EXCEPTION 'Недостаточно прав: операция доступна администратору БД' USING ERRCODE = '42501';
    END IF;
    UPDATE administrators SET failed_logins = 0, locked_until = NULL WHERE admin_id = p_admin_id;
    INSERT INTO admin_actions (admin_id, action_type, details)
    VALUES (p_actor, 'unlock_account', format('Снята блокировка входа с пользователя с кодом %s', p_admin_id));
END $$;

CREATE OR REPLACE FUNCTION fn_create_admin(p_actor int, p_login varchar, p_password text,
                                           p_full_name varchar, p_email varchar, p_role_code varchar)
RETURNS int
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
DECLARE
    v_role smallint;
    v_id   int;
BEGIN
    IF NOT fn_is_dbadmin(p_actor) THEN
        RAISE EXCEPTION 'Недостаточно прав: операция доступна администратору БД' USING ERRCODE = '42501';
    END IF;
    IF p_password IS NULL OR length(p_password) < 8 OR octet_length(p_password) > 72 THEN
        RAISE EXCEPTION 'Пароль должен содержать не менее 8 символов и не более 72 байт' USING ERRCODE = '23514';
    END IF;
    SELECT role_id INTO v_role FROM roles WHERE code = p_role_code;
    IF v_role IS NULL THEN
        RAISE EXCEPTION 'Неизвестная роль: %', p_role_code USING ERRCODE = '23503';
    END IF;

    INSERT INTO administrators (role_id, login, password_hash, full_name, email)
    VALUES (v_role, p_login, public.crypt(p_password, public.gen_salt('bf', 11)),
            p_full_name, NULLIF(btrim(p_email), ''))
    RETURNING admin_id INTO v_id;

    INSERT INTO admin_actions (admin_id, action_type, details)
    VALUES (p_actor, 'user_management', format('Создана учётная запись %s (роль %s)', p_login, p_role_code));
    RETURN v_id;
END $$;

CREATE OR REPLACE FUNCTION fn_set_admin_password(p_actor int, p_admin_id int, p_new_password text)
RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
BEGIN
    IF NOT fn_is_dbadmin(p_actor) THEN
        RAISE EXCEPTION 'Недостаточно прав: операция доступна администратору БД' USING ERRCODE = '42501';
    END IF;
    IF p_new_password IS NULL OR length(p_new_password) < 8 OR octet_length(p_new_password) > 72 THEN
        RAISE EXCEPTION 'Пароль должен содержать не менее 8 символов и не более 72 байт' USING ERRCODE = '23514';
    END IF;
    INSERT INTO admin_actions (admin_id, action_type, details)
    VALUES (p_actor, 'user_management', format('Сброшен пароль пользователя с кодом %s', p_admin_id));

    UPDATE administrators
    SET password_hash = public.crypt(p_new_password, public.gen_salt('bf', 11))
    WHERE admin_id = p_admin_id;
END $$;

CREATE OR REPLACE FUNCTION fn_set_admin_active(p_actor int, p_admin_id int, p_active boolean)
RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
BEGIN
    IF NOT fn_is_dbadmin(p_actor) THEN
        RAISE EXCEPTION 'Недостаточно прав: операция доступна администратору БД' USING ERRCODE = '42501';
    END IF;
    INSERT INTO admin_actions (admin_id, action_type, details)
    VALUES (p_actor, 'user_management',
            format('Пользователь с кодом %s: %s', p_admin_id,
                   CASE WHEN p_active THEN 'активирован' ELSE 'заблокирован' END));

    UPDATE administrators SET is_active = p_active WHERE admin_id = p_admin_id;
END $$;

CREATE OR REPLACE FUNCTION fn_upsert_computer(p_host varchar, p_os_name varchar, p_os_version varchar,
                                              p_os_arch varchar, p_cpu_model varchar,
                                              p_cpu_cores int, p_cpu_mhz int, p_ram_mb int)
RETURNS int
LANGUAGE plpgsql AS $$
DECLARE
    v_id int;
BEGIN
    PERFORM fn_require_actor(NULL);
    SELECT computer_id INTO v_id FROM computers WHERE host_name = p_host;
    IF v_id IS NULL THEN
        SELECT min(computer_id) INTO v_id FROM computers WHERE is_active
        HAVING count(*) = 1;
    END IF;

    IF v_id IS NULL THEN
        INSERT INTO computers (host_name, os_name, os_version, os_architecture,
                               cpu_model, cpu_cores, cpu_max_mhz, ram_total_mb)
        VALUES (p_host, p_os_name, p_os_version, p_os_arch, p_cpu_model, p_cpu_cores, p_cpu_mhz, p_ram_mb)
        RETURNING computer_id INTO v_id;
    ELSE
        UPDATE computers
        SET host_name = p_host, os_name = p_os_name, os_version = p_os_version,
            os_architecture = p_os_arch, cpu_model = p_cpu_model, cpu_cores = p_cpu_cores,
            cpu_max_mhz = p_cpu_mhz, ram_total_mb = p_ram_mb
        WHERE computer_id = v_id;
    END IF;
    RETURN v_id;
END $$;

CREATE OR REPLACE FUNCTION fn_sync_volumes(p_computer_id int, p_volumes jsonb) RETURNS int
LANGUAGE plpgsql AS $$
DECLARE
    v_cnt int;
BEGIN
    PERFORM fn_require_actor(NULL);
    INSERT INTO disk_volumes (computer_id, mount_point, label, file_system, total_gb)
    SELECT p_computer_id, v.mount_point, COALESCE(v.label, ''), COALESCE(v.file_system, ''), v.total_gb
    FROM jsonb_to_recordset(COALESCE(p_volumes, '[]'::jsonb))
         AS v(mount_point text, label text, file_system text, total_gb numeric)
    WHERE v.total_gb > 0
    ON CONFLICT (computer_id, mount_point) DO UPDATE
        SET label = EXCLUDED.label,
            file_system = EXCLUDED.file_system,
            total_gb = EXCLUDED.total_gb;
    GET DIAGNOSTICS v_cnt = ROW_COUNT;
    RETURN v_cnt;
END $$;

CREATE OR REPLACE FUNCTION fn_save_snapshot(p_computer_id int, p_admin_id int, p_kind varchar,
                                            p_taken_at timestamptz, p_metrics jsonb,
                                            p_processes jsonb, p_connections jsonb, p_disks jsonb)
RETURNS bigint
LANGUAGE plpgsql AS $$
DECLARE
    v_id bigint;
BEGIN
    PERFORM fn_require_actor(p_admin_id);
    INSERT INTO snapshots (computer_id, admin_id, taken_at, kind)
    VALUES (p_computer_id, p_admin_id, COALESCE(p_taken_at, now()), COALESCE(p_kind, 'auto'))
    RETURNING snapshot_id INTO v_id;

    INSERT INTO metric_values (snapshot_id, metric_type_id, value)
    SELECT v_id, mt.metric_type_id, m.value
    FROM jsonb_to_recordset(COALESCE(p_metrics, '[]'::jsonb)) AS m(code text, value numeric)
    JOIN metric_types mt ON mt.code = m.code;

    INSERT INTO programs (name, exe_path)
    SELECT DISTINCT btrim(p.name), btrim(COALESCE(p.path, ''))
    FROM jsonb_to_recordset(COALESCE(p_processes, '[]'::jsonb)) AS p(name text, path text)
    WHERE btrim(COALESCE(p.name, '')) <> ''
    ON CONFLICT (name, exe_path) DO NOTHING;

    INSERT INTO process_records (snapshot_id, program_id, pid, owner_name, cpu_percent, ram_mb,
                                 disk_read_kbps, disk_write_kbps, thread_count)
    SELECT v_id, pg.program_id, p.pid, COALESCE(p.owner, ''),
           COALESCE(p.cpu, 0), COALESCE(p.ram_mb, 0),
           COALESCE(p.disk_read, 0), COALESCE(p.disk_write, 0), COALESCE(p.threads, 0)
    FROM jsonb_to_recordset(COALESCE(p_processes, '[]'::jsonb))
         AS p(pid int, name text, path text, owner text, cpu numeric, ram_mb numeric,
              disk_read numeric, disk_write numeric, threads int)
    JOIN programs pg ON pg.name = btrim(p.name) AND pg.exe_path = btrim(COALESCE(p.path, ''))
    ON CONFLICT (snapshot_id, pid) DO NOTHING;

    INSERT INTO net_connections (snapshot_id, record_id, protocol, local_address, local_port,
                                 remote_address, remote_port, state)
    SELECT v_id, pr.record_id, upper(c.protocol), c.local_address::inet, c.local_port,
           NULLIF(c.remote_address, '')::inet, c.remote_port, c.state
    FROM jsonb_to_recordset(COALESCE(p_connections, '[]'::jsonb))
         AS c(pid int, protocol text, local_address text, local_port int,
              remote_address text, remote_port int, state text)
    LEFT JOIN process_records pr ON pr.snapshot_id = v_id AND pr.pid = c.pid;

    INSERT INTO disk_states (snapshot_id, volume_id, free_gb)
    SELECT v_id, v.volume_id, d.free_gb
    FROM jsonb_to_recordset(COALESCE(p_disks, '[]'::jsonb)) AS d(mount_point text, free_gb numeric)
    JOIN disk_volumes v ON v.computer_id = p_computer_id AND v.mount_point = d.mount_point;

    RETURN v_id;
END $$;

CREATE OR REPLACE FUNCTION fn_snapshot_at(p_computer_id int, p_moment timestamptz) RETURNS bigint
LANGUAGE sql STABLE AS $$
    SELECT snapshot_id
    FROM snapshots
    WHERE computer_id = p_computer_id AND taken_at <= p_moment
    ORDER BY taken_at DESC
    LIMIT 1;
$$;

CREATE OR REPLACE PROCEDURE sp_log_action(p_admin_id int, p_computer_id int, p_type varchar,
                                          p_pid int, p_name varchar, p_success boolean, p_details text)
LANGUAGE plpgsql AS $$
BEGIN
    PERFORM fn_require_actor(p_admin_id);
    IF p_type NOT IN ('kill_process','manual_snapshot') THEN
        RAISE EXCEPTION 'Invalid action' USING ERRCODE = '42501';
    END IF;
    INSERT INTO admin_actions (admin_id, computer_id, action_type, target_pid, target_name, is_success, details)
    VALUES (p_admin_id, p_computer_id, p_type, p_pid, p_name, COALESCE(p_success, true), p_details);
END $$;

CREATE OR REPLACE PROCEDURE sp_acknowledge_alerts(p_admin_id int, p_computer_id int DEFAULT NULL,
                                                  p_alert_id bigint DEFAULT NULL)
LANGUAGE plpgsql AS $$
DECLARE
    v_cnt int;
BEGIN
    PERFORM fn_require_actor(p_admin_id);
    UPDATE load_alerts a
    SET acknowledged_by = p_admin_id, acknowledged_at = now()
    FROM snapshots s
    WHERE s.snapshot_id = a.snapshot_id
      AND a.acknowledged_at IS NULL
      AND (p_alert_id IS NULL OR a.alert_id = p_alert_id)
      AND (p_computer_id IS NULL OR s.computer_id = p_computer_id);
    GET DIAGNOSTICS v_cnt = ROW_COUNT;

    IF v_cnt > 0 THEN
        INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
        VALUES (p_admin_id, p_computer_id, 'acknowledge', format('Подтверждено оповещений: %s', v_cnt));
    END IF;
END $$;

CREATE OR REPLACE PROCEDURE sp_archive_old_snapshots(p_admin_id int, p_computer_id int DEFAULT NULL,
                                                     p_older_than_days int DEFAULT NULL)
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
DECLARE
    r          record;
    v_cut      timestamptz;
    v_deleted  bigint;
    v_total    bigint := 0;
BEGIN
    IF NOT fn_is_dbadmin(p_admin_id) THEN
        RAISE EXCEPTION 'Недостаточно прав: архивирование доступно администратору БД' USING ERRCODE = '42501';
    END IF;

    FOR r IN
        SELECT c.computer_id, COALESCE(p_older_than_days, mp.retention_days) AS keep_days
        FROM computers c
        JOIN monitoring_policies mp ON mp.computer_id = c.computer_id
        WHERE p_computer_id IS NULL OR c.computer_id = p_computer_id
    LOOP
        v_cut := date_trunc('day', now()) - make_interval(days => r.keep_days);

        INSERT INTO metric_daily_stats (computer_id, metric_type_id, stat_date,
                                        avg_value, min_value, max_value, samples_count)
        SELECT s.computer_id, mv.metric_type_id, s.taken_at::date,
               round(avg(mv.value), 2), min(mv.value), max(mv.value), count(*)
        FROM snapshots s
        JOIN metric_values mv ON mv.snapshot_id = s.snapshot_id
        WHERE s.computer_id = r.computer_id AND s.taken_at < v_cut
        GROUP BY s.computer_id, mv.metric_type_id, s.taken_at::date
        ON CONFLICT (computer_id, metric_type_id, stat_date) DO UPDATE
            SET avg_value     = EXCLUDED.avg_value,
                min_value     = EXCLUDED.min_value,
                max_value     = EXCLUDED.max_value,
                samples_count = EXCLUDED.samples_count;

        DELETE FROM snapshots WHERE computer_id = r.computer_id AND taken_at < v_cut;
        GET DIAGNOSTICS v_deleted = ROW_COUNT;
        v_total := v_total + v_deleted;
    END LOOP;

    DELETE FROM programs pg
    WHERE NOT EXISTS (SELECT 1 FROM process_records pr WHERE pr.program_id = pg.program_id);

    INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
    VALUES (p_admin_id, p_computer_id, 'archive',
            format('Удалено детальных снимков: %s (результат свёрнут в metric_daily_stats)', v_total));
END $$;

CREATE OR REPLACE FUNCTION fn_report_top_processes(p_computer_id int, p_from timestamptz, p_to timestamptz,
                                                   p_sort varchar DEFAULT 'cpu', p_limit int DEFAULT 10)
RETURNS TABLE (program_name varchar, avg_cpu numeric, max_cpu numeric,
               avg_ram_mb numeric, max_ram_mb numeric, avg_disk_kbps numeric, appearances bigint)
LANGUAGE sql STABLE AS $$
    SELECT pg.name,
           round(avg(pr.cpu_percent), 2),
           max(pr.cpu_percent),
           round(avg(pr.ram_mb), 1),
           max(pr.ram_mb),
           round(avg(pr.disk_read_kbps + pr.disk_write_kbps), 1),
           count(*)
    FROM process_records pr
    JOIN snapshots s  ON s.snapshot_id = pr.snapshot_id
    JOIN programs  pg ON pg.program_id = pr.program_id
    WHERE s.computer_id = p_computer_id
      AND s.taken_at >= p_from AND s.taken_at < p_to
    GROUP BY pg.program_id, pg.name
    ORDER BY CASE p_sort
                 WHEN 'ram'  THEN avg(pr.ram_mb)
                 WHEN 'disk' THEN avg(pr.disk_read_kbps + pr.disk_write_kbps)
                 ELSE avg(pr.cpu_percent)
             END DESC,
             pg.name
    LIMIT p_limit;
$$;

CREATE OR REPLACE FUNCTION fn_report_load_summary(p_computer_id int, p_from timestamptz, p_to timestamptz)
RETURNS TABLE (metric_code varchar, metric_title varchar, unit varchar,
               avg_value numeric, min_value numeric, max_value numeric, p95_value numeric, samples bigint)
LANGUAGE sql STABLE AS $$
    SELECT mt.code, mt.title, mt.unit,
           round(avg(mv.value), 2),
           min(mv.value),
           max(mv.value),
           round((percentile_cont(0.95) WITHIN GROUP (ORDER BY mv.value::float8))::numeric, 2),
           count(*)
    FROM metric_values mv
    JOIN snapshots    s  ON s.snapshot_id = mv.snapshot_id
    JOIN metric_types mt ON mt.metric_type_id = mv.metric_type_id
    WHERE s.computer_id = p_computer_id
      AND s.taken_at >= p_from AND s.taken_at < p_to
    GROUP BY mt.metric_type_id, mt.code, mt.title, mt.unit
    ORDER BY mt.metric_type_id;
$$;

CREATE OR REPLACE FUNCTION fn_report_peak_intervals(p_computer_id int, p_from timestamptz, p_to timestamptz,
                                                    p_metric_code varchar, p_threshold numeric DEFAULT NULL,
                                                    p_max_gap_sec int DEFAULT 120)
RETURNS TABLE (interval_start timestamptz, interval_end timestamptz, duration_sec int,
               peak_value numeric, avg_value numeric, points bigint)
LANGUAGE sql STABLE AS $$
    WITH thr AS (
        SELECT metric_type_id, COALESCE(p_threshold, warn_threshold) AS t
        FROM metric_types
        WHERE code = p_metric_code
    ),
    pts AS (
        SELECT s.taken_at, mv.value, mv.value >= thr.t AS hot
        FROM snapshots s
        JOIN metric_values mv ON mv.snapshot_id = s.snapshot_id
        JOIN thr ON thr.metric_type_id = mv.metric_type_id
        WHERE s.computer_id = p_computer_id
          AND s.taken_at >= p_from AND s.taken_at < p_to
          AND thr.t IS NOT NULL
    ),
    marked AS (
        SELECT taken_at, value, hot,
               CASE WHEN hot AND (lag(hot) OVER w IS DISTINCT FROM true
                                  OR taken_at - lag(taken_at) OVER w > make_interval(secs => p_max_gap_sec))
                    THEN 1 ELSE 0 END AS brk
        FROM pts
        WINDOW w AS (ORDER BY taken_at)
    ),
    grp AS (
        SELECT taken_at, value, hot, sum(brk) OVER (ORDER BY taken_at) AS g
        FROM marked
    )
    SELECT min(taken_at),
           max(taken_at),
           extract(epoch FROM max(taken_at) - min(taken_at))::int,
           max(value),
           round(avg(value), 2),
           count(*)
    FROM grp
    WHERE hot
    GROUP BY g
    ORDER BY 1;
$$;

CREATE OR REPLACE FUNCTION fn_metric_timeline(p_computer_id int, p_metric_code varchar,
                                              p_from timestamptz, p_to timestamptz,
                                              p_max_points int DEFAULT 500)
RETURNS TABLE (taken_at timestamptz, value float8)
LANGUAGE sql STABLE AS $$
    WITH pts AS (
        SELECT s.taken_at AS ts, mv.value AS v,
               row_number() OVER (ORDER BY s.taken_at) AS rn,
               count(*) OVER () AS cnt
        FROM snapshots s
        JOIN metric_values mv ON mv.snapshot_id = s.snapshot_id
        JOIN metric_types  mt ON mt.metric_type_id = mv.metric_type_id
        WHERE s.computer_id = p_computer_id
          AND mt.code = p_metric_code
          AND s.taken_at >= p_from AND s.taken_at < p_to
    )
    SELECT ts, v::float8
    FROM pts
    WHERE rn % GREATEST(1, ceil(cnt::numeric / GREATEST(p_max_points, 1))::int) = 0
    ORDER BY ts;
$$;

CREATE OR REPLACE FUNCTION fn_db_stats()
RETURNS TABLE (table_name text, row_estimate bigint, total_size text)
LANGUAGE sql STABLE AS $$
    SELECT c.relname::text,
           GREATEST(c.reltuples, 0)::bigint,
           pg_size_pretty(pg_total_relation_size(c.oid))
    FROM pg_class c
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'tracker' AND c.relkind = 'r'
    ORDER BY pg_total_relation_size(c.oid) DESC;
$$;
