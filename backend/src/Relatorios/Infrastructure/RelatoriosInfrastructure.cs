using System.Globalization;
using System.Text.Json;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Relatorios.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Flow4Tech.Relatorios.Infrastructure;

/// <summary>EF context of the read model (schema owned by <c>0227_relatorios_base_de_leitura.sql</c>). It maps no entity: every statement is SQL kept visible, from a tenant transaction.</summary>
internal sealed class RelatoriosDbContext(TenantTransaction transaction) : TenantDbContext(transaction);

internal sealed class LinhaDeMetodo
{
    public string Metodo { get; set; } = "";

    public int Pagamentos { get; set; }

    public int Estornos { get; set; }

    public long Aplicado { get; set; }

    public long Estornado { get; set; }

    public long Gorjeta { get; set; }
}

internal sealed class LinhaDeOperador
{
    public Guid OperadorId { get; set; }

    public int Pagamentos { get; set; }

    public int Estornos { get; set; }

    public long Aplicado { get; set; }

    public long Estornado { get; set; }

    public long Gorjeta { get; set; }
}

internal sealed class ContagemDeComandas
{
    public int Fechadas { get; set; }

    public int Canceladas { get; set; }
}

internal sealed class LinhaDoHistorico
{
    public Guid ComandaId { get; set; }

    public Guid UnidadeId { get; set; }

    public int Numero { get; set; }

    public string Estado { get; set; } = "";

    public DateOnly Dia { get; set; }

    public Guid? GarcomId { get; set; }

    public Guid? EncerradaPor { get; set; }

    public long? Total { get; set; }

    public DateTimeOffset? AbertaEm { get; set; }

    public DateTimeOffset? EncerradaEm { get; set; }

    public string Metodos { get; set; } = "";
}

internal sealed class LinhaDeTurno
{
    public Guid TurnoId { get; set; }

    public Guid OperadorId { get; set; }

    public DateOnly Dia { get; set; }

    public DateTimeOffset? AbertoEm { get; set; }

    public DateTimeOffset FechadoEm { get; set; }

    public long Fundo { get; set; }

    public long Esperado { get; set; }

    public long Contado { get; set; }

    public long Diferenca { get; set; }

    public string Situacao { get; set; } = "";

    public Guid? AprovadoPor { get; set; }

    public string? Motivo { get; set; }
}

internal sealed class LinhaDeCortesia
{
    public Guid ItemId { get; set; }

    public Guid ComandaId { get; set; }

    public DateOnly Dia { get; set; }

    public string Tipo { get; set; } = "";

    public string ProdutoNome { get; set; } = "";

    public int Quantidade { get; set; }

    public long Valor { get; set; }

    public string Motivo { get; set; } = "";

    public Guid ResponsavelId { get; set; }
}

internal sealed class LinhaDePerdaLida
{
    public Guid MovimentoId { get; set; }

    public DateOnly Dia { get; set; }

    public Guid InsumoId { get; set; }

    public decimal Quantidade { get; set; }

    public long Valor { get; set; }

    public string Motivo { get; set; } = "";

    public Guid ResponsavelId { get; set; }
}

internal sealed class TotalDeLinhas
{
    public int Linhas { get; set; }

    public long Valor { get; set; }
}

internal sealed class LinhaDeReceita
{
    public long Bruta { get; set; }

    public int Comandas { get; set; }

    public long Estornos { get; set; }

    public long Descontos { get; set; }
}

internal sealed class LinhaDeProdutoVendido
{
    public Guid ProdutoId { get; set; }

    public string ProdutoNome { get; set; } = "";

    public long Quantidade { get; set; }

    public long Receita { get; set; }

    public long Custo { get; set; }

    public bool Completo { get; set; }
}

internal sealed class LinhaDeGarcomLida
{
    public Guid? GarcomId { get; set; }

    public int Comandas { get; set; }

    public long Total { get; set; }

    public long Itens { get; set; }

    public long Receita { get; set; }
}

internal sealed class LinhaDeProdutoLida
{
    public Guid ProdutoId { get; set; }

    public string ProdutoNome { get; set; } = "";

    public long Quantidade { get; set; }

    public long Receita { get; set; }
}

internal sealed class LinhaDePicoLida
{
    public int DiaDaSemana { get; set; }

    public int? Hora { get; set; }

    public int Comandas { get; set; }

    public long Total { get; set; }
}

internal sealed class Contagem
{
    public int Total { get; set; }
}

/// <summary>
/// The read model on PostgreSQL. Reads touch ONLY the <c>relatorio_*</c> tables and the events of the outbox (never <c>comandas</c> or <c>pagamentos</c>), so a heavy report cannot contend with the salão, and run in a read-only
/// transaction with a timeout. RLS filters by organization; no query names it.
/// </summary>
public sealed class PostgresRelatoriosStore : IRelatoriosStore
{
    /// <summary>The most lines a list answers (the totals still cover the whole period).</summary>
    private const int LimiteDasLinhas = 1000;

