# Cambia la dirección pública de Nexo en el servidor. Antes comprueba el DNS y, si algo falla, deja la anterior.
#   .\deploy\servidor\cambiar-dominio.ps1 -Servidor 203.0.113.10 -Llave C:\Users\yo\.ssh\nexo-aws.pem -Dominio nexo.midominio.com
#Requires -Version 7
param(
    [Parameter(Mandatory)][string]$Servidor,
    [Parameter(Mandatory)][string]$Llave,
    [Parameter(Mandatory)][ValidatePattern('^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$')][string]$Dominio,
    [string]$Usuario = 'ubuntu'
)
$ErrorActionPreference = 'Stop'
$destino = "${Usuario}@${Servidor}"
# Lleva solo los archivos que hacen falta, para no publicar a la vez otros cambios del código.
$archivos = 'nexo.sh', 'Caddyfile', 'docker-compose.app.yml' | ForEach-Object { Join-Path $PSScriptRoot $_ }
scp -i $Llave @archivos "${destino}:nexo/app/deploy/servidor/"
if ($LASTEXITCODE -ne 0) { throw 'No se pudo conectar con el servidor.' }
# sed quita los finales de línea de Windows, si los hay.
ssh -t -i $Llave $destino "sed -i 's/\r`$//' ~/nexo/app/deploy/servidor/{nexo.sh,Caddyfile,docker-compose.app.yml} && bash ~/nexo/app/deploy/servidor/nexo.sh cambiar-dominio $Dominio"
if ($LASTEXITCODE -ne 0) { throw 'No se cambió la dirección. Revisa el mensaje de arriba.' }
