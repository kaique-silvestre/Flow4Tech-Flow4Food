using System.Globalization;
using System.Text;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Relatorios.Domain;

namespace Flow4Tech.Relatorios.Application;

/// <summary>An account seen as a request: the recipient of an e-mail has no session, but the one authorization engine still decides what they may read.</summary>
internal sealed record ContextoDoDestinatario(OrganizationContext Organization, Guid UserId) : IRequestContext
{
    public Guid SessionId => Guid.Empty;
}

/// <summary>What one person gets of a stored summary (F4-0236): only the sections they chose and the permission of what each one shows lets them see, and the text of the e-mail.</summary>
internal static class VisaoDoResumo
{
    /// <summary>Null when the person may not read the summary at all. A null <paramref name="escolhidas"/> means "every section" (a reader who is no recipient).</summary>
    public static async Task<ResumoDoDia?> AplicarAsync(IPermissaoDeRelatorios permissoes, IRequestContext quem, ResumoDoDia cheio, IReadOnlyList<string>? escolhidas, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(permissoes);
        ArgumentNullException.ThrowIfNull(cheio);
        if (!await permissoes.PodeAsync(quem, ResumoDoDiaPermissions.Ver, cancellationToken))
        {
            return null;
        }

        async Task<bool> PodeAsync(string secao, params string[] necessarias)
        {
            if (escolhidas is not null && !escolhidas.Contains(secao))
            {
                return false;
            }

            foreach (var permissao in necessarias)
            {
                if (!await permissoes.PodeAsync(quem, permissao, cancellationToken))
                {
                    return false;
                }
            }

            return true;
        }

        var vendas = await PodeAsync(RegrasDoResumoDoDia.Vendas, RelatoriosPermissions.VerVendas);
        var formas = await PodeAsync(RegrasDoResumoDoDia.FormasDePagamento, RelatoriosPermissions.VerVendas);
        var cmv = await PodeAsync(RegrasDoResumoDoDia.Cmv, RelatoriosPermissions.VerVendas, RelatoriosPermissions.VerCustos);
        var caixa = await PodeAsync(RegrasDoResumoDoDia.Caixa, RelatoriosPermissions.VerCaixa);
        var estoque = await PodeAsync(RegrasDoResumoDoDia.EstoqueCritico, AlertaPermissions.Receber);
        return cheio with
        {
            Vendas = vendas ? cheio.Vendas : null,
            FormasDePagamento = formas ? cheio.FormasDePagamento : null,
            Cmv = cmv ? cheio.Cmv : null,
            Caixa = caixa ? cheio.Caixa : null,
            Estoque = estoque ? cheio.Estoque : null,
        };
    }

    public static (string Assunto, string Texto) Texto(ResumoDoDia resumo)
    {
        ArgumentNullException.ThrowIfNull(resumo);
        var texto = new StringBuilder();
        _ = texto.AppendLine(CultureInfo.InvariantCulture, $"Resumo do dia {resumo.Dia:dd/MM/yyyy}").AppendLine();
        if (resumo.Vendas is { } v)
        {
            _ = texto.AppendLine(CultureInfo.InvariantCulture, $"Faturamento: {Moeda(v.LiquidoCentavos)} ({v.Comandas} comandas, ticket médio {(v.TicketMedioCentavos is { } t ? Moeda(t) : "-")})");
            _ = texto.AppendLine(CultureInfo.InvariantCulture, $"  Mesmo dia da semana anterior: {Moeda(v.SemanaAnterior.LiquidoCentavos)} ({Variacao(v.SemanaAnterior.VariacaoDoLiquidoPontosBase)})");
            _ = texto.AppendLine(CultureInfo.InvariantCulture, $"  Média das últimas quatro semanas: {Moeda(v.MediaDeQuatroSemanas.LiquidoCentavos)} ({Variacao(v.MediaDeQuatroSemanas.VariacaoDoLiquidoPontosBase)})");
        }

        if (resumo.FormasDePagamento is { Count: > 0 } formas)
        {
            _ = texto.AppendLine().AppendLine("Formas de pagamento:");
            foreach (var forma in formas)
            {
                _ = texto.AppendLine(CultureInfo.InvariantCulture, $"  {forma.Metodo}: {Moeda(forma.LiquidoCentavos)}");
            }
        }

        if (resumo.Cmv is { } cmv)
        {
            _ = texto.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"CMV: {Moeda(cmv.CustoCentavos)}{(cmv.CmvPontosBase is { } p ? $" ({Percentual(p)} da receita)" : " (custo incompleto)")}");
        }

        if (resumo.Caixa is { } caixa)
        {
            _ = texto.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Caixa: {caixa.Turnos} turnos fechados, esperado {Moeda(caixa.EsperadoCentavos)}, contado {Moeda(caixa.ContadoCentavos)}, diferença {Moeda(caixa.DiferencaCentavos)}");
        }

        if (resumo.Estoque is { } estoque)
        {
            _ = texto.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Estoque crítico: {estoque.Total} itens");
            foreach (var item in estoque.Itens)
            {
                _ = texto.AppendLine(CultureInfo.InvariantCulture, $"  {item.Nome}: {item.Disponivel.ToString("0.###", CultureInfo.InvariantCulture)} {item.UnidadeBase} (mínimo {item.Limite.ToString("0.###", CultureInfo.InvariantCulture)})");
            }
        }

        return (string.Create(CultureInfo.InvariantCulture, $"Resumo do dia {resumo.Dia:dd/MM/yyyy}"), texto.ToString());
    }

    /// <summary>Reais in the Brazilian way (R$ 1.234,56), written by hand so it does not depend on the culture data of the host.</summary>
    internal static string Moeda(long centavos)
    {
        var absoluto = Math.Abs(centavos);
        var reais = (absoluto / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.');
        return string.Create(CultureInfo.InvariantCulture, $"{(centavos < 0 ? "-" : string.Empty)}R$ {reais},{absoluto % 100:00}");
    }

    private static string Percentual(long pontosBase) => string.Create(CultureInfo.InvariantCulture, $"{(pontosBase < 0 ? "-" : string.Empty)}{Math.Abs(pontosBase) / 100},{Math.Abs(pontosBase) % 100:00}%");

    private static string Variacao(long? pontosBase) => pontosBase is { } p ? string.Create(CultureInfo.InvariantCulture, $"{(p > 0 ? "+" : string.Empty)}{Percentual(p)}") : "sem base de comparação";
}
