using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>What was sold in a window. <paramref name="Produtos"/> null = the comandas left the database before it was ever frozen. <paramref name="Final"/>: the window ended and none of its comandas is open.</summary>
public sealed record LeituraDaJanela(IReadOnlyList<ProdutoDaJanela>? Produtos, bool Final, int Comandas, int ComandasAbertas);

/// <summary>The sales of a window of hours, frozen or read from the comandas (ADR-041): the one place that decides between the two. Runs inside a unit of work.</summary>
public sealed class JanelasDeVenda(ILeituraDeVendasDaJanela vendas, IVendasDaJanelaStore store, IAuditLog audit, IClock clock)
{
    /// <summary>Freezes the window when it became final and <paramref name="congelar"/> is asked. <paramref name="request"/>: who is reading, for the audit; null for a routine of the platform.</summary>
    public async Task<LeituraDaJanela> LerAsync(OrganizationContext unidade, IRequestContext? request, JanelaDoEvento janela, IClassificadorDeDia dias, bool congelar, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        if (await store.AcharAsync(unidade.OrganizationId, unidade.UnitId, janela, cancellationToken) is { } congeladas)
        {
            return new LeituraDaJanela(congeladas.Produtos, true, congeladas.Comandas, 0);
        }

        // The archive is asked AFTER the comandas were read: it marks the month before the first row leaves, so a "no" here means the read was whole.
        var lidas = await vendas.LerAsync(unidade.OrganizationId, unidade.UnitId, janela.Desde, janela.Ate, cancellationToken);
        if (await ArquivadaAsync(unidade, janela, dias, cancellationToken))
        {
            return new LeituraDaJanela(null, false, 0, 0);
        }

        var final = clock.UtcNow >= janela.Ate && lidas.ComandasAbertas == 0;
        if (final && congelar)
        {
            await CongelarAsync(unidade, request, janela, lidas, cancellationToken);
        }

        return new LeituraDaJanela(Produtos(lidas), final, lidas.Comandas, lidas.ComandasAbertas);
    }

    /// <summary>For the archiving: freezes the window whatever is still open in it.</summary>
    public async Task CongelarSeFaltaAsync(OrganizationContext unidade, JanelaDoEvento janela, IClassificadorDeDia dias, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        if (await store.AcharAsync(unidade.OrganizationId, unidade.UnitId, janela, cancellationToken) is null)
        {
            var lidas = await vendas.LerAsync(unidade.OrganizationId, unidade.UnitId, janela.Desde, janela.Ate, cancellationToken);
            if (!await ArquivadaAsync(unidade, janela, dias, cancellationToken))
            {
                await CongelarAsync(unidade, null, janela, lidas, cancellationToken);
            }
        }
    }

    /// <summary>Did (or may) comandas of this window leave the database? They are archived by the month of their operating day.</summary>
    public Task<bool> ArquivadaAsync(OrganizationContext unidade, JanelaDoEvento janela, IClassificadorDeDia dias, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unidade);
        ArgumentNullException.ThrowIfNull(dias);
        return store.ArquivadoAsync(unidade.OrganizationId, [.. new[] { janela.Desde, janela.Ate }.Select(i => RegrasDeAgregados.MesDe(dias.DoInstante(i))).Distinct()], cancellationToken);
    }

    private static List<ProdutoDaJanela> Produtos(VendasDaJanela v) => [.. v.Produtos.Select(p => new ProdutoDaJanela(p.ProdutoId, p.ProdutoNome, p.Quantidade, p.LiquidoCentavos, p.CustoCentavos, p.CustoCompleto))];

    private async Task CongelarAsync(OrganizationContext unidade, IRequestContext? request, JanelaDoEvento janela, VendasDaJanela lidas, CancellationToken ct)
    {
        if (!await store.CongelarAsync(unidade.OrganizationId, unidade.UnitId, janela, new VendasCongeladas(lidas.Comandas, Produtos(lidas), clock.UtcNow), ct))
        {
            return;
        }

        var entrada = new AuditEntry
        {
            Action = ResultadoDoEventoAuditActions.Congelar,
            ObjectType = "vendas_janela",
            ObjectId = unidade.UnitId.ToString("D"),
            After = new JsonObject
            {
                ["desde"] = janela.Desde.ToString("O", CultureInfo.InvariantCulture),
                ["ate"] = janela.Ate.ToString("O", CultureInfo.InvariantCulture),
                ["comandas"] = lidas.Comandas,
                ["vendasCentavos"] = lidas.Produtos.Sum(p => p.LiquidoCentavos),
            },
        };
        await (request is null ? audit.RecordAsync(unidade, entrada, ct) : audit.RecordAsync(request, entrada, ct));
    }
}
