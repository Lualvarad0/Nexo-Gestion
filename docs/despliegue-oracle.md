# Alternativa: Nexo en Oracle Cloud

Usa los mismos scripts que [AWS](despliegue-aws.md). Solo cambia cómo se crea el servidor.

## 1. Crear el servidor

1. Crea la cuenta en [Oracle Cloud Free Tier](https://www.oracle.com/cloud/free/). Elige bien la región principal: los recursos gratuitos solo se crean ahí.
2. En la consola, abre **Create a VM instance** y configura:

| Opción | Valor |
| --- | --- |
| Image | Canonical Ubuntu 24.04 |
| Shape | Ampere, `VM.Standard.A1.Flex`, con 2 OCPU y 12 GB |
| Networking | Red nueva, subred pública y **Assign a public IPv4 address** |
| SSH keys | **Generate a key pair for me**. Guarda la clave privada: no se puede volver a descargar |
| Boot volume | 100 GB (el plan incluye 200 GB en total) |

Si aparece `out of host capacity`, Oracle no tiene cupo en ese momento. Prueba con otro *availability domain* o más tarde.

3. Abre los puertos: **Networking > Virtual Cloud Networks**, tu red, tu subred, **Default Security List**, **Add Ingress Rules**. Origen `0.0.0.0/0`, protocolo TCP, puerto de destino `80`. Repite con `443`. No abras el 5432.

## 2. Conseguir la dirección

En [DuckDNS](https://www.duckdns.org) crea un subdominio, por ejemplo `mi-nexo`, y pon la IP pública del servidor. Si ya tienes un dominio, crea un registro A hacia esa IP. Comprueba con `nslookup mi-nexo.duckdns.org` que devuelve la IP antes de seguir, porque el certificado HTTPS depende de ello.

## 3. Instalar y operar

Sigue la guía de AWS desde el [paso 3](despliegue-aws.md#3-instalar), con la IP y la clave de este servidor.

**Riesgo de inactividad.** Oracle puede recuperar un servidor gratuito si durante 7 días el uso de CPU, red y memoria queda por debajo del 20 % ([condiciones](https://docs.oracle.com/en-us/iaas/Content/FreeTier/resourceref.htm)). En la prueba, todos los contenedores en reposo usaron unos 600 MB, cerca del 5 % de 12 GB, así que Nexo con poco uso puede entrar en ese caso. Atiende los avisos de Oracle y mantén copias fuera.
