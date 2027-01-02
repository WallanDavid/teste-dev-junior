# Mini Gestão de Pedidos

Cadastro e consulta de pedidos em .NET 8, SQL Server e React, feito em um processo seletivo.

[![CI](https://github.com/WallanDavid/teste-dev-junior/actions/workflows/ci.yml/badge.svg)](https://github.com/WallanDavid/teste-dev-junior/actions/workflows/ci.yml)
[![Espelho](https://github.com/WallanDavid/teste-dev-junior/actions/workflows/mirror.yml/badge.svg)](https://gitlab.com/WallanDavid/teste-dev-junior)

| Documento | Conteúdo |
|---|---|
| [Debug da query](docs/debug-query.md) | Parte 4: o que estava errado, as medições e a correção |
| [Como usei o Claude Code](docs/claude-code.md) | Fluxo de trabalho e o que precisei corrigir no código gerado |
| [Decisões técnicas](docs/decisoes.md) | O que escolhi e por quê |
| [Especificação](docs/spec.md) e [plano](docs/plan.md) | Regras de negócio, contratos da API e critérios de aceite |

## Demo

Ainda não há versão publicada. A infraestrutura para isso está em [pedidos-live](https://github.com/WallanDavid/pedidos-live).

## Instalação

Requer Docker.

```bash
git clone https://github.com/WallanDavid/teste-dev-junior
cd teste-dev-junior
docker compose up --build
```

O banco é criado com dados de exemplo, sem nenhum passo manual.

| Serviço | Endereço |
|---|---|
| Aplicação | http://localhost:3000 |
| API e Swagger | http://localhost:8080/swagger |
| SQL Server | `localhost,1433`, usuário `sa`, senha `Pedidos_Dev2026`, banco `Pedidos` |

A senha é só de desenvolvimento e pode ser trocada com a variável `MSSQL_SA_PASSWORD`. Para zerar o banco, rode `docker compose down -v`.

## Uso

Na aplicação, crie pedidos, filtre a lista por cliente e período e veja os clientes que mais compraram. Na API:

| Método | Rota | O que faz |
|---|---|---|
| `POST` | `/pedidos` | Cria um pedido e baixa o estoque |
| `GET` | `/pedidos?clienteId=&dataInicio=&dataFim=&pagina=&tamanhoPagina=` | Lista os pedidos, dos mais novos aos mais antigos |
| `GET` | `/pedidos/{id}` | Mostra um pedido |
| `GET` | `/relatorios/top-clientes?dataInicio=&dataFim=` | Os 5 clientes que mais compraram no período |
| `GET` | `/clientes` e `/produtos` | Listas de apoio |
| `GET` | `/health` | Situação da API e do banco |

Dados inválidos devolvem 400. Regras de negócio, como estoque insuficiente, devolvem 422.

### Testes

| Tipo | Comando | Requer |
|---|---|---|
| Unitários | `dotnet test tests/Pedidos.UnitTests` | .NET 8 SDK |
| Integração | `dotnet test tests/Pedidos.IntegrationTests` | .NET 8 SDK e Docker |
| Frontend | `cd frontend && npm ci && npm run lint && npm run build` | Node 24 |
| Ponta a ponta | `cd e2e && npm ci && npx playwright install chromium && npx playwright test` | Node 24 e a aplicação no ar |

Os testes de integração usam um SQL Server real. Com `TEST_DB=Postgres`, os mesmos testes rodam em PostgreSQL. O CI roda tudo a cada push.

## Arquitetura

```mermaid
flowchart LR
  web[React + nginx] -- /api --> api[API .NET 8]
  api --> app[Application]
  app --> domain[Domain]
  infra[Infrastructure] -- implementa interfaces --> app
  api --> infra
  infra --> db[(SQL Server ou PostgreSQL)]
```

- As regras de pedido ficam no `Domain` e são testadas sem banco.
- A baixa de estoque é uma única instrução `UPDATE` condicional, na mesma transação do pedido. Dois pedidos simultâneos não vendem o mesmo item.
- O schema vem dos scripts em [`database/`](database), e não de migrations. Os testes de integração usam os mesmos scripts.
- O SQL Server é o padrão. Para usar PostgreSQL, crie as tabelas com [`database/postgres/schema.sql`](database/postgres/schema.sql) e defina `Database:Provider` como `Postgres`.

## Limitações conhecidas

- Não há login: qualquer pessoa com acesso à aplicação cria e consulta pedidos.
- Pedidos não podem ser editados nem cancelados.
- Uma mudança no schema precisa ser feita nos scripts do SQL Server e do PostgreSQL.

## Licença

Nenhuma licença foi definida: o código pode ser lido, mas não reutilizado sem autorização.
