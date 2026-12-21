using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class PoliticaRow
{
    public bool PermiteEscrita { get; set; }

    public int MinutosMaximos { get; set; }

    public bool MotivoObrigatorio { get; set; }
}

/// <summary>The impersonation policy of each administrator (migration 0395), on the transaction of the platform unit of work in progress.</summary>
internal sealed class PostgresPoliticasDeImpersonacao : IPoliticasDeImpersonacao
{
    public async Task<PoliticaDeImpersonacao?> LerAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database
            .SqlQuery<PoliticaRow>($"SELECT permite_escrita AS \"PermiteEscrita\", minutos_maximos AS \"MinutosMaximos\", motivo_obrigatorio AS \"MotivoObrigatorio\" FROM plataforma_politicas_impersonacao WHERE administrador_id = {administradorId}")
            .ToListAsync(cancellationToken);
        return linhas.Count == 0 ? null : new PoliticaDeImpersonacao(linhas[0].PermiteEscrita, linhas[0].MinutosMaximos, linhas[0].MotivoObrigatorio);
    }

    public async Task SalvarAsync(Guid administradorId, PoliticaDeImpersonacao politica, Guid por, DateTimeOffset em, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(politica);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_politicas_impersonacao (administrador_id, permite_escrita, minutos_maximos, motivo_obrigatorio, atualizada_em, atualizada_por)
            VALUES ({administradorId}, {politica.PermiteEscrita}, {politica.MinutosMaximos}, {politica.MotivoObrigatorio}, {em}, {por})
            ON CONFLICT (administrador_id) DO UPDATE SET permite_escrita = EXCLUDED.permite_escrita, minutos_maximos = EXCLUDED.minutos_maximos,
              motivo_obrigatorio = EXCLUDED.motivo_obrigatorio, atualizada_em = EXCLUDED.atualizada_em, atualizada_por = EXCLUDED.atualizada_por
            """,
            cancellationToken);
    }
}

/// <summary>The global switch as the APP sees it: a read of the platform table on the platform credential (the application credential has no privilege there). One short unit of work per call, no cache.</summary>
internal sealed class ChaveDeImpersonacaoDaPlataforma(IChavesGlobais chaves, IUnidadeDaPlataforma unidade) : IChaveDeImpersonacao
{
    public async Task<bool> DesligadaAsync(CancellationToken cancellationToken) =>
        (await unidade.ExecutarAsync(ct => chaves.ImpersonacaoDesligadaAsync(ct), cancellationToken)).Valor;
}
