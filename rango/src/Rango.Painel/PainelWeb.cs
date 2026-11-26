using System.Reflection;
using System.Text.Json;
using Rango.Plataforma;

namespace Rango.Painel;

public static class PainelWeb
{
    public static WebApplication Criar(Painel painel, string url)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        string html;
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("painel.html")!)
        using (var leitor = new StreamReader(s)) html = leitor.ReadToEnd();

        app.MapGet("/", () => Results.Content(html, "text/html; charset=utf-8"));
        app.MapGet("/estado", () => Results.Json(painel.Estado(), Json.Opcoes));
        app.MapPost("/acao", async (HttpRequest req) =>
        {
            try
            {
                var acao = await JsonSerializer.DeserializeAsync<JsonElement>(req.Body);
                return Results.Json(await painel.AcaoAsync(acao), Json.Opcoes);
            }
            catch (Exception e) { return Results.Json(new { erro = e.Message }, Json.Opcoes, statusCode: 500); }
        });
        return app;
    }
}
