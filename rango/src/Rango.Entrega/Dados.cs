using Dapper;
using Npgsql;

namespace Rango.Entrega;

internal interface IDadosDaEntrega
{
    Task GravarPosicaoAsync(int entregador, double lat, double lng);
}

/// <summary>No PostgreSQL, com o usuário "entrega", que só enxerga o esquema entrega. Uma linha por posição: é o volume do 4.1.</summary>
internal sealed class DadosDaEntregaNoPostgres(NpgsqlDataSource banco) : IDadosDaEntrega
{
    public async Task GravarPosicaoAsync(int entregador, double lat, double lng)
    {
        await using var con = await banco.OpenConnectionAsync();
        await con.ExecuteAsync("INSERT INTO entrega.posicoes (entregador_id, lat, lng) VALUES (@entregador, @lat, @lng)",
            new { entregador, lat, lng });
    }
}

internal sealed class DadosDaEntregaEmMemoria : IDadosDaEntrega
{
    private long _posicoes;
    public async Task GravarPosicaoAsync(int entregador, double lat, double lng)
    {
        await Task.Delay(1);
        Interlocked.Increment(ref _posicoes);
    }
}
