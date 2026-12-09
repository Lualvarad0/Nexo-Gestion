# Perfil · comparación con la maqueta aprobada

## Revisión inicial a 1366×768

La aplicación local respondió en localhost:8080. Playwright abrió las cinco pestañas con el técnico de prueba y guardó las capturas de página completa en Front/.angular/perfil-antes/.

- [x] Datos, Seguridad, Notificaciones, Preferencias y Empresas capturadas y revisadas en Chrome.
- [x] Maqueta localizada en Prototipo/Nexo · Mi perfil.html. Sus cinco capturas a 1366×768 están en Front/.angular/perfil-maqueta-antes/. Se revisaron el CSS y el JavaScript integrados.
- [x] Comparadas las cinco pestañas a 1366×768. Los grupos pendientes se detallan abajo. La maqueta termina en una nota de demostración que no corresponde al producto.

## Diferencias observadas en el perfil anterior

- [x] Encabezado. El avatar mide 68 px y muestra iniciales. Falta usar la foto del usuario y poner rol, empresa y correo en la misma línea, con tono azul o violeta según rol.
- [x] Datos personales. Hay una sola tarjeta ancha. Falta grilla de 320 px + ancho flexible, máximo 1200 px y una columna por debajo de 1100 px. Falta tarjeta de foto centrada (96 px, cambiar/quitar, cámara, POST con límite 2 MB y cuadrado de 400 px sin EXIF, reflejo inmediato en el encabezado y el pie del sidebar).
- [x] Firma. Falta la tarjeta violeta y el canvas de 110 px, borde punteado, soporte de dedo y mouse, imagen previa y borrado. Guardar PNG mediante PUT al pulsar Guardar cambios y usar la firma en los comprobantes.
- [x] Datos y teléfono. Ordenar nombre; cédula y teléfono; correo y cargo; ciudad y nacimiento. Cédula bloqueada con indicador de validación y ayuda; correo/cargo bloqueados con candado al lado de la etiqueta. Ciudad debe ser select. El teléfono es de solo lectura en la pantalla actual; faltan prefijo fijo +593, formato local, validación de 9 dígitos con 9 inicial y confirmación de seis dígitos por WhatsApp antes de sustituir el teléfono. Corregir el cargo del seed que aparece como Tecnico.
- [ ] Seguridad. Contraseña y 2FA están lado a lado y las sesiones van debajo en una tabla. Apilar contraseña y 2FA a la izquierda, sesiones a la derecha. Faltan barra de cuatro segmentos, interruptor 2FA y sesiones en filas con dispositivo, lugar si disponible, tiempo relativo y acciones; conservar identificación de la sesión actual, cierre de las demás y fecha de alta.
- [x] Notificaciones. Solo hay una casilla general de correo. Faltan las siete filas (visita asignada, orden asignada, presupuesto aprobado, respuesta de soporte, devolución, reposición y resumen), interruptores En Nexo/Correo/WhatsApp, No molestar y GET/PUT de preferencias.
- [ ] Preferencias. Existe una sola casilla para el sidebar. Faltan las miniaturas Claro/Oscuro/Sistema y los selectores e interruptores de pantalla de trabajo del HTML aprobado.
- [ ] Empresas y roles. La tabla actual solo muestra empresa, rol y sucursales. Faltan iniciales o logo, empresa actual, etiquetas de permisos positivos y bloqueados y cambio de empresa.
- [x] Estilo común. Faltan íconos de 30 px con tinte en cabeceras, radios de 12 px, títulos de 15 px, etiquetas de 13 px, ayudas de 12 px en gris e interruptores visuales. La barra de guardado existe para los datos actuales, pero falta el punto ámbar y cubrir las nuevas preferencias y firma.
- [x] Después de corregir, recapturar maqueta y aplicación en 1920×1000, 1366×768 y 390×844. Probar foto, firma, teléfono, notificaciones y guardado. Hacer un commit fix(perfil) por grupo.

## Decisiones

La referencia es el HTML dedicado de Prototipo. En su CSS, una regla posterior de .two también aplica una sola columna y otra regla de datos muestra dos columnas iguales en escritorio. Se priorizan los 320 px solicitados expresamente y el salto a una columna bajo 1100 px. Se conserva el layout real. La bitácora anterior con información de APIs y autenticación es docs/perfil-configuracion-busqueda-PENDIENTE.md.


## Grupos aplicados

- [x] profile-page.ts y profile-page.css: encabezado, pestañas, radios, iconos de cabecera y barra de guardado. Se verificó el build de Angular. Las imágenes persistentes y las demás diferencias siguen en sus grupos.

- [x] Seguridad: contraseña y 2FA a la izquierda, sesiones activas a la derecha, medidor de fuerza, interruptor de activación y actividad relativa. Se conserva la política vigente de contraseña. No se muestra una ubicación sin datos reales ni se habilita desactivar 2FA hasta que exista esa operación. Compila Angular.

- [x] Datos personales: grilla 320 px + panel flexible, ciudad con selector, campos bloqueados y tarjetas. Foto cuadrada procesada en el servidor y mostrada en el encabezado y pie del sidebar. Firma en canvas con puntero, DPR, vista guardada y borrado mediante la barra. Migración 20261207135131_ProfileMedia aplicada en PostgreSQL de pruebas; compilan Angular y .NET. Pendientes verificación del teléfono, indicador de cédula validada y copia de firma en el comprobante.

