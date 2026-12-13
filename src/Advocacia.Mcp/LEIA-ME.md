# Servidor MCP: o sistema dentro do seu Claude

Liga o Claude do computador (app Claude ou Claude Code) aos dados do escritório. Funciona com a assinatura do Claude:
não usa a chave da API nem consome a franquia de IA do sistema.

## O que aparece no Claude

- **Um prompt por agente**, os mesmos do site (assistente, triagem, resumo, redator, contratos, mensagens e os que o
  escritório criar). Lidos do banco a cada uso: editou no site, vale aqui na hora.
- **Ferramentas**: buscar_clientes, obter_cliente, buscar_processos, obter_processo, ler_documento (PDF vira texto, no
  próprio computador), salvar_minuta (só grava rascunho), listar_agentes e usar_agente.

## Publicar

```powershell
dotnet publish src/Advocacia.Mcp -c Release -o publicado/mcp
```

Publique de novo sempre que o código mudar.

## Ligar no app Claude

Claude → Configurações → Desenvolvedor → Editar configuração, e coloque:

```json
{
  "mcpServers": {
    "advocacia": {
      "command": "C:\\Users\\alexs\\Downloads\\Nova pasta\\advocacia-app\\publicado\\mcp\\advocacia-mcp.exe",
      "args": ["--Escritorio:Pasta=C:\\Users\\alexs\\Downloads\\Nova pasta\\advocacia-app\\escritorios\\pcp"]
    }
  }
}
```

Feche e abra o Claude. Os agentes ficam no botão **+** → **advocacia**. Ou escreva na conversa: "use o agente redator".

## Ligar no Claude Code

```powershell
claude mcp add advocacia --scope user -- "C:\Users\alexs\Downloads\Nova pasta\advocacia-app\publicado\mcp\advocacia-mcp.exe" "--Escritorio:Pasta=C:\Users\alexs\Downloads\Nova pasta\advocacia-app\escritorios\pcp"
```

Os agentes viram comandos: `/mcp__advocacia__redator`, `/mcp__advocacia__contratos` etc.

## Cuidados

- Lê o banco direto da pasta do escritório. Não precisa do site ligado, e os dois podem rodar juntos.
- Os dados dos clientes vão para a sua conta do Claude. Em Configurações → Privacidade, deixe desligado o uso das
  conversas para treinar modelos.
