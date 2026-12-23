# Auditoría del superadministrador · QA 8081

- [x] A1 Causa de los 0 registros y corrección
- [ ] A2 Modelo y migración
- [ ] A3 Registro inalterable y verificación
- [ ] A4 Eventos registrados
- [ ] A5 API
- [ ] A6 Tablero
- [ ] A7 Personalizar
- [ ] A8 Estados vacíos
- [ ] A9 Móvil
- [ ] A10 Pruebas y capturas

## A1 · Causa

- El guardado funcionaba. El inicio de sesión (correcto o fallido) y el alta del superadministrador con `--bootstrap-only` no escribían en la auditoría. La configuración que cambia el propietario tampoco, porque `Company` no es una entidad de inquilino y el interceptor solo registraba esas.
- Los cambios de empresa hechos desde la plataforma sí se registraban. En una instalación nueva, con solo el alta y el inicio de sesión, el resultado era 0.
- Ahora los tres casos dejan registro. Lo ocurrido antes no se puede reconstruir.
- Del correo escrito en un intento fallido solo se guarda lo que tiene forma de correo, por si alguien escribe ahí su contraseña.