- [x] Notificaciones: siete filas, tres canales, interruptores y rango de No molestar. GET/PUT persisten por usuario y el borrador se integra con la barra de guardado. Migración 20261207140100_ProfileNotificationPreferences aplicada en PostgreSQL de pruebas, cinco pruebas aprobadas. La misma migración corrige el cargo legacy «Tecnico». La entrega real por canal queda a cargo de los servicios emisores; este cambio guarda las preferencias y el rango.
- Chrome comprobó que la foto se refleja en el encabezado y el sidebar, y que la firma puede guardarse, recuperarse y borrarse.

- [x] Preferencias y Empresas: miniaturas, interruptores y selectores de la maqueta, preferencias del puesto guardadas desde la barra y usadas en este navegador; filas de empresas con iniciales, sucursales, rol y cambio de espacio. Los permisos se muestran para la empresa activa porque es la que provee permisos efectivos. Oscuro y Según el sistema aparecen como próximos, y falta fecha de vínculo con cada empresa.

- [x] Comprobantes: la recepción copia la firma vigente de quien recibe el equipo a la orden y el PDF la imprime en «Firma de recepción», separada de la firma del cliente. La prueba confirma que borrar la firma del perfil no altera el comprobante anterior. Pasaron cuatro pruebas de recepción; no requirió otra migración.

- [x] Teléfono editable con prefijo Ecuador, validación del formato, código de seis dígitos y persistencia después de verificar. Cédula marca la validación del dígito de control con el algoritmo que ya usa recepción. La migración 20261207153045_ProfilePhoneVerification se aplicó en PostgreSQL de pruebas. La integración comprobó la expiración a los 10 minutos, el límite de cinco intentos y la actualización solo con el código correcto.
- WhatsApp real: inyectar en el proceso de la API WhatsApp__ProfileVerification__SenderId, __GraphVersion, __AccessToken, __Template y __Language (todas con el prefijo completo WhatsApp__ProfileVerification). Usar el ID numérico del número emisor, token desde secretos del despliegue, versión de Graph admitida y plantilla AUTHENTICATION con botón de copiar código aprobada para ese idioma. No se envió un mensaje real durante las pruebas. Documentación: https://www.postman.com/meta/whatsapp-business-platform/request/6vkv46u/create-authentication-template-w-otp-copy-code-button

- [x] Ajustes de la comparación: iconos específicos del proyecto, lista de sesiones con acción individual, botón de borrar firma al lado de la ayuda, menor altura en filas de notificaciones y etiquetas de permisos con el tinte indicado. Se probaron compilación y lint.
- [x] /api/perfil ofrece foto, firma, teléfono, verificación y notificaciones bajo autenticación. La aplicación conserva /api/v1/profile como ruta interna. La prueba del teléfono pasó también en /api/perfil.

## Diferencias restantes

- [ ] Verificar la entrega real por WhatsApp con el emisor y la plantilla configurados. El código y sus límites se probaron con un emisor simulado.
- [ ] Habilitar Oscuro y Según el sistema cuando exista un tema oscuro global. Las miniaturas de ambos muestran «Próximamente». Las preferencias de trabajo se recuerdan en el navegador, vinculadas al usuario.
- [ ] Habilitar la desactivación de 2FA. Se conserva el interruptor para activar y el asistente actual. No hay datos de ubicación de las sesiones, por lo que se muestra el dispositivo y tiempo de actividad.
- [ ] Añadir fecha de ingreso y permisos efectivos de otras empresas. Los permisos visibles son los de la empresa activa.
- Los valores de ejemplo de la maqueta (firma dibujada, otras empresas, fecha, teléfono ya verificado) se sustituyen por datos reales. Se conservaron el layout, el sistema de iconos y el mínimo de 10 caracteres de la política de contraseña. Datos personales usa la columna izquierda de 320 px que se pidió, frente a las columnas iguales que se ven en el HTML a 1366.

## Verificación final

- [x] Treinta capturas, cinco pestañas por versión en 1920×1000, 1366×768 y 390×844. Comparador local: Front/.angular/perfil-final/index.html. En móvil, la pestaña abierta queda visible incluso si se llega por su URL.
- [x] Playwright verificó el guardado y recuperación de notificaciones, la edición de datos, la validación de contraseña, foto y avatar del sidebar, y guardar/recuperar/borrar la firma. Cuatro pruebas de Chrome en el último entorno local.
- [x] Producción local, lint y diez pruebas de integración de perfil, teléfono y equipo recibido en verde. Las tres migraciones están aplicadas en pruebas y en localhost. Angular advierte que el bundle inicial de 834,49 kB supera el presupuesto de 650 kB.
- [ ] Probar la cámara física en dispositivos móviles. Se usa el selector de archivo de imagen del dispositivo y sus opciones nativas. La foto se actualiza en la cabecera y el sidebar; mostrarla en el portal de seguimiento público es independiente.

## Ajuste de ancho a petición posterior

- Se retiró el límite de 1200 px de Mi perfil. Las cinco pestañas ocupan todo el ancho útil y conservan la columna de Foto y Firma de 320 px en escritorio.
- Chrome verificó 1624 px de ancho útil a 1920×1000, 1070 px a 1366×768 y 362 px a 390×844. Inicio, Clientes, Servicio técnico y Configuración ya cubrían los 1624 px disponibles en escritorio.
