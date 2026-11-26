using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Rango.Plataforma;

namespace Rango.Catalogo;

public static class RegistroDoCatalogo
{
    /// <summary>Registra o módulo: a API pública (ModuloCatalogo) e, por trás dela, os dados no PostgreSQL ou em memória.</summary>
    public static IServiceCollection AddCatalogo(this IServiceCollection servicos, OpcoesDoRango opcoes, Ambiente ambiente)
    {
        IDadosDoCatalogo dados = opcoes.Modo == Modo.Docker
            ? new DadosDoCatalogoNoPostgres(NpgsqlDataSource.Create(opcoes.ConexaoCatalogo))
            : new DadosDoCatalogoEmMemoria();
        return servicos.AddSingleton(new ModuloCatalogo(dados, ambiente.Cenario, ambiente.Cache));
    }
}
