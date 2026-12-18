-- Ask only for new roles. Keep existing credentials unchanged.
SELECT NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'tracker_app') AS create_app,
       NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'tracker_dba') AS create_dba
\gset

\if :create_app
    CREATE ROLE tracker_app LOGIN;
    \password tracker_app
\endif
\if :create_dba
    CREATE ROLE tracker_dba LOGIN;
    \password tracker_dba
\endif
SET search_path = tracker, public;

GRANT CONNECT ON DATABASE systracker TO tracker_app, tracker_dba;

GRANT USAGE ON SCHEMA tracker TO tracker_app;
REVOKE ALL ON ALL TABLES IN SCHEMA tracker FROM tracker_app;
REVOKE ALL ON ALL SEQUENCES IN SCHEMA tracker FROM tracker_app;
REVOKE EXECUTE ON ALL ROUTINES IN SCHEMA tracker FROM PUBLIC, tracker_app;
REVOKE CREATE ON SCHEMA tracker FROM PUBLIC, tracker_app, tracker_dba;

GRANT SELECT ON roles, computers, monitoring_policies, disk_volumes, metric_types,
    snapshots, metric_values, programs, process_records, disk_states, net_connections,
    load_alerts, admin_actions, metric_daily_stats, hardware_components, incidents,
    maintenance_records, login_attempts, v_snapshot_metrics, v_open_alerts, v_latest_snapshot,
    v_hardware, v_incidents TO tracker_app;
GRANT UPDATE (interval_sec, retention_days, collect_processes, collect_network, updated_by)
    ON monitoring_policies TO tracker_app;
GRANT SELECT (admin_id, role_id, login, full_name, email, is_active, created_at, last_login_at,
              failed_logins, locked_until)
    ON administrators TO tracker_app;

-- Mutations run only through these routines, with a fixed search path.
DO $$
DECLARE r record;
BEGIN
    FOR r IN SELECT p.oid::regprocedure AS signature, p.proname
             FROM pg_proc p WHERE p.pronamespace = 'tracker'::regnamespace
               AND p.prokind IN ('f','p') AND p.prorettype <> 'trigger'::regtype
               AND p.proname IN (
                   'fn_actor_matches','fn_is_dbadmin','fn_authenticate','fn_login_state',
                   'fn_unlock_admin','fn_create_admin','fn_set_admin_password','fn_set_admin_active',
                   'fn_upsert_computer','fn_sync_volumes','fn_save_snapshot','fn_snapshot_at',
                   'sp_log_action','sp_acknowledge_alerts','sp_archive_old_snapshots',
                   'fn_report_top_processes','fn_report_load_summary','fn_report_peak_intervals',
                   'fn_metric_timeline','fn_db_stats','fn_component_type_title','fn_priority_title',
                   'fn_reaction_hours','fn_status_title','fn_status_is_final','fn_add_component',
                   'sp_replace_component','sp_set_component_status','fn_create_incident',
                   'sp_change_incident_status','sp_assign_incident','fn_log_maintenance',
                   'fn_report_incidents','fn_report_expiring','fn_report_maintenance','fn_report_logins'
               )
    LOOP
        IF r.proname IN ('fn_upsert_computer','fn_sync_volumes','fn_save_snapshot',
            'sp_log_action','sp_acknowledge_alerts','fn_add_component','sp_replace_component',
            'sp_set_component_status','fn_create_incident','sp_change_incident_status',
            'sp_assign_incident','fn_log_maintenance') THEN
            EXECUTE format('ALTER ROUTINE %s SECURITY DEFINER', r.signature);
            EXECUTE format('ALTER ROUTINE %s SET search_path = pg_catalog, tracker, pg_temp', r.signature);
        END IF;
        EXECUTE format('GRANT EXECUTE ON ROUTINE %s TO tracker_app', r.signature);
    END LOOP;
END $$;
ALTER FUNCTION trg_policy_audit() SECURITY DEFINER;
ALTER FUNCTION trg_policy_audit() SET search_path = pg_catalog, tracker, pg_temp;

CREATE OR REPLACE FUNCTION fn_session_dbadmin() RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
    SELECT EXISTS (SELECT 1 FROM administrators WHERE fn_is_dbadmin(admin_id));
$$;
REVOKE EXECUTE ON FUNCTION fn_session_dbadmin() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION fn_session_dbadmin() TO tracker_app;
ALTER TABLE login_attempts ENABLE ROW LEVEL SECURITY;
ALTER TABLE admin_actions ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS login_read ON login_attempts;
DROP POLICY IF EXISTS audit_read ON admin_actions;
CREATE POLICY login_read ON login_attempts FOR SELECT TO tracker_app USING (fn_session_dbadmin());
CREATE POLICY audit_read ON admin_actions FOR SELECT TO tracker_app USING (fn_session_dbadmin());
DROP POLICY IF EXISTS login_dba ON login_attempts;
DROP POLICY IF EXISTS audit_dba ON admin_actions;
CREATE POLICY login_dba ON login_attempts TO tracker_dba USING (true);
CREATE POLICY audit_dba ON admin_actions TO tracker_dba USING (true);

GRANT USAGE ON SCHEMA tracker TO tracker_dba;
GRANT ALL ON ALL TABLES IN SCHEMA tracker TO tracker_dba;
GRANT ALL ON ALL SEQUENCES IN SCHEMA tracker TO tracker_dba;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA tracker TO tracker_dba;
GRANT EXECUTE ON ALL PROCEDURES IN SCHEMA tracker TO tracker_dba;

ALTER ROLE tracker_app SET search_path = tracker, public;
ALTER ROLE tracker_dba SET search_path = tracker, public;
