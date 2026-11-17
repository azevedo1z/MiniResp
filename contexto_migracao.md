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
├── RushHour.slnx                  solução (.NET 8 target; SDK 10 também instalado)
├── docker-compose.yml             postgres + redis + api1(:8081) + api2(:8082) + nginx(:8080); pool 8 por API
├── Dockerfile                     build multi-stage .NET 8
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

- **Stack:** .NET 8 (target `net8.0`), ASP.NET Core Minimal API.
- **Acesso a dados:** **Dapper + Npgsql** com **SQL puro**, para manter o `UPDATE` atômico **visível**.
- **Banco:** **PostgreSQL** como fonte da verdade durável, compartilhada por todas as instâncias.
- **Modelo:** `events (id, name, capacity)` e `inventory (event_id, available CHECK >= 0)`. Separadas de propósito: na Fase 2, `inventory` é o que migra para o Redis.
- **Pool:** `Maximum Pool Size=8` por API. Numa linha quente, mais conexões só aumentam a fila no lock. Sem ADR para isso.
- **Redis:** no compose e registrado no DI, **fora do caminho quente** até a Fase 2.
- **Fases:** Fase 1 = banco correto e durável (concluída). Fase 2 = Redis na frente, justificado pelo teto medido. Depois = holds com TTL, idempotência, fila de espera, pagamento (cada um vira um ADR).
- **Idioma:** comentários de código e config do RushHour em **inglês**; conversa em **pt-BR**.
- **IDE:** ao criar/remover arquivos por fora do VS, fazer **Reload Project**.

---

## 5. Próximo passo: Fase 2

1. **EU decido o desenho Redis + Postgres** e registro no **ADR 002**. Perguntas em aberto:
   - Se toda reserva aprovada pelo Redis ainda fizer o mesmo `UPDATE inventory` no Postgres, de forma síncrona, qual é o teto?
   - Se o Postgres não decrementar mais um contador, o que ele grava, e dá para registrar uma reserva sem disputar uma linha?
   - Se o Redis reiniciar no meio da venda, de onde vem o saldo, e esse valor está certo?
2. **A IA monta o encanamento:** `RedisInventoryStore` com `InitializeAsync`/`GetAvailableAsync` prontos e `TryReserveAsync` como stub; escolha da implementação por configuração, para medir Postgres e Redis lado a lado; a infra que o desenho exigir.
3. **EU implemento o `TryReserveAsync` no Redis** (decremento atômico condicional).
4. **Medir** com o `load-test.sh` e comparar com o teto da Fase 1.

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
