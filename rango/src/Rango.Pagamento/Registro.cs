using Microsoft.Extensions.DependencyInjection;
using Rango.Plataforma;

namespace Rango.Pagamento;

public static class RegistroDoPagamento
{
    public static IServiceCollection AddPagamento(this IServiceCollection servicos, OpcoesDoRango opcoes, Ambiente ambiente) =>
        servicos.AddSingleton(new ModuloPagamento(Terceiro.Cliente(opcoes.UrlPagamento), ambiente.Cenario,
            new ProtecaoDoPagamento(ambiente.Log, opcoes.Nome)));
}
