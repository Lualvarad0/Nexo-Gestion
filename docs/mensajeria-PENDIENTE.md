# Mensajería gratuita
- [x] M1 Receptor de entrega
- [x] M2 Desactivar Meta
- [x] M3 Canales gratuitos por empresa
- [x] M4 Evolution privado, QR y configuración
- [x] M5 Eventos, plantillas y cola
- [x] M6 Seguimiento público
- [x] M7 Webhook y estados
- [x] M8 Respaldo y alerta administrativa
- [x] M9 Resultado de llamadas
- [ ] M10 Pruebas, instancia conectada y capturas

## M1 · receptor de la entrega

PostgreSQL confirmó receiver_name Andrea Bajaña en ST-1085 de Clínica Santa Lucía. Fue el dato registrado por la prueba. Sin receptor se usa el cliente al entregar y al leer órdenes históricas.

## M2 · desactivar Cloud API de Meta

Opción futura únicamente. Se conserva WhatsAppTransport sin registrar. Tampoco se activa con credenciales antiguas. Sin configuración en pantalla ni variables obligatorias de Meta. La verificación de perfil por este transporte queda inactiva.

## M3 · selección de canal y contacto manual

Se prioriza la instancia conectada de la empresa. Alternativas gratuitas con correo automático, wa.me, teléfono y correo manual. Un enlace manual no implica envío confirmado.

## M4 · vincular una instancia privada de Evolution por empresa

