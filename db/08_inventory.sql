SET search_path TO tracker, public;


CREATE TABLE hardware_components (
    component_id    int           GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    computer_id     int           NOT NULL REFERENCES computers (computer_id) ON DELETE CASCADE,
    type_code       varchar(12)   NOT NULL
                    CHECK (type_code IN ('MOTHERBOARD', 'CPU', 'RAM', 'SSD', 'HDD', 'GPU',
                                         'PSU', 'COOLER', 'NIC', 'MONITOR')),
    vendor          varchar(100)  CHECK (vendor IS NULL OR btrim(vendor) <> ''),
    model           varchar(150)  NOT NULL CHECK (btrim(model) <> ''),
    serial_number   varchar(60)   UNIQUE,
    specification   varchar(200)  NOT NULL DEFAULT '',
    installed_on    date          NOT NULL DEFAULT current_date,
    warranty_until  date,
    status          varchar(12)   NOT NULL DEFAULT 'installed'
                    CHECK (status IN ('installed', 'faulty', 'replaced', 'removed')),
    removed_on      date,
    replaced_by     int           REFERENCES hardware_components (component_id) ON DELETE SET NULL,
    price_rub       numeric(10,2) CHECK (price_rub IS NULL OR price_rub >= 0),
    notes           text,
    CHECK (warranty_until IS NULL OR warranty_until >= installed_on),
    CHECK (removed_on IS NULL OR removed_on >= installed_on),
    CHECK ((status IN ('installed', 'faulty')) = (removed_on IS NULL)),
    CHECK (replaced_by IS NULL OR replaced_by <> component_id)
);
COMMENT ON TABLE hardware_components IS 'Комплектующие компьютера: текущие и снятые (история замен)';
COMMENT ON COLUMN hardware_components.replaced_by IS 'Комплектующее, установленное взамен данного';

CREATE TABLE incidents (
    incident_id   int           GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    computer_id   int           NOT NULL REFERENCES computers (computer_id) ON DELETE CASCADE,
    title         varchar(200)  NOT NULL CHECK (length(btrim(title)) >= 5),
    description   text          NOT NULL DEFAULT '',
    priority      varchar(10)   NOT NULL DEFAULT 'normal'
                  CHECK (priority IN ('critical', 'high', 'normal', 'low')),
    status        varchar(12)   NOT NULL DEFAULT 'new'
                  CHECK (status IN ('new', 'in_progress', 'waiting', 'resolved', 'closed')),
    alert_id      bigint        REFERENCES load_alerts (alert_id) ON DELETE SET NULL,
    component_id  int           REFERENCES hardware_components (component_id) ON DELETE SET NULL,
    created_by    int           REFERENCES administrators (admin_id),
    assigned_to   int           REFERENCES administrators (admin_id),
    created_at    timestamptz   NOT NULL DEFAULT now(),
    closed_at     timestamptz,
    resolution    text,
    CHECK (closed_at IS NULL OR closed_at >= created_at)
);
COMMENT ON TABLE incidents IS 'Инциденты: сбои и неполадки, требующие действий администратора';
COMMENT ON COLUMN incidents.created_by IS 'NULL — инцидент создан автоматически по критическому оповещению';

CREATE TABLE maintenance_records (
    record_id     int          GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    computer_id   int          NOT NULL REFERENCES computers (computer_id) ON DELETE CASCADE,
    work_type     varchar(40)  NOT NULL
                  CHECK (work_type IN ('Очистка от пыли', 'Замена термопасты', 'Обновление драйверов',
                                       'Проверка дисков', 'Резервное копирование',
                                       'Установка обновлений ОС', 'Замена комплектующего')),
    admin_id      int          NOT NULL REFERENCES administrators (admin_id),
    component_id  int          REFERENCES hardware_components (component_id) ON DELETE SET NULL,
    performed_at  timestamptz  NOT NULL DEFAULT now(),
    duration_min  smallint     NOT NULL DEFAULT 0 CHECK (duration_min BETWEEN 0 AND 1440),
    notes         text
);
COMMENT ON TABLE maintenance_records IS 'Выполненные работы по обслуживанию компьютера';

