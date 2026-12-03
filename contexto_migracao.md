# Contexto de Migração — Projeto RushHour

> Resumo para continuar a sessão de aprendizado de **system design** exatamente de onde paramos.
> Cole isto no início da nova conversa.

---

## 0. Quem sou eu e como quero trabalhar (regras da relação)

- Sou desenvolvedor **.NET / C#** no Windows (Visual Studio, pasta `source/repos`), subindo de pleno para **sênior**, com foco em **system design**.
- Valorizo **clean code**, **zero code smell** e **zero inconsistência**. Respostas em **português**.
- **Regra de ouro do nosso método:** este é um projeto de aprendizado. **A IA monta apenas o encanamento/estrutura (boilerplate, infra, acesso a dados puro); EU implemento a lógica que ensina (as decisões de system design).** Não é pra IA entregar a solução das partes interessantes mastigada — ela deixa um stub + orientação e a gente conversa os tradeoffs.
  - **A linha exata:** encanamento/acesso a dados puro (DI, Dockerfile, initializer, plumbing de endpoint, CRUD do catálogo, `INSERT`/`SELECT`) = IA. Métodos que carregam lógica de system design (ex.: `TryReserveAsync`, o decremento atômico anti-overselling) = EU.
  - Antes de implementar qualquer método, a pergunta é: *"isso é encanamento ou é a lição?"* Se for a lição, fica como stub pra mim.

---

## 1. Objetivo atual

Construir o **RushHour**: um sandbox de aprendizado de system design modelando um **sistema de venda de ingressos para grandes eventos**. O problema central:

> Vender **exatamente** N ingressos quando muita gente tenta comprar no mesmo instante — **sem overselling** (nunca vender o N+1).

O projeto serve pra praticar, na pele, os temas: **concorrência/race conditions, atomicidade (CAS), caching (Redis), load balancing e escala horizontal**. A filosofia é: **não jogar tecnologia no problema — deixar o problema pedir a tecnologia.**

---

## 2. Progresso (o que já foi concluído)

### Conceitos já dominados (em conversa, com profundidade)
- **Race condition** e o padrão "check-then-act" (`if (temIngresso()) update()`) que **fura** mesmo numa máquina só.
- **CAS (Compare-And-Swap):** gravar condicional + atômico. O que define CAS é o **write condicional**, não evitar o read.
- **Atomicidade vs. coerência de cache:** coerência garante **visibilidade**, não atomicidade. Atomicidade se **pede** (`Interlocked`, `lock`, `LOCK CMPXCHG`).
- **Onde mora o estoque define o porteiro da atomicidade:** RAM do processo → CPU; linha de banco → row lock; várias máquinas → banco ou Redis.
- **Row lock + `READ COMMITTED`:** o `UPDATE` trava a linha até o commit; quem chega depois espera e, ao acordar, **reavalia o `WHERE`** contra o valor commitado. Leitores não esperam (MVCC). O lock é por linha: eventos diferentes não se bloqueiam.
- **Snapshot por comando:** numa CTE com `UPDATE`, o `SELECT` externo vê o valor de **antes**; o `RETURNING` é a única janela para o valor novo.
- **`CHECK (available >= 0)`** é o airbag (invariante), o `WHERE` é o freio (decisão).
- **Caminho quente vs. frio:** no pico, ~90% das requisições são recusas (`409`), que não escrevem nem pegam lock.
- **Pool de conexões:** connection vs. pool vs. `Maximum Pool Size` vs. `max_connections`. Orçamento: instâncias × pool ≤ `max_connections` do Postgres. Pool cheio = fila na API, não erro.
- **Medição:** p50/p95/p99 (contenção aparece primeiro na cauda) e **Lei de Little** (latência ≈ concorrência ÷ vazão).
- **.NET:** stack vs. heap, gerações do GC (custo proporcional aos sobreviventes), LOH, `class`/`record`/`struct`, quando micro-otimizar (Lei de Amdahl).

### Fase 1 concluída
- `TryReserveAsync` implementado em `PostgresInventoryStore`: CTE com `UPDATE` condicional + `SELECT` na tabela base, distinguindo `Reserved` / `SoldOut` / `NotFound` num único round-trip.
- **ADR 001** (`docs/adr/001-overselling_guard.md`): CAS no SQL.
- **Correção provada** via load balancer, duas instâncias: 50 × `200`, 450 × `409`, `available = 0`.
- Infra ajustada a partir das medições: nginx (`worker_processes auto`, `worker_connections 10240`, keepalive com o upstream); `Maximum Pool Size=8` por API; `.gitattributes` com `*.sh text eol=lf`.
- `tests/load-test.sh`: a carga é disparada pelo **oha** num container na rede do compose (o Git Bash travava no fork com muitos processos). Mostra vazão, p50/p95/p99 e contagem por status.

