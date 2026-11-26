#!/usr/bin/env bash
# Sobe o Rango (.NET 10) com Docker: nginx, 2 instâncias do app, PostgreSQL, Redis, RabbitMQ, Toxiproxy, e abre o painel.
# A primeira vez constrói a imagem (precisa baixar as imagens do .NET e os pacotes do NuGet: use uma rede sem bloqueio).
set -euo pipefail
cd "$(dirname "$0")"
docker info >/dev/null 2>&1 || { echo "O Docker não está rodando. Abra o Docker Desktop e tente de novo (ou use o plano B: ./local.sh)."; exit 1; }
docker compose up -d --build
# o nginx guarda o endereço dos apps quando sobe: se um app foi recriado (código novo), ele apontaria para o endereço velho
docker compose restart nginx >/dev/null
echo -n "Esperando o painel"
for _ in $(seq 1 90); do
  if curl -fs http://localhost:8080/estado >/dev/null 2>&1; then echo " pronto."; break; fi
  echo -n "."; sleep 2
done
curl -fs http://localhost:8080/estado >/dev/null || { echo; echo "O painel não respondeu. Veja: docker compose logs painel app1"; exit 1; }
echo "Painel:   http://localhost:8080"
echo "RabbitMQ: http://localhost:15672  (usuário e senha: rango)"
[ "${NAO_ABRIR:-}" = 1 ] || open http://localhost:8080 2>/dev/null || true
