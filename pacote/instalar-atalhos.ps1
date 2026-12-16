# Cria os atalhos do sistema na área de trabalho e no menu Iniciar, apontando para onde esta pasta está.
$ErrorActionPreference = "Stop"
$programa = $PSScriptRoot
$exe = Join-Path $programa "Advocacia.exe"
if (-not (Test-Path $exe)) { throw "Não achei $exe." }

$pastaPacote = Split-Path $programa
if ($pastaPacote -match "OneDrive|Downloads|\\Temp\\") {
    Write-Host ""
    Write-Host "ATENÇÃO: esta pasta está em $pastaPacote" -ForegroundColor Yellow
    Write-Host "O melhor é deixar o sistema numa pasta fixa, fora do OneDrive e de Downloads (ex.: C:\Sistema PCP)." -ForegroundColor Yellow
    Write-Host "O OneDrive sincronizando o banco de dados pode estragar o arquivo." -ForegroundColor Yellow
    Write-Host ""
}

$ws = New-Object -ComObject WScript.Shell
$lugares = @([Environment]::GetFolderPath("Desktop"), (Join-Path ([Environment]::GetFolderPath("Programs")) "Sistema PCP"))
New-Item -ItemType Directory -Force $lugares[1] | Out-Null

foreach ($lugar in $lugares) {
    $a = $ws.CreateShortcut((Join-Path $lugar "Sistema PCP.lnk"))
    $a.TargetPath = $exe
    $a.WorkingDirectory = $programa
    $a.IconLocation = "$exe,0"
    $a.Description = "Sistema do escritório"
    $a.Save()

    $d = $ws.CreateShortcut((Join-Path $lugar "Sistema PCP - demonstração.lnk"))
    $d.TargetPath = $exe
    $d.Arguments = '--escritorio "..\escritorios\demo"'
    $d.WorkingDirectory = $programa
    $d.IconLocation = "$exe,0"
    $d.Description = "Sistema do escritório com dados fictícios, para demonstração"
    $d.Save()
}

Write-Host "Atalhos criados na área de trabalho e no menu Iniciar:"
Write-Host "  Sistema PCP                  -> o sistema de verdade do escritório"
Write-Host "  Sistema PCP - demonstração   -> dados fictícios, para apresentar"
