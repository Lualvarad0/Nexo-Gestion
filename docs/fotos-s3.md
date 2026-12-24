# Guardar las fotos en Amazon S3

Saca de la base de datos lo que más crece, para que el disco del servidor no se llene. Se hace una sola vez, en unos 10 minutos.

| Pasa a S3 | Se queda en la base |
| --- | --- |
| Fotos y firmas de recepción de equipos | Logo de cada empresa |
| Fotos y firmas de visitas | Firma de entrega de la orden |
| Fotos de productos | Firma de perfil |
| Fotos de perfil | |
| Adjuntos de tickets de soporte | |

Lo de la derecha pesa poco y casi no crece.

## Cómo funciona

Cada foto se guarda primero en la base y, en menos de un minuto, pasa a S3. La copia de la base se quita solo cuando S3 confirma la suya. Si S3 falla, se puede seguir recibiendo equipos: las fotos esperan en la base y se reintenta cada minuto. Las que ya existen pasan igual, sin detener Nexo.

El bucket es privado. Las fotos se siguen abriendo desde Nexo, con los mismos permisos de siempre.

## En la consola de AWS

Usa la región **EE. UU. Este (Norte de Virginia) us-east-1**, la misma del servidor.

### 1. Crear el bucket

1. Busca **S3** y ábrelo. Pulsa **Crear bucket**.
2. Tipo **Uso general**. Si la consola ofrece elegir el espacio de nombres, usa el **regional de la cuenta**: así el nombre no choca con el de nadie.
3. **Nombre del bucket**: en minúsculas y sin espacios. Por ejemplo, `nexo-gestion`. Con el espacio de nombres de la cuenta, Amazon le añade un final propio, como `-111122223333-us-east-1-an`. Anota el **nombre completo**, tal como sale en la lista de buckets: es el que se usa en todo lo que sigue.
4. **Configuración de bloqueo de acceso público**: déjala activada.
5. **Control de versiones de buckets**: elige **Habilitar**. Permite recuperar una foto borrada.
6. Deja lo demás como está y pulsa **Crear bucket**.

Si el bucket ya existe, el control de versiones se revisa en su pestaña **Propiedades**.

### 2. Borrar las versiones viejas a los 30 días (opcional)

Sin esta regla, una foto borrada o reemplazada se puede recuperar siempre, a cambio de ocupar algo más de espacio. Con ella, solo durante 30 días. Las fotos en uso no se tocan en ningún caso. Se puede añadir más adelante.

1. Entra al bucket, pestaña **Administración**, y pulsa **Crear regla de ciclo de vida**.
2. Nombre: `limpiar-versiones`. Elige que se aplique a todos los objetos del bucket y marca la casilla de confirmación.
3. En las acciones, marca **solo** la que elimina permanentemente las versiones **no actuales**. En los días escribe `30`. No marques la que hace caducar las versiones actuales: borraría las fotos en uso.
4. Pulsa **Crear regla**.

### 3. Crear el permiso

1. Busca **IAM**, entra en **Políticas** y pulsa **Crear política**.
2. Elige **JSON**, borra lo que haya y pega esto, cambiando `NOMBRE-DEL-BUCKET` por el nombre completo en los dos sitios:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"],
      "Resource": "arn:aws:s3:::NOMBRE-DEL-BUCKET/*"
    },
    {
      "Effect": "Allow",
      "Action": "s3:ListBucket",
      "Resource": "arn:aws:s3:::NOMBRE-DEL-BUCKET"
    }
  ]
}
```

3. **Siguiente**, nombre `nexo-gestion-s3`, y **Crear política**.

### 4. Darle el permiso al servidor

1. En **IAM > Roles**, pulsa **Crear rol**.
2. **Servicio de AWS**, caso de uso **EC2**, **Siguiente**.
3. Busca y marca `nexo-gestion-s3`, **Siguiente**. Nombre del rol: `nexo-servidor`. **Crear rol**.
4. En **EC2 > Instancias**, selecciona `nexo`: **Acciones > Seguridad > Modificar rol de IAM**. Elige `nexo-servidor` y pulsa **Actualizar rol de IAM**.

Así el servidor entra a S3 sin claves que guardar ni que se puedan filtrar.

## En el servidor

Con esta versión de Nexo ya publicada, entra por SSH y ejecuta:

```bash
bash ~/nexo/app/deploy/servidor/nexo.sh fotos NOMBRE-DEL-BUCKET
```

Primero guarda y lee un archivo de prueba. Si algo falla, no cambia nada. Si va bien, activa S3 y empieza a pasar las fotos. Para ver cuántas faltan, repite la orden sin el nombre del bucket. También se ve en Nexo, en **Estado del sistema > Almacenamiento**.

### Si la prueba falla

| Mensaje | Qué revisar |
| --- | --- |
| `todavía no tiene un rol de IAM` | Paso 4. El rol tarda hasta un minuto en llegar al servidor |
| `NoSuchBucket` | El nombre del bucket. Tiene que ser el completo, con el final que añadió Amazon |
| `AccessDenied` | Que el nombre del bucket esté bien en los dos sitios de la política |
| `PermanentRedirect` o `AuthorizationHeaderMalformed` | El bucket está en otra región. Añádela al final: `fotos NOMBRE-DEL-BUCKET us-east-2` |
| No encuentra credenciales (`credentials`), aunque muestra el rol | Los contenedores no alcanzan los datos del servidor. Abre **CloudShell** en la consola de AWS y ejecuta la orden de abajo con el ID de la instancia |

```bash
aws ec2 modify-instance-metadata-options --region us-east-1 --instance-id i-XXXXXXXX --http-put-response-hop-limit 2 --http-endpoint enabled
```

## Respaldo

El respaldo diario deja de incluir las fotos que ya pasaron a S3, y por eso pesa mucho menos. Las cuida el bucket: Amazon guarda cada archivo en varios centros de datos y, con el control de versiones, una foto borrada se puede recuperar (durante 30 días si se puso la regla del paso 2).

- **No borres el bucket.** Un respaldo de la base restaurado sin él muestra los datos, pero no las fotos.
- **Si cierras la cuenta de AWS o termina el plan gratuito, las fotos se pierden con ella.** Antes, descarga una copia: `aws s3 sync s3://NOMBRE-DEL-BUCKET fotos`.
- Si mudas Nexo a otro servidor de EC2 en la misma cuenta, asígnale el rol `nexo-servidor`. Fuera de EC2 no hay rol y hará falta otra forma de darle acceso.
- Una vez que hay fotos en S3, no se puede volver a una versión de Nexo anterior a este cambio.

El disco que ya ocupaba la base no se encoge, pero ese espacio queda libre para los datos nuevos.

## Cuánto cuesta

En us-east-1, [S3 Standard](https://aws.amazon.com/s3/pricing/) cuesta unos 0,023 USD por GB al mes, más 0,005 USD por cada 1000 fotos subidas.
