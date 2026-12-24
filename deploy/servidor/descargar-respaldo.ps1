# Crea un respaldo completo en el servidor y lo descarga a esta PC (por defecto a backups/servidor, que Git ignora).
# El archivo contiene los datos y las claves de Nexo: guárdalo en un lugar privado.
# Al terminar avisa a Nexo, que muestra la fecha en Configuración > Copias y retención.
#   .\deploy\servidor\descargar-respaldo.ps1 -Servidor 203.0.113.10 -Llave C:\Users\yo\.ssh\nexo-aws.pem
#Requires -Version 7
param(
    [Parameter(Mandatory)][string]$Servidor,
    [Parameter(Mandatory)][string]$Llave,
    [string]$Destino = (Join-Path $PSScriptRoot '..' '..' 'backups' 'servidor'),
    [string]$Usuario = 'ubuntu'
)
$ErrorActionPreference = 'Stop'
$nexo = 'bash ~/nexo/app/deploy/servidor/nexo.sh'
New-Item -ItemType Directory -Force $Destino | Out-Null
$salida = ssh -i $Llave "${Usuario}@${Servidor}" "$nexo empaquetar"
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el respaldo en el servidor.' }
$remoto = @($salida)[-1].Trim()
$archivo = Split-Path $remoto -Leaf
$local = Join-Path $Destino $archivo
$esperado = [long](ssh -i $Llave "${Usuario}@${Servidor}" "stat -c %s '$remoto'")
scp -i $Llave "${Usuario}@${Servidor}:$remoto" $Destino
if ($LASTEXITCODE -ne 0) { throw 'No se pudo descargar el respaldo.' }
if ((Get-Item $local).Length -ne $esperado) { throw 'El respaldo llegó incompleto. Repite la descarga.' }
ssh -i $Llave "${Usuario}@${Servidor}" "rm '$remoto'"
Write-Host "Respaldo guardado en $local"

# El token lo crea el servidor y sirve una sola vez: no se muestra ni se guarda. Si el aviso falla, el respaldo ya está en la PC.
try {
    $aviso = ssh -i $Llave "${Usuario}@${Servidor}" "$nexo autorizar-aviso '$archivo'"
    if ($LASTEXITCODE -ne 0) { throw 'el servidor no autorizó el aviso' }
    $direccion, $token = @($aviso)[-1].Trim() -split ' ', 2
    Invoke-RestMethod -Method Post -Uri "$direccion/api/v1/backups/downloaded" -ContentType 'application/json' -Body (@{ token = $token } | ConvertTo-Json) -TimeoutSec 30 | Out-Null
    Write-Host 'Nexo anotó la fecha de esta descarga.'
} catch {
    Write-Warning "El respaldo está guardado, pero Nexo no pudo anotar la fecha: $($_.Exception.Message)"
}
exit 0
