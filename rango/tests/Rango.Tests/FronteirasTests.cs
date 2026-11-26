using System.Reflection;
using NetArchTest.Rules;
using Rango.Avisos;
using Rango.Catalogo;
using Rango.Entrega;
using Rango.Pagamento;
using Rango.Pedidos;

namespace Rango.Tests;

/// <summary>
/// As fronteiras do monólito modular, conferidas a cada build. O compilador já barra o uso de uma classe internal
/// de outro módulo; estes testes barram o que ele não vê: a direção das dependências entre os módulos.
/// </summary>
public class FronteirasTests
{
    private static readonly Assembly Catalogo = typeof(ModuloCatalogo).Assembly;
    private static readonly Assembly Pagamento = typeof(ModuloPagamento).Assembly;
    private static readonly Assembly Avisos = typeof(ModuloAvisos).Assembly;
    private static readonly Assembly Pedidos = typeof(ModuloPedidos).Assembly;
    private static readonly Assembly Entrega = typeof(ModuloEntrega).Assembly;

    [Theory]
    [InlineData("Catalogo")]
    [InlineData("Pagamento")]
    [InlineData("Avisos")]
    public void Os_modulos_da_base_nao_dependem_de_outro_modulo(string modulo)
    {
        var assembly = modulo switch { "Catalogo" => Catalogo, "Pagamento" => Pagamento, _ => Avisos };
        var outros = new[] { "Rango.Catalogo", "Rango.Pagamento", "Rango.Avisos", "Rango.Pedidos", "Rango.Entrega", "Rango.Api" }
            .Where(n => n != "Rango." + modulo).ToArray();
        var r = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(outros).GetResult();
        Assert.True(r.IsSuccessful, Falhas(r));
    }

    [Fact]
    public void Pedidos_nao_depende_de_Entrega_nem_do_host()
    {
        var r = Types.InAssembly(Pedidos).ShouldNot().HaveDependencyOnAny("Rango.Entrega", "Rango.Api").GetResult();
        Assert.True(r.IsSuccessful, Falhas(r));
    }

    [Fact]
    public void Entrega_so_usa_Pedidos()
    {
        var r = Types.InAssembly(Entrega).ShouldNot().HaveDependencyOnAny("Rango.Catalogo", "Rango.Pagamento", "Rango.Avisos", "Rango.Api").GetResult();
        Assert.True(r.IsSuccessful, Falhas(r));
    }

    [Fact]
    public void Os_dados_de_cada_modulo_sao_internos()
    {
        foreach (var assembly in new[] { Catalogo, Pedidos, Entrega })
        {
            var r = Types.InAssembly(assembly).That().HaveNameStartingWith("Dados").Or().HaveNameStartingWith("IDados")
                .ShouldNot().BePublic().GetResult();
            Assert.True(r.IsSuccessful, Falhas(r));
        }
    }

    private static string Falhas(TestResult r) => "fora da regra: " + string.Join(", ", r.FailingTypeNames ?? []);
}
