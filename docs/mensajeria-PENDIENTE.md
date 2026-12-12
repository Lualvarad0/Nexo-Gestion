# Mensajería gratuita
- [x] M1 Receptor de entrega
- [x] M2 Desactivar Meta
- [x] M3 Canales gratuitos por empresa
- [ ] M4 Evolution privado, QR y configuración
- [ ] M5 Eventos, plantillas y cola
- [ ] M6 Seguimiento público
- [ ] M7 Webhook y estados
- [ ] M8 Respaldo y alerta administrativa
- [ ] M9 Resultado de llamadas
- [ ] M10 Pruebas, instancia conectada y capturas

## M1 · receptor de la entrega

PostgreSQL confirmó receiver_name Andrea Bajaña en ST-1085 de Clínica Santa Lucía. Fue el dato registrado por la prueba. Sin receptor se usa el cliente al entregar y al leer órdenes históricas.

## M2 · desactivar Cloud API de Meta

Opción futura únicamente. Se conserva WhatsAppTransport sin registrar. Tampoco se activa con credenciales antiguas. Sin configuración en pantalla ni variables obligatorias de Meta. La verificación de perfil por este transporte queda inactiva.

## M3 · selección de canal y contacto manual

Se prioriza la instancia conectada de la empresa. Alternativas gratuitas con correo automático, wa.me, teléfono y correo manual. Un enlace manual no implica envío confirmado.