CREATE TABLE login_attempts (
    attempt_id    bigint       GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    login         varchar(40)  NOT NULL,
    admin_id      int          REFERENCES administrators (admin_id) ON DELETE SET NULL,
    attempted_at  timestamptz  NOT NULL DEFAULT now(),
    is_success    boolean      NOT NULL,
    reason        varchar(25)  NOT NULL
                  CHECK (reason IN ('ok', 'unknown_login', 'inactive', 'locked',
                                    'wrong_password', 'wrong_password_locked'))
);
COMMENT ON TABLE login_attempts IS 'Журнал попыток входа в приложение';

CREATE INDEX ix_hw_computer_status   ON hardware_components (computer_id, status);
CREATE INDEX ix_hw_warranty          ON hardware_components (warranty_until) WHERE status = 'installed';
CREATE INDEX ix_incidents_status     ON incidents (status, created_at DESC);
CREATE INDEX ix_incidents_alert      ON incidents (alert_id) WHERE alert_id IS NOT NULL;
CREATE INDEX ix_maint_computer_time  ON maintenance_records (computer_id, performed_at DESC);
CREATE INDEX ix_login_attempts_time  ON login_attempts (attempted_at DESC);
CREATE INDEX ix_login_attempts_login ON login_attempts (login, attempted_at DESC);

CREATE OR REPLACE FUNCTION fn_component_type_title(p_code varchar) RETURNS varchar
LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE p_code
        WHEN 'MOTHERBOARD' THEN 'Системная плата'      WHEN 'CPU'     THEN 'Процессор'
        WHEN 'RAM'         THEN 'Модуль памяти'        WHEN 'SSD'     THEN 'Твердотельный накопитель'
        WHEN 'HDD'         THEN 'Жёсткий диск'         WHEN 'GPU'     THEN 'Видеокарта'
        WHEN 'PSU'         THEN 'Блок питания'         WHEN 'COOLER'  THEN 'Система охлаждения'
        WHEN 'NIC'         THEN 'Сетевой адаптер'      WHEN 'MONITOR' THEN 'Монитор'
        ELSE p_code END::varchar;
$$;

CREATE OR REPLACE FUNCTION fn_priority_title(p_code varchar) RETURNS varchar
LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE p_code WHEN 'critical' THEN 'Критический' WHEN 'high' THEN 'Высокий'
                       WHEN 'normal' THEN 'Обычный' WHEN 'low' THEN 'Низкий' ELSE p_code END::varchar;
$$;

CREATE OR REPLACE FUNCTION fn_reaction_hours(p_code varchar) RETURNS int
LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE p_code WHEN 'critical' THEN 2 WHEN 'high' THEN 8 WHEN 'normal' THEN 24 ELSE 72 END;
$$;

CREATE OR REPLACE FUNCTION fn_status_title(p_code varchar) RETURNS varchar
LANGUAGE sql IMMUTABLE AS $$
    SELECT CASE p_code WHEN 'new' THEN 'Новый' WHEN 'in_progress' THEN 'В работе'
                       WHEN 'waiting' THEN 'Ожидает запчасть' WHEN 'resolved' THEN 'Решён'
                       WHEN 'closed' THEN 'Закрыт' ELSE p_code END::varchar;
$$;

CREATE OR REPLACE FUNCTION fn_status_is_final(p_code varchar) RETURNS boolean
LANGUAGE sql IMMUTABLE AS $$
    SELECT p_code IN ('resolved', 'closed');
$$;

CREATE VIEW v_hardware AS
SELECT h.component_id, h.computer_id, h.type_code, fn_component_type_title(h.type_code) AS type_title,
       h.vendor AS vendor_name, h.model, h.serial_number, h.specification,
       h.installed_on, h.warranty_until, h.status, h.removed_on, h.price_rub,
       h.replaced_by, h.notes,
       CASE WHEN h.warranty_until IS NULL THEN NULL
            ELSE h.warranty_until - current_date END AS warranty_days_left
FROM hardware_components h;

