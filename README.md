# Sistema do escritório · Pereira | Camphorst | Pilatti

Sistema interno do escritório: **atendimentos (CRM)**, **clientes com checklist de documentos e anotações**, **agenda compartilhada**, **quadro de tarefas**, **pesquisa rápida** e **mensagens prontas para o WhatsApp**. Tem também um **assistente de IA (Claude)** opcional que lê processos, resume e redige peças.

Feito em **C# / .NET 10, ASP.NET Core, EF Core (SQLite)**. A tela web é HTML/JS puro servido pela própria API, sem dependências externas.

## Como rodar

Requisito: [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet run --project src/Advocacia.Api
```

Abra **http://localhost:5210**. A documentação da API fica em **/scalar**.

Primeiro passo: em **Configurações › Equipe e mensagens**, cadastre as pessoas da equipe (elas aparecem como responsáveis).

## Versão 1.0

| Tela | O que faz |
|---|---|
| **Início** | Agenda de hoje e dos próximos 7 dias, tarefas de hoje, contagem de atendimentos por status e clientes com documentos pendentes |
| **Atendimentos** | Quadro com 🟢 Novo · 🟡 Aguardando documentos · 🔵 Proposta enviada · 🟣 Cliente fechado · ⚫ Não fechou. Arraste a ficha para mudar o status. Cada ficha tem nome, telefone, área, origem, responsável e observações. **Virar cliente** cria o cadastro com o checklist |
| **Clientes** | Dados pessoais, CPF/CNPJ (validado, opcional), RG, WhatsApp e telefone. Na ficha: **checklist de documentos** (RG, CPF, comprovante de residência, procuração, contrato, CNIS, mais o que quiser adicionar), **anotações** com data e autor, compromissos, tarefas e processos |
| **Copiar mensagem** | Modelos prontos (solicitar documentos, confirmar reunião, confirmar perícia, cobrar retorno, informar andamento) já preenchidos com o primeiro nome, os documentos que faltam e o próximo compromisso. Copia com um clique ou abre direto no WhatsApp. Os modelos são editáveis |
| **Agenda** | Semana com audiência, perícia, reunião, retorno e prazo, cada tipo de uma cor. Cliente, responsável, local e observações. Filtro por pessoa |
| **Tarefas** | Quadro estilo Trello: Hoje · Esta semana · Mais tarde · Feito. Arrastar e soltar, responsável, cliente e prazo (fica vermelho se atrasar) |
| **Pesquisa rápida** | Barra no topo de todas as telas (atalho `/`). Digite "joao" e aparece cadastro, telefone, processos, observações e a última anotação. Não diferencia acentos nem maiúsculas, e também busca por telefone, CPF e número do processo |

### Integrações (Configurações › Integrações)

**DataJud (CNJ): andamentos dos processos.** Já vem ligado, é gratuito e não precisa de cadastro.
- Todo dia, a partir das 7h, o sistema consulta os processos que não estão arquivados nem encerrados e têm número CNJ. O tribunal é descoberto pelo próprio número.
- Os andamentos aparecem na ficha do processo. Os novos ficam destacados na lista de processos e no Início, e o assistente de IA também enxerga os últimos andamentos.
- Na primeira consulta, o histórico entra como já visto: "novo" é só o que chegar depois.
- Limitações do DataJud: pode atrasar alguns dias em relação ao tribunal, às vezes demora para responder, e processos em segredo de justiça não aparecem.
- O CNJ troca a chave pública de tempos em tempos. Se aparecer "O DataJud recusou a chave", copie a chave atual em [datajud-wiki.cnj.jus.br/api-publica/acesso](https://datajud-wiki.cnj.jus.br/api-publica/acesso) e rode:

```powershell
dotnet user-secrets set "DataJud:ApiKey" "<chave-atual>" --project src/Advocacia.Api
```

**Google Agenda.** Cada compromisso criado, alterado ou excluído vai na hora para uma agenda compartilhada do escritório no Google, e quem assina essa agenda recebe os lembretes no celular. Prazos viram eventos de dia inteiro; os demais compromissos ficam com 1 hora.
1. No [Google Cloud Console](https://console.cloud.google.com/), crie um projeto e ative a **Google Calendar API**.
2. Crie uma **conta de serviço** e gere uma **chave JSON**. Guarde o arquivo fora da pasta do sistema.
3. No Google Agenda, crie a agenda do escritório. Compartilhe com o e-mail da conta de serviço com a permissão **Fazer alterações nos eventos**, e também com a equipe.
4. Configure e reinicie o sistema:

```powershell
dotnet user-secrets set "GoogleAgenda:ArquivoCredenciais" "C:\escritorio\google-agenda.json" --project src/Advocacia.Api
dotnet user-secrets set "GoogleAgenda:CalendarioId" "<id-da-agenda>@group.calendar.google.com" --project src/Advocacia.Api
```

5. Em **Integrações**, clique em **Testar e enviar todos os compromissos**.

Se o Google estiver fora, o compromisso fica salvo no sistema e é reenviado sozinho a cada 10 minutos. Altere os compromissos sempre pelo sistema: mudanças feitas direto no Google são sobrescritas.

As duas integrações precisam que o sistema fique ligado num computador ou servidor com internet.

### Login e perfis

- **Primeiro acesso**: com o banco sem usuários, a tela pede o administrador do escritório.
- **Usuários** (Configurações › Usuários, só administrador): cadastra a equipe com uma senha provisória; a pessoa cria a própria senha no primeiro acesso. "Nova senha" resolve esquecimento e bloqueio.
- **Perfis**: Administrador (tudo, inclusive usuários, agentes e integrações), Advogado (dia a dia, equipe e mensagens) e Secretaria (dia a dia, sem excluir registros).
- **Segurança**: senha com hash, bloqueio de 15 min após 5 erros, limite de tentativas por IP, sessão em cookie HttpOnly/SameSite=Strict de 10 h. Trocar a senha, mudar o perfil ou desativar o usuário encerra as sessões dele na hora.
- As anotações saem com o nome de quem está logado.

### Assistente IA (opcional)

Funciona só com uma chave de API do [Claude Console](https://platform.claude.com), cobrada por uso e separada da assinatura do Claude:

```powershell
dotnet user-secrets set "Claude:ApiKey" "<sua-chave>" --project src/Advocacia.Api
```

- **Agentes** (cada um com modelo e ferramentas próprios):
  - Assistente do Escritório (Sonnet): consultas do dia a dia.
  - Triagem de Atendimento (Sonnet): área, perguntas e documentos a pedir a partir do relato.
  - Resumo de Processos, Redator de Peças e Revisor de Contratos (Opus): trabalho pesado sobre autos e contratos.
  - Mensagens para Clientes (Haiku): textos simples para WhatsApp.
- Os agentes padrão são atualizados pelo sistema; quando o escritório edita um, ele passa a ser "personalizado" e não é mais mexido.
- **Contexto enxuto**: quando uma conversa passa de `Claude:LimiteContextoTokens` (60 mil), o começo dela vira um resumo feito pelo Haiku e só ele segue para as próximas perguntas. A tela continua mostrando a conversa inteira.
- **Plano de IA** (`PlanoIa`): franquia mensal em dólares de API (`FranquiaMensalUsd`; 0 = sem limite). O escritório vê só o percentual, no rodapé do menu. Ao chegar a 100% os agentes param; um administrador pode contratar um pacote adicional (`PrecoPacote`), que soma mais uma franquia no mês. Os pacotes ficam registrados em `/api/ia/pacotes` para a cobrança.
- **Detalhes técnicos**: Messages API com o loop de ferramentas no servidor (`Services/Claude`), PDFs pela Files API, cache de prompt automático e fallback de recusa (Opus e Sonnet).

### App de Windows

`src/Advocacia.Desktop` abre o sistema numa janela própria (WebView2), sem navegador: o servidor roda escondido só neste PC (127.0.0.1:5290), com os dados na pasta do escritório, e fecha junto com a janela. Links de fora (Google Agenda, tribunais) abrem no navegador padrão.

```powershell
.\publicar-app.ps1 -Escritorio pcp
```

Publica em `publicado\desktop` (app, servidor em `api\` e MCP em `mcp\`) e cria o atalho "Sistema do Escritório" na área de trabalho. Sem `-Escritorio`, o app pergunta a pasta na primeira abertura (fica em `advocacia-desktop.json`). Feche o app antes de publicar de novo. O backup diário e as rotinas automáticas só rodam com o app aberto.

### Agentes no Claude do computador (MCP)

O projeto `src/Advocacia.Mcp` é um servidor MCP: o app Claude ou o Claude Code do computador consultam clientes, processos e documentos e trabalham como cada agente do site, usando a assinatura do Claude (sem chave de API). Como publicar e ligar: [src/Advocacia.Mcp/LEIA-ME.md](src/Advocacia.Mcp/LEIA-ME.md).

**Modo de teste do chat do site:** com `Claude__Modo=ClaudeCode` no `config/*.env` do escritório, o chat dos agentes no site roda no Claude Code deste computador (assinatura de quem está logado nele), com o modelo e o esforço de cada agente e só as ferramentas liberadas para ele, através do servidor MCP publicado em `publicado/mcp`. Não usa a API nem conta na franquia. É só para testes no próprio PC: a assinatura é pessoal e não pode atender a equipe do escritório. Apague a linha para voltar à API.

### Uma pasta por escritório

Tudo de um escritório fica em `escritorios/<sigla>/`, fora do código:

```
escritorios/pcp/
  banco/      advocacia.db (o banco de dados)
  arquivos/   documentos enviados nos processos
  chaves/     chaves da sessão de login
  backups/    uma cópia do banco por dia (últimos 30)
  config/     pcp.env: nome, chave do Claude, plano de IA, Google Agenda
```

O sistema usa a pasta indicada em `Escritorio:Pasta` (no desenvolvimento, `escritorios/pcp`) e lê o `config/*.env` dela. Para guardar ou levar um escritório, basta copiar a pasta dele.

Em produção, cada escritório roda um container próprio com a pasta dele montada:

```powershell
docker compose up -d --build pcp
```

Novo escritório: crie `escritorios/<sigla>/config/<sigla>.env` a partir do `pcp.env.exemplo`, copie o bloco `pcp` do `docker-compose.yml` e troque a sigla e a porta. Na frente, um proxy com HTTPS (ex.: Caddy) publica cada porta no domínio do escritório.

## Identidade visual

Preto e branco, com títulos em serifa, como no logo. O logo em `wwwroot/img/logo.svg` é um redesenho vetorial. Para usar o arquivo original, salve-o como `wwwroot/img/logo.png` e troque o `src` da imagem no `index.html`.

## Testes

```powershell
dotnet test
```

São 45 testes, que cobrem:
- CPF/CNPJ e o checklist automático
- mensagens prontas com o link do WhatsApp
- a pesquisa rápida sem acento
- atendimento que vira cliente
- agenda e painel do início
- tarefas trocando de coluna
- o fluxo do assistente com um Claude simulado
- DataJud (tribunal pelo número, leitura da resposta, andamentos novos sem duplicar)
- Google Agenda (envio, reenvio quando o Google cai, exclusão pendente)
- a atualização de um banco antigo sem perder dados
- login, bloqueio, perfis e troca de senha
- franquia de IA, pacote adicional e resumo de conversas longas
- atualização dos agentes padrão sem mexer nos personalizados
- backup diário do banco
- servidor MCP: um prompt por agente e as ferramentas lendo o banco

## Antes de usar com dados reais

- **HTTPS**: fora da rede local, publique só atrás de HTTPS (o cookie de sessão não deve trafegar sem criptografia).
- **Banco**: SQLite. Ao iniciar, o sistema acrescenta sozinho as tabelas e colunas novas de cada versão, sem apagar dados. Para hospedar com mais gente usando ao mesmo tempo, passar para migrations e PostgreSQL/SQL Server.
- **Backup**: o sistema copia o banco todo dia para `backups/`. Para estar protegido de perda do computador, copie também a pasta do escritório para fora dele (nuvem ou HD externo).
- **Sigilo/LGPD**: com o assistente IA ligado, os documentos vão para a API da Anthropic. Revise a retenção de dados e assine o DPA.

## Próximos passos

1. Lembretes por WhatsApp (os do celular já vêm pelo Google Agenda)
2. Financeiro básico: honorários por cliente, valor e pago ✅/❌
3. Exportar minutas para .docx com o timbre do escritório
