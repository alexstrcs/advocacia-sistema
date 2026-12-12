# PCP · Pereira | Camphorst | Pilatti

Tudo deste escritório fica nesta pasta. Nada dele fica dentro do código do sistema.

| Pasta | O que tem |
|---|---|
| `banco/` | O banco de dados (`advocacia.db`): clientes, processos, agenda, tarefas, usuários, conversas e uso da IA. |
| `arquivos/` | Os documentos enviados nos processos (PDF, TXT), separados por processo. |
| `chaves/` | As chaves que protegem a sessão de login. Se apagar, todo mundo precisa entrar de novo. |
| `backups/` | Uma cópia do banco por dia (`advocacia-AAAA-MM-DD.db`), feita sozinha. Ficam os últimos 30 dias. |
| `config/` | `pcp.env`: nome do escritório, chave do Claude, plano de IA e Google Agenda. Use o `pcp.env.exemplo` como modelo. |

Cópia de segurança completa: copie a pasta `pcp` inteira.

Restaurar um backup: pare o sistema, troque `banco/advocacia.db` pelo arquivo escolhido em `backups/` e ligue de novo.
