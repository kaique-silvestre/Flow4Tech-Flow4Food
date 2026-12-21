using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

/// <summary>The aggregate functions of migration 0380 as the application layer sees them (platform credential, no organization context).</summary>
internal sealed class LeituraAgregada(CrossTenantDatabase database) : ILeituraAgregada
{
    public async Task<IReadOnlyList<FilaDaOrganizacao>> FilasAsync(CancellationToken cancellationToken) =>
        [.. (await database.FilasDoOutboxAsync(cancellationToken)).Select(l => new FilaDaOrganizacao(l.OrganizacaoId, l.Pendentes, l.Falhas, l.MaisAntigaEm))];

    public async Task<IReadOnlyList<VerificacaoDaOrganizacaoLida>> VerificacoesAsync(CancellationToken cancellationToken) =>
        [.. (await database.VerificacaoDaAuditoriaAsync(cancellationToken)).Select(l => new VerificacaoDaOrganizacaoLida(l.OrganizacaoId, l.VerificadoEm, l.ViolacaoSequencia, l.ViolacaoTipo))];

    public async Task<IReadOnlyList<UsoDaOrganizacao>> UsoAsync(DateTimeOffset agora, int dias, CancellationToken cancellationToken) =>
        [.. (await database.UsoDasOrganizacoesAsync(agora, RegrasDoCockpit.Fuso, dias, cancellationToken)).Select(l =>
            new UsoDaOrganizacao(l.OrganizacaoId, l.Nome, l.SuspensaEm, l.EncerradaEm, l.CriadaEm, l.Unidades, l.Usuarios, l.UltimoAcesso, l.ComandasHoje, l.ComandasNoPeriodo))];

    public async Task<IReadOnlyList<ComandasDoDia>> ComandasPorDiaAsync(DateTimeOffset agora, int dias, CancellationToken cancellationToken) =>
        [.. (await database.ComandasPorDiaAsync(agora, RegrasDoCockpit.Fuso, dias, cancellationToken)).Select(l => new ComandasDoDia(l.OrganizacaoId, l.Dia, l.Comandas))];
}

internal sealed class ChaveRow
{
    public bool Valor { get; set; }

    public string Motivo { get; set; } = "";

    public DateTimeOffset Em { get; set; }

    public string Por { get; set; } = "";
}

/// <summary>The global switches (migration 0380), on the transaction of the platform unit of work in progress. Append-only: the current value is the newest row.</summary>
internal sealed class PostgresChavesGlobais : IChavesGlobais
{
    public async Task<ChaveGlobalVigente> ImpersonacaoDesligadaAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<ChaveRow>(
            $"""
            SELECT c.valor AS "Valor", c.motivo AS "Motivo", c.criada_em AS "Em", a.nome AS "Por"
              FROM plataforma_chaves_globais c JOIN plataforma_administradores a ON a.id = c.administrador_id
             WHERE c.chave = 'impersonacao-desligada' ORDER BY c.sequencia DESC LIMIT 1
            """).ToListAsync(cancellationToken);
        return linhas.Count == 0 ? new ChaveGlobalVigente(false, null, null, null) : new ChaveGlobalVigente(linhas[0].Valor, linhas[0].Motivo, linhas[0].Em, linhas[0].Por);
    }

    public async Task DefinirImpersonacaoDesligadaAsync(bool valor, string motivo, Guid administradorId, DateTimeOffset em, CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO plataforma_chaves_globais (chave, valor, motivo, administrador_id, criada_em) VALUES ('impersonacao-desligada', {valor}, {motivo}, {administradorId}, {em})",
            cancellationToken);
    }
}
