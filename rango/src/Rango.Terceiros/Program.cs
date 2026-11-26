using Rango.Terceiros;

var app = TerceirosFalsos.Criar("0.0.0.0");
Console.WriteLine("terceiros no ar: pagamento 9001 (300 ms), restaurante 9002 (150 ms), push 9003 (60 ms)");
await app.RunAsync();
