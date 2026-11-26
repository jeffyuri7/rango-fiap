using Rango.Api;
using Rango.Plataforma;

// No Docker: o Rango (NOME=app1 ou app2; COPIA=2 na segunda instância).
var opcoes = OpcoesDoRango.DoAmbiente();
var ambiente = await Ambiente.NoDockerAsync();
var app = RangoApi.Criar(opcoes, ambiente, "http://0.0.0.0:8000", segundaInstancia: Environment.GetEnvironmentVariable("COPIA") == "2");
Console.WriteLine($"{opcoes.Nome} no ar na porta 8000");
await app.RunAsync();