Integración basada en Evolution API. Imagen oficial evoapicloud/evolution-api:v2.3.8 fijada también por digest. [Licencia de 2.3.8](https://github.com/evolution-foundation/evolution-api/blob/2.3.8/LICENSE) Apache 2.0 con atribución adicional visible en Configuración. [Versiones](https://github.com/evolution-foundation/evolution-api/releases) 2.4.0-rc1 introduce activación. En 2.3.8 se comprobó inicio, creación y generación del QR sin licencia ni clave de la Foundation. Variables privadas EVOLUTION_API_KEY y EVOLUTION_DB_PASSWORD en .env local (generar 32 bytes aleatorios hexadecimales independientes). Base y volumen propios. Sin puerto publicado. Solo Nexo en la red de mensajería además de Evolution. No compartir capturas del QR.

## M5 · avisos transaccionales y plantillas de la empresa

Solo Recibido, Presupuesto, Listo y Entrega. Se retira el recordatorio automático anterior a favor de la acción Llamar. Cola persistente con una cabeza por empresa, espera aleatoria de 5 a 15 segundos entre rondas. Plantillas en preferencias de la empresa, con validación de variables. Se reutiliza el índice único y el token de presupuesto.

## M6 · seguimiento público de la orden

Ruta /seguimiento/{numero}#token. Reutiliza la vista, las respuestas y el token del presupuesto. Dos aperturas verificadas con Playwright en ST-1083 y dos eventos internos. El mismo token para otro número devuelve 404.

## M7 · autenticar webhooks y mostrar recibos de los avisos

EF aplicó 20261212121335_MessageReceipts. Clave de webhook por instancia derivada de la API key con HMAC, validación en tiempo constante, estado monotónico, mensaje entrante único por empresa e ID externo. La respuesta se vincula por mensaje citado o por el aviso más reciente al mismo teléfono. La prueba de integración con PostgreSQL aislado verificó rechazo sin clave, lectura anterior a entrega, error tardío y duplicados. El perfil público permite el host interno api para Evolution y nginx bloquea el webhook público. Tras 24 h se ofrece llamar solo si no hubo lectura confirmada por WhatsApp ni apertura del seguimiento. Una señal no sustituye a la otra.

## M8 · respaldo manual y alertas al administrador

Cuando falta conexión se ofrece wa.me con el texto preparado y se usa correo si está disponible. En fallo de envío se ofrece el enlace sin marcarlo como enviado. El navegador no abre una ventana automáticamente. El usuario confirma el envío dentro de WhatsApp. La desconexión y los errores notifican por correo al propietario y a administradores activos.

## M9 · registrar el resultado de las llamadas

Se normaliza el número de Ecuador a E.164. Al volver se ofrece Contestó, No contestó, Aprobó y Rechazó. El resultado queda como Llamada en Actividad sin alterar la etapa. Playwright comprobó el enlace de ST-1043, simuló el retorno sin llamar y verificó Contestó en la API real.

## M10 · pruebas de estados, respaldo y permisos de mensajería

Perfil público existente en 8080 conservado, sin recrear contenedores, usuarios ni respaldos. La publicación local de validación usa el proyecto aislado nexo-msg-qa (Compose base y anulación local Front/.angular/msg.yml, archivo de secretos ignorado Front/.angular/msg.env, sin puertos públicos). API real y web en http://localhost:8081 y Mailpit en localhost:8026. No enviar mensajes de prueba a clientes ni a contactos de demostración. Para uso desde otro dispositivo, App:PublicUrl debe ser un dominio accesible por HTTPS.

- [x] ST-1043 en la base de prueba. Playwright comprobó recepción, diagnóstico y envío. Mailpit recibió los dos correos con seguimiento. En ausencia de instancia abierta el enlace wa.me contenía el mismo seguimiento. La apertura muestra el ojo y «Abrió el seguimiento» sin modificar el recibo del correo.
- [x] Pruebas con PostgreSQL aislado de credenciales de otra instancia, lectura antes de entrega, error tardío, recepción duplicada, fallo de entrega con recuperación manual y llamada tras 24 horas. Ocho pruebas de integración seleccionadas, 25 de dominio y lint correctos.
- [x] Desconexión simulada desde la red privada de Evolution (401 sin clave, 200 con la clave por empresa y alertas en Mailpit). Ruta pública del webhook bloqueada. No se usó Meta.
- [ ] Escanear desde el teléfono de prueba el QR de Configuración → WhatsApp en TecnoSur. Verificar estado abierto y número real, enviar a un segundo contacto de prueba autorizado y contrastar estados y respuesta entrante. No adjuntar códigos QR ni claves al repositorio.

Renovación del QR comprobada al volver a pedirlo. El técnico recibe 403 al consultar estado y plantillas. Capturas locales en Front/.angular/orden/whatsapp.png y avisos.png. Se corrigió el seed de clave para bases nuevas sin ST-1044 usando ST-1036 como referencia alternativa. La vinculación y la prueba del canal real siguen pendientes.

### M10 · lectura, apertura y reintentos

- [x] 5bdec0d separa readAt (recibo de WhatsApp) de trackingOpenedAt (visita al seguimiento). Con cualquiera de los dos desaparece «No ha visto el aviso · Llamar». Playwright en localhost:8081 verificó ST-1043 con correo «✓ enviado» y «Abrió el seguimiento 20:30», sin lectura de WhatsApp. Captura local Front/.angular/orden/senales-1043.png.
- [x] ST-1045, control sin teléfono. Dos solicitudes simultáneas con la misma revisión para pasar de diagnóstico a aprobación devolvieron 204 y 409. La repetición devolvió 409. Un solo aviso de presupuesto en Actividad y un solo correo de presupuesto en Mailpit, además del correo de recepción. Nueve pruebas de integración seleccionadas correctas, incluido un solo registro en la cola para un doble envío y reintento. Esta prueba cubre la repetición de la transición, no un corte del proceso después de que el proveedor acepte el mensaje.
- [ ] Verificación real de WhatsApp. En el proyecto nexo-msg-qa el estado en vivo de Evolution fue close, el listado indicó connecting y la API de TecnoSur respondió connected=false, sin emisor vinculado. Falta identificar el destinatario personal de prueba. No se envió a números de demostración ni se desconectó la instancia. Al retomar, verificar el emisor, enviar al destinatario confirmado, observar entrega y lectura, comprobar la respuesta entrante y solo entonces desconectar desde Configuración y comprobar wa.me y alerta al administrador. La URL localhost:8081 es local al equipo de prueba.
