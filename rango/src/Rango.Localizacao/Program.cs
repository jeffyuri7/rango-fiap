using Rango.Localizacao;
using Rango.Plataforma;

var app = LocalizacaoApi.Criar(await Ambiente.NoDockerAsync(), "http://0.0.0.0:8000");
Console.WriteLine("localização no ar na porta 8000");
await app.RunAsync();
