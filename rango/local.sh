#!/usr/bin/env bash
# Plano B, sem Docker: o Rango inteiro num processo só, com tudo em memória (precisa só do .NET 10 SDK).
# O painel abre em http://localhost:8080. Ctrl+C para parar.
set -euo pipefail
cd "$(dirname "$0")"
(sleep 6; [ "${NAO_ABRIR:-}" = 1 ] || open http://localhost:8080 2>/dev/null || true) &
exec dotnet run --project src/Rango.Local -c Release
