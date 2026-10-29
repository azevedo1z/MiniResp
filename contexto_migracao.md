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
- **CAS (Compare-And-Swap):** gravar condicional + atômico ("só grava se o valor ainda for o que li"); a leitura pode correr solta, a **escrita** detecta a mudança e recua. Ler antes é normal; o que define CAS é o **write condicional**, não evitar o read.
- **Atomicidade vs. coerência de cache:** coerência de cache (hardware, sempre ligada) garante **visibilidade**, não atomicidade. Atomicidade você **pede** via instrução de CPU (`LOCK CMPXCHG`), alcançada por `Interlocked`/`lock`/`ConcurrentDictionary`.
- **Thread / processo / núcleo:** os 3 cenários — 1 máquina/1 thread, 1 máquina/N threads (RAM compartilhada → CAS local funciona), N máquinas/N threads (RAM isolada → precisa de porteiro externo).
- **Onde mora o estoque define o porteiro da atomicidade:** RAM do processo → CPU; linha de banco → row lock do banco (`UPDATE ... WHERE available > 0`); várias máquinas → Redis.
- **Por que Redis e não só banco:** o banco fica **correto mas lento** sob pico (hot row serializa via lock; cada escrita vai ao disco). Redis = memória compartilhada e rápida. Arquitetura real usa **os dois**: Redis (caminho quente) + banco (durabilidade), com tradeoffs.
- **CAS é system design?** Sim — controle de concorrência é tópico central de system design. Não é obrigatório em todo projeto; é obrigatório onde há **escrita concorrente disputada** e a correção importa (estoque, dinheiro, reservas, contadores).

### Fundação construída e verificada
- Solução **.NET 8** (`RushHour.slnx` — formato novo, o usuário usa esse mesmo). Build **0 warnings / 0 errors**.
- API mínima com endpoints: `POST /events`, `GET /events/{id}`, `POST /events/{id}/reservations`, `GET /health`.
- **Refactor concluído:** saiu o `InMemoryInventoryStore` (confundia papel de banco e cache); entrou **PostgreSQL como fonte da verdade** via **Dapper + Npgsql** (SQL na mão de propósito, pra ver o SQL atômico — não EF Core).
- `docker-compose.yml` com **postgres + redis + api1 + api2 + nginx** (load balancer).
- **`TryReserveAsync` revertido para stub** (lança `NotImplementedException`) — é o meu próximo exercício.

### NÃO verificado ainda ⚠️
- O caminho Postgres **nunca rodou de ponta a ponta** — **Docker Desktop não está instalado** na máquina. O usuário **estava instalando** o Docker Desktop (via WSL2) quando paramos.

---

## 3. Arquivos envolvidos

```
RushHour/
├── RushHour.slnx                  solução (.NET 8 target; SDK 10 também instalado)
├── docker-compose.yml             postgres + redis + api1(:8081) + api2(:8082) + nginx(:8080)
├── Dockerfile                     build multi-stage .NET 8
├── deploy/nginx.conf              load balancer round-robin (header X-Upstream)
├── tests/requests.http            smoke tests manuais
├── tests/load-test.sh             teste de concorrência (curl + xargs -P)
├── docs/adr/                      Architecture Decision Records (a preencher)
├── README.md                      visão geral + 3 experimentos
└── src/RushHour.Api/
    ├── Program.cs                 DI: NpgsqlDataSource, stores, DatabaseInitializer; Redis pronto (Fase 2)
    ├── appsettings.json           ConnectionStrings: Postgres (localhost:5432) e Redis (localhost:6379)
    ├── Domain/Event.cs            record Event(Id, Name, Capacity)
    ├── Abstractions/
    │   ├── IEventCatalog.cs        contrato metadados (Create, Get)
    │   └── IInventoryStore.cs      contrato estoque (Initialize, GetAvailable, TryReserve) — SEAM principal
    ├── Infrastructure/
    │   ├── PostgresEventCatalog.cs       INSERT/SELECT de eventos (PRONTO — encanamento)
    │   ├── PostgresInventoryStore.cs     Initialize+GetAvailable prontos; TryReserveAsync = STUB (MEU exercício)
    │   └── DatabaseInitializer.cs        cria schema no boot, com retry (PRONTO)
    └── Endpoints/
        ├── EventEndpoints.cs              POST /events, GET /events/{id}
        └── ReservationEndpoints.cs        POST /events/{id}/reservations
```

