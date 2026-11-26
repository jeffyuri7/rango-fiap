#!/usr/bin/env bash
# Para o Rango e apaga os containers (o banco volta ao estado inicial na próxima subida).
cd "$(dirname "$0")" && docker compose down
