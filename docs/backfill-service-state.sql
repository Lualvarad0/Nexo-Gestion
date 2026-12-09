-- Ejecutar como el rol de migraciones. La relación por empresa conserva el aislamiento.
UPDATE service_orders AS order_row
SET state_since = COALESCE(
    (SELECT MAX(event_row.at)
     FROM service_order_status_changes AS event_row
     WHERE event_row.service_order_id = order_row.id AND event_row.company_id = order_row.company_id),
    order_row.received_at
)
WHERE order_row.state_since IS DISTINCT FROM COALESCE(
    (SELECT MAX(event_row.at)
     FROM service_order_status_changes AS event_row
     WHERE event_row.service_order_id = order_row.id AND event_row.company_id = order_row.company_id),
    order_row.received_at
);