**Foco de cada arquivo-chave agora:**
- `PostgresInventoryStore.cs` → **onde EU vou implementar** o `TryReserveAsync`.
- `IInventoryStore.cs` → o contrato/seam que não muda quando trocar implementação (ex.: Redis na Fase 2).

---

## 4. Decisões e regras definidas

- **Stack:** .NET 8 (target `net8.0`), ASP.NET Core Minimal API.
- **Acesso a dados:** **Dapper + Npgsql** com **SQL puro** — escolhido de propósito pra manter o `UPDATE` atômico **visível** (EF Core esconderia).
- **Banco:** **PostgreSQL** como fonte da verdade durável, compartilhada por todas as instâncias.
- **Modelo:** duas tabelas — `events (id, name, capacity)` e `inventory (event_id, available CHECK >= 0)`. Separadas de propósito: na Fase 2, `inventory` é que migra pro Redis.
- **Padrão anti-overselling (a implementar):** um único `UPDATE inventory SET available = available - @q WHERE event_id = @id AND available >= @q RETURNING available` — CAS relacional. A condição mora **dentro** do write; `RETURNING` devolve o novo valor; **linhas afetadas** distinguem sucesso (1) de esgotado (0). **Nunca** `SELECT` seguido de `UPDATE` separado.
- **Redis:** está no compose e pronto pra injetar, mas **fora do caminho quente** — é a **Fase 2**, entra só quando o gargalo do banco for **medido**.
- **Fases:** Fase 1 = banco correto e durável. Fase 2 = Redis na frente por necessidade medida. Depois = holds com TTL, idempotência, fila de espera, pagamento (cada um vira um ADR em `docs/adr/`).
- **IDE:** ao criar/remover arquivos por fora do VS, fazer **Reload Project** (o disco/compilador estão certos; o Solution Explorer às vezes desatualiza — foi o que causou o susto de "arquivo excluído do projeto").

---

## 5. Próximo passo imediato

1. **Terminar a instalação do Docker Desktop** (estava em andamento, via WSL2). Validar com `docker --version` e `docker compose version`.
2. **Eu subo o stack (é encanamento, mas como demora, quero ver o processo das imagens subindo.):** `docker compose up -d --build` (postgres + redis + 2 APIs + nginx).
3. **EU implemento o `TryReserveAsync`** em `src/RushHour.Api/Infrastructure/PostgresInventoryStore.cs` — hoje é um stub que lança `NotImplementedException`. Objetivo: decremento atômico condicional que nunca vende a mais, retornando `Reserved` (com remaining), `SoldOut` (com current) ou `NotFound`. **A IA deve me deixar tentar e discutir minha abordagem — não implementar por mim.**
4. **Provar a Fase 1:** rodar `tests/load-test.sh` através do load balancer (`HOST=http://localhost:8080`) e confirmar que sucessos = capacidade exata, estoque parando em 0, mesmo com tráfego nas duas instâncias compartilhando o Postgres.

> **Erro/pendência atual:** nenhum erro de código (build limpo). O bloqueio é **infra**: Docker ainda não instalado → o caminho Postgres nunca foi executado. Assim que o Docker subir, seguir do passo 2.

---

## Como rodar (referência rápida)

```powershell
# tudo no Docker (LB:8080, api1:8081, api2:8082, postgres:5432, redis:6379)
docker compose up --build

# ou API local contra a infra dockerizada
docker compose up -d postgres redis
dotnet run --project src/RushHour.Api

# teste de concorrência (Git Bash / WSL)
HOST=http://localhost:8080 CAPACITY=50 REQUESTS=500 CONCURRENCY=50 bash tests/load-test.sh
```