### Evidência medida para a Fase 2
- **Teto da linha quente: ~320 a 465 reservas/s** (~2,1 a 2,5 ms por reserva), independente do tamanho do pool: só uma conexão escreve por vez.
- 50.000 reservas com 500 simultâneas: **441 req/s, p50 1,08 s, p99 2,87 s** (Little: 500 ÷ 441 ≈ 1,13 s).
- Recusas (`409`) não pegam lock: p50 ~3 ms.

---

## 3. Arquivos envolvidos

```
RushHour/
├── RushHour.slnx                  solução (target .NET 11)
├── docker-compose.yml             postgres + redis + api1(:8081) + api2(:8082) + nginx(:8080); pool 8 por API
├── Dockerfile                     build multi-stage .NET 11
├── .gitattributes                 *.sh com LF (bash quebra com CRLF)
├── deploy/nginx.conf              load balancer round-robin (header X-Upstream), tunado para alta concorrência
├── tests/requests.http            smoke tests manuais
├── tests/load-test.sh             teste de carga (oha em container; vazão, percentis, status)
├── docs/adr/001-overselling_guard.md
├── README.md                      visão geral
└── src/RushHour.Api/
    ├── Program.cs                 DI: NpgsqlDataSource, stores, DatabaseInitializer; IConnectionMultiplexer registrado, fora do caminho quente
    ├── Domain/Event.cs            record Event(Id, Name, Capacity)
    ├── Abstractions/
    │   ├── IEventCatalog.cs        contrato metadados (Create, Get)
    │   └── IInventoryStore.cs      contrato estoque (Initialize, GetAvailable, TryReserve): SEAM principal
    ├── Infrastructure/
    │   ├── PostgresEventCatalog.cs       INSERT/SELECT de eventos
    │   ├── PostgresInventoryStore.cs     implementação da Fase 1 (CAS relacional)
    │   └── DatabaseInitializer.cs        cria schema no boot, com retry
    └── Endpoints/
        ├── EventEndpoints.cs              POST /events, GET /events/{id}
        └── ReservationEndpoints.cs        POST /events/{id}/reservations
```

---

## 4. Decisões e regras definidas

- **Stack:** .NET 11 (target `net11.0`; o .NET 8 perdeu suporte em 10/11/2026), ASP.NET Core Minimal API.
- **Acesso a dados:** **Dapper + Npgsql** com **SQL puro**, para manter o `UPDATE` atômico **visível**.
- **Banco:** **PostgreSQL** como fonte da verdade durável, compartilhada por todas as instâncias.
- **Modelo:** `events (id, name, capacity)` e `inventory (event_id, available CHECK >= 0)`. Separadas de propósito: na Fase 2, `inventory` é o que migra para o Redis.
- **Pool:** `Maximum Pool Size=8` por API. Numa linha quente, mais conexões só aumentam a fila no lock. Sem ADR para isso.
- **Redis:** no compose e registrado no DI, **fora do caminho quente** até a Fase 2.
- **Desenho da Fase 2 (sem ADR, decidido em conversa):**
  - **Síncrona, gravando a reserva:** o Redis decide (script Lua que confere e decrementa); a API faz `INSERT` de uma linha por ingresso no Postgres e só então responde `200`. Cada `INSERT` é uma linha nova, então não há fila no lock. O Postgres continua sendo o registro durável de quem reservou.
  - **Redis fora do ar = fail closed:** recusa com `503`, nunca vende sem o Redis. Degradar para o Postgres foi descartado: duas fontes decidindo o saldo ao mesmo tempo (partição de rede, volta do Redis com saldo velho) causam overselling.
  - **AOF ligado** no Redis, sabendo que na configuração usual uma queda ainda pode perder até ~1 s de escritas.
- **Fases:** Fase 1 = banco correto e durável (concluída). Fase 2 = Redis na frente, justificado pelo teto medido. Depois = holds com TTL, idempotência, fila de espera, pagamento (cada um vira um ADR).
- **Idioma:** comentários de código e config do RushHour em **inglês**; conversa em **pt-BR**.
- **IDE:** ao criar/remover arquivos por fora do VS, fazer **Reload Project**.

---

## 5. Próximo passo: Fase 2

