# Crea un respaldo completo en el servidor y lo descarga a esta PC (por defecto a backups/servidor, que Git ignora).
# El archivo contiene los datos y las claves de Nexo: guárdalo en un lugar privado.
#   .\deploy\servidor\descargar-respaldo.ps1 -Servidor 203.0.113.10 -Llave C:\Users\yo\.ssh\nexo-aws.pem
#Requires -Version 7
param(
    [Parameter(Mandatory)][string]$Servidor,
    [Parameter(Mandatory)][string]$Llave,
    [string]$Destino = (Join-Path $PSScriptRoot '..' '..' 'backups' 'servidor'),
    [string]$Usuario = 'ubuntu'
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Destino | Out-Null
$salida = ssh -i $Llave "${Usuario}@${Servidor}" 'bash ~/nexo/app/deploy/servidor/nexo.sh empaquetar'
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el respaldo en el servidor.' }
$remoto = @($salida)[-1].Trim()
scp -i $Llave "${Usuario}@${Servidor}:$remoto" $Destino
if ($LASTEXITCODE -ne 0) { throw 'No se pudo descargar el respaldo.' }
ssh -i $Llave "${Usuario}@${Servidor}" "rm '$remoto'"
Write-Host "Respaldo guardado en $(Join-Path $Destino (Split-Path $remoto -Leaf))"
