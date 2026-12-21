using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class PagamentoRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public long ValorCentavos { get; set; }

    public string Moeda { get; set; } = "";

    public DateOnly PagoEm { get; set; }

    public string Referencia { get; set; } = "";

    public string? Observacao { get; set; }

    public DateTimeOffset? PeriodoAntes { get; set; }

    public DateTimeOffset PeriodoDepois { get; set; }

    public Guid AdministradorId { get; set; }

    public DateTimeOffset RegistradoEm { get; set; }
}

internal sealed class AjusteRow
{
    public Guid Id { get; set; }

    public Guid OrganizacaoId { get; set; }

    public DateTimeOffset Vencimento { get; set; }

    public long PrecoCentavos { get; set; }

    public long ValorCentavos { get; set; }

    public int Percentual { get; set; }

    public string Motivo { get; set; } = "";

    public Guid AdministradorId { get; set; }

    public DateTimeOffset CriadoEm { get; set; }
}

/// <summary>
/// The MANUAL billing door (F4-0287, decision 4): the payment is recorded by the administrator and written with the renewed paid period by <c>plataforma_registrar_pagamento</c> (migration 0410), in one
/// transaction, on the platform credential. A provider replaces this class, not the service.
/// </summary>
internal sealed class CobrancaManual(CrossTenantDatabase database, IUnidadeDaPlataforma unidade) : IPortaDeCobranca
{
    public string Provedor => "manual";

    public Task<string> ConfirmarAsync(PagamentoConfirmado pagamento, AssinaturaDaOrganizacao nova, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pagamento);
        ArgumentNullException.ThrowIfNull(nova);
        return database.RegistrarPagamentoAsync(
            new PagamentoLinha(
                pagamento.Id,
                pagamento.OrganizacaoId,
                pagamento.Valor.Cents,
                pagamento.Valor.Currency,
                pagamento.PagoEm,
                pagamento.Referencia,
                pagamento.Observacao,
                pagamento.Antes.Estado,
                pagamento.Antes.PeriodoPagoAte,
                pagamento.AdministradorId,
                pagamento.RegistradoEm),
            new AssinaturaLinha(pagamento.OrganizacaoId, nova.Estado, nova.Modo, nova.Desde, nova.Motivo, nova.TesteFim, nova.PeriodoPagoAte, nova.ToleranciaDias, nova.ExcecaoAte, nova.LeituraAte, null),
            cancellationToken);
    }

    public Task<IReadOnlyList<PagamentoRegistrado>> RecentesAsync(int maximo, CancellationToken cancellationToken) =>
        unidade.ExecutarAsync<IReadOnlyList<PagamentoRegistrado>>(
            async ct =>
            {
                await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
                var linhas = await context.Database.SqlQuery<PagamentoRow>(
                    $"""
                    SELECT id AS "Id", organizacao_id AS "OrganizacaoId", valor_centavos AS "ValorCentavos", moeda AS "Moeda", pago_em AS "PagoEm", referencia AS "Referencia", observacao AS "Observacao",
                           periodo_antes AS "PeriodoAntes", periodo_depois AS "PeriodoDepois", administrador_id AS "AdministradorId", registrado_em AS "RegistradoEm"
                      FROM plataforma_pagamentos ORDER BY registrado_em DESC, id LIMIT {maximo}
                    """).ToListAsync(ct);
                return [.. linhas.Select(l => new PagamentoRegistrado(l.Id, l.OrganizacaoId, new Money(l.ValorCentavos, l.Moeda), l.PagoEm, l.Referencia, l.Observacao, l.PeriodoAntes, l.PeriodoDepois, l.AdministradorId, l.RegistradoEm))];
            },
            cancellationToken);
}

/// <summary>The adjustments on <c>plataforma_ajustes_de_cobranca</c>, on the transaction of the platform unit of work in progress (SELECT and INSERT only).</summary>
internal sealed class PostgresAjustesDeCobranca : IAjustesDeCobranca
{
    public async Task<IReadOnlyList<AjusteDeCobranca>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.SqlQuery<AjusteRow>(
            $"""
            SELECT id AS "Id", organizacao_id AS "OrganizacaoId", vencimento AS "Vencimento", preco_centavos AS "PrecoCentavos", valor_centavos AS "ValorCentavos", percentual AS "Percentual",
                   motivo AS "Motivo", administrador_id AS "AdministradorId", criado_em AS "CriadoEm"
              FROM plataforma_ajustes_de_cobranca
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new AjusteDeCobranca(l.Id, l.OrganizacaoId, l.Vencimento, l.PrecoCentavos, l.ValorCentavos, l.Percentual, l.Motivo, l.AdministradorId, l.CriadoEm))];
    }

    public async Task<bool> InserirAsync(AjusteDeCobranca ajuste, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ajuste);
        await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
        var linhas = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO plataforma_ajustes_de_cobranca (id, organizacao_id, vencimento, preco_centavos, valor_centavos, moeda, percentual, motivo, administrador_id, criado_em)
            VALUES ({ajuste.Id}, {ajuste.OrganizacaoId}, {ajuste.Vencimento}, {ajuste.PrecoEmCentavos}, {ajuste.ValorEmCentavos}, {CobrancaDaPlataforma.Moeda}, {ajuste.Percentual}, {ajuste.Motivo}, {ajuste.AdministradorId}, {ajuste.CriadoEm})
            ON CONFLICT (organizacao_id, vencimento) DO NOTHING
            """,
            cancellationToken);
        return linhas == 1;
    }
}
