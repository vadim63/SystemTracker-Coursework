SET search_path TO tracker, public;

CREATE OR REPLACE FUNCTION trg_snapshot_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM computers
                   WHERE computer_id = NEW.computer_id AND is_active) THEN
        RAISE EXCEPTION 'Компьютер с идентификатором % не зарегистрирован или отключён от мониторинга',
            NEW.computer_id USING ERRCODE = '23514';
    END IF;
    IF NEW.taken_at > now() + interval '5 minutes' THEN
        RAISE EXCEPTION 'Время снимка (%) лежит в будущем', NEW.taken_at
            USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_snapshots_validate
    BEFORE INSERT ON snapshots
    FOR EACH ROW EXECUTE FUNCTION trg_snapshot_validate();

CREATE OR REPLACE FUNCTION trg_metric_value_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_unit  varchar(15);
    v_code  varchar(30);
BEGIN
    SELECT unit, code INTO v_unit, v_code
    FROM metric_types WHERE metric_type_id = NEW.metric_type_id;

    IF v_unit = '%' AND NEW.value > 100 THEN
        RAISE EXCEPTION 'Значение показателя % (%) не может превышать 100 %%', v_code, NEW.value
            USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_metric_values_validate
    BEFORE INSERT OR UPDATE OF value ON metric_values
    FOR EACH ROW EXECUTE FUNCTION trg_metric_value_validate();

CREATE OR REPLACE FUNCTION trg_metric_value_alert() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_warn   numeric(12,2);
    v_crit   numeric(12,2);
    v_sev    varchar(10);
    v_thr    numeric(12,2);
    v_taken  timestamptz;
BEGIN
    SELECT warn_threshold, crit_threshold INTO v_warn, v_crit
    FROM metric_types WHERE metric_type_id = NEW.metric_type_id;

    IF v_crit IS NOT NULL AND NEW.value >= v_crit THEN
        v_sev := 'critical';  v_thr := v_crit;
    ELSIF v_warn IS NOT NULL AND NEW.value >= v_warn THEN
        v_sev := 'warning';   v_thr := v_warn;
    ELSE
        IF TG_OP = 'UPDATE' THEN
            DELETE FROM load_alerts
            WHERE snapshot_id = NEW.snapshot_id
              AND metric_type_id = NEW.metric_type_id
              AND acknowledged_at IS NULL;
        END IF;
        RETURN NULL;
    END IF;

    SELECT taken_at INTO v_taken FROM snapshots WHERE snapshot_id = NEW.snapshot_id;

    INSERT INTO load_alerts (snapshot_id, metric_type_id, severity, metric_value, threshold, detected_at)
    VALUES (NEW.snapshot_id, NEW.metric_type_id, v_sev, NEW.value, v_thr, v_taken)
    ON CONFLICT (snapshot_id, metric_type_id)
    DO UPDATE SET severity     = EXCLUDED.severity,
                  metric_value = EXCLUDED.metric_value,
                  threshold    = EXCLUDED.threshold;
    RETURN NULL;
END $$;

CREATE TRIGGER trg_metric_values_alert
    AFTER INSERT OR UPDATE OF value ON metric_values
    FOR EACH ROW EXECUTE FUNCTION trg_metric_value_alert();

CREATE OR REPLACE FUNCTION trg_disk_state_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_total numeric(10,2);
BEGIN
    SELECT total_gb INTO v_total FROM disk_volumes WHERE volume_id = NEW.volume_id;
    IF NEW.free_gb > v_total THEN
        RAISE EXCEPTION 'Свободное место (% ГБ) превышает ёмкость тома (% ГБ)', NEW.free_gb, v_total
            USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_disk_states_validate
    BEFORE INSERT OR UPDATE OF free_gb ON disk_states
    FOR EACH ROW EXECUTE FUNCTION trg_disk_state_validate();

CREATE OR REPLACE FUNCTION trg_program_normalize() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    NEW.name     := btrim(NEW.name);
    NEW.exe_path := btrim(COALESCE(NEW.exe_path, ''));
    IF NEW.name = '' THEN
        RAISE EXCEPTION 'Имя программы не может быть пустым' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_programs_normalize
    BEFORE INSERT OR UPDATE ON programs
    FOR EACH ROW EXECUTE FUNCTION trg_program_normalize();

CREATE OR REPLACE FUNCTION trg_computer_default_policy() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO monitoring_policies (computer_id) VALUES (NEW.computer_id);
    RETURN NULL;
END $$;

CREATE TRIGGER trg_computers_default_policy
    AFTER INSERT ON computers
    FOR EACH ROW EXECUTE FUNCTION trg_computer_default_policy();

CREATE OR REPLACE FUNCTION trg_policy_touch() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    NEW.updated_at := now();
    RETURN NEW;
END $$;

CREATE TRIGGER trg_policies_touch
    BEFORE UPDATE ON monitoring_policies
    FOR EACH ROW EXECUTE FUNCTION trg_policy_touch();

CREATE OR REPLACE FUNCTION trg_policy_audit() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.updated_by IS NOT NULL
       AND (NEW.interval_sec, NEW.retention_days, NEW.collect_processes, NEW.collect_network)
           IS DISTINCT FROM
           (OLD.interval_sec, OLD.retention_days, OLD.collect_processes, OLD.collect_network) THEN
        INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
        VALUES (NEW.updated_by, NEW.computer_id, 'change_policy',
                format('Интервал: %s→%s с; хранение: %s→%s сут; процессы: %s→%s; сеть: %s→%s',
                       OLD.interval_sec, NEW.interval_sec,
                       OLD.retention_days, NEW.retention_days,
                       OLD.collect_processes, NEW.collect_processes,
                       OLD.collect_network, NEW.collect_network));
    END IF;
    RETURN NULL;
END $$;

CREATE TRIGGER trg_policies_audit
    AFTER UPDATE ON monitoring_policies
    FOR EACH ROW EXECUTE FUNCTION trg_policy_audit();

CREATE OR REPLACE FUNCTION trg_admin_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_dba_role  smallint;
    v_others    int;
    v_loses     boolean;
BEGIN
    SELECT role_id INTO v_dba_role FROM roles WHERE code = 'dbadmin';

    IF TG_OP = 'DELETE' THEN
        v_loses := true;
    ELSE
        v_loses := (NOT NEW.is_active) OR (NEW.role_id <> OLD.role_id);
    END IF;

    IF OLD.role_id = v_dba_role AND OLD.is_active AND v_loses THEN
        SELECT count(*) INTO v_others
        FROM administrators
        WHERE role_id = v_dba_role AND is_active AND admin_id <> OLD.admin_id;
        IF v_others = 0 THEN
            RAISE EXCEPTION 'Нельзя удалить, отключить или понизить последнего активного администратора БД'
                USING ERRCODE = '23514';
        END IF;
    END IF;

    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_administrators_guard
    BEFORE UPDATE OR DELETE ON administrators
    FOR EACH ROW EXECUTE FUNCTION trg_admin_guard();

CREATE OR REPLACE FUNCTION trg_actions_immutable() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'Записи журнала действий нельзя изменять или удалять'
        USING ERRCODE = '23514';
END $$;

CREATE TRIGGER trg_admin_actions_immutable
    BEFORE UPDATE OR DELETE ON admin_actions
    FOR EACH ROW EXECUTE FUNCTION trg_actions_immutable();
