\set ON_ERROR_STOP on
\encoding UTF8
BEGIN;
SET search_path = tracker, public;
-- Only run on a disposable demo database as the installer.
SELECT encode(public.gen_random_bytes(20), 'hex') AS fixture \gset
UPDATE administrators SET password_hash = public.crypt(:'fixture', public.gen_salt('bf'))
WHERE login IN ('sysadmin','dba');
SET SESSION AUTHORIZATION tracker_app;
SELECT o_admin_id FROM fn_authenticate('sysadmin', :'fixture');
DO $$
BEGIN
    IF NOT fn_actor_matches(2) OR fn_actor_matches(1) OR fn_is_dbadmin(1)
       OR EXISTS (SELECT FROM login_attempts) THEN
        RAISE EXCEPTION 'Invalid sysadmin permissions';
    END IF;
    BEGIN
        PERFORM fn_unlock_admin(1, 2);
        RAISE EXCEPTION 'Actor impersonation accepted';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    BEGIN
        UPDATE monitoring_policies SET retention_days=retention_days+1, updated_by=2 WHERE computer_id=1;
        RAISE EXCEPTION 'Unauthorized retention change';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    IF has_table_privilege('tracker_app','tracker.snapshots','INSERT')
       OR has_column_privilege('tracker_app','tracker.administrators','password_hash','SELECT')
       OR has_table_privilege('tracker_app','tracker.app_sessions','SELECT') THEN
        RAISE EXCEPTION 'Direct write or secret access';
    END IF;
    UPDATE monitoring_policies SET interval_sec=12, updated_by=2 WHERE computer_id=1;
    PERFORM fn_create_incident(2,1,'Test incident','Smoke test','normal');
    CALL sp_log_action(2,1,'manual_snapshot',NULL,NULL,true,NULL);
END $$;
SELECT o_admin_id FROM fn_authenticate('dba', :'fixture');
DO $$
BEGIN
    IF NOT fn_is_dbadmin(1) OR NOT EXISTS (SELECT FROM login_attempts) THEN
        RAISE EXCEPTION 'Missing dbadmin permissions';
    END IF;
    UPDATE monitoring_policies SET retention_days=60,updated_by=1 WHERE computer_id=1;
    PERFORM fn_unlock_admin(1,2);
    PERFORM fn_set_admin_password(1,1,gen_random_uuid()::text);
    IF fn_actor_matches(1) THEN RAISE EXCEPTION 'Stale session'; END IF;
END $$;
ROLLBACK;
\echo PASS access