    public async Task<IReadOnlyList<VendasPorMetodo>> VendasPorMetodoAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, dia, operador, metodo) = (filtro.UnidadeId, filtro.Dia, filtro.OperadorId, filtro.Metodo);
        var linhas = await context.Database.SqlQuery<LinhaDeMetodo>(
            $"""
            SELECT metodo AS "Metodo", SUM(pagamentos)::int AS "Pagamentos", SUM(estornos)::int AS "Estornos", SUM(aplicado_centavos)::bigint AS "Aplicado", SUM(estornado_centavos)::bigint AS "Estornado", SUM(gorjeta_centavos)::bigint AS "Gorjeta"
            FROM relatorio_vendas_dia
            WHERE unidade_id = {unidade} AND dia = {dia} AND ({operador}::uuid IS NULL OR operador_id = {operador}::uuid) AND ({metodo}::text IS NULL OR metodo = {metodo}::text)
            GROUP BY metodo ORDER BY metodo
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new VendasPorMetodo(l.Metodo, l.Pagamentos, l.Estornos, l.Aplicado, l.Estornado, l.Gorjeta))];
    }

    public async Task<IReadOnlyList<VendasPorOperador>> VendasPorOperadorAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, dia, operador, metodo) = (filtro.UnidadeId, filtro.Dia, filtro.OperadorId, filtro.Metodo);
        var linhas = await context.Database.SqlQuery<LinhaDeOperador>(
            $"""
            SELECT operador_id AS "OperadorId", SUM(pagamentos)::int AS "Pagamentos", SUM(estornos)::int AS "Estornos", SUM(aplicado_centavos)::bigint AS "Aplicado", SUM(estornado_centavos)::bigint AS "Estornado", SUM(gorjeta_centavos)::bigint AS "Gorjeta"
            FROM relatorio_vendas_dia
            WHERE unidade_id = {unidade} AND dia = {dia} AND ({operador}::uuid IS NULL OR operador_id = {operador}::uuid) AND ({metodo}::text IS NULL OR metodo = {metodo}::text)
            GROUP BY operador_id ORDER BY operador_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new VendasPorOperador(l.OperadorId, l.Pagamentos, l.Estornos, l.Aplicado, l.Estornado, l.Gorjeta))];
    }

    public async Task<(int Fechadas, int Canceladas)> ContarComandasAsync(Guid organizationId, FiltroDeVendas filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, dia, operador, metodo) = (filtro.UnidadeId, filtro.Dia, filtro.OperadorId, filtro.Metodo);
        var linhas = await context.Database.SqlQuery<ContagemDeComandas>(
            $"""
            SELECT (COUNT(*) FILTER (WHERE c.estado = 'fechada'))::int AS "Fechadas", (COUNT(*) FILTER (WHERE c.estado = 'cancelada'))::int AS "Canceladas"
            FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.dia = {dia}
              AND ({operador}::uuid IS NULL OR c.garcom_id = {operador}::uuid OR c.encerrada_por = {operador}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
            """).ToListAsync(cancellationToken);
        var linha = linhas.Single();
        return (linha.Fechadas, linha.Canceladas);
    }

    public async Task<PaginaDoHistorico> HistoricoAsync(Guid organizationId, FiltroDeHistorico filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, operador, metodo, estado, limite, deslocamento) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.OperadorId, filtro.Metodo, filtro.Estado, filtro.Limite, filtro.Deslocamento);
        var total = (await context.Database.SqlQuery<Contagem>(
            $"""
            SELECT COUNT(*)::int AS "Total" FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.dia BETWEEN {de} AND {ate} AND ({estado}::text IS NULL OR c.estado = {estado}::text)
              AND ({operador}::uuid IS NULL OR c.garcom_id = {operador}::uuid OR c.encerrada_por = {operador}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
            """).ToListAsync(cancellationToken)).Single().Total;
        var linhas = await context.Database.SqlQuery<LinhaDoHistorico>(
            $"""
            SELECT c.comanda_id AS "ComandaId", c.unidade_id AS "UnidadeId", c.numero AS "Numero", c.estado AS "Estado", c.dia AS "Dia", c.garcom_id AS "GarcomId", c.encerrada_por AS "EncerradaPor",
                   c.total_centavos AS "Total", c.aberta_em AS "AbertaEm", c.encerrada_em AS "EncerradaEm",
                   COALESCE((SELECT string_agg(DISTINCT p.metodo, ',' ORDER BY p.metodo) FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id), '') AS "Metodos"
            FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.dia BETWEEN {de} AND {ate} AND ({estado}::text IS NULL OR c.estado = {estado}::text)
              AND ({operador}::uuid IS NULL OR c.garcom_id = {operador}::uuid OR c.encerrada_por = {operador}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
            ORDER BY c.dia DESC, COALESCE(c.encerrada_em, c.aberta_em) DESC, c.comanda_id
            LIMIT {limite} OFFSET {deslocamento}
            """).ToListAsync(cancellationToken);
        return new PaginaDoHistorico(
            [.. linhas.Select(l => new ComandaDoHistorico(l.ComandaId, l.UnidadeId, l.Numero, l.Estado, l.Dia, l.GarcomId, l.EncerradaPor, l.Total, l.AbertaEm, l.EncerradaEm, l.Metodos.Length == 0 ? [] : l.Metodos.Split(',')))],
            total,
            OrigemDoPeriodo.Sem);
    }

    public async Task<IReadOnlyList<TurnoDeCaixa>> TurnosFechadosAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, pessoa) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.PessoaId);
        var linhas = await context.Database.SqlQuery<LinhaDeTurno>(
            $"""
            SELECT turno_id AS "TurnoId", operador_id AS "OperadorId", dia AS "Dia", aberto_em AS "AbertoEm", fechado_em AS "FechadoEm", COALESCE(fundo_centavos, 0) AS "Fundo",
                   esperado_centavos AS "Esperado", contado_centavos AS "Contado", diferenca_centavos AS "Diferenca", situacao AS "Situacao", aprovado_por AS "AprovadoPor", motivo_aprovacao AS "Motivo"
            FROM relatorio_turnos_caixa
            WHERE unidade_id = {unidade} AND fechado_em IS NOT NULL AND dia BETWEEN {de} AND {ate} AND ({pessoa}::uuid IS NULL OR operador_id = {pessoa}::uuid)
            ORDER BY fechado_em, turno_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new TurnoDeCaixa(l.TurnoId, l.OperadorId, l.Dia, l.AbertoEm, l.FechadoEm, l.Fundo, l.Esperado, l.Contado, l.Diferenca, l.Situacao, l.AprovadoPor, l.Motivo))];
    }

    public async Task<(TotaisDeCortesias Totais, IReadOnlyList<CortesiaDoRelatorio> Linhas)> CortesiasAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, pessoa, limite) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.PessoaId, LimiteDasLinhas);
        var totais = (await context.Database.SqlQuery<TotalDeLinhas>(
            $"""
            SELECT COUNT(*)::int AS "Linhas", COALESCE(SUM(valor_centavos), 0)::bigint AS "Valor" FROM relatorio_cortesias
            WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND NOT cancelada AND ({pessoa}::uuid IS NULL OR responsavel_id = {pessoa}::uuid)
            """).ToListAsync(cancellationToken)).Single();
        var linhas = await context.Database.SqlQuery<LinhaDeCortesia>(
            $"""
            SELECT item_id AS "ItemId", comanda_id AS "ComandaId", dia AS "Dia", tipo AS "Tipo", produto_nome AS "ProdutoNome", quantidade AS "Quantidade", valor_centavos AS "Valor", motivo AS "Motivo", responsavel_id AS "ResponsavelId"
            FROM relatorio_cortesias
            WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND NOT cancelada AND ({pessoa}::uuid IS NULL OR responsavel_id = {pessoa}::uuid)
            ORDER BY dia DESC, ocorrido_em DESC, item_id LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return (new TotaisDeCortesias(totais.Linhas, totais.Valor), [.. linhas.Select(l => new CortesiaDoRelatorio(l.ItemId, l.ComandaId, l.Dia, l.Tipo, l.ProdutoNome, l.Quantidade, l.Valor, l.Motivo, l.ResponsavelId))]);
    }

    public async Task<(TotaisDePerdas Totais, IReadOnlyList<LinhaDePerda> Linhas)> PerdasAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, pessoa, limite) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.PessoaId, LimiteDasLinhas);
        var totais = (await context.Database.SqlQuery<TotalDeLinhas>(
            $"""
            SELECT COUNT(*)::int AS "Linhas", COALESCE(SUM(valor_centavos), 0)::bigint AS "Valor" FROM relatorio_perdas
            WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND NOT estornada AND ({pessoa}::uuid IS NULL OR responsavel_id = {pessoa}::uuid)
            """).ToListAsync(cancellationToken)).Single();
        var linhas = await context.Database.SqlQuery<LinhaDePerdaLida>(
            $"""
            SELECT movimento_id AS "MovimentoId", dia AS "Dia", insumo_id AS "InsumoId", quantidade AS "Quantidade", valor_centavos AS "Valor", motivo AS "Motivo", responsavel_id AS "ResponsavelId"
            FROM relatorio_perdas
            WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND NOT estornada AND ({pessoa}::uuid IS NULL OR responsavel_id = {pessoa}::uuid)
            ORDER BY dia DESC, ocorrido_em DESC, movimento_id LIMIT {limite}
            """).ToListAsync(cancellationToken);
        return (new TotaisDePerdas(totais.Linhas, totais.Valor), [.. linhas.Select(l => new LinhaDePerda(l.MovimentoId, l.Dia, l.InsumoId, l.Quantidade, l.Valor, l.Motivo, l.ResponsavelId))]);
    }

    public async Task<IReadOnlyList<LinhaDeCmv>> CmvAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate) = (filtro.UnidadeId, filtro.De, filtro.Ate);
        var linhas = await context.Database.SqlQuery<LinhaDeProdutoVendido>(
            $"""
            SELECT produto_id AS "ProdutoId", MAX(produto_nome) AS "ProdutoNome", SUM(quantidade)::bigint AS "Quantidade", SUM(receita_centavos)::bigint AS "Receita",
                   COALESCE(SUM(custo_centavos), 0)::bigint AS "Custo", BOOL_AND(custo_centavos IS NOT NULL AND custo_completo) AS "Completo"
            FROM relatorio_itens_vendidos
            WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND tipo = 'normal'
            GROUP BY produto_id ORDER BY SUM(receita_centavos) DESC, MAX(produto_nome), produto_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new LinhaDeCmv(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.Receita, l.Custo, l.Completo))];
    }

    public async Task<IReadOnlyList<LinhaDeGarcom>> VendasPorGarcomAsync(Guid organizationId, FiltroDeVendasDoPeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, garcom, metodo, produtos) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.GarcomId, filtro.Metodo, filtro.ProdutoIds?.ToArray());
        var linhas = await context.Database.SqlQuery<LinhaDeGarcomLida>(
            $"""
            SELECT c.garcom_id AS "GarcomId", COUNT(*)::int AS "Comandas", COALESCE(SUM(c.total_centavos), 0)::bigint AS "Total",
                   COALESCE(SUM(it.quantidade), 0)::bigint AS "Itens", COALESCE(SUM(it.receita), 0)::bigint AS "Receita"
            FROM relatorio_comandas c
            LEFT JOIN LATERAL (
              SELECT SUM(i.quantidade) AS quantidade, SUM(i.receita_centavos) AS receita FROM relatorio_itens_vendidos i
              WHERE i.comanda_id = c.comanda_id AND i.tipo = 'normal' AND ({produtos}::uuid[] IS NULL OR i.produto_id = ANY({produtos}::uuid[]))
            ) it ON true
            WHERE c.unidade_id = {unidade} AND c.estado = 'fechada' AND c.dia BETWEEN {de} AND {ate}
              AND ({garcom}::uuid IS NULL OR c.garcom_id = {garcom}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
              AND ({produtos}::uuid[] IS NULL OR it.quantidade IS NOT NULL)
            GROUP BY c.garcom_id ORDER BY SUM(c.total_centavos) DESC, c.garcom_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new LinhaDeGarcom(l.GarcomId, l.Comandas, l.Total, l.Itens, l.Receita))];
    }

    public async Task<IReadOnlyList<LinhaDeProduto>> VendasPorProdutoAsync(Guid organizationId, FiltroDeVendasDoPeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, garcom, metodo, produtos) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.GarcomId, filtro.Metodo, filtro.ProdutoIds?.ToArray());
        var linhas = await context.Database.SqlQuery<LinhaDeProdutoLida>(
            $"""
            SELECT i.produto_id AS "ProdutoId", MAX(i.produto_nome) AS "ProdutoNome", SUM(i.quantidade)::bigint AS "Quantidade", SUM(i.receita_centavos)::bigint AS "Receita"
            FROM relatorio_itens_vendidos i
            LEFT JOIN relatorio_comandas c ON c.comanda_id = i.comanda_id
            WHERE i.unidade_id = {unidade} AND i.dia BETWEEN {de} AND {ate} AND i.tipo = 'normal'
              AND ({produtos}::uuid[] IS NULL OR i.produto_id = ANY({produtos}::uuid[]))
              AND ({garcom}::uuid IS NULL OR c.garcom_id = {garcom}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = i.comanda_id AND p.metodo = {metodo}::text))
            GROUP BY i.produto_id
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new LinhaDeProduto(l.ProdutoId, l.ProdutoNome, l.Quantidade, l.Receita))];
    }

    public async Task<IReadOnlyList<LinhaDePico>> PicoAsync(Guid organizationId, FiltroDeVendasDoPeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate, garcom, metodo, produtos) = (filtro.UnidadeId, filtro.De, filtro.Ate, filtro.GarcomId, filtro.Metodo, filtro.ProdutoIds?.ToArray());
        var linhas = await context.Database.SqlQuery<LinhaDePicoLida>(
            $"""
            SELECT EXTRACT(dow FROM c.dia)::int AS "DiaDaSemana", c.hora_local::int AS "Hora", COUNT(*)::int AS "Comandas", COALESCE(SUM(c.total_centavos), 0)::bigint AS "Total"
            FROM relatorio_comandas c
            WHERE c.unidade_id = {unidade} AND c.estado = 'fechada' AND c.dia BETWEEN {de} AND {ate}
              AND ({garcom}::uuid IS NULL OR c.garcom_id = {garcom}::uuid)
              AND ({metodo}::text IS NULL OR EXISTS (SELECT 1 FROM relatorio_pagamentos p WHERE p.comanda_id = c.comanda_id AND p.metodo = {metodo}::text))
              AND ({produtos}::uuid[] IS NULL OR EXISTS (SELECT 1 FROM relatorio_itens_vendidos i WHERE i.comanda_id = c.comanda_id AND i.tipo = 'normal' AND i.produto_id = ANY({produtos}::uuid[])))
            GROUP BY EXTRACT(dow FROM c.dia), c.hora_local
            ORDER BY 1, 2
            """).ToListAsync(cancellationToken);
        return [.. linhas.Select(l => new LinhaDePico(l.DiaDaSemana, l.Hora, l.Comandas, l.Total))];
    }

    public async Task<ReceitaDoPeriodo> ReceitaAsync(Guid organizationId, FiltroDePeriodo filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await using var context = await SomenteLeituraAsync(organizationId, cancellationToken);
        var (unidade, de, ate) = (filtro.UnidadeId, filtro.De, filtro.Ate);
        var linha = await context.Database.SqlQuery<LinhaDeReceita>(
            $"""
            SELECT (SELECT COALESCE(SUM(total_centavos), 0) FROM relatorio_comandas WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND estado = 'fechada')::bigint AS "Bruta",
                   (SELECT COUNT(*) FROM relatorio_comandas WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND estado = 'fechada')::int AS "Comandas",
                   (SELECT COALESCE(SUM(desconto_centavos), 0) FROM relatorio_comandas WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate} AND estado = 'fechada')::bigint AS "Descontos",
                   (SELECT COALESCE(SUM(estornado_centavos), 0) FROM relatorio_vendas_dia WHERE unidade_id = {unidade} AND dia BETWEEN {de} AND {ate})::bigint AS "Estornos"
            """).SingleAsync(cancellationToken);
        return new ReceitaDoPeriodo(linha.Bruta, linha.Comandas, linha.Estornos, linha.Descontos);
    }

    private static async Task<RelatoriosDbContext> SomenteLeituraAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var context = new RelatoriosDbContext(TenantUnitOfWork.Require(organizationId));
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL transaction_read_only = on", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"SET LOCAL statement_timeout = '15s'", cancellationToken);
        return context;
    }
}

internal sealed class EventoLido
{
    public Guid Id { get; set; }

    public string Tipo { get; set; } = "";

    public string Payload { get; set; } = "";

    public DateTimeOffset OcorridoEm { get; set; }
}

internal sealed class PagamentoConhecido
{
    public Guid ComandaId { get; set; }

    public string Metodo { get; set; } = "";
}

/// <summary>
/// Turns an event into rows of the read model, in the transaction it is given. Every event lands on the operating day (of its unit) in which it OCCURRED, so a refund of yesterday's payment is today's
/// figure and a past day never moves. Used by the live consumers and by the rebuild, so both produce the same rows.
/// </summary>
internal sealed class ProjetorDeRelatorios(IDiaDoRelatorio dias, IHoraLocalDaUnidade horas)
{
    public static readonly string[] Tipos =
    [
        ComandaAberta.Type, ComandaFechada.Type, ComandaCancelada.Type, PagamentoRegistrado.Type, PagamentoEstornado.Type,
        CaixaAberto.Type, CaixaFechado.Type, CaixaDiferencaAprovada.Type,
        ItemCortesia.Type, ItemBrinde.Type, ItemCancelado.Type, ComandaItensVendidos.Type,
        EstoqueMovimentado.Type,
    ];

    /// <summary>Of the stock movements only the losses and the reversals matter here; the rebuild skips the others in SQL so it counts only events it applies.</summary>
    public static readonly string[] TiposDeMovimentoDoRelatorio = [TiposDeMovimento.SaidaPerda, TiposDeMovimento.Estorno];

    /// <summary>Lock key of the organization's read model: consumers take it shared, the rebuild takes it exclusive, so a rebuild never interleaves with an event being applied.</summary>
    public static string Chave(Guid organizationId) => string.Create(CultureInfo.InvariantCulture, $"relatorios:{organizationId:N}");

    /// <summary>
    /// Applies one event. A refund whose payment is not in the read model is a retry in live delivery (the payment event may still be on its way: it throws) but, on a <paramref name="reconstrucao"/>,
    /// where every event is already there, it is an orphan: it is skipped and false is returned, so one bad event never aborts the rebuild.
    /// </summary>
    public async Task<bool> AplicarAsync(TenantTransaction transaction, OutboxMessage message, Dictionary<(Guid Unidade, DateTimeOffset Minuto), DateOnly>? memoria, bool reconstrucao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await using var context = new RelatoriosDbContext(transaction);
        var org = message.Organization.OrganizationId;
        var quando = message.OccurredAt;
        switch (message.EventType)
        {
            case ComandaAberta.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaAberta>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, garcom_id, aberta_em)
                        VALUES ({org}, {e.ComandaId}, {e.UnidadeId}, {e.Numero}, 'aberta', {dia}, {e.GarcomId}, {quando})
                        ON CONFLICT (organizacao_id, comanda_id) DO UPDATE SET numero = EXCLUDED.numero, garcom_id = EXCLUDED.garcom_id, aberta_em = EXCLUDED.aberta_em
                        """,
                        cancellationToken);
                    break;
                }

            case ComandaFechada.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaFechada>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    var hora = (short)(await horas.LocalAsync(new OrganizationContext(org, e.UnidadeId), quando, cancellationToken)).Hour;
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, encerrada_por, total_centavos, encerrada_em, hora_local, desconto_centavos, taxa_servico_centavos)
                        VALUES ({org}, {e.ComandaId}, {e.UnidadeId}, {e.Numero}, 'fechada', {dia}, {e.FechadaPor}, {e.TotalCentavos}, {quando}, {hora}, {e.DescontoCentavos}, {e.TaxaServicoCentavos})
                        ON CONFLICT (organizacao_id, comanda_id) DO UPDATE SET estado = 'fechada', dia = EXCLUDED.dia, encerrada_por = EXCLUDED.encerrada_por, total_centavos = EXCLUDED.total_centavos, encerrada_em = EXCLUDED.encerrada_em, hora_local = EXCLUDED.hora_local,
                                                                             desconto_centavos = EXCLUDED.desconto_centavos, taxa_servico_centavos = EXCLUDED.taxa_servico_centavos
                        """,
                        cancellationToken);
                    break;
                }

            case ComandaCancelada.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaCancelada>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_comandas (organizacao_id, comanda_id, unidade_id, numero, estado, dia, encerrada_por, encerrada_em)
                        VALUES ({org}, {e.ComandaId}, {e.UnidadeId}, {e.Numero}, 'cancelada', {dia}, {e.CanceladaPor}, {quando})
                        ON CONFLICT (organizacao_id, comanda_id) DO UPDATE SET estado = 'cancelada', dia = EXCLUDED.dia, encerrada_por = EXCLUDED.encerrada_por, encerrada_em = EXCLUDED.encerrada_em
                        """,
                        cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync($"UPDATE relatorio_cortesias SET cancelada = true WHERE comanda_id = {e.ComandaId}", cancellationToken);
                    break;
                }

            case PagamentoRegistrado.Type:
                {
                    var e = JsonSerializer.Deserialize<PagamentoRegistrado>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"INSERT INTO relatorio_pagamentos (organizacao_id, pagamento_id, comanda_id, unidade_id, metodo) VALUES ({org}, {e.PagamentoId}, {e.ComandaId}, {e.UnidadeId}, {e.Metodo}) ON CONFLICT DO NOTHING",
                        cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, pagamentos, aplicado_centavos, gorjeta_centavos)
                        VALUES ({org}, {e.UnidadeId}, {dia}, {e.OperadorId}, {e.Metodo}, 1, {e.AplicadoCentavos}, {e.GorjetaCentavos})
                        ON CONFLICT (organizacao_id, unidade_id, dia, operador_id, metodo)
                        DO UPDATE SET pagamentos = relatorio_vendas_dia.pagamentos + 1, aplicado_centavos = relatorio_vendas_dia.aplicado_centavos + EXCLUDED.aplicado_centavos, gorjeta_centavos = relatorio_vendas_dia.gorjeta_centavos + EXCLUDED.gorjeta_centavos
                        """,
                        cancellationToken);
                    break;
                }

            case PagamentoEstornado.Type:
                {
                    var e = JsonSerializer.Deserialize<PagamentoEstornado>(message.Payload)!;
                    var pagamento = e.PagamentoId;
                    var conhecido = (await context.Database.SqlQuery<PagamentoConhecido>($"SELECT comanda_id AS \"ComandaId\", metodo AS \"Metodo\" FROM relatorio_pagamentos WHERE pagamento_id = {pagamento}").ToListAsync(cancellationToken)).SingleOrDefault();
                    if (conhecido is null)
                    {
                        return reconstrucao ? false : throw new InvalidOperationException("The refund arrived before the payment it refunds; the delivery is retried.");
                    }

                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    var devolvido = -e.ValorCentavos;
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_vendas_dia (organizacao_id, unidade_id, dia, operador_id, metodo, estornos, estornado_centavos)
                        VALUES ({org}, {e.UnidadeId}, {dia}, {e.OperadorId}, {conhecido.Metodo}, 1, {devolvido})
                        ON CONFLICT (organizacao_id, unidade_id, dia, operador_id, metodo)
                        DO UPDATE SET estornos = relatorio_vendas_dia.estornos + 1, estornado_centavos = relatorio_vendas_dia.estornado_centavos + EXCLUDED.estornado_centavos
                        """,
                        cancellationToken);
                    break;
                }

            case CaixaAberto.Type:
                {
                    var e = JsonSerializer.Deserialize<CaixaAberto>(message.Payload)!;
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_turnos_caixa (organizacao_id, turno_id, unidade_id, operador_id, aberto_em, fundo_centavos)
                        VALUES ({org}, {e.TurnoId}, {e.UnidadeId}, {e.OperadorId}, {quando}, {e.FundoCentavos})
                        ON CONFLICT (organizacao_id, turno_id) DO UPDATE SET aberto_em = EXCLUDED.aberto_em, fundo_centavos = EXCLUDED.fundo_centavos
                        """,
                        cancellationToken);
                    break;
                }

            case CaixaFechado.Type:
                {
                    var e = JsonSerializer.Deserialize<CaixaFechado>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_turnos_caixa (organizacao_id, turno_id, unidade_id, operador_id, dia, fechado_em, esperado_centavos, contado_centavos, diferenca_centavos, situacao)
                        VALUES ({org}, {e.TurnoId}, {e.UnidadeId}, {e.OperadorId}, {dia}, {quando}, {e.EsperadoCentavos}, {e.ContadoCentavos}, {e.DiferencaCentavos}, {e.Situacao})
                        ON CONFLICT (organizacao_id, turno_id) DO UPDATE SET dia = EXCLUDED.dia, fechado_em = EXCLUDED.fechado_em, esperado_centavos = EXCLUDED.esperado_centavos,
                          contado_centavos = EXCLUDED.contado_centavos, diferenca_centavos = EXCLUDED.diferenca_centavos, situacao = EXCLUDED.situacao
                        """,
                        cancellationToken);
                    break;
                }

            case CaixaDiferencaAprovada.Type:
                {
                    var e = JsonSerializer.Deserialize<CaixaDiferencaAprovada>(message.Payload)!;
                    var linhas = await context.Database.ExecuteSqlAsync(
                        $"UPDATE relatorio_turnos_caixa SET aprovado_por = {e.AprovadorId}, motivo_aprovacao = {e.Motivo}, situacao = 'aprovada' WHERE turno_id = {e.TurnoId} AND fechado_em IS NOT NULL",
                        cancellationToken);
                    if (linhas == 0)
                    {
                        return reconstrucao ? false : throw new InvalidOperationException("The approval arrived before the closing it approves; the delivery is retried.");
                    }

                    break;
                }

            case ItemCortesia.Type:
                {
                    var e = JsonSerializer.Deserialize<ItemCortesia>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_cortesias (organizacao_id, item_id, comanda_id, unidade_id, dia, ocorrido_em, tipo, produto_id, produto_nome, quantidade, valor_centavos, motivo, responsavel_id)
                        VALUES ({org}, {e.ItemId}, {e.ComandaId}, {e.UnidadeId}, {dia}, {quando}, 'cortesia', {e.ProdutoId}, {e.ProdutoNome}, {e.Quantidade}, {e.ValorDeTabelaCentavos}, {e.Motivo}, {e.DadaPor})
                        ON CONFLICT DO NOTHING
                        """,
                        cancellationToken);
                    break;
                }

            case ItemBrinde.Type:
                {
                    var e = JsonSerializer.Deserialize<ItemBrinde>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    _ = await context.Database.ExecuteSqlAsync(
                        $"""
                        INSERT INTO relatorio_cortesias (organizacao_id, item_id, comanda_id, unidade_id, dia, ocorrido_em, tipo, produto_id, produto_nome, quantidade, valor_centavos, motivo, responsavel_id)
                        VALUES ({org}, {e.ItemId}, {e.ComandaId}, {e.UnidadeId}, {dia}, {quando}, 'brinde', {e.ProdutoId}, {e.ProdutoNome}, {e.Quantidade}, {e.ValorDeTabelaCentavos}, {e.Motivo}, {e.DadoPor})
                        ON CONFLICT DO NOTHING
                        """,
                        cancellationToken);
                    break;
                }

            case ItemCancelado.Type:
                {
                    // Most cancelled items are plain lines, not courtesies: no row to mark is the normal case, never an error.
                    var e = JsonSerializer.Deserialize<ItemCancelado>(message.Payload)!;
                    _ = await context.Database.ExecuteSqlAsync($"UPDATE relatorio_cortesias SET cancelada = true WHERE item_id = {e.ItemId}", cancellationToken);
                    break;
                }

            case ComandaItensVendidos.Type:
                {
                    var e = JsonSerializer.Deserialize<ComandaItensVendidos>(message.Payload)!;
                    var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                    foreach (var item in e.Itens)
                    {
                        _ = await context.Database.ExecuteSqlAsync(
                            $"""
                            INSERT INTO relatorio_itens_vendidos (organizacao_id, item_id, comanda_id, unidade_id, dia, produto_id, produto_nome, tipo, quantidade, receita_centavos, custo_centavos, custo_completo)
                            VALUES ({org}, {item.ItemId}, {e.ComandaId}, {e.UnidadeId}, {dia}, {item.ProdutoId}, {item.ProdutoNome}, {item.Tipo}, {item.Quantidade}, {item.ReceitaCentavos}, {item.CustoCentavos}, {item.CustoCompleto})
                            ON CONFLICT DO NOTHING
                            """,
                            cancellationToken);
                    }

                    break;
                }

            case EstoqueMovimentado.Type:
                {
                    var e = JsonSerializer.Deserialize<EstoqueMovimentado>(message.Payload)!;
                    if (e.Tipo == TiposDeMovimento.SaidaPerda)
                    {
                        var dia = await DiaAsync(org, e.UnidadeId, quando, memoria, cancellationToken);
                        var quantidade = Math.Abs(e.Quantidade);
                        var valor = Math.Abs(e.ValorCentavos);
                        _ = await context.Database.ExecuteSqlAsync(
                            $"""
                            INSERT INTO relatorio_perdas (organizacao_id, movimento_id, unidade_id, dia, ocorrido_em, insumo_id, quantidade, valor_centavos, motivo, responsavel_id)
                            VALUES ({org}, {e.MovimentoId}, {e.UnidadeId}, {dia}, {quando}, {e.InsumoId}, {quantidade}, {valor}, {e.Motivo}, {e.UsuarioId ?? Guid.Empty})
                            ON CONFLICT DO NOTHING
                            """,
                            cancellationToken);
                    }
                    else if (e.Tipo == TiposDeMovimento.Estorno && e.EstornaId is { } original)
                    {
                        _ = await context.Database.ExecuteSqlAsync($"UPDATE relatorio_perdas SET estornada = true WHERE movimento_id = {original}", cancellationToken);
                    }

                    break;
                }

            default:
                throw new InvalidOperationException($"The read model does not consume '{message.EventType}'.");
        }

        return true;
    }

    private async Task<DateOnly> DiaAsync(Guid organizationId, Guid unidadeId, DateTimeOffset quando, Dictionary<(Guid Unidade, DateTimeOffset Minuto), DateOnly>? memoria, CancellationToken cancellationToken)
    {
        // The rollover is a time of day with minute resolution, so every instant of one minute is on the same operating day.
        var minuto = new DateTimeOffset(quando.Year, quando.Month, quando.Day, quando.Hour, quando.Minute, 0, quando.Offset);
        if (memoria is not null && memoria.TryGetValue((unidadeId, minuto), out var guardado))
        {
            return guardado;
        }

        var dia = await dias.DoInstanteAsync(new OrganizationContext(organizationId, unidadeId), quando, cancellationToken);
        memoria?.Add((unidadeId, minuto), dia);
        return dia;
    }
}

/// <summary>One consumer per event type. Order matters inside the delivery transaction: the shared lock of the organization first (a rebuild holds it exclusively), then the inbox mark, then the effect.</summary>
internal sealed class ConsumidorDeRelatorio(string eventType, ProjetorDeRelatorios projetor, IProcessedEventStore inbox) : IOutboxConsumer
{
    public string Name => NomeDoConsumidor(eventType);

    public string EventType => eventType;

    public static string NomeDoConsumidor(string tipo) => "relatorios." + tipo;

    public async Task HandleAsync(OutboxMessage message, TenantTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await using (var context = new RelatoriosDbContext(transaction))
        {
            var chave = ProjetorDeRelatorios.Chave(message.Organization.OrganizationId);
            _ = await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({chave}, 0))", cancellationToken);
        }

        if (await inbox.TryMarkAsync(Name, message, transaction, cancellationToken))
        {
            _ = await projetor.AplicarAsync(transaction, message, null, false, cancellationToken);
        }
    }
}

/// <summary>
/// Rebuilds the read model of the organization: under the exclusive lock, empties the three tables and replays every relevant event of <c>outbox_eventos</c> in the order it happened. The replayed events are
/// marked as consumed in the inbox, so the live consumers never apply them a second time. Runs in the unit of work in progress.
/// </summary>
internal sealed class ReconstrutorDeRelatorios(ProjetorDeRelatorios projetor, IProcessedEventStore inbox, ITechnicalLog log) : IReconstrutorDeRelatorios
{
    private const int Lote = 500;

    public async Task<ResultadoDaReconstrucao> ReconstruirAsync(OrganizationContext organization, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        var transaction = TenantUnitOfWork.Require(organization.OrganizationId);
        await using (var context = new RelatoriosDbContext(transaction))
        {
            var chave = ProjetorDeRelatorios.Chave(organization.OrganizationId);
            _ = await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);

            // A month that was archived (F4-0318) has its aggregates frozen and its events gone from the database: replaying would erase its days and not bring them back, so the rebuild refuses before touching anything.
            if ((await context.Database.SqlQuery<bool>($"""SELECT EXISTS (SELECT 1 FROM relatorio_mes WHERE congelado) AS "Value" """).ToListAsync(cancellationToken)).Single())
            {
                return new ResultadoDaReconstrucao(0, 0, true);
            }

            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_vendas_dia", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_pagamentos", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_comandas", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_turnos_caixa", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_cortesias", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_perdas", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM relatorio_itens_vendidos", cancellationToken);
        }

        var memoria = new Dictionary<(Guid Unidade, DateTimeOffset Minuto), DateOnly>();
        var tipos = ProjetorDeRelatorios.Tipos;
        var movimentos = ProjetorDeRelatorios.TiposDeMovimentoDoRelatorio;
        var (ultimoEm, ultimoId) = (DateTimeOffset.UnixEpoch, Guid.Empty);
        var (total, ignorados) = (0, 0);
        while (true)
        {
            List<EventoLido> lote;
            await using (var context = new RelatoriosDbContext(transaction))
            {
                lote = await context.Database.SqlQuery<EventoLido>(
                    $"""
                    SELECT id AS "Id", tipo AS "Tipo", payload::text AS "Payload", ocorrido_em AS "OcorridoEm" FROM outbox_eventos
                    WHERE tipo = ANY({tipos}) AND (tipo <> {EstoqueMovimentado.Type} OR payload->>'Tipo' = ANY({movimentos})) AND (ocorrido_em, id) > ({ultimoEm}, {ultimoId})
                    ORDER BY ocorrido_em, id LIMIT {Lote}
                    """).ToListAsync(cancellationToken);
            }

            foreach (var evento in lote)
            {
                var mensagem = new OutboxMessage(evento.Id, organization, evento.Tipo, evento.Payload, evento.OcorridoEm, 0);
                _ = await inbox.TryMarkAsync(ConsumidorDeRelatorio.NomeDoConsumidor(evento.Tipo), mensagem, transaction, cancellationToken);
                if (await projetor.AplicarAsync(transaction, mensagem, memoria, true, cancellationToken))
                {
                    total++;
                }
                else
                {
                    ignorados++;
                    log.Write(LogSeverity.Warning, "relatorios.evento-orfao-ignorado", new Dictionary<string, object?>(StringComparer.Ordinal) { ["EventoId"] = evento.Id, ["OrganizacaoId"] = organization.OrganizationId, ["Tipo"] = evento.Tipo });
                }
            }

            if (lote.Count < Lote)
            {
                return new ResultadoDaReconstrucao(total, ignorados);
            }

            (ultimoEm, ultimoId) = (lote[^1].OcorridoEm, lote[^1].Id);
        }
    }
}

public static class RelatoriosServiceCollectionExtensions
{
    /// <summary>
    /// Registers the reports module (read model, consumers, service). Needs <c>AddTenantData</c>, <c>AddAuditoria</c>, <c>AddOutboxWorker</c>, <c>IClock</c>, and an
    /// <see cref="IDiaDoRelatorio"/> (adapted in the host).
    /// </summary>
    /// <summary><paramref name="resumoDoDia"/> is read when the host starts: how often the daily summary round runs; null leaves it off (F4-0236).</summary>
    public static IServiceCollection AddRelatorios(this IServiceCollection services, Func<IServiceProvider, TimeSpan?>? resumoDoDia = null, Func<IServiceProvider, TimeSpan?>? agregados = null, Func<IServiceProvider, TimeSpan?>? pacotes = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IProcessedEventStore, DatabaseProcessedEventStore>();
        services.AddSingleton<IRelatoriosStore, PostgresRelatoriosStore>();
        services.AddSingleton<IHistoricoLegadoStore, PostgresHistoricoLegadoStore>();
        services.AddSingleton<ImportadorDoHistoricoLegado>();
        services.AddSingleton<ConsultaDasImportacoesDoHistorico>();
        services.AddSingleton<ProjetorDeRelatorios>();
        services.AddSingleton<IReconstrutorDeRelatorios, ReconstrutorDeRelatorios>();
        services.AddSingleton<GestaoDeRelatorios>();
        services.AddSingleton<SimuladorDePrecos>();
        services.AddSingleton<GestaoDosTemposDaCozinha>();
        services.AddSingleton<IVendasDaJanelaStore, PostgresVendasDaJanelaStore>();
        services.AddSingleton<JanelasDeVenda>();
        services.AddSingleton<GestaoDoResultadoDoEvento>();
        services.AddSingleton<GestaoDoRankingDeEventos>();
        services.AddSingleton<ExportacaoDeVendasDoPeriodo>();
        services.TryAddSingleton<OpcoesDeExportacao>();
        services.AddSingleton<IListaExportavel, ContasAPagarExportaveis>();
        services.AddSingleton<ExportacaoDeLista>();
        services.AddSingleton<IDashboardStore, PostgresDashboardStore>();
        services.AddSingleton<GestaoDoDashboard>();
        services.AddSingleton<IPainelAoVivoStore, PostgresPainelAoVivoStore>();
        services.TryAddSingleton(new PainelAoVivoOptions());
        services.AddSingleton<GestaoDoPainelAoVivo>();
        services.AddSingleton<IResumoDoDiaStore, PostgresResumoDoDiaStore>();
        services.TryAddSingleton<SalesUnitsDatabase>();
        services.AddSingleton<IUnidadesDoResumo, UnidadesDoResumoDoDia>();
        services.AddSingleton<GestaoDoResumoDoDia>();
        services.AddSingleton<GeradorDoResumoDoDia>();
        services.AddHostedService(provider => new RodadaEmSegundoPlano(
            () => provider.GetRequiredService<GeradorDoResumoDoDia>().RodarAsync,
            "resumo-do-dia",
            provider.GetRequiredService<ITechnicalLog>(),
            () => resumoDoDia?.Invoke(provider),
            provider.EmRepouso));
        services.AddSingleton<IAgregadosStore, PostgresAgregadosStore>();
        services.AddSingleton<GestaoDeAgregadosMensais>();
        services.AddHostedService(provider => new RodadaEmSegundoPlano(
            () => provider.GetRequiredService<GestaoDeAgregadosMensais>().RodarAsync,
            "agregados-mensais",
            provider.GetRequiredService<ITechnicalLog>(),
            () => agregados?.Invoke(provider),
            provider.EmRepouso));
        // The accountant package (F4-0316): the round prepares the requested ZIPs and removes the expired ones. Without the cold layer (host adapter) nothing can be requested.
        services.TryAddSingleton<IArquivoDoPacote, ArquivoDoPacoteIndisponivel>();
        services.AddSingleton<IPacotesStore, PostgresPacotesStore>();
        services.AddSingleton<GestaoDoPacoteDoContador>();
        services.AddHostedService(provider => new RodadaEmSegundoPlano(
            () => provider.GetRequiredService<GestaoDoPacoteDoContador>().RodarAsync,
            "pacote-do-contador",
            provider.GetRequiredService<ITechnicalLog>(),
            () => pacotes?.Invoke(provider),
            provider.EmRepouso));
        foreach (var tipo in ProjetorDeRelatorios.Tipos)
        {
            services.AddSingleton<IOutboxConsumer>(provider => new ConsumidorDeRelatorio(tipo, provider.GetRequiredService<ProjetorDeRelatorios>(), provider.GetRequiredService<IProcessedEventStore>()));
        }

        return services;
    }
}

/// <summary>No cold layer configured: the package cannot be kept, so it cannot be asked for.</summary>
internal sealed class ArquivoDoPacoteIndisponivel : IArquivoDoPacote
{
    public bool Disponivel => false;

    public Task GravarAsync(Guid organizationId, string chave, byte[] conteudo, CancellationToken cancellationToken) => throw new InvalidOperationException("The cold layer is not configured.");

    public Task<byte[]?> LerAsync(Guid organizationId, string chave, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);

    public Task ApagarAsync(string chave, CancellationToken cancellationToken) => Task.CompletedTask;
}
