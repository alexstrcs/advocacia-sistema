# Recria o escritório de demonstração com as datas de hoje (apaga o que estava na demonstração).
$ErrorActionPreference = "Stop"
$programa = $PSScriptRoot
$demo = Join-Path (Split-Path $programa) "escritorios\demo"

$aberto = Get-Process -Name Advocacia, Advocacia.Api -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$programa*" }
if ($aberto) { throw "Feche o sistema antes de recriar a demonstração." }

& (Join-Path $programa "criar-demo.ps1") -Api (Join-Path $programa "api\Advocacia.Api.exe") -Pasta $demo
Write-Host "Pronto. Abra o atalho 'Sistema PCP - demonstração'. O login está em escritorios\demo\LEIA-ME-DEMO.txt."
