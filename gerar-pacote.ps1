# Gera o pacote para levar a outro computador (pendrive ou zip): o sistema com o .NET embutido
# (não precisa instalar nada no Windows 11), a pasta do escritório vazia e o escritório de demonstração.
# Uso:  .\gerar-pacote.ps1 [-Escritorio pcp] [-Nome "Sistema PCP"]
# Resultado: publicado\pacote\<Nome>\ e publicado\pacote\<Nome>.zip
param([string]$Escritorio = "pcp", [string]$Nome = "Sistema PCP")

$ErrorActionPreference = "Stop"
$raiz = $PSScriptRoot
$saida = Join-Path $raiz "publicado\pacote"
$pacote = Join-Path $saida $Nome
$programa = Join-Path $pacote "programa"
$modelo = Join-Path $raiz "escritorios\$Escritorio"
if (-not (Test-Path "$modelo\config\$Escritorio.env.exemplo")) { throw "Não achei escritorios\$Escritorio\config\$Escritorio.env.exemplo." }

if (Test-Path $pacote) { Remove-Item $pacote -Recurse -Force }
New-Item -ItemType Directory -Force $programa | Out-Null

# ---------- programa (self-contained: leva o .NET junto) ----------
$opcoes = @("-c", "Release", "-r", "win-x64", "--self-contained", "true", "--nologo", "-v", "quiet")
dotnet publish (Join-Path $raiz "src\Advocacia.Desktop") @opcoes -o $programa
if ($LASTEXITCODE) { throw "Falha ao publicar o app." }
dotnet publish (Join-Path $raiz "src\Advocacia.Api") @opcoes -o (Join-Path $programa "api")
if ($LASTEXITCODE) { throw "Falha ao publicar o servidor." }
dotnet publish (Join-Path $raiz "src\Advocacia.Mcp") @opcoes -o (Join-Path $programa "mcp")
if ($LASTEXITCODE) { throw "Falha ao publicar o MCP." }
Remove-Item (Join-Path $programa "api\appsettings.Development.json") -ErrorAction SilentlyContinue
Get-ChildItem $programa -Recurse -Filter *.pdb | Remove-Item

# A pasta do escritório é relativa ao programa: o pacote funciona copiado para qualquer lugar.
@{ PastaEscritorio = "..\escritorios\$Escritorio"; Porta = 5290 } | ConvertTo-Json |
    Set-Content (Join-Path $programa "advocacia-desktop.json") -Encoding UTF8

# ---------- escritório real, vazio (nada do banco, chaves ou arquivos deste PC vai junto) ----------
$destinoEsc = Join-Path $pacote "escritorios\$Escritorio"
foreach ($p in "banco", "arquivos", "chaves", "backups", "config") { New-Item -ItemType Directory -Force "$destinoEsc\$p" | Out-Null }
Copy-Item "$modelo\LEIA-ME.md" $destinoEsc -ErrorAction SilentlyContinue
Copy-Item "$modelo\config\$Escritorio.env.exemplo" "$destinoEsc\config\"
Copy-Item "$modelo\config\$Escritorio.env.exemplo" "$destinoEsc\config\$Escritorio.env"

# ---------- escritório de demonstração ----------
Copy-Item (Join-Path $raiz "criar-demo.ps1") $programa
& (Join-Path $raiz "criar-demo.ps1") -Api (Join-Path $programa "api\Advocacia.Api.exe") -Pasta (Join-Path $pacote "escritorios\demo")

# ---------- atalhos e guia ----------
Copy-Item (Join-Path $raiz "pacote\instalar-atalhos.ps1") $programa
Copy-Item (Join-Path $raiz "pacote\recriar-demo.ps1") $programa
Copy-Item (Join-Path $raiz "pacote\COMO INSTALAR.html") $pacote
$ascii = New-Object Text.ASCIIEncoding
[IO.File]::WriteAllText((Join-Path $pacote "Instalar atalhos.cmd"),
    "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0programa\instalar-atalhos.ps1`"`r`npause`r`n", $ascii)
[IO.File]::WriteAllText((Join-Path $pacote "Recriar demonstração.cmd"),
    "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0programa\recriar-demo.ps1`"`r`npause`r`n", $ascii)

# ---------- zip ----------
$zip = "$pacote.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($pacote, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)

$mb = [math]::Round((Get-Item $zip).Length / 1MB)
Write-Host "Pacote: $pacote"
Write-Host "Zip:    $zip ($mb MB)"
