SET search_path TO tracker, public;

PREPARE q1_latest_state AS
SELECT c.host_name, l.taken_at,
       m.cpu_load, m.ram_load, m.disk_activity, m.net_recv_kbps, m.net_sent_kbps
FROM computers c
LEFT JOIN v_latest_snapshot l ON l.computer_id = c.computer_id
LEFT JOIN v_snapshot_metrics m ON m.snapshot_id = l.snapshot_id
WHERE c.is_active
ORDER BY c.host_name;

PREPARE q2_state_at (int, timestamptz) AS
SELECT s.snapshot_id, s.taken_at, mt.code, mt.title, mt.unit, mv.value
FROM snapshots s
JOIN metric_values mv ON mv.snapshot_id = s.snapshot_id
JOIN metric_types  mt ON mt.metric_type_id = mv.metric_type_id
WHERE s.snapshot_id = fn_snapshot_at($1, $2)
ORDER BY mt.metric_type_id;

PREPARE q3_processes (bigint, text) AS
SELECT pr.pid, pg.name, pr.owner_name, pr.cpu_percent, pr.ram_mb,
       pr.disk_read_kbps, pr.disk_write_kbps, pr.thread_count
FROM process_records pr
JOIN programs pg ON pg.program_id = pr.program_id
WHERE pr.snapshot_id = $1
  AND ($2 = '' OR pg.name ILIKE '%' || $2 || '%')
ORDER BY pr.cpu_percent DESC, pg.name;

PREPARE q4_connections (bigint) AS
SELECT nc.protocol, host(nc.local_address) AS local_address, nc.local_port,
       host(nc.remote_address) AS remote_address, nc.remote_port, nc.state,
       pg.name AS program_name, pr.pid
FROM net_connections nc
LEFT JOIN process_records pr ON pr.record_id = nc.record_id
LEFT JOIN programs pg ON pg.program_id = pr.program_id
WHERE nc.snapshot_id = $1
ORDER BY nc.protocol, nc.local_port;

PREPARE q5_top_processes (int, timestamptz, timestamptz, varchar, int) AS
SELECT * FROM fn_report_top_processes($1, $2, $3, $4, $5);

PREPARE q6_load_summary (int, timestamptz, timestamptz) AS
SELECT * FROM fn_report_load_summary($1, $2, $3);

PREPARE q7_peak_intervals (int, timestamptz, timestamptz, varchar, numeric) AS
SELECT * FROM fn_report_peak_intervals($1, $2, $3, $4, $5);

PREPARE q8_alerts (int, timestamptz, timestamptz, varchar) AS
SELECT a.alert_id, a.detected_at, mt.title, a.severity, a.metric_value, mt.unit,
       a.threshold, a.acknowledged_at, adm.full_name AS acknowledged_by
FROM load_alerts a
JOIN snapshots    s  ON s.snapshot_id = a.snapshot_id
JOIN metric_types mt ON mt.metric_type_id = a.metric_type_id
LEFT JOIN administrators adm ON adm.admin_id = a.acknowledged_by
WHERE s.computer_id = $1
  AND a.detected_at >= $2 AND a.detected_at < $3
  AND ($4 = '' OR a.severity = $4)
ORDER BY a.detected_at DESC;

PREPARE q9_disks (bigint) AS
SELECT v.mount_point, v.label, v.file_system, v.total_gb, d.free_gb,
       round(100 * (v.total_gb - d.free_gb) / v.total_gb, 1) AS used_percent
FROM disk_states d
JOIN disk_volumes v ON v.volume_id = d.volume_id
WHERE d.snapshot_id = $1
ORDER BY v.mount_point;

PREPARE q10_hourly_cpu (int, timestamptz, timestamptz) AS
SELECT extract(hour FROM s.taken_at AT TIME ZONE 'UTC')::int AS hour_utc,
       round(avg(mv.value), 1) AS avg_cpu,
       max(mv.value)           AS max_cpu
FROM snapshots s
JOIN metric_values mv ON mv.snapshot_id = s.snapshot_id
JOIN metric_types  mt ON mt.metric_type_id = mv.metric_type_id AND mt.code = 'CPU_LOAD'
WHERE s.computer_id = $1 AND s.taken_at >= $2 AND s.taken_at < $3
GROUP BY 1
ORDER BY 1;

PREPARE u1_update_policy (int, int, int, boolean, boolean, int) AS
UPDATE monitoring_policies
SET interval_sec = $2, retention_days = $3, collect_processes = $4, collect_network = $5, updated_by = $6
WHERE computer_id = $1;

PREPARE u2_update_thresholds (varchar, numeric, numeric) AS
UPDATE metric_types SET warn_threshold = $2, crit_threshold = $3 WHERE code = $1;

PREPARE d1_deactivate_computer (int) AS
UPDATE computers SET is_active = false WHERE computer_id = $1;

PREPARE d2_delete_volume (int, varchar) AS
DELETE FROM disk_volumes WHERE computer_id = $1 AND mount_point = $2;
