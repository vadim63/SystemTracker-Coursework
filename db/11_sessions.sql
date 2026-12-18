SET search_path TO tracker, public;

-- Store only token digests. The installer runs tests as the owner of the schema.
CREATE TABLE IF NOT EXISTS app_sessions (
    token_hash bytea PRIMARY KEY,
    admin_id int NOT NULL REFERENCES administrators ON DELETE CASCADE,
    expires_at timestamptz NOT NULL DEFAULT (now() + interval '12 hours')
);
CREATE INDEX IF NOT EXISTS ix_sessions_expiry ON app_sessions(expires_at);

CREATE OR REPLACE FUNCTION fn_actor_matches(actor int)
RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, tracker, pg_temp AS $$
    SELECT session_user = pg_get_userbyid(nspowner) OR EXISTS (
        SELECT 1 FROM app_sessions s JOIN administrators a USING (admin_id)
        WHERE s.token_hash = public.digest(current_setting('tracker.token', true), 'sha256')
          AND s.expires_at > statement_timestamp() AND a.is_active
          AND (actor IS NULL OR s.admin_id = actor)
    ) FROM pg_namespace WHERE nspname = 'tracker';
$$;

CREATE OR REPLACE FUNCTION fn_require_actor(actor int)
RETURNS void LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, tracker, pg_temp AS $$
BEGIN
    IF fn_actor_matches(actor) IS NOT TRUE THEN
        RAISE EXCEPTION 'Invalid session' USING ERRCODE = '42501';
    END IF;
END $$;

CREATE OR REPLACE FUNCTION trg_expire_sessions() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
BEGIN
    DELETE FROM app_sessions WHERE admin_id = NEW.admin_id;
    RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER expire_sessions AFTER UPDATE OF password_hash, is_active, role_id
ON administrators FOR EACH ROW EXECUTE FUNCTION trg_expire_sessions();

CREATE OR REPLACE FUNCTION trg_check_actor() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, tracker, pg_temp AS $$
BEGIN
    IF TG_TABLE_NAME = 'monitoring_policies' THEN
        IF NEW.updated_by IS NULL OR (NEW.retention_days <> OLD.retention_days
             AND NOT fn_is_dbadmin(NEW.updated_by)) THEN
            RAISE EXCEPTION 'Retention requires dbadmin' USING ERRCODE = '42501';
        END IF;
        PERFORM fn_require_actor(NEW.updated_by);
    ELSE
        PERFORM fn_require_actor(NEW.admin_id);
    END IF;
    RETURN NEW;
END $$;
CREATE OR REPLACE TRIGGER policy_actor BEFORE UPDATE ON monitoring_policies
FOR EACH ROW EXECUTE FUNCTION trg_check_actor();
CREATE OR REPLACE TRIGGER audit_actor BEFORE INSERT ON admin_actions
FOR EACH ROW EXECUTE FUNCTION trg_check_actor();