CREATE VIEW v_incidents AS
SELECT i.incident_id, i.computer_id, i.title, i.description,
       i.priority AS priority_code, fn_priority_title(i.priority) AS priority_title,
       fn_reaction_hours(i.priority) AS reaction_hours,
       i.status AS status_code, fn_status_title(i.status) AS status_title,
       fn_status_is_final(i.status) AS is_final,
       i.alert_id, i.component_id,
       COALESCE(cb.login, 'система') AS created_by_login,
       ab.login AS assigned_login, i.assigned_to,
       i.created_at, i.closed_at, i.resolution,
       (NOT fn_status_is_final(i.status)
        AND now() > i.created_at + make_interval(hours => fn_reaction_hours(i.priority))) AS is_overdue
FROM incidents i
LEFT JOIN administrators cb ON cb.admin_id = i.created_by
LEFT JOIN administrators ab ON ab.admin_id = i.assigned_to;

CREATE OR REPLACE FUNCTION trg_hw_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    NEW.model := btrim(NEW.model);
    NEW.vendor := NULLIF(btrim(NEW.vendor), '');
    NEW.serial_number := NULLIF(upper(btrim(NEW.serial_number)), '');

    IF NEW.type_code = 'CPU' AND NEW.vendor IS NOT NULL AND lower(NEW.vendor) NOT IN ('intel', 'amd') THEN
        RAISE EXCEPTION 'Производитель «%» не выпускает процессоры: укажите Intel или AMD', NEW.vendor
            USING ERRCODE = '23514';
    END IF;

    IF NEW.type_code IN ('MOTHERBOARD', 'CPU') AND NEW.status = 'installed' AND EXISTS (
        SELECT 1 FROM hardware_components h
        WHERE h.computer_id = NEW.computer_id AND h.type_code = NEW.type_code
          AND h.status = 'installed' AND h.component_id IS DISTINCT FROM NEW.component_id) THEN
        RAISE EXCEPTION 'На компьютере уже установлено комплектующее типа «%»; сначала оформите замену',
            fn_component_type_title(NEW.type_code) USING ERRCODE = '23514';
    END IF;

    IF NEW.status IN ('replaced', 'removed') AND NEW.removed_on IS NULL THEN
        NEW.removed_on := current_date;
    END IF;
    IF NEW.status IN ('installed', 'faulty') THEN
        NEW.removed_on := NULL;
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_hardware_validate
    BEFORE INSERT OR UPDATE ON hardware_components
    FOR EACH ROW EXECUTE FUNCTION trg_hw_validate();

CREATE OR REPLACE FUNCTION trg_hw_faulty_incident() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.status = 'faulty' AND (TG_OP = 'INSERT' OR OLD.status <> 'faulty') THEN
        INSERT INTO incidents (computer_id, title, description, priority, status, component_id)
        VALUES (NEW.computer_id,
                'Неисправность: ' || fn_component_type_title(NEW.type_code) || ' ' || NEW.model,
                'Комплектующее отмечено как неисправное', 'high', 'new', NEW.component_id);
    END IF;
    RETURN NULL;
END $$;

CREATE TRIGGER trg_hardware_faulty_incident
    AFTER INSERT OR UPDATE OF status ON hardware_components
    FOR EACH ROW EXECUTE FUNCTION trg_hw_faulty_incident();

CREATE OR REPLACE FUNCTION trg_incident_validate() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'UPDATE' AND fn_status_is_final(OLD.status) AND fn_status_is_final(NEW.status)
       AND (NEW.title, NEW.description, NEW.priority, NEW.assigned_to)
           IS DISTINCT FROM (OLD.title, OLD.description, OLD.priority, OLD.assigned_to) THEN
        RAISE EXCEPTION 'Инцидент № % закрыт; для изменения его нужно открыть повторно', OLD.incident_id
            USING ERRCODE = '23514';
    END IF;

    IF fn_status_is_final(NEW.status) THEN
        IF NEW.resolution IS NULL OR btrim(NEW.resolution) = '' THEN
            RAISE EXCEPTION 'Для закрытия инцидента укажите решение' USING ERRCODE = '23514';
        END IF;
        NEW.closed_at := COALESCE(NEW.closed_at, now());
    ELSE
        NEW.closed_at := NULL;
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER trg_incidents_validate
    BEFORE INSERT OR UPDATE ON incidents
    FOR EACH ROW EXECUTE FUNCTION trg_incident_validate();

CREATE OR REPLACE FUNCTION trg_alert_incident() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    v_comp  int;
    v_title varchar(80);
