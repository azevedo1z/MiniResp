# Contexto de Experimentação — Projeto RushHour

> Roteiro de experimentos e backlog de design, extraído do README para manter o
> README enxuto. Arquivo pessoal (não versionado, está no `.gitignore`).

## Três experimentos para começar

1. **Observar o load balancer.** Chamar `http://localhost:8080/health` repetidamente e
   observar o `instance` (e o header de resposta `X-Upstream`) alternar entre os dois
   containers da API.

2. **Correção entre instâncias.** Rodar o teste de carga através do load balancer:
   ```bash
   HOST=http://localhost:8080 CAPACITY=50 REQUESTS=500 CONCURRENCY=50 bash tests/load-test.sh
   ```
   As reservas bem-sucedidas batem exatamente com a capacidade, mesmo com as requisições
   espalhadas pelas duas instâncias. Elas compartilham a mesma linha do PostgreSQL, então o
   UPDATE atômico nunca vende a mais.

3. **Sentir o gargalo (a razão do Redis).** Aumentar bastante a carga (`CAPACITY=100000
   REQUESTS=50000 CONCURRENCY=500`) e observar a latência. Continua *correto*, mas cada reserva
   disputa a mesma linha e vai ao disco. Essa contenção é o que o Redis vai aliviar em seguida.

> No Windows, rodar o `load-test.sh` pelo Git Bash ou WSL (ele usa `curl` + `xargs -P`).

## Para onde levar em seguida (backlog de design)

Redis na frente do caminho quente · holds com reserva por TTL · reservas idempotentes ·
sala de espera virtual / fila · pagamento como etapa separada · rate limiting e proteção contra bots.
Escolher um, escrever um ADR em `docs/adr/`, e então conversamos sobre os trade-offs.
