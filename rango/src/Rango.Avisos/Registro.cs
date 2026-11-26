using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rango.Plataforma;

namespace Rango.Avisos;

public static class RegistroDosAvisos
{
    public const int Consumidores = 2;  // por instância do app: cada um avisa um pedido por vez (~0,2 s)

    public static IServiceCollection AddAvisos(this IServiceCollection servicos, OpcoesDoRango opcoes, Ambiente ambiente)
    {
        var modulo = new ModuloAvisos(Terceiro.Cliente(opcoes.UrlRestaurante), Terceiro.Cliente(opcoes.UrlPush), ambiente.Fila);
        servicos.AddSingleton(modulo);
        // o consumidor roda sempre; só recebe mensagens quando o aviso está na fila
        servicos.AddHostedService(_ => new ConsumidorDeAvisos(modulo, ambiente.Fila));
        return servicos;
    }
}

internal sealed class ConsumidorDeAvisos(ModuloAvisos avisos, IFila fila) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken parar) =>
        Task.WhenAll(Enumerable.Range(0, RegistroDosAvisos.Consumidores).Select(_ => Task.Run(async () =>
        {
            while (!parar.IsCancellationRequested)
            {
                try { await fila.ConsumirAsync(avisos.AvisarOsDoisAsync, parar); }
                catch (OperationCanceledException) { return; }
                catch { await Task.Delay(2000, parar); }  // a fila caiu: reconecta
            }
        }, parar)));
}
