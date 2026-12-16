# Cria (ou recria) o escritório de DEMONSTRAÇÃO com dados fictícios, com datas a partir de hoje.
# Usa o próprio servidor do sistema, numa porta só deste PC, e fecha no fim.
# Uso:  .\criar-demo.ps1 -Api <caminho do Advocacia.Api.exe> -Pasta <pasta do escritório demo>
# O login da demonstração fica em <pasta>\LEIA-ME-DEMO.txt.
param(
    [Parameter(Mandatory)][string]$Api,
    [Parameter(Mandatory)][string]$Pasta,
    [int]$Porta = 5391
)

$ErrorActionPreference = "Stop"
$Api = (Resolve-Path $Api).Path
$Pasta = [IO.Path]::GetFullPath($Pasta)

# Só apaga pasta que é de demonstração (tem a marca) ou está vazia.
if (Test-Path $Pasta) {
    $marca = Join-Path $Pasta ".demonstracao"
    if (-not (Test-Path $marca) -and (Get-ChildItem $Pasta -Force | Measure-Object).Count -gt 0) {
        throw "A pasta $Pasta não é de demonstração. Não vou apagar."
    }
    Remove-Item $Pasta -Recurse -Force
}
New-Item -ItemType Directory -Force "$Pasta\config" | Out-Null
Set-Content (Join-Path $Pasta ".demonstracao") "Pasta criada pelo criar-demo.ps1. Pode apagar." -Encoding UTF8
$utf8 = New-Object Text.UTF8Encoding $false
[IO.File]::WriteAllText("$Pasta\config\demo.env", @"
# Escritório de demonstração (dados fictícios).
Escritorio__Nome=Pereira | Camphorst | Pilatti – Advocacia e Consultoria Jurídica (demonstração)
Escritorio__Sobre=Escritório em Pato Branco/PR. Tribunais mais comuns: TJPR, TRF4 (Justiça Federal do Paraná) e TRT9.

# Chave do Claude do escritório (a mesma do pcp.env) para mostrar os agentes de IA.
Claude__ApiKey=

PlanoIa__Nome=Essencial
PlanoIa__FranquiaMensalUsd=25
PlanoIa__PrecoPacote=R$ 99,00

# Os processos daqui são fictícios: não consulta o DataJud sozinho.
DataJud__ConsultaAutomatica=false
"@, $utf8)

# ---------- servidor ----------
$psi = New-Object Diagnostics.ProcessStartInfo $Api
$psi.WorkingDirectory = Split-Path $Api
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.Arguments = "--urls=http://127.0.0.1:$Porta --contentRoot=`"$(Split-Path $Api)`" --Escritorio:Pasta=`"$Pasta`""
$psi.EnvironmentVariables["ASPNETCORE_ENVIRONMENT"] = "Production"
$servidor = [Diagnostics.Process]::Start($psi)
$base = "http://127.0.0.1:$Porta"

try {
    $limite = (Get-Date).AddSeconds(90)
    while ($true) {
        try { Invoke-RestMethod "$base/api/auth/situacao" -TimeoutSec 2 | Out-Null; break }
        catch { if ((Get-Date) -gt $limite -or $servidor.HasExited) { throw "O servidor não abriu." }; Start-Sleep -Milliseconds 500 }
    }

    $sessao = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    function Chamar([string]$metodo, [string]$url, $corpo = $null) {
        $p = @{ Method = $metodo; Uri = "$base$url"; WebSession = $sessao; ContentType = "application/json; charset=utf-8" }
        if ($null -ne $corpo) { $p.Body = [Text.Encoding]::UTF8.GetBytes(($corpo | ConvertTo-Json -Depth 5)) }
        Invoke-RestMethod @p
    }

    # Login da demonstração: senha gerada agora, anotada no LEIA-ME-DEMO.txt.
    $letras = "abcdefghjkmnpqrstuvwxyz"; $numeros = "23456789"
    $senha = -join ((1..6 | ForEach-Object { $letras[(Get-Random -Maximum $letras.Length)] }) + (1..4 | ForEach-Object { $numeros[(Get-Random -Maximum $numeros.Length)] }))
    $email = "demo@demonstracao.local"
    Chamar Post "/api/auth/primeiro-acesso" @{ nome = "Demonstração"; email = $email; senha = $senha } | Out-Null

    # ---------- equipe ----------
    $ana = Chamar Post "/api/equipe" @{ nome = "Dra. Ana Ribeiro"; email = "ana@demonstracao.local" }
    $bruno = Chamar Post "/api/equipe" @{ nome = "Dr. Bruno Lima"; email = "bruno@demonstracao.local" }
    $carla = Chamar Post "/api/equipe" @{ nome = "Carla Souza (secretaria)"; email = "carla@demonstracao.local" }

    # ---------- clientes ----------
    $hoje = (Get-Date).Date
    function Cliente($nome, $tel, $obs, $docs, $recebidos) {
        # Todo cliente novo já vem com a lista padrão (RG, CPF, comprovante, procuração, contrato, CNIS):
        # aqui só entram os documentos a mais do caso, e os primeiros da lista ficam como recebidos.
        $c = Chamar Post "/api/clientes" @{ nome = $nome; telefone = $tel; whatsApp = $tel; endereco = "Pato Branco/PR"; observacoes = $obs }
        $itens = @($c.checklist)
        foreach ($d in $docs) { $itens += Chamar Post "/api/clientes/$($c.id)/checklist" @{ nome = $d } }
        foreach ($item in ($itens | Select-Object -First $recebidos)) {
            Chamar Put "/api/clientes/$($c.id)/checklist/$($item.id)" @{ recebido = $true } | Out-Null
        }
        $c
    }
    $prev = @("Declaração de hipossuficiência", "Carta de indeferimento do INSS")
    $trab = @("Carteira de trabalho", "Holerites", "Termo de rescisão")
    $fam = @("Certidão de casamento", "Certidão de nascimento dos filhos", "Comprovante de renda")
    $c1 = Cliente "Maria Aparecida dos Santos" "(46) 90000-0101" "Agricultora, 61 anos. Trabalhou em regime de economia familiar desde 1985." $prev 7
    $c2 = Cliente "João Carlos Pereira" "(46) 90000-0102" "Motorista. Afastado por problema na coluna desde agosto." $prev 3
    $c3 = Cliente "Luciana Ferreira" "(46) 90000-0103" "Ex-funcionária de madeireira. Horas extras não pagas." $trab 4
    $c4 = Cliente "Roberto e Simone Almeida" "(46) 90000-0104" "Divórcio consensual, dois filhos menores." $fam 2
    $c5 = Cliente "Transportes Sudoeste Ltda" "(46) 90000-0105" "Cliente empresarial. Revisão de contrato de financiamento de caminhões." @("Contrato social", "Contrato de financiamento", "Extratos") 5
    $c6 = Cliente "Antônio Marcos Oliveira" "(46) 90000-0106" "Inventário do pai. Três herdeiros." @("Certidão de óbito", "Matrícula do imóvel", "Documentos dos herdeiros") 2
    $c7 = Cliente "Fernanda Costa" "(46) 90000-0107" "BPC/LOAS para o filho com deficiência." $prev 2
    $c8 = Cliente "Paulo Henrique Martins" "(46) 90000-0108" "Pensão por morte da esposa." $prev 4

    Chamar Post "/api/clientes/$($c1.id)/anotacoes" @{ texto = "Trouxe as notas de venda de produção rural de 1990 a 2020. Faltam as de 2005 a 2008."; autor = "Carla Souza" } | Out-Null
    Chamar Post "/api/clientes/$($c1.id)/anotacoes" @{ texto = "Testemunhas: vizinhos Sr. Olívio e Dona Teresa, confirmaram que podem ir à audiência."; autor = "Dra. Ana Ribeiro" } | Out-Null
    Chamar Post "/api/clientes/$($c3.id)/anotacoes" @{ texto = "Prefere contato por WhatsApp depois das 18h."; autor = "Carla Souza" } | Out-Null

    # ---------- processos (números fictícios) ----------
    function Processo($cliente, $titulo, $numero, $area, $tribunal, $parte, $status = "Ativo", $obs = $null) {
        Chamar Post "/api/processos" @{ clienteId = $cliente.id; titulo = $titulo; numero = $numero; area = $area; tribunal = $tribunal; parteContraria = $parte; status = $status; observacoes = $obs }
    }
    $p1 = Processo $c1 "Aposentadoria por idade rural" "5004321-00.2026.4.04.7012" "Previdenciário" "TRF4" "INSS" "Ativo" "Audiência de instrução marcada. Levar as duas testemunhas."
    $p2 = Processo $c2 "Auxílio por incapacidade temporária" "5007788-00.2026.4.04.7012" "Previdenciário" "TRF4" "INSS" "Ativo" "Perícia médica judicial agendada."
    $p3 = Processo $c3 "Reclamatória trabalhista – horas extras e adicional noturno" "0000456-00.2026.5.09.0072" "Trabalhista" "TRT9" "Madeireira Exemplo Ltda"
    $p4 = Processo $c4 "Divórcio consensual com guarda compartilhada" "0001234-00.2026.8.16.0131" "Família" "TJPR" "—" "AguardandoCliente"
    $p5 = Processo $c5 "Revisional de contrato de financiamento" "0002345-00.2026.8.16.0131" "Cível" "TJPR" "Banco Exemplo S.A."
    $p6 = Processo $c6 "Inventário extrajudicial" $null "Sucessões" "Cartório" "—" "AguardandoCliente"
    Processo $c7 "BPC/LOAS – pessoa com deficiência" "5009900-00.2026.4.04.7012" "Previdenciário" "TRF4" "INSS" | Out-Null
    Processo $c8 "Pensão por morte" "5001100-00.2025.4.04.7012" "Previdenciário" "TRF4" "INSS" "Encerrado" "Benefício concedido em 2025." | Out-Null

    # Documentos de exemplo para mostrar os agentes de IA (Resumo do processo, Redator).
    Add-Type -AssemblyName System.Net.Http
    $handler = New-Object Net.Http.HttpClientHandler
    $handler.CookieContainer = $sessao.Cookies
    $http = New-Object Net.Http.HttpClient $handler
    function Documento($processo, $nome, $texto) {
        $form = New-Object Net.Http.MultipartFormDataContent
        $arquivo = New-Object Net.Http.ByteArrayContent (, [Text.Encoding]::UTF8.GetBytes($texto))
        $arquivo.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::Parse("text/plain")
        $form.Add($arquivo, "arquivosEnviados", $nome)
        $r = $http.PostAsync("$base/api/processos/$($processo.id)/documentos", $form).Result
        if (-not $r.IsSuccessStatusCode) { throw "Falha ao enviar $nome : $($r.Content.ReadAsStringAsync().Result)" }
    }
    Documento $p1 "Relato da cliente (exemplo).txt" @"
RELATO DA CLIENTE – MARIA APARECIDA DOS SANTOS (dados fictícios, para demonstração)

Nascida em 1965, em Pato Branco/PR. Trabalha na roça desde os 12 anos com os pais, no sítio da família
na comunidade de Linha Fictícia, interior do município. Casou em 1985 com Sebastião dos Santos, também
agricultor, e passou a trabalhar no lote do casal (8 hectares), plantando milho, feijão e criando galinhas
e porcos para consumo e venda do excedente na feira do município.

Nunca teve carteira assinada. O marido teve um vínculo urbano curto em 1998 (6 meses numa cerealista).
Possui notas de produtor rural em nome do casal de 1990 a 2004 e de 2009 a 2020. Faltam as de 2005 a 2008,
período em que vendia para atravessadores sem nota. Tem bloco de produtor e ficha da cooperativa.

Pediu aposentadoria por idade rural no INSS em março de 2026. Indeferida por "falta de comprovação do
período de carência", porque o INSS não aceitou o período de 2005 a 2008 e considerou o vínculo urbano do
marido como descaracterizador do regime de economia familiar.

Testemunhas: Olívio Bortolini (vizinho há 30 anos) e Teresa Zanella (vizinha e compradora de ovos).
Quer saber quanto tempo demora e se recebe os atrasados desde o pedido no INSS.
"@
    Documento $p1 "Indeferimento do INSS (exemplo).txt" @"
COMUNICAÇÃO DE DECISÃO (modelo fictício, para demonstração)

Requerente: Maria Aparecida dos Santos. Espécie: 41 – Aposentadoria por idade (rural).
Data de entrada do requerimento: 10/03/2026.

Em atenção ao seu pedido, informamos que não foi reconhecido o direito ao benefício, pois não foi
comprovado o exercício de atividade rural, em regime de economia familiar, no período imediatamente
anterior ao requerimento, pelo número de meses exigido para a carência (180 meses).

Períodos não reconhecidos: 01/2005 a 12/2008 (ausência de início de prova material).
Observação: consta vínculo urbano do cônjuge (06/1998 a 11/1998), o que afasta a presunção de regime
de economia familiar para o período.

Prazo para recurso: 30 dias a contar da ciência desta decisão.
"@
    Documento $p3 "Resumo do caso (exemplo).txt" @"
Cliente: Luciana Ferreira (dados fictícios). Função: operadora de máquina na Madeireira Exemplo Ltda,
de 02/2021 a 09/2026. Jornada registrada: 7h às 17h. Jornada real: 6h às 19h de segunda a sexta,
e sábados até 12h, sem registro no ponto. Trabalhou em turno noturno (22h às 5h) em 2023 por 4 meses,
sem adicional. Foi dispensada sem justa causa. Recebeu verbas rescisórias, mas sem as horas extras.
Tem conversas de WhatsApp com o encarregado pedindo para "chegar mais cedo" e duas colegas como testemunhas.
"@

    # ---------- atendimentos (funil) ----------
    function Atendimento($nome, $tel, $area, $origem, $status, $obs, $resp) {
        Chamar Post "/api/atendimentos" @{ nome = $nome; telefone = $tel; area = $area; origem = $origem; status = $status; observacoes = $obs; responsavelId = $resp.id } | Out-Null
    }
    Atendimento "Sérgio Bianchi" "(46) 90000-0201" "Previdenciário" "Indicação" "Novo" "Quer saber se já pode se aposentar. 58 anos, trabalhou 20 anos em frigorífico." $ana
    Atendimento "Juliana Moraes" "(46) 90000-0202" "Trabalhista" "Instagram" "Novo" "Demitida grávida. Ligar hoje." $bruno
    Atendimento "Edson Rocha" "(46) 90000-0203" "Previdenciário" "Google" "AguardandoDocumentos" "Pedido de BPC para a mãe. Pediu a lista de documentos." $ana
    Atendimento "Cláudia Vieira" "(46) 90000-0204" "Família" "Indicação" "AguardandoDocumentos" "Revisão de pensão alimentícia." $bruno
    Atendimento "Mercado Bom Preço Ltda" "(46) 90000-0205" "Empresarial" "Site" "PropostaEnviada" "Consultoria trabalhista mensal. Proposta enviada por e-mail." $bruno
    Atendimento "Rosângela Pinto" "(46) 90000-0206" "Previdenciário" "Rádio" "PropostaEnviada" "Revisão da vida toda. Aguardando resposta da proposta." $ana
    Atendimento "Valdir Becker" "(46) 90000-0207" "Cível" "Indicação" "NaoFechou" "Achou caro. Retornar em 3 meses." $bruno

    # ---------- agenda (a partir de hoje) ----------
    function Dia($n) { $d = $hoje; $u = 0; while ($u -lt $n) { $d = $d.AddDays(1); if ($d.DayOfWeek -ne "Saturday" -and $d.DayOfWeek -ne "Sunday") { $u++ } }; $d }
    function Compromisso($titulo, $tipo, $quando, $local, $cliente, $resp, $obs = $null) {
        Chamar Post "/api/agenda" @{ titulo = $titulo; tipo = $tipo; inicio = $quando.ToString("yyyy-MM-ddTHH:mm:ss"); local = $local; clienteId = $cliente.id; responsavelId = $resp.id; observacoes = $obs } | Out-Null
    }
    $semCliente = @{ id = $null }
    Compromisso "Reunião de equipe" "Reuniao" $hoje.AddHours(8.5) "Sala de reuniões" $semCliente $ana "Pauta: novos atendimentos e prazos da semana."
    Compromisso "Atendimento inicial – aposentadoria" "Retorno" $hoje.AddHours(10) "Escritório" $c7 $carla
    Compromisso "Audiência de instrução" "Audiencia" $hoje.AddHours(14) "Justiça Federal – Pato Branco, sala 2" $c1 $ana "Levar as testemunhas Olívio e Teresa."
    Compromisso "Perícia médica judicial" "Pericia" (Dia 1).AddHours(9) "Justiça Federal – Pato Branco" $c2 $ana "Levar exames e atestados recentes."
    Compromisso "Assinatura do acordo de divórcio" "Reuniao" (Dia 1).AddHours(15.5) "Escritório" $c4 $bruno
    Compromisso "Prazo: réplica" "Prazo" (Dia 2) $null $c5 $bruno
    Compromisso "Audiência inicial (conciliação)" "Audiencia" (Dia 3).AddHours(13.5) "Vara do Trabalho de Pato Branco" $c3 $bruno
    Compromisso "Retorno: documentos do inventário" "Retorno" (Dia 3).AddHours(17) "Escritório" $c6 $carla
    Compromisso "Prazo: recurso ao INSS" "Prazo" (Dia 4) $null $c7 $ana
    Compromisso "Reunião com cliente empresarial" "Reuniao" (Dia 6).AddHours(10) "Transportes Sudoeste" $c5 $bruno
    Compromisso "Audiência de conciliação" "Audiencia" (Dia 8).AddHours(14) "Fórum de Pato Branco" $c4 $bruno

    # ---------- tarefas ----------
    function Tarefa($titulo, $coluna, $resp, $cliente, $prazoDias = $null, $descricao = $null) {
        $prazo = if ($null -ne $prazoDias) { (Dia $prazoDias).ToString("yyyy-MM-dd") } else { $null }
        Chamar Post "/api/tarefas" @{ titulo = $titulo; coluna = $coluna; responsavelId = $resp.id; clienteId = $cliente.id; prazo = $prazo; descricao = $descricao } | Out-Null
    }
    Tarefa "Separar documentos para a audiência da Maria" "Hoje" $carla $c1 0
    Tarefa "Ligar para a Juliana (demitida grávida)" "Hoje" $bruno $semCliente 0
    Tarefa "Revisar cálculo das horas extras" "Hoje" $bruno $c3 1
    Tarefa "Minuta do acordo de divórcio" "EstaSemana" $bruno $c4 1 "Guarda compartilhada, pensão de 30% do salário mínimo por filho."
    Tarefa "Pedir CNIS atualizado do João" "EstaSemana" $carla $c2 2
    Tarefa "Réplica no processo da Transportes Sudoeste" "EstaSemana" $bruno $c5 2
    Tarefa "Recurso administrativo do BPC" "EstaSemana" $ana $c7 4
    Tarefa "Organizar arquivo de processos encerrados" "MaisTarde" $carla $semCliente
    Tarefa "Enviar procuração para o Antônio assinar" "Feito" $carla $c6

    $leia = @"
ESCRITÓRIO DE DEMONSTRAÇÃO – dados fictícios (criado em $((Get-Date).ToString("dd/MM/yyyy HH:mm")))

Login para a demonstração:
  E-mail: $email
  Senha:  $senha

Tudo aqui é inventado: clientes, telefones, processos e números. Pode mexer à vontade.
Para recriar com as datas de hoje: "Recriar demonstração.cmd" (apaga esta pasta e monta de novo).
Para mostrar os agentes de IA: coloque a chave do Claude em config\demo.env (Claude__ApiKey=).
"@
    [IO.File]::WriteAllText((Join-Path $Pasta "LEIA-ME-DEMO.txt"), $leia, $utf8)
    Write-Host "Demonstração criada em $Pasta (login em LEIA-ME-DEMO.txt)."
}
finally {
    if (-not $servidor.HasExited) { $servidor.Kill(); $servidor.WaitForExit(10000) | Out-Null }
}
