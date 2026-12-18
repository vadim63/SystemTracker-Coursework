SET search_path = tracker, public;
SET client_min_messages = notice;

BEGIN;

DO $$
DECLARE
    v_dba  int;  v_sys int;
    v_comp int;  v_snap bigint;
    v_cnt  int;  v_sev text;
    v_ram  smallint;
    v_inc  int;  v_hw int;  v_new int;  v_txt text;
BEGIN
    SELECT admin_id INTO v_dba FROM administrators WHERE login = 'dba';
    SELECT admin_id INTO v_sys FROM administrators WHERE login = 'sysadmin';
    SELECT metric_type_id INTO v_ram FROM metric_types WHERE code = 'RAM_LOAD';

    SELECT count(*) INTO v_cnt FROM fn_authenticate('dba', 'Dba#2026');
    RAISE NOTICE 'V01 вход с верным паролем: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM fn_authenticate('dba', 'неверный пароль');
    RAISE NOTICE 'V02 вход с неверным паролем отклонён: %', CASE WHEN v_cnt = 0 THEN 'PASS' ELSE 'FAIL' END;

    INSERT INTO computers (host_name, os_name, os_version, os_architecture, cpu_model, cpu_cores, cpu_max_mhz, ram_total_mb)
    VALUES ('TEST-PC-99', 'Windows 11', '10.0.22631', '64-bit', 'Test CPU', 4, 3000, 8192)
    RETURNING computer_id INTO v_comp;
    SELECT count(*) INTO v_cnt FROM monitoring_policies WHERE computer_id = v_comp AND interval_sec = 10;
    RAISE NOTICE 'V03 политика по умолчанию создана: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    BEGIN
        INSERT INTO snapshots (computer_id, taken_at) VALUES (v_comp, now() + interval '1 day');
        RAISE NOTICE 'V04 снимок из будущего отклонён: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V04 снимок из будущего отклонён: PASS';
    END;

    BEGIN
        v_snap := fn_save_snapshot(v_comp, NULL, 'auto', now(),
                  '[{"code":"RAM_LOAD","value":120}]'::jsonb, '[]'::jsonb, '[]'::jsonb, '[]'::jsonb);
        RAISE NOTICE 'V05 загрузка 120 %% отклонена: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V05 загрузка 120 %% отклонена: PASS';
    END;

    v_snap := fn_save_snapshot(v_comp, NULL, 'auto', now(),
              '[{"code":"CPU_LOAD","value":97},{"code":"RAM_LOAD","value":50}]'::jsonb,
              '[]'::jsonb, '[]'::jsonb, '[]'::jsonb);
    SELECT severity INTO v_sev FROM load_alerts a
    JOIN metric_types mt USING (metric_type_id)
    WHERE a.snapshot_id = v_snap AND mt.code = 'CPU_LOAD';
    RAISE NOTICE 'V06 оповещение critical создано: %', CASE WHEN v_sev = 'critical' THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM load_alerts WHERE snapshot_id = v_snap;
    RAISE NOTICE 'V07 для нормального значения оповещения нет: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    PERFORM fn_sync_volumes(v_comp, '[{"mount_point":"C:","label":"","file_system":"NTFS","total_gb":100}]'::jsonb);
    BEGIN
        v_snap := fn_save_snapshot(v_comp, NULL, 'auto', now() + interval '1 second', '[]'::jsonb, '[]'::jsonb, '[]'::jsonb,
                  '[{"mount_point":"C:","free_gb":150}]'::jsonb);
        RAISE NOTICE 'V08 свободно больше ёмкости отклонено: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V08 свободно больше ёмкости отклонено: PASS';
    END;

    v_snap := fn_save_snapshot(v_comp, v_dba, 'manual', now() + interval '2 seconds',
              '[{"code":"CPU_LOAD","value":10}]'::jsonb,
              '[{"pid":100,"name":" test.exe ","path":"C:\\test.exe","owner":"user","cpu":1.5,"ram_mb":20,"disk_read":0,"disk_write":0,"threads":3}]'::jsonb,
              '[{"pid":100,"protocol":"tcp","local_address":"10.0.0.2","local_port":50000,"remote_address":"1.2.3.4","remote_port":443,"state":"ESTABLISHED"}]'::jsonb,
              '[{"mount_point":"C:","free_gb":40}]'::jsonb);
    SELECT count(*) INTO v_cnt FROM net_connections n JOIN process_records r USING (record_id)
    WHERE n.snapshot_id = v_snap AND n.protocol = 'TCP';
    RAISE NOTICE 'V09 снимок и связь соединения с процессом: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM programs WHERE name = 'test.exe';
    RAISE NOTICE 'V10 имя программы нормализовано (пробелы удалены): %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    UPDATE monitoring_policies SET interval_sec = 30, updated_by = v_dba WHERE computer_id = v_comp;
    SELECT count(*) INTO v_cnt FROM admin_actions WHERE action_type = 'change_policy' AND computer_id = v_comp;
    RAISE NOTICE 'V11 изменение политики записано в журнал: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    BEGIN
        UPDATE administrators SET is_active = false WHERE admin_id = v_dba;
        RAISE NOTICE 'V12 защита последнего администратора БД: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V12 защита последнего администратора БД: PASS';
    END;

    BEGIN
        UPDATE admin_actions SET details = 'подмена' WHERE computer_id = v_comp;
        RAISE NOTICE 'V13 запись журнала нельзя изменить: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V13 запись журнала нельзя изменить: PASS';
    END;

    BEGIN
        CALL sp_archive_old_snapshots(v_sys, v_comp, 30);
        RAISE NOTICE 'V14 архивация запрещена системному администратору: FAIL';
    EXCEPTION WHEN insufficient_privilege THEN
        RAISE NOTICE 'V14 архивация запрещена системному администратору: PASS';
    END;

    v_snap := fn_save_snapshot(v_comp, NULL, 'auto', now() - interval '40 days',
              '[{"code":"CPU_LOAD","value":20}]'::jsonb, '[]'::jsonb, '[]'::jsonb, '[]'::jsonb);
    CALL sp_archive_old_snapshots(v_dba, v_comp, 30);
    SELECT count(*) INTO v_cnt FROM metric_daily_stats WHERE computer_id = v_comp;
    RAISE NOTICE 'V15 суточная статистика создана: %', CASE WHEN v_cnt >= 1 THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM snapshots WHERE computer_id = v_comp AND taken_at < now() - interval '30 days';
    RAISE NOTICE 'V16 старые снимки удалены: %', CASE WHEN v_cnt = 0 THEN 'PASS' ELSE 'FAIL' END;

    SELECT count(*) INTO v_cnt
    FROM fn_report_load_summary((SELECT computer_id FROM computers WHERE host_name = 'WS-DEV-01'),
                                now() - interval '5 days', now() + interval '1 day');
    RAISE NOTICE 'V17 сводка нагрузки по тестовым данным: %', CASE WHEN v_cnt > 0 THEN 'PASS' ELSE 'FAIL' END;

    SELECT count(*) INTO v_cnt FROM incidents i JOIN load_alerts a USING (alert_id)
    WHERE a.snapshot_id IN (SELECT snapshot_id FROM snapshots WHERE computer_id = v_comp) AND i.created_by IS NULL;
    RAISE NOTICE 'V18 инцидент по критическому оповещению: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    v_snap := fn_save_snapshot(v_comp, NULL, 'auto', now() + interval '3 seconds',
              '[{"code":"CPU_LOAD","value":99}]'::jsonb, '[]'::jsonb, '[]'::jsonb, '[]'::jsonb);
    SELECT count(*) INTO v_cnt FROM incidents WHERE computer_id = v_comp AND created_by IS NULL;
    RAISE NOTICE 'V19 повторный инцидент не создан: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    SELECT incident_id INTO v_inc FROM incidents WHERE computer_id = v_comp AND created_by IS NULL;
    BEGIN
        CALL sp_change_incident_status(v_sys, v_inc, 'closed');
        RAISE NOTICE 'V20 закрытие без решения отклонено: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V20 закрытие без решения отклонено: PASS';
    END;

    CALL sp_change_incident_status(v_sys, v_inc, 'in_progress');
    CALL sp_change_incident_status(v_sys, v_inc, 'closed', 'Завершён зависший процесс');
    SELECT count(*) INTO v_cnt FROM admin_actions
    WHERE action_type = 'incident' AND details LIKE format('Инцидент № %s: состояние%%', v_inc);
    RAISE NOTICE 'V21 смена состояний записана в журнал (2 записи): %', CASE WHEN v_cnt = 2 THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM incidents WHERE incident_id = v_inc AND closed_at IS NOT NULL;
    RAISE NOTICE 'V22 время закрытия проставлено: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    BEGIN
        UPDATE incidents SET title = 'Изменённое название' WHERE incident_id = v_inc;
        RAISE NOTICE 'V23 изменение закрытого инцидента отклонено: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V23 изменение закрытого инцидента отклонено: PASS';
    END;

    v_hw := fn_add_component(v_sys, v_comp, 'CPU', NULL, 'Test CPU A', 'SN-A-1', '', current_date, NULL, NULL);
    BEGIN
        PERFORM fn_add_component(v_sys, v_comp, 'CPU', NULL, 'Test CPU B', 'SN-B-1', '', current_date, NULL, NULL);
        RAISE NOTICE 'V24 второй процессор отклонён: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V24 второй процессор отклонён: PASS';
    END;

    CALL sp_set_component_status(v_sys, v_hw, 'faulty');
    SELECT count(*) INTO v_cnt FROM incidents WHERE component_id = v_hw;
    RAISE NOTICE 'V25 инцидент по неисправности: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;

    CALL sp_replace_component(v_sys, v_hw, NULL, 'Test CPU C', 'sn-c-1', '', NULL, 1000, 'Тест', v_new);
    SELECT count(*) INTO v_cnt FROM hardware_components
    WHERE component_id = v_hw AND status = 'replaced' AND replaced_by = v_new AND removed_on IS NOT NULL;
    RAISE NOTICE 'V26 старое комплектующее снято и связано с новым: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;
    SELECT status INTO v_txt FROM incidents WHERE component_id = v_hw;
    RAISE NOTICE 'V27 инцидент по комплектующему закрыт: %', CASE WHEN v_txt = 'closed' THEN 'PASS' ELSE 'FAIL' END;
    SELECT serial_number INTO v_txt FROM hardware_components WHERE component_id = v_new;
    RAISE NOTICE 'V28 серийный номер нормализован: %', CASE WHEN v_txt = 'SN-C-1' THEN 'PASS' ELSE 'FAIL' END;

    BEGIN
        PERFORM fn_add_component(v_sys, v_comp, 'TOASTER', NULL, 'Test X', NULL, '', current_date, NULL, NULL);
        RAISE NOTICE 'V29 неизвестный тип комплектующего отклонён: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V29 неизвестный тип комплектующего отклонён: PASS';
    END;

    BEGIN
        PERFORM fn_add_component(v_sys, v_comp, 'CPU', 'DeepCool', 'Test CPU', NULL, '', current_date, NULL, NULL);
        RAISE NOTICE 'V37 процессор от производителя не из Intel/AMD отклонён: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V37 процессор от производителя не из Intel/AMD отклонён: PASS';
    END;

    BEGIN
        PERFORM fn_log_maintenance(v_sys, v_comp, 'Покраска корпуса', NULL, 10, NULL);
        RAISE NOTICE 'V30 неизвестный вид работ отклонён: FAIL';
    EXCEPTION WHEN check_violation THEN
        RAISE NOTICE 'V30 неизвестный вид работ отклонён: PASS';
    END;

    FOR i IN 1..5 LOOP PERFORM fn_authenticate('sysadmin', 'неверно'); END LOOP;
    SELECT count(*) INTO v_cnt FROM fn_authenticate('sysadmin', 'Sys#2026');
    RAISE NOTICE 'V31 учётная запись заблокирована: %', CASE WHEN v_cnt = 0 THEN 'PASS' ELSE 'FAIL' END;
    PERFORM fn_unlock_admin(v_dba, v_sys);
    SELECT count(*) INTO v_cnt FROM fn_authenticate('sysadmin', 'Sys#2026');
    RAISE NOTICE 'V32 после разблокировки вход возможен: %', CASE WHEN v_cnt = 1 THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM login_attempts WHERE login = 'sysadmin' AND reason = 'wrong_password_locked';
    RAISE NOTICE 'V33 блокировка записана в журнал входов: %', CASE WHEN v_cnt >= 1 THEN 'PASS' ELSE 'FAIL' END;

    SELECT count(*) INTO v_cnt FROM fn_report_incidents(v_comp, now() - interval '1 day', now() + interval '1 day');
    RAISE NOTICE 'V34 отчёт по инцидентам: %', CASE WHEN v_cnt = 4 THEN 'PASS' ELSE 'FAIL' END;
    SELECT count(*) INTO v_cnt FROM fn_report_expiring(1, 3650);
    RAISE NOTICE 'V35 отчёт по истекающим гарантиям: %', CASE WHEN v_cnt > 0 THEN 'PASS' ELSE 'FAIL' END;

    UPDATE computers SET is_active = false WHERE computer_id = v_comp;
    SELECT fn_upsert_computer('RENAMED-PC', 'Windows 11', '10.0.22631', '64-bit', 'Test CPU', 6, 4400, 16384) INTO v_cnt;
    RAISE NOTICE 'V36 запись компьютера обновлена, а не создана: %',
        CASE WHEN v_cnt = 1 AND (SELECT count(*) FROM computers WHERE host_name = 'RENAMED-PC') = 1 THEN 'PASS' ELSE 'FAIL' END;
END $$;

ROLLBACK;
