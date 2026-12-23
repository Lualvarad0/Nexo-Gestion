# Ejecutar con PowerShell 7 desde la copia local de Nexo.
param([string]$Correo)
$ErrorActionPreference = 'Stop'
if (!$Correo) { $Correo = Read-Host 'Correo propio del primer superadministrador' }
if ($Correo -notmatch '^[^@\s]+@[^@\s]+$') { throw 'Correo no valido' }
$clave = Read-Host 'Clave de 20 a 128 caracteres con mayuscula, minuscula, numero y simbolo' -AsSecureString
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $OutputEncoding = [System.Text.UTF8Encoding]::new($false)
    # El secreto solo pasa por stdin al proceso temporal.
    @($Correo, [System.Net.NetworkCredential]::new('', $clave).Password) |
        docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml run --rm --no-deps -T api --bootstrap-only
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo completar el alta.' }
} finally {
    $clave.Dispose()
    Pop-Location
}