1. **DECIDIDO: a garantia no banco é a chave única no número do ingresso.** O valor devolvido pelo Redis vira o número do ingresso, e a tabela `reservations` tem `PRIMARY KEY (event_id, ticket_number)`. Números diferentes não se bloqueiam no índice único, então não volta a fila do lock. Alternativa discutida e descartada: ingressos pré-criados (melhor para assentos marcados).
2. **FEITO (IA): encanamento da Fase 2.** Tabela `reservations` no `DatabaseInitializer`; `RedisInventoryStore` com `InitializeAsync`/`GetAvailableAsync` prontos e `TryReserveAsync` como stub; seleção do backend por `INVENTORY_STORE` (padrão `Postgres`), visível no `/health`; AOF com volume no compose; resiliência com Polly (timeout + circuit breaker, valores conservadores em `appsettings.json` > `Redis:Resilience`); falha do Redis vira `503` com `Retry-After`. Validado derrubando o Redis: `503` imediato, disjuntor abriu, meio-abriu e fechou na volta.
   - Atenção: criar evento com o Redis fora grava o evento no Postgres e responde `503` sem a chave no Redis. A recuperação do item 3 (chave inexistente) cobre esse caso.
   - Atenção: a tabela `reservations` tem chave estrangeira para `events`, como o resto do schema. Toda inserção confere a linha do evento; se a Fase 2 medir abaixo do esperado, é um suspeito a investigar.
3. **FEITO (rodada 1): `TryReserveAsync` no Redis.** Regra ajustada: o usuário decide o desenho (a lição), a IA traduz em código (encanamento). Decisões:
   - Script Lua faz o CAS e devolve `{status, valor}`; os ingressos vão do saldo novo até saldo novo + quantidade − 1; um único `INSERT ... generate_series`.
   - **(A) número já vendido** (chave primária violada, Redis acima da verdade): responde `503` com `Retry-After: 1` e loga aviso. Sem nova tentativa automática.
   - **(B) falha temporária do Postgres** depois do decremento: aceita a perda dos números (vende a menos, a direção segura), responde `503` e loga quantos se perderam. **Sem `INCRBY`**: com ingressos numerados, devolver o saldo não devolve aqueles números e causa colisões.
   - Erros não temporários sobem como `500`, para não mascarar bugs.
   - Validado: 50/450/`available = 0` com 50 linhas e números 0 a 49; `quantity > 1`; Redis dessincronizado gera `503` sem venda a mais; evento inexistente gera `404`.
   - **Rodada 2 (pendente):** chave inexistente no Redis hoje vira `NotFound`; falta reconstruir o saldo a partir do Postgres quando o Redis perdeu os dados.
4. **Medir** com o `load-test.sh` e comparar com o teto de ~440 reservas/s da Fase 1.

### Resiliência (discutido; implementado no item 2)

Peças que implementam o fail closed:

- **Timeout:** limite curto de espera pelo Redis. Sem ele, as requisições ficam presas num servidor que não responde e as threads/conexões da API se esgotam. É a base das outras peças.
- **Retry:** perigoso na reserva. Se o script Lua executou mas a resposta se perdeu (timeout), tentar de novo decrementa duas vezes. Regra: só se repete com segurança o que é idempotente. Sem retry automático na reserva por enquanto.
- **Circuit breaker** ([padrão](https://learn.microsoft.com/en-us/azure/architecture/patterns/circuit-breaker)): *fechado* (normal, conta falhas) → *aberto* (após muitas falhas seguidas, para de chamar o Redis e responde o fallback na hora, sem pagar timeout) → *meio-aberto* (após um tempo, deixa chamadas de teste passarem; se funcionarem, fecha). Sem ele, cada requisição paga o timeout inteiro antes do `503`.
- **Fallback:** `503`, já decidido.
- **No .NET:** [Polly](https://www.pollydocs.org/strategies/circuit-breaker.html), integrado via [`Microsoft.Extensions.Resilience`](https://learn.microsoft.com/en-us/dotnet/core/resilience/).
- **Divisão proposta:** a configuração é encanamento (IA). Os números (quantas falhas abrem o circuito, quanto tempo fica aberto) são do usuário; se não houver preferência, começar conservador e ajustar derrubando o Redis no meio de um teste de carga.

---

## Como rodar (referência rápida)

```powershell
# tudo no Docker (LB:8080, api1:8081, api2:8082, postgres:5432, redis:6379)
docker compose up -d --build

# ou API local contra a infra dockerizada
docker compose up -d postgres redis
dotnet run --project src/RushHour.Api
```

```bash
# teste de carga (Git Bash; requer Docker e o stack de pé)
CAPACITY=100000 REQUESTS=50000 CONCURRENCY=500 bash tests/load-test.sh
```
