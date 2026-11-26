// Plano B: o Rango inteiro num processo só, sem Docker.
//
//   ./local.sh    (ou: dotnet run --project src/Rango.Local)   → painel em http://localhost:8080
//
// O que muda em relação ao Docker (diga isso se perguntarem):
// - o banco, o cache e a fila são estruturas em memória, com os mesmos tempos (o cardápio leva ~30 ms);
// - a lentidão e a queda dos terceiros são ligadas dentro deles, e não pela rede (Toxiproxy);
// - "2 instâncias" são dois conjuntos de 6 vagas no mesmo processo, e não um segundo container atrás do nginx.
using Rango.Api;
using Rango.Localizacao;
using Rango.Painel;
using Rango.Plataforma;
using Rango.Terceiros;

const int portaApp = 8001, portaLocalizacao = 8002, portaPainel = 8080;
var ambiente = Ambiente.EmMemoria();
var rede = new RedeLocal();
var opcoes = new OpcoesDoRango
{
    Modo = Modo.Memoria,
    Nome = "app",
    UrlPagamento = "http://127.0.0.1:9001",
    UrlRestaurante = "http://127.0.0.1:9002",
    UrlPush = "http://127.0.0.1:9003",
};

var painel = new Painel(new ControleLocal(ambiente, rede, portaApp, portaLocalizacao));
var apps = new[]
{
    TerceirosFalsos.Criar("127.0.0.1", rede),
    RangoApi.Criar(opcoes, ambiente, $"http://127.0.0.1:{portaApp}"),
    LocalizacaoApi.Criar(ambiente, $"http://127.0.0.1:{portaLocalizacao}"),
    PainelWeb.Criar(painel, $"http://127.0.0.1:{portaPainel}"),
};
try
{
    foreach (var app in apps) await app.StartAsync();
}
catch (IOException e)
{
    Console.WriteLine($"Uma porta está ocupada ({e.Message}). O Docker do Rango está no ar? Rode ./parar.sh, ou confira: lsof -i :8080");
    return 1;
}
await painel.IniciarAsync();
Console.WriteLine($"Rango (sem Docker) no ar. Painel: http://localhost:{portaPainel}  ·  Ctrl+C para parar.");
await Task.WhenAll(apps.Select(a => a.WaitForShutdownAsync()));
return 0;
