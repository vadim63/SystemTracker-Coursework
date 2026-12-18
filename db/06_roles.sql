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
GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA tracker TO tracker_app;
GRANT DELETE ON disk_volumes TO tracker_app;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA tracker TO tracker_app;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA tracker TO tracker_app;
GRANT EXECUTE ON ALL PROCEDURES IN SCHEMA tracker TO tracker_app;

REVOKE ALL ON administrators FROM tracker_app;
GRANT SELECT (admin_id, role_id, login, full_name, email, is_active, created_at, last_login_at,
              failed_logins, locked_until)
    ON administrators TO tracker_app;

REVOKE UPDATE ON admin_actions FROM tracker_app;

REVOKE INSERT, UPDATE ON login_attempts FROM tracker_app;

GRANT USAGE, CREATE ON SCHEMA tracker TO tracker_dba;
GRANT ALL ON ALL TABLES IN SCHEMA tracker TO tracker_dba;
GRANT ALL ON ALL SEQUENCES IN SCHEMA tracker TO tracker_dba;
GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA tracker TO tracker_dba;
GRANT EXECUTE ON ALL PROCEDURES IN SCHEMA tracker TO tracker_dba;

ALTER ROLE tracker_app SET search_path = tracker, public;
ALTER ROLE tracker_dba SET search_path = tracker, public;
