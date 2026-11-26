using System.Diagnostics;
using System.Threading.RateLimiting;
using Rango.Avisos;
using Rango.Catalogo;
using Rango.Entrega;
using Rango.Pagamento;
using Rango.Pedidos;
using Rango.Plataforma;

namespace Rango.Api;

public sealed record NovoPedido(int RestauranteId, int[] Itens);
public sealed record Aceite(int Entregador);
public sealed record Posicao(double Lat, double Lng);

/// <summary>
/// O host do Rango: monta os cinco módulos num processo só (um deploy) e expõe as rotas do slide.
///   GET  /restaurantes                    os restaurantes perto
///   GET  /restaurantes/{id}/cardapio      o cardápio (a consulta pesada; com cache, sai do Redis)
///   POST /pedidos                         consulta os preços, grava, cobra, avisa restaurante e push (ou deixa na fila)
///   POST /pedidos/{id}/aceite             o entregador aceita (com ou sem a condição na gravação)
///   PUT  /entregadores/{id}/posicao       a posição, a cada 5 s
/// e as do painel: GET /status, POST /admin/preco, POST /admin/pedido-livre.
/// </summary>
public static class RangoApi
{
    public static WebApplication Criar(OpcoesDoRango opcoes, Ambiente ambiente, string url, bool segundaInstancia = false)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.ClearProviders();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = Json.Opcoes.PropertyNamingPolicy;
        });

        // os módulos: cada um registra a sua API pública, e só ela
        builder.Services
            .AddCatalogo(opcoes, ambiente)
            .AddPagamento(opcoes, ambiente)
            .AddAvisos(opcoes, ambiente)
            .AddPedidos(opcoes, ambiente)
            .AddEntrega(opcoes);

        var app = builder.Build();
        var vagas = new Vagas(opcoes.Modo == Modo.Memoria ? 2 : 1);
        var pedidosCriados = 0;

        app.Use(async (ctx, proximo) =>
        {
            var caminho = ctx.Request.Path.Value ?? "/";
            if (caminho is "/saude" or "/status") { await proximo(ctx); return; }  // o painel sempre consegue perguntar

            var cenario = ambiente.Cenario.Atual;
            if (segundaInstancia && cenario.Instancias < 2)
            {
                // fora do load balancer: responde 503 na hora, e o nginx manda a requisição para a app1
                await Results.Json(new { erro = "esta instância está fora do load balancer" }, statusCode: 503).ExecuteAsync(ctx);
                return;
            }

            var espera = Stopwatch.StartNew();
            RateLimitLease vaga;
            try { vaga = await vagas.Escolher(cenario, caminho).AcquireAsync(1, ctx.RequestAborted); }
            catch (OperationCanceledException) { return; }  // o cliente desistiu enquanto esperava
            using (vaga)
            {
                if (!vaga.IsAcquired || espera.Elapsed > Vagas.Desistencia)
                {
                    // esperou mais do que qualquer cliente espera: não gasta uma vaga com quem já foi embora
                    await Results.Json(new { erro = "esperou demais por uma vaga" }, statusCode: 503).ExecuteAsync(ctx);
                    return;
                }
                try { await proximo(ctx); }
                catch (Exception e) when (!ctx.Response.HasStarted)
                {
                    await Results.Json(new { erro = e.Message[..Math.Min(200, e.Message.Length)] }, statusCode: 500).ExecuteAsync(ctx);
                }
            }
        });

        app.MapGet("/saude", () => new { ok = true });
        app.MapGet("/status", (ModuloPagamento pagamento) => new
        {
            nome = opcoes.Nome,
            ocupadas = vagas.Ocupadas,
            vagas = vagas.Total(ambiente.Cenario.Atual),
            circuit_breaker = pagamento.EstadoDoCircuitBreaker,
            pagamento_em_uso = pagamento.ChamadasNoCompartimento,
            pedidos = pedidosCriados,
        });

        app.MapGet("/restaurantes", (ModuloCatalogo catalogo) => catalogo.RestaurantesAsync());
        app.MapGet("/restaurantes/{id:int}/cardapio", (int id, ModuloCatalogo catalogo) => catalogo.CardapioAsync(id));

        app.MapPost("/pedidos", async (NovoPedido novo, ModuloPedidos pedidos) =>
        {
            var r = await pedidos.CriarAsync(novo.RestauranteId, novo.Itens);
            if (r.Status == 201) Interlocked.Increment(ref pedidosCriados);
            return Results.Json(new { status = r.Status, mensagem = r.Mensagem, ms = r.Ms, etapas = r.Etapas, id = r.Id, app = opcoes.Nome },
                statusCode: r.Status);
        });
        app.MapGet("/pedidos/{id:long}", async (long id, ModuloPedidos pedidos) =>
            await pedidos.ConsultarAsync(id) is { } p ? Results.Json(p) : Results.NotFound());
        app.MapPost("/pedidos/{id:long}/aceite", async (long id, Aceite aceite, ModuloEntrega entrega) =>
            await entrega.AceitarAsync(id, aceite.Entregador)
                ? Results.Json(new { pedido = id, entregador = aceite.Entregador, mensagem = "aceito: pode ir buscar" })
                : Results.Json(new { pedido = id, mensagem = "já aceito por outro entregador" }, statusCode: 409));
        app.MapPut("/entregadores/{id:int}/posicao", async (int id, Posicao p, ModuloEntrega entrega) =>
        {
            await entrega.RegistrarPosicaoAsync(id, p.Lat, p.Lng);
            return new { ok = true };
        });

        app.MapPost("/admin/preco", async (ModuloCatalogo catalogo) => new { preco = await catalogo.MudarUmPrecoAsync() });
        app.MapPost("/admin/pedido-livre", async (ModuloPedidos pedidos) => Results.Json(new { id = await pedidos.CriarPedidoProntoAsync() }, statusCode: 201));

        ambiente.Log.Escrever(opcoes.Nome, $"no ar ({Vagas.PorInstancia} vagas){(segundaInstancia ? " · segunda instância" : "")}");
        return app;
    }
}
