# Parte 4: debug da query

## Query original

```sql
SELECT c.Nome, SUM(i.Quantidade * i.PrecoUnitario) AS Total
FROM Clientes c
LEFT JOIN Pedidos p ON p.ClienteId = c.Id
LEFT JOIN ItensPedido i ON i.PedidoId = p.Id
WHERE YEAR(p.DataPedido) = 2026
GROUP BY c.Nome
ORDER BY Total
```

## O que estava errado

| # | Problema | Efeito |
|---|---|---|
| 1 | `GROUP BY c.Nome` | **Resultado incorreto.** Clientes diferentes com o mesmo nome viram uma linha só, com os valores somados. |
| 2 | `ORDER BY Total` (crescente) | **Resultado incorreto.** Num ranking de quem mais comprou, o 1º lugar aparece por último. Também não havia desempate determinístico. |
| 3 | `WHERE YEAR(p.DataPedido) = 2026` | **Lentidão.** Função aplicada na coluna não é *sargável*: o SQL Server precisa ler todos os pedidos, calcular `YEAR()` linha a linha e só então filtrar. Nenhum índice em `DataPedido` pode ser usado com *seek*. |
| 4 | `LEFT JOIN` + filtro no `WHERE` sobre a tabela da direita | **Intenção ambígua.** Para clientes sem pedido, `p.DataPedido` é `NULL` e o `WHERE` os elimina, então o `LEFT JOIN` vira, na prática, `INNER JOIN`. Para um ranking de "quem comprou" o `INNER` é o correto, e deixá-lo explícito evita que alguém "conserte" movendo o filtro para o `ON` e passe a listar clientes com total `NULL`. |

## Como investiguei

Segui o roteiro da skill [`analisar-query`](../.claude/skills/analisar-query/SKILL.md): **corretude primeiro, depois performance**.

**1. Corretude, na carga de exemplo** (que tem um homônimo proposital: "Ana Souza", ids 1 e 9):

| | Original | Corrigida |
|---|---|---|
| Linhas | 8 | 9 |
| "Ana Souza" | 1 linha, **R$ 16.502,70** | id 1: R$ 9.543,90 · id 9: R$ 6.958,80 (16.502,70 = soma das duas) |
| Primeira linha | Felipe Andrade (o que **menos** comprou) | Ana Souza id 1 (o que mais comprou) |

**2. Volume.** Com 30 pedidos não dá para medir nada, então o [`database/debug/10-carga-volume.sql`](../database/debug/10-carga-volume.sql) gera **20 mil clientes** (só 200 nomes distintos, ~100 homônimos por nome), **500 mil pedidos** entre 2020 e 2026 e **1,25 milhão de itens**.

**3. Medição** com [`database/debug/05-medicao.sql`](../database/debug/05-medicao.sql) (`SET STATISTICS IO, TIME ON`; 2ª execução, cache quente; resultado gravado em tabela temporária para não medir o envio das linhas):

| | Original | Corrigida |
|---|---|---|
| Leituras lógicas em `Pedidos` | 2.293 | **342** (−85%) |
| Leituras lógicas em `ItensPedido` | 7.576 | 7.576 |
| `Workfile` (spill do hash para o tempdb) | 320 | **0** |
| CPU | 2.082 ms | **939 ms** (−55%) |
| Tempo decorrido | 397 ms | **279 ms** |
| Linhas retornadas | **208** (20 mil clientes colapsados em 208 nomes) | 19.426 |
| Soma de todos os totais | 486.470.861,70 | 486.470.861,70 (mesmo dinheiro, distribuído certo) |

**4. Plano de execução** (`SET SHOWPLAN_TEXT ON`):

- **Original**: `Index Scan` em todo `IX_Pedidos_ClienteId_DataPedido` (500 mil linhas) → `Compute Scalar(datepart(year, DataPedido))` → `Filter([Expr]=(2026))`. O filtro só acontece **depois** de ler tudo. Em seguida: `Hash Match (Partial Aggregate)` por `Nome`, `Sort` por `Nome` e `Stream Aggregate`, mais um `Sort` final por `Total`. A agregação por texto custou o spill em `Workfile`.
- **Corrigida**: `Index Seek` em `IX_Pedidos_DataPedido` com `SEEK: DataPedido >= '2026-01-01' AND DataPedido < '2027-01-01'`, lendo só os ~71 mil pedidos de 2026. O índice inclui `ClienteId`, então não há *key lookup*. Agrega por `ClienteId` (inteiro) e só depois junta com `Clientes` para pegar o nome.
- **`ItensPedido` continua com scan nas duas versões, e isso é o correto.** O otimizador usa *hash join* com *bitmap filter* (`PROBE(Opt_Bitmap)`) sobre o índice clusterizado. Como ~14% dos itens são de 2026, fazer ~71 mil *seeks* em `UX_ItensPedido_PedidoId_ProdutoId` sairia mais caro que uma varredura sequencial filtrada.

## Query corrigida

```sql
DECLARE @inicio DATETIME2(3) = '2026-01-01',
        @fim    DATETIME2(3) = '2027-01-01'; -- exclusivo

WITH TotaisPorCliente AS (
    SELECT p.ClienteId,
           COUNT(DISTINCT p.Id)                AS QuantidadePedidos,
           SUM(i.Quantidade * i.PrecoUnitario) AS Total
    FROM dbo.Pedidos p
    JOIN dbo.ItensPedido i ON i.PedidoId = p.Id
    WHERE p.DataPedido >= @inicio          -- sargável: usa IX_Pedidos_DataPedido
      AND p.DataPedido <  @fim             -- intervalo semiaberto: pega o dia 31/12 inteiro
    GROUP BY p.ClienteId                   -- agrupa pela chave, não pelo nome
)
SELECT DENSE_RANK() OVER (ORDER BY t.Total DESC) AS Posicao,
       c.Id, c.Nome, t.QuantidadePedidos, t.Total
FROM TotaisPorCliente t
JOIN dbo.Clientes c ON c.Id = t.ClienteId
ORDER BY t.Total DESC, c.Id;               -- maior primeiro, desempate determinístico
```

Índices usados (criados em `database/02-create-tables.sql`):

```sql
CREATE INDEX IX_Pedidos_DataPedido ON dbo.Pedidos (DataPedido DESC) INCLUDE (ClienteId);
CREATE UNIQUE INDEX UX_ItensPedido_PedidoId_ProdutoId
    ON dbo.ItensPedido (PedidoId, ProdutoId) INCLUDE (Quantidade, PrecoUnitario);
```

O endpoint `GET /relatorios/top-clientes` usa exatamente essa lógica (com `TOP (5)`), em `RelatorioQueries`. O teste de integração `TopClientes_ClientesHomonimos_NaoSaoSomadosJuntos` protege contra a regressão do item 1.

**Próximo passo, se o volume crescer:** o custo restante é a varredura de `ItensPedido`. Gravar `ValorTotal` em `Pedidos` (o pedido não é editável, então é seguro) e incluí-lo em `IX_Pedidos_DataPedido` eliminaria esse join. A expectativa é que a consulta leia só as páginas do *seek* em `Pedidos`. Não implementei porque hoje não há necessidade de performance que justifique desnormalizar (ver [plan.md](plan.md), ajuste #2).

**Detalhe percebido no plano:** com literais (`'2026-01-01'`) o plano mostra `GetRangeWithMismatchedTypes`, porque o literal é `varchar` e é convertido. Com parâmetros `DATETIME2` (como na API e no script) a conversão some.
