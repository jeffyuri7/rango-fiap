#!/bin/bash
# Slide 6.5: o atalho entre módulos, barrado duas vezes. Não mexe nos arquivos daqui.
#
# 1. O compilador: numa cópia temporária, o módulo Pedidos tenta usar a classe de dados do Catálogo
#    ("é só um SELECT, é mais rápido"). A classe é internal: o build falha.
# 2. O banco: o usuário do módulo Pedidos tenta ler a tabela do Catálogo. Ele só enxerga o esquema pedidos:
#    o PostgreSQL recusa. (Precisa do Docker no ar: ./subir.sh)
set -uo pipefail
aqui="$(cd "$(dirname "$0")" && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

echo "1. O atalho no código (Pedidos usando a classe de dados do Catálogo):"
cp -R "$aqui/src" "$aqui/Directory.Build.props" "$tmp/"
find "$tmp/src" -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
python3 - "$tmp/src/Rango.Pedidos/ModuloPedidos.cs" <<'PY'
import sys, pathlib
p = pathlib.Path(sys.argv[1]); s = p.read_text(encoding='utf-8')
antes = "        var precos = await _catalogo.PrecosAsync(itens);\n"
depois = ("        // \"é só um SELECT, é mais rápido\": usa a classe de dados do catálogo, sem passar pela API dele\n"
          "        var atalho = new Rango.Catalogo.DadosDoCatalogoNoPostgres(Npgsql.NpgsqlDataSource.Create(\"\"));\n"
          "        var precos = await atalho.PrecosAsync(itens);\n")
assert antes in s
p.write_text(s.replace(antes, depois), encoding='utf-8')
PY
grep -n "atalho" "$tmp/src/Rango.Pedidos/ModuloPedidos.cs" | sed 's/^/   /'
echo
echo "   dotnet build:"
dotnet build "$tmp/src/Rango.Pedidos" -nologo -v q 2>&1 | grep -o "error CS0122: [^[]*" | sort -u | sed 's/^/   ✗ /'
echo

echo "2. O atalho no banco (o usuário do módulo Pedidos lendo a tabela do Catálogo):"
if docker compose -f "$aqui/docker-compose.yml" ps --status running postgres 2>/dev/null | grep -q postgres; then
  echo "   SELECT preco FROM catalogo.itens LIMIT 1;   (conectado como pedidos)"
  docker compose -f "$aqui/docker-compose.yml" exec -T -e PGPASSWORD=pedidos postgres \
    psql -h localhost -U pedidos -d rango -c "SELECT preco FROM catalogo.itens LIMIT 1" 2>&1 | sed 's/^/   ✗ /'
else
  echo "   (o Docker do Rango não está no ar: rode ./subir.sh para ver esta parte)"
fi
exit 0
