SET search_path TO tracker, public;

INSERT INTO hardware_components (computer_id, type_code, vendor, model, serial_number, specification,
                                 installed_on, warranty_until, price_rub) VALUES
 (1, 'MOTHERBOARD', 'MSI',             'PRO B660M-A DDR4',          'MSB660A2301',  'LGA1700, mATX, 4×DDR4',       '2023-02-10', '2026-02-10', 13990),
 (1, 'CPU',         'Intel',           'Core i5-12400F',            'X2H41500977',  '6 ядер, 12 потоков, 4,4 ГГц', '2023-02-10', '2026-02-10', 14490),
 (1, 'RAM',         'Kingston',        'FURY Beast KF432C16BB/8',   'KF8A11930',    'DDR4 8 ГБ 3200 МГц',          '2023-02-10', '2033-02-10', 2390),
 (1, 'RAM',         'Kingston',        'FURY Beast KF432C16BB/8',   'KF8A11931',    'DDR4 8 ГБ 3200 МГц',          '2023-02-10', '2033-02-10', 2390),
 (1, 'SSD',         'Samsung',         '980 MZ-V8V500BW',           'S64DNX0T4012', 'NVMe 500 ГБ',                 '2023-02-10', '2028-02-10', 5290),
 (1, 'HDD',         'Western Digital', 'Blue WD10EZEX',             'WCC6Y4PL0211', 'SATA 1 ТБ, 7200 об/мин',      '2023-02-10', '2025-02-10', 4190),
 (1, 'GPU',         'MSI',             'GeForce GTX 1650 D6 VENTUS','602V38907312', '4 ГБ GDDR6',                  '2023-02-10', '2026-02-10', 15990),
 (1, 'PSU',         'Be quiet!',       'System Power 10 550W',      'BN32691412',   '550 Вт, 80+ Bronze',          '2023-02-10', '2026-02-10', 5990),
 (1, 'COOLER',      'DeepCool',        'AG400',                     NULL,           'Башенный, 4 тепловые трубки', '2023-02-10', NULL,         1690),
 (1, 'MONITOR',     'AOC',             '24G2SPU',                   'AHVM31A00412', '23,8", IPS, 165 Гц',          '2024-06-03', '2027-06-03', 15490);

INSERT INTO hardware_components (computer_id, type_code, vendor, model, serial_number, specification,
                                 installed_on, warranty_until, status, removed_on, price_rub, notes) VALUES
 (1, 'HDD', 'Western Digital', 'Blue WD5000AAKX', 'WCAYUJ771903', 'SATA 500 ГБ',
  '2019-09-01', '2021-09-01', 'replaced', '2023-02-10', 2900, 'Перенесён со старого компьютера');

UPDATE hardware_components SET replaced_by = (SELECT component_id FROM hardware_components WHERE serial_number = 'WCC6Y4PL0211')
WHERE serial_number = 'WCAYUJ771903';

INSERT INTO maintenance_records (computer_id, work_type, admin_id, performed_at, duration_min, notes) VALUES
 (1, 'Очистка от пыли',          2, '2026-03-14 10:00+05', 40, 'Плановая чистка'),
 (1, 'Замена термопасты',        2, '2025-08-20 15:30+05', 25, 'Температура CPU снизилась на 7 °C'),
 (1, 'Обновление драйверов',     2, '2026-09-01 12:00+05', 20, 'Видеодрайвер и чипсет'),
 (1, 'Проверка дисков',          2, '2026-10-25 18:00+05', 15, 'Ошибок не обнаружено'),
 (1, 'Резервное копирование',    2, '2026-11-18 20:00+05', 35, 'Копия D:\Проекты на внешний диск'),
 (1, 'Установка обновлений ОС',  2, '2026-11-12 09:00+05', 30, 'Накопительное обновление');

SELECT fn_save_snapshot(1, NULL, 'auto', date_trunc('minute', now()) - interval '5 hours 7 minutes',
       '[{"code":"CPU_LOAD","value":98.4},{"code":"RAM_LOAD","value":91.2},{"code":"RAM_USED_MB","value":14942},
         {"code":"DISK_ACTIVITY","value":34},{"code":"DISK_READ","value":2100},{"code":"DISK_WRITE","value":900},
         {"code":"NET_RECV","value":310},{"code":"NET_SENT","value":95}]'::jsonb,
       '[]'::jsonb, '[]'::jsonb, '[]'::jsonb);

SELECT fn_create_incident(2, 1, 'Шум вентилятора видеокарты',
       'При нагрузке слышен посторонний шум вентилятора GPU', 'low', NULL,
       (SELECT component_id FROM hardware_components WHERE serial_number = '602V38907312'));
SELECT fn_create_incident(2, 1, 'Медленная загрузка Windows',
       'Время загрузки выросло до 2 минут', 'normal');

DO $$
DECLARE v_id int := (SELECT max(incident_id) FROM incidents);
BEGIN
    CALL sp_change_incident_status(2, v_id, 'in_progress');
    CALL sp_change_incident_status(2, v_id, 'resolved', 'Отключена автозагрузка 6 программ, загрузка 35 с');
END $$;

INSERT INTO login_attempts (login, admin_id, attempted_at, is_success, reason) VALUES
 ('sysadmin', 2, now() - interval '2 days 3 hours', true,  'ok'),
 ('sysadmin', 2, now() - interval '1 day 2 hours',  false, 'wrong_password'),
 ('sysadmin', 2, now() - interval '1 day 2 hours' + interval '30 seconds', true, 'ok'),
 ('dba',      1, now() - interval '1 day',          true,  'ok'),
 ('admin',    NULL, now() - interval '20 hours',    false, 'unknown_login'),
 ('root',     NULL, now() - interval '20 hours' + interval '5 seconds', false, 'unknown_login');

ANALYZE;