BEGIN
    IF NEW.severity <> 'critical' THEN RETURN NULL; END IF;

    SELECT s.computer_id INTO v_comp FROM snapshots s WHERE s.snapshot_id = NEW.snapshot_id;
    SELECT title INTO v_title FROM metric_types WHERE metric_type_id = NEW.metric_type_id;

    IF EXISTS (SELECT 1
               FROM incidents i
               JOIN load_alerts la ON la.alert_id = i.alert_id
               WHERE i.computer_id = v_comp AND NOT fn_status_is_final(i.status)
                 AND la.metric_type_id = NEW.metric_type_id) THEN
        RETURN NULL;
    END IF;

    INSERT INTO incidents (computer_id, title, description, priority, status, alert_id, created_at)
    VALUES (v_comp,
            'Критическая нагрузка: ' || v_title,
            format('Значение %s при пороге %s', NEW.metric_value, NEW.threshold),
            'high', 'new', NEW.alert_id, NEW.detected_at);
    RETURN NULL;
END $$;

CREATE TRIGGER trg_load_alerts_incident
    AFTER INSERT ON load_alerts
    FOR EACH ROW EXECUTE FUNCTION trg_alert_incident();

CREATE TRIGGER trg_login_attempts_immutable
    BEFORE UPDATE OR DELETE ON login_attempts
    FOR EACH ROW EXECUTE FUNCTION trg_actions_immutable();

CREATE OR REPLACE FUNCTION fn_add_component(p_actor int, p_computer_id int, p_type_code varchar,
                                            p_vendor varchar, p_model varchar, p_serial varchar,
                                            p_spec varchar, p_installed_on date, p_warranty date,
                                            p_price numeric)
RETURNS int
LANGUAGE plpgsql AS $$
DECLARE
    v_id int;
BEGIN
    INSERT INTO hardware_components (computer_id, type_code, vendor, model, serial_number,
                                     specification, installed_on, warranty_until, price_rub)
    VALUES (p_computer_id, upper(p_type_code), p_vendor, p_model, p_serial, COALESCE(p_spec, ''),
            COALESCE(p_installed_on, current_date), p_warranty, p_price)
    RETURNING component_id INTO v_id;

    INSERT INTO admin_actions (admin_id, computer_id, action_type, target_name, details)
    VALUES (p_actor, p_computer_id, 'hardware', p_model, 'Добавлено комплектующее');
    RETURN v_id;
END $$;

CREATE OR REPLACE PROCEDURE sp_replace_component(p_actor int, p_old_id int, p_vendor varchar,
                                                 p_model varchar, p_serial varchar, p_spec varchar,
                                                 p_warranty date, p_price numeric, p_reason text,
                                                 INOUT p_new_id int DEFAULT NULL)
LANGUAGE plpgsql AS $$
DECLARE
    o hardware_components%ROWTYPE;
BEGIN
    SELECT * INTO o FROM hardware_components WHERE component_id = p_old_id FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Комплектующее с кодом % не найдено', p_old_id USING ERRCODE = '23503';
    END IF;
    IF o.status NOT IN ('installed', 'faulty') THEN
        RAISE EXCEPTION 'Комплектующее уже снято с компьютера' USING ERRCODE = '23514';
    END IF;

    UPDATE hardware_components SET status = 'replaced', removed_on = current_date
    WHERE component_id = p_old_id;

    INSERT INTO hardware_components (computer_id, type_code, vendor, model, serial_number,
                                     specification, installed_on, warranty_until, price_rub)
    VALUES (o.computer_id, o.type_code, p_vendor, p_model, p_serial, COALESCE(p_spec, ''),
            current_date, p_warranty, p_price)
    RETURNING component_id INTO p_new_id;

    UPDATE hardware_components SET replaced_by = p_new_id WHERE component_id = p_old_id;

    UPDATE incidents
    SET status = 'closed', resolution = 'Комплектующее заменено: ' || p_model
    WHERE component_id = p_old_id AND NOT fn_status_is_final(status);

    INSERT INTO maintenance_records (computer_id, work_type, admin_id, component_id, duration_min, notes)
    VALUES (o.computer_id, 'Замена комплектующего', p_actor, p_new_id, 30, p_reason);

    INSERT INTO admin_actions (admin_id, computer_id, action_type, target_name, details)
    VALUES (p_actor, o.computer_id, 'hardware', p_model,
            format('Замена: %s → %s. Причина: %s', o.model, p_model, COALESCE(p_reason, '—')));
