# Principais decisões técnicas

- **Scripts SQL como fonte da verdade do schema** (sem EF Migrations). O teste pede scripts explícitos, e índices pensados para as consultas são mais claros em SQL. O EF só mapeia, e os testes de integração usam os mesmos scripts, então divergência entre os dois quebra o build.
- **Camadas Domain → Application → Infrastructure → Api.** Regras de pedido ficam no domínio (`Pedido.Criar`), testáveis sem banco. Leitura (`IPedidoQueries`) separada de escrita (`IPedidoRepository`): leituras projetam direto para DTO com `AsNoTracking`.
- **`Result<T>`/`Error` em vez de exceções** para regra de negócio. Um único ponto (`ResultExtensions`) traduz para HTTP: validação → **400** com erros por campo; regra → **422**; inexistente na URL → **404**. Todo erro tem um `code` estável que o frontend usa.
- **Baixa de estoque atômica**: `UPDATE Produtos SET Estoque = Estoque - @q WHERE Id = @id AND Estoque >= @q` na mesma transação do pedido, mais `CHECK (Estoque >= 0)` como última barreira. Essa decisão mudou durante o desenvolvimento (ver [o que precisei corrigir](claude-code.md)).
- **Valor total calculado dos itens**, não armazenado (uma fonte da verdade). O preço unitário é **copiado** do produto no momento do pedido.
- **Datas em UTC e filtros inclusivos convertidos para intervalo semiaberto** `[início, fim + 1 dia)`. Inclui o último dia inteiro e mantém o predicado sargável (a mesma lição da [Parte 4](debug-query.md)).
- **Paginação estável**: `ORDER BY DataPedido DESC, Id DESC`.
- **`TimeProvider` injetado** para testar a data do pedido de forma determinística.
- **Frontend sem biblioteca de UI**: cliente HTTP tipado que interpreta ProblemDetails, `useAsync` que cancela requisições obsoletas (trocar filtro rápido não mostra resultado velho), labels acessíveis (o Playwright usa `getByLabel`/`getByRole`).
- **nginx com proxy `/api`** no Docker e proxy equivalente no Vite em dev: sem CORS e sem URL da API embutida no bundle.
