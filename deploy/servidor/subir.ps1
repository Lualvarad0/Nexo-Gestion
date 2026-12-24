# Sube al servidor la versión de Nexo que está en el último commit local y la pone en marcha.
# No usa GitHub ni sube .env. Uso (PowerShell 7, desde cualquier carpeta):
#   .\deploy\servidor\subir.ps1 -Servidor 203.0.113.10 -Llave C:\Users\yo\.ssh\nexo-aws.pem -Dominio mi-nexo.duckdns.org
#Requires -Version 7
param(
    [Parameter(Mandatory)][string]$Servidor,
    [Parameter(Mandatory)][string]$Llave,
    # Solo se usa la primera vez, para crear la configuración del servidor. Después, cambiar-dominio.ps1.
    [Parameter(Mandatory)][ValidatePattern('^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$')][string]$Dominio,
    [string]$Usuario = 'ubuntu'
)
$ErrorActionPreference = 'Stop'
$paquete = Join-Path ([System.IO.Path]::GetTempPath()) "nexo-$([guid]::NewGuid().ToString('N')).tar.gz"
Push-Location (Join-Path $PSScriptRoot '..' '..')
try {
    if (git status --porcelain --untracked-files=no) { Write-Warning 'Hay cambios sin commit: no se subirán.' }
    # autocrlf=false: en el servidor los archivos deben llegar con los finales de línea del repositorio.
    # COMMIT dice qué versión es; Nexo la muestra en Configuración > Versiones.
    $commit = git rev-parse HEAD
    git -c core.autocrlf=false archive --format=tar.gz -o $paquete "--add-virtual-file=COMMIT:$commit" HEAD -- Back Front deploy docker-compose.yml docker-compose.public.yml global.json Directory.Build.props Directory.Packages.props .dockerignore
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo empaquetar el código.' }
    scp -i $Llave $paquete "${Usuario}@${Servidor}:nexo-nuevo.tar.gz"
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo subir el código.' }
    # La versión anterior queda en ~/nexo/app.anterior por si hay que volver a ella.
    $remoto = 'set -e; mkdir -p ~/nexo; cd ~/nexo; rm -rf app.nuevo; mkdir app.nuevo; tar -xzf ~/nexo-nuevo.tar.gz -C app.nuevo; rm ~/nexo-nuevo.tar.gz; ' +
        'rm -rf app.anterior; if [ -d app ]; then mv app app.anterior; fi; mv app.nuevo app; ' +
        "bash app/deploy/servidor/instalar.sh $Dominio"
    ssh -t -i $Llave "${Usuario}@${Servidor}" $remoto
    if ($LASTEXITCODE -ne 0) { throw 'La instalación en el servidor falló. Revisa los mensajes de arriba.' }
} finally {
    Remove-Item $paquete -ErrorAction SilentlyContinue
    Pop-Location
}