END $$;

CREATE OR REPLACE PROCEDURE sp_set_component_status(p_actor int, p_component_id int, p_status varchar)
LANGUAGE plpgsql AS $$
DECLARE
    v_comp int; v_model varchar; v_old varchar;
BEGIN
    SELECT computer_id, model, status INTO v_comp, v_model, v_old
    FROM hardware_components WHERE component_id = p_component_id FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Комплектующее с кодом % не найдено', p_component_id USING ERRCODE = '23503';
    END IF;
    IF (v_old, p_status) NOT IN (('installed', 'faulty'), ('installed', 'removed'),
                                 ('faulty', 'installed'), ('faulty', 'removed'), ('removed', 'installed')) THEN
        RAISE EXCEPTION 'Нельзя сменить состояние комплектующего: % → %', v_old, p_status
            USING ERRCODE = '23514';
    END IF;

    UPDATE hardware_components SET status = p_status WHERE component_id = p_component_id;

    INSERT INTO admin_actions (admin_id, computer_id, action_type, target_name, details)
    VALUES (p_actor, v_comp, 'hardware', v_model, 'Новое состояние: ' || p_status);
END $$;

CREATE OR REPLACE FUNCTION fn_create_incident(p_actor int, p_computer_id int, p_title varchar,
                                              p_description text, p_priority varchar,
                                              p_alert_id bigint DEFAULT NULL, p_component_id int DEFAULT NULL)
RETURNS int
LANGUAGE plpgsql AS $$
DECLARE
    v_id int;
BEGIN
    INSERT INTO incidents (computer_id, title, description, priority, status,
                           alert_id, component_id, created_by, assigned_to)
    VALUES (p_computer_id, btrim(p_title), COALESCE(p_description, ''), p_priority, 'new',
            p_alert_id, p_component_id, p_actor, p_actor)
    RETURNING incident_id INTO v_id;

    INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
    VALUES (p_actor, p_computer_id, 'incident', format('Зарегистрирован инцидент № %s', v_id));
    RETURN v_id;
END $$;

CREATE OR REPLACE PROCEDURE sp_change_incident_status(p_actor int, p_incident_id int, p_status varchar,
                                                      p_resolution text DEFAULT NULL)
LANGUAGE plpgsql AS $$
DECLARE
    v_comp int;
BEGIN
    UPDATE incidents
    SET status      = p_status,
        resolution  = COALESCE(NULLIF(btrim(p_resolution), ''), resolution),
        assigned_to = COALESCE(assigned_to, p_actor)
    WHERE incident_id = p_incident_id
    RETURNING computer_id INTO v_comp;
    IF v_comp IS NULL THEN
        RAISE EXCEPTION 'Инцидент № % не найден', p_incident_id USING ERRCODE = '23503';
    END IF;

    INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
    VALUES (p_actor, v_comp, 'incident',
            format('Инцидент № %s: состояние «%s»', p_incident_id, fn_status_title(p_status)));
END $$;

CREATE OR REPLACE PROCEDURE sp_assign_incident(p_actor int, p_incident_id int, p_assignee int)
LANGUAGE plpgsql AS $$
DECLARE
    v_comp int;
    v_name varchar;
BEGIN
    SELECT full_name INTO v_name FROM administrators WHERE admin_id = p_assignee AND is_active;
    IF v_name IS NULL THEN
        RAISE EXCEPTION 'Ответственный с кодом % не найден или отключён', p_assignee USING ERRCODE = '23503';
    END IF;

    UPDATE incidents SET assigned_to = p_assignee WHERE incident_id = p_incident_id
    RETURNING computer_id INTO v_comp;
    IF v_comp IS NULL THEN
        RAISE EXCEPTION 'Инцидент № % не найден', p_incident_id USING ERRCODE = '23503';
    END IF;

    INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
    VALUES (p_actor, v_comp, 'incident',
            format('Инцидент № %s: назначен ответственный %s', p_incident_id, v_name));
