using Rango.Plataforma;

namespace Rango.Localizacao;

public sealed record Posicao(double Lat, double Lng);

/// <summary>O serviço de localização do v5: só recebe posições e guarda a última de cada entregador. Não toca o banco do pedido.</summary>
public static class LocalizacaoApi
{
    public static WebApplication Criar(Ambiente ambiente, string url)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapGet("/", () => new { ok = true });
        app.MapPut("/entregadores/{id:int}/posicao", async (int id, Posicao p) =>
        {
            await ambiente.Posicoes.GravarAsync(id, p.Lat, p.Lng);
            return new { ok = true };
        });
        return app;
    }
}
