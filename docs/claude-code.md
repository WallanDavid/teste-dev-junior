# Como usei o Claude Code

## Fluxo

1. **Spec primeiro** (`docs/spec.md`): regras numeradas e critérios de aceite. Os testes referenciam esses números (`// CA06`), então dá para rastrear requisito → teste.
2. **Plano** (`docs/plan.md`) revisado antes de codar. A tabela "Ajustes e discordâncias" registra 10 pontos em que a proposta inicial foi alterada.
3. **Implementação em commits pequenos**, camada por camada, com testes junto. O histórico mostra a evolução, inclusive os commits `fix(...)` das correções descritas abaixo.

## Rules, hooks, skills e MCP

| Peça | Arquivo | Para quê |
|---|---|---|
| Rules | [`CLAUDE.md`](../CLAUDE.md) | Arquitetura, convenções de nome, como rodar build/testes e regras do tipo "nunca use `YEAR()` no WHERE" e "baixa de estoque é sempre UPDATE condicional". |
| Hook `PostToolUse` | [`.claude/hooks/post-edit.mjs`](../.claude/hooks/post-edit.mjs) | Depois de cada edição compila o projeto `.csproj` mais próximo (ou roda `tsc` no frontend/e2e). Se falhar, devolve **exit 2** com só as linhas de erro, e o Claude corrige na mesma interação. |
| Hook `PreToolUse` | [`.claude/hooks/guard-git.mjs`](../.claude/hooks/guard-git.mjs) | Bloqueia `push --force`, `rebase`, `commit --amend`, `reset --hard`, `merge --squash`. O histórico é avaliado, então reescrever é proibido. |
| Skill | [`novo-endpoint`](../.claude/skills/novo-endpoint/SKILL.md) | Passo a passo para um endpoint novo seguindo as camadas: spec → Application → Infrastructure → Api → teste unitário → teste de integração. |
| Skill | [`analisar-query`](../.claude/skills/analisar-query/SKILL.md) | Roteiro de investigação de query lenta/errada: corretude primeiro, depois índices, STATISTICS IO/TIME e plano. Foi o roteiro usado na Parte 4. |
| MCP | [`.mcp.json`](../.mcp.json) | [DBHub](https://github.com/bytebase/dbhub) apontando para o SQL Server do compose. Ferramentas `search_objects` e `execute_sql`. |

**Como o MCP foi usado.** O `.mcp.json` foi criado no meio da sessão de desenvolvimento, e o Claude Code só carrega servidores MCP no início de uma sessão. Por isso:

- a conexão foi **validada falando o protocolo MCP diretamente** com o servidor (`initialize` → `tools/list` → `execute_sql` listando os índices de `dbo.Pedidos`), o que confirmou o DSN, o banco e os índices criados pelos scripts;
- as **medições da Parte 4 foram feitas com `sqlcmd`** dentro do compose, porque `SET STATISTICS IO/TIME` e `SET SHOWPLAN_TEXT` dependem de mensagens do servidor e de lotes separados, que o `execute_sql` não devolve. A skill `analisar-query` documenta essa divisão;
- em sessões seguintes o servidor aparece em `/mcp` e o Claude usa `search_objects` para conferir schema/índices e `execute_sql` para consultas de verificação (ex.: achar homônimos, conferir estoque depois de um teste), sem precisar abrir outro cliente SQL.

## O que funcionou bem

- **O hook de build pegou erros de verdade na hora.** Exemplo: em `tests/Pedidos.UnitTests/Builders.cs`, `nameof(Domain.Entities.Produto.Id)` não compilava porque o namespace `Pedidos.UnitTests.Domain` sombreava `Pedidos.Domain`. O erro voltou no mesmo passo e foi corrigido antes de seguir.
- **O hook de git funcionou até demais**: bloqueou um comando de *teste do próprio hook* que só continha o texto `git push --force` dentro de uma string. Foi falso positivo, mas mostra que a guarda está ativa.
- **Testes de integração com os scripts reais** deram confiança para mexer no banco: a troca do mecanismo de estoque (abaixo) foi validada contra SQL Server de verdade em segundos.
- **Spec com critérios numerados**: cada teste de integração cita o critério que cobre (`// CA06`), então conferir cobertura é um `grep`.

## O que precisei corrigir no código gerado

| # | Problema | Como apareceu | Correção |
|---|---|---|---|
| 1 | **Concorrência de estoque.** A 1ª versão usava `ROWVERSION` (otimista) e devolvia 409 em conflito. | O E2E rodando com 3 workers recebeu **409 com estoque sobrando**: dois pedidos de "Mouse" (estoque 200) colidiram. Tentei *retry* com releitura (3 tentativas), e um teste de integração com 5 pedidos simultâneos falhou **5 de 5**, porque sob contenção eles colidem de novo a cada rodada. | `UPDATE ... WHERE Estoque >= @q` atômico na transação; 0 linhas → 422. Removidos `RowVersion` e o 409. Teste de regressão adicionado. Commit `fix(pedidos): troca concorrência otimista por baixa de estoque atômica`. |
| 2 | Data em formato inválido (`?dataInicio=abc`) e JSON malformado retornavam **500**. | Smoke test manual da API. | `BadRequestExceptionHandler` → 400 ProblemDetails. Coberto por teste de integração. |
| 3 | Valores monetários saíam como `399.0000`. | Leitura do JSON real: `int × decimal(18,2)` volta com escala 4 do SQL Server. | `DinheiroJsonConverter` normaliza para 2 casas. |
| 4 | Aviso do EF de precisão decimal no tipo do relatório (`SqlQuery`). | Saída dos testes de integração. | Convenção global `HavePrecision(18, 2)`. |
| 5 | Lint (oxlint): `setState` síncrono dentro de `useEffect` e `new Date()` durante o render. | `npm run lint`. | `useAsync` passou a **derivar** `loading` de uma chave; data inicial calculada no inicializador do `useState`. |
| 6 | Testes E2E frágeis: seletor de heading ambíguo (`"Pedidos"` casava com `"Mini Gestão de Pedidos"`), leitura das linhas antes da resposta filtrada chegar e suposição de "meu pedido é a 1ª linha" (falsa com workers paralelos). | Rodando `--repeat-each=3 --workers=3`. | `exact: true`, asserções com retry automático (`toHaveCount`) e remoção da suposição de ordem (já coberta na integração, CA09). |
| 7 | Carga de exemplo tinha um "pedido sem itens" para um cliente descrito como "sem pedidos". | Revisão do seed. | Removido; a API nem permite criar pedido sem itens. |
| 8 | Script de volume com `RETURN` para não rodar duas vezes, mas `RETURN` só sai do **lote** atual, e os `GO` seguintes rodariam mesmo assim. | Revisão antes de executar. | Um único lote com `IF ... ELSE BEGIN ... END`. |
| 9 | Modal com rolagem horizontal (nomes de produto longos). | Teste manual no navegador. | `min-width: 0` nos itens do grid. |

## Limitações percebidas

- O hook de build roda **a cada arquivo**. Ao criar vários arquivos interdependentes em sequência, os primeiros acusam erro porque o próximo ainda não existe. É ruído inofensivo (o último build passa), mas consome contexto. Uma melhoria seria rodar o build no evento `Stop` (fim do turno) em vez de por edição.
- O `guard-git` olha o texto do comando, então pode dar falso positivo quando o padrão aparece dentro de uma string.
