using Rango.Painel;

// No Docker: o painel em http://localhost:8080 (dentro do Compose, na porta 8080).
var painel = new Painel(await ControleDocker.CriarAsync());
await painel.IniciarAsync();
var app = PainelWeb.Criar(painel, "http://0.0.0.0:8080");
Console.WriteLine("painel no ar: http://localhost:8080");
await app.RunAsync();
