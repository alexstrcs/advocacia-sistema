# Publica o app de Windows do sistema em publicado\desktop e cria o atalho na área de trabalho.
# Uso:  .\publicar-app.ps1                  (pergunta a pasta do escritório na primeira abertura)
#       .\publicar-app.ps1 -Escritorio pcp  (já deixa apontado para escritorios\pcp)
param([string]$Escritorio = "")

$ErrorActionPreference = "Stop"
$raiz = $PSScriptRoot
$destino = Join-Path $raiz "publicado\desktop"

$aberto = Get-Process -Name Advocacia -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$destino*" }
if ($aberto) { throw "Feche o app do sistema antes de publicar." }

dotnet publish (Join-Path $raiz "src\Advocacia.Desktop") -c Release -o $destino --nologo -v quiet
if ($LASTEXITCODE) { throw "Falha ao publicar o app." }
dotnet publish (Join-Path $raiz "src\Advocacia.Api") -c Release -o (Join-Path $destino "api") --nologo -v quiet
if ($LASTEXITCODE) { throw "Falha ao publicar o servidor." }
dotnet publish (Join-Path $raiz "src\Advocacia.Mcp") -c Release -o (Join-Path $destino "mcp") --nologo -v quiet
if ($LASTEXITCODE) { throw "Falha ao publicar o MCP." }

# O servidor do app roda em produção: as configurações de desenvolvimento não vão junto.
Remove-Item (Join-Path $destino "api\appsettings.Development.json") -ErrorAction SilentlyContinue

if ($Escritorio) {
    $pasta = (Resolve-Path (Join-Path $raiz "escritorios\$Escritorio")).Path
    @{ PastaEscritorio = $pasta; Porta = 5290 } | ConvertTo-Json | Set-Content (Join-Path $destino "advocacia-desktop.json") -Encoding UTF8
}

$exe = Join-Path $destino "Advocacia.exe"
$atalho = Join-Path ([Environment]::GetFolderPath("Desktop")) "Sistema do Escritório.lnk"
$ws = New-Object -ComObject WScript.Shell
$l = $ws.CreateShortcut($atalho)
$l.TargetPath = $exe
$l.WorkingDirectory = $destino
$l.IconLocation = "$exe,0"
$l.Description = "Sistema do escritório"
$l.Save()

Write-Host "Pronto: $exe"
Write-Host "Atalho: $atalho"