END $$;

CREATE OR REPLACE FUNCTION fn_log_maintenance(p_actor int, p_computer_id int, p_work_type varchar,
                                              p_component_id int, p_duration int, p_notes text,
                                              p_performed_at timestamptz DEFAULT NULL)
RETURNS int
LANGUAGE plpgsql AS $$
DECLARE
    v_id int;
BEGIN
    INSERT INTO maintenance_records (computer_id, work_type, admin_id, component_id,
                                     performed_at, duration_min, notes)
    VALUES (p_computer_id, p_work_type, p_actor, p_component_id,
            COALESCE(p_performed_at, now()), COALESCE(p_duration, 0), NULLIF(btrim(p_notes), ''))
    RETURNING record_id INTO v_id;

    INSERT INTO admin_actions (admin_id, computer_id, action_type, details)
    VALUES (p_actor, p_computer_id, 'maintenance', 'Выполнена работа: ' || p_work_type);
    RETURN v_id;
END $$;

CREATE OR REPLACE FUNCTION fn_report_incidents(p_computer_id int, p_from timestamptz, p_to timestamptz)
RETURNS TABLE (priority_title varchar, total bigint, closed bigint, open bigint,
               overdue bigint, avg_hours_to_close numeric)
LANGUAGE sql STABLE AS $$
    SELECT fn_priority_title(p.code),
           count(i.incident_id),
           count(i.incident_id) FILTER (WHERE fn_status_is_final(i.status)),
           count(i.incident_id) FILTER (WHERE NOT fn_status_is_final(i.status)),
           count(i.incident_id) FILTER (WHERE NOT fn_status_is_final(i.status)
                                        AND now() > i.created_at + make_interval(hours => fn_reaction_hours(p.code))),
           round(avg(extract(epoch FROM i.closed_at - i.created_at) / 3600)
                 FILTER (WHERE fn_status_is_final(i.status))::numeric, 1)
    FROM (VALUES ('critical'), ('high'), ('normal'), ('low')) AS p(code)
    LEFT JOIN incidents i ON i.priority = p.code
                         AND i.computer_id = p_computer_id
                         AND i.created_at >= p_from AND i.created_at < p_to
    GROUP BY p.code
    ORDER BY fn_reaction_hours(p.code);
$$;

CREATE OR REPLACE FUNCTION fn_report_expiring(p_computer_id int, p_days int DEFAULT 90)
RETURNS TABLE (kind text, object_name text, expires_on date, days_left int)
LANGUAGE sql STABLE AS $$
    SELECT 'Гарантия', type_title || ': ' || model, warranty_until, warranty_days_left
    FROM v_hardware
    WHERE computer_id = p_computer_id AND status = 'installed'
      AND warranty_until IS NOT NULL AND warranty_days_left <= p_days
    ORDER BY 3;
$$;

CREATE OR REPLACE FUNCTION fn_report_maintenance(p_computer_id int, p_from timestamptz, p_to timestamptz)
RETURNS TABLE (work_title varchar, works bigint, total_minutes bigint, last_performed timestamptz)
LANGUAGE sql STABLE AS $$
    SELECT m.work_type, count(*), COALESCE(sum(m.duration_min), 0), max(m.performed_at)
    FROM maintenance_records m
    WHERE m.computer_id = p_computer_id
      AND m.performed_at >= p_from AND m.performed_at < p_to
    GROUP BY m.work_type
    ORDER BY count(*) DESC, m.work_type;
$$;

CREATE OR REPLACE FUNCTION fn_report_logins(p_from timestamptz, p_to timestamptz)
RETURNS TABLE (login varchar, success bigint, failed bigint, locks bigint, last_attempt timestamptz)
LANGUAGE sql STABLE AS $$
    SELECT la.login,
           count(*) FILTER (WHERE la.is_success),
           count(*) FILTER (WHERE NOT la.is_success),
           count(*) FILTER (WHERE la.reason = 'wrong_password_locked'),
           max(la.attempted_at)
    FROM login_attempts la
    WHERE la.attempted_at >= p_from AND la.attempted_at < p_to
    GROUP BY la.login
    ORDER BY count(*) FILTER (WHERE NOT la.is_success) DESC, la.login;
$$;
