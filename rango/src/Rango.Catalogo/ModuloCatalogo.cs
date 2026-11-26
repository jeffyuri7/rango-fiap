using System.Text.Json;
using Rango.Plataforma;

namespace Rango.Catalogo;

public sealed record Restaurante(int Id, string Nome, double Lat, double Lng);
public sealed record ItemDoCardapio(int Id, string Nome, decimal Preco);
public sealed record Cardapio(int Restaurante, string Fonte, IReadOnlyList<ItemDoCardapio> Itens);

/// <summary>
/// A API pública do módulo Catálogo (ModuloCatalogo). É tudo o que os outros módulos (e as rotas) podem chamar:
/// os dados ficam em classes internal, que nenhum outro projeto enxerga.
/// </summary>
public sealed class ModuloCatalogo
{
    public static readonly TimeSpan ValidadeDoCache = TimeSpan.FromSeconds(10);  // o preço velho que o cache pode mostrar

    private readonly IDadosDoCatalogo _dados;
    private readonly ICenario _cenario;
    private readonly ICache _cache;

    internal ModuloCatalogo(IDadosDoCatalogo dados, ICenario cenario, ICache cache) => (_dados, _cenario, _cache) = (dados, cenario, cache);

    public Task<IReadOnlyList<Restaurante>> RestaurantesAsync() => _dados.RestaurantesAsync(20);

    /// <summary>O cardápio: a consulta pesada. Com o cache ligado (bloco 4), o cache-aside: lê do cache; se não achar, do banco, e guarda.</summary>
    public async Task<Cardapio> CardapioAsync(int restauranteId)
    {
        var comCache = _cenario.Atual.Cache;
        var chave = $"cardapio:{restauranteId}";
        if (comCache && await _cache.LerAsync(chave) is { } guardado)
            return new Cardapio(restauranteId, "cache", JsonSerializer.Deserialize<List<ItemDoCardapio>>(guardado, Json.Opcoes)!);

        var itens = await _dados.CardapioAsync(restauranteId);
        if (comCache)
            await _cache.GravarAsync(chave, JsonSerializer.Serialize(itens, Json.Opcoes), ValidadeDoCache);
        return new Cardapio(restauranteId, "banco", itens);
    }

    /// <summary>O preço de cada item, para o pedido. É assim que Pedidos lê o catálogo: por aqui, nunca pela tabela.</summary>
    public Task<IReadOnlyDictionary<int, decimal>> PrecosAsync(IReadOnlyCollection<int> itens) => _dados.PrecosAsync(itens);

    /// <summary>Para a demonstração do preço velho (4.3): sobe em R$ 1 o primeiro prato do restaurante 21.</summary>
    public Task<decimal> MudarUmPrecoAsync() => _dados.MudarUmPrecoAsync(restauranteDaDemonstracao: 21);
}
