using System.Globalization;

namespace Flow4Tech.Plataforma.Application;

public static class NivelDeAtencao
{
    public const string Critico = "critico";
    public const string Atencao = "atencao";
    public const string Info = "info";
}

public sealed record DiaDoGrafico(DateOnly Dia, int Comandas);

public sealed record ItemDeAtencao(Guid OrganizacaoId, string Nome, string Nivel, string Motivo);

public sealed record UsoNaTabela(Guid OrganizacaoId, string Nome, string Situacao, int Unidades, int Usuarios, int ComandasHoje, int ComandasNoPeriodo, DateTimeOffset? UltimoAcesso);

public sealed record PaginaDeUso(IReadOnlyList<UsoNaTabela> Itens, int Total, int Pagina, int Tamanho);

/// <summary>The cockpit. <see cref="EmTeste"/> and <see cref="EmTesteAcabando"/> are null until the subscriptions exist (F4-0286); revenue and delay arrive with F4-0287.</summary>
public sealed record Cockpit(int Ativas, int? EmTeste, int? EmTesteAcabando, int ComandasHoje, IReadOnlyList<DiaDoGrafico> Serie, IReadOnlyList<ItemDeAtencao> Atencao, PaginaDeUso Uso);

/// <summary>Pure rules of the cockpit: what asks for attention and the words for it.</summary>
public static class RegrasDoCockpit
{
    public const int DiasDoGrafico = 14;
    public const int DiasSemAcesso = 14;
    public const string Fuso = "America/Sao_Paulo";

    /// <summary>Brazil has no daylight saving time since 2019, so the zone is a fixed -03:00 here (the SQL uses the named zone).</summary>
    public static readonly TimeSpan Deslocamento = TimeSpan.FromHours(-3);

    public static DateOnly Hoje(DateTimeOffset agora) => DateOnly.FromDateTime(agora.ToOffset(Deslocamento).DateTime);

    /// <summary>The last <paramref name="dias"/> days ending today, oldest first, zeros where nothing happened.</summary>
    public static IReadOnlyList<DiaDoGrafico> Serie(DateOnly hoje, int dias, IEnumerable<ComandasDoDia> linhas)
    {
        var porDia = linhas.GroupBy(l => l.Dia).ToDictionary(g => g.Key, g => g.Sum(l => l.Comandas));
        return [.. Enumerable.Range(0, dias).Select(i => hoje.AddDays(i - (dias - 1))).Select(d => new DiaDoGrafico(d, porDia.GetValueOrDefault(d)))];
    }

    public static IReadOnlyList<ItemDeAtencao> Atencao(IEnumerable<UsoDaOrganizacao> usos, IReadOnlyDictionary<Guid, FilaDaOrganizacao> filas, IReadOnlySet<Guid> auditoriaViolada, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(usos);
        ArgumentNullException.ThrowIfNull(filas);
        ArgumentNullException.ThrowIfNull(auditoriaViolada);
        var itens = new List<ItemDeAtencao>();
        foreach (var o in usos.Where(u => u.EncerradaEm is null))
        {
            if (auditoriaViolada.Contains(o.OrganizacaoId))
            {
                itens.Add(new ItemDeAtencao(o.OrganizacaoId, o.Nome, NivelDeAtencao.Critico, "Cadeia de auditoria violada"));
            }

            if (filas.TryGetValue(o.OrganizacaoId, out var f))
            {
                if (f.Falhas > 0)
                {
                    itens.Add(new ItemDeAtencao(o.OrganizacaoId, o.Nome, NivelDeAtencao.Atencao, $"{f.Falhas} evento(s) com falha na fila"));
                }
                else if (RegrasDaOperacao.SituacaoDaFila(0, f.MaisAntigaEm, agora) == SituacaoDaRotina.Atrasada)
                {
                    itens.Add(new ItemDeAtencao(o.OrganizacaoId, o.Nome, NivelDeAtencao.Atencao, "Fila de eventos atrasada"));
                }
            }

            if (o.SuspensaEm is not null)
            {
                itens.Add(new ItemDeAtencao(o.OrganizacaoId, o.Nome, NivelDeAtencao.Info, "Suspensa"));
            }
            else if (o.UltimoAcesso is { } u ? agora - u > TimeSpan.FromDays(DiasSemAcesso) : agora - o.CriadaEm > TimeSpan.FromDays(3))
            {
                itens.Add(new ItemDeAtencao(o.OrganizacaoId, o.Nome, NivelDeAtencao.Info, o.UltimoAcesso is null ? "Nunca acessou" : $"Sem acesso há mais de {DiasSemAcesso} dias"));
            }
        }

        return [.. itens.OrderBy(i => i.Nivel == NivelDeAtencao.Critico ? 0 : i.Nivel == NivelDeAtencao.Atencao ? 1 : 2).ThenBy(i => i.Nome, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)).ThenBy(i => i.OrganizacaoId)];
    }
}

/// <summary>The cockpit of the platform (F4-0282): only aggregates, from the narrow functions of migration 0380, filtered by the scope of the administrator.</summary>
public sealed class CockpitDaPlataforma(ILeituraAgregada leitura, IOperadorDaPlataforma operador, IEscopoDosAdministradores escopo, IUnidadeDaPlataforma unidade, Flow4Tech.Kernel.IClock clock)
{
    public const int TamanhoPadrao = 10;
    public const int TamanhoMaximo = 100;

    public async Task<Cockpit> LerAsync(Guid administradorId, string? busca, string? situacao, int pagina, int tamanho, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        var meu = await unidade.ExecutarAsync(ct => escopo.LerAsync(administradorId, ct), cancellationToken);
        var (usos, dias, filas, verificacoes) = await operador.ExecutarAsync(async () =>
            (await leitura.UsoAsync(agora, RegrasDoCockpit.DiasDoGrafico, cancellationToken),
             await leitura.ComandasPorDiaAsync(agora, RegrasDoCockpit.DiasDoGrafico, cancellationToken),
             await leitura.FilasAsync(cancellationToken),
             await leitura.VerificacoesAsync(cancellationToken)));
        var meus = usos.Where(u => meu.Permite(u.OrganizacaoId)).ToList();
        var ids = meus.Select(u => u.OrganizacaoId).ToHashSet();
        var violadas = verificacoes.Where(v => v.ViolacaoSequencia is not null && ids.Contains(v.OrganizacaoId)).Select(v => v.OrganizacaoId).ToHashSet();
        var tabela = meus
            .Select(u => new UsoNaTabela(u.OrganizacaoId, u.Nome, SituacaoDaOrganizacao.De(u.SuspensaEm, u.EncerradaEm), u.Unidades, u.Usuarios, u.ComandasHoje, u.ComandasNoPeriodo, u.UltimoAcesso))
            .Where(u => (string.IsNullOrEmpty(situacao) || situacao == "todas" || u.Situacao == situacao)
                        && (string.IsNullOrWhiteSpace(busca) || CultureInfo.InvariantCulture.CompareInfo.IndexOf(u.Nome, busca.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0))
            .OrderByDescending(u => u.ComandasHoje).ThenBy(u => u.Nome, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)).ThenBy(u => u.OrganizacaoId)
            .ToList();
        var tamanhoFinal = tamanho is < 1 or > TamanhoMaximo ? TamanhoPadrao : tamanho;
        var paginaFinal = Math.Max(1, pagina);
        return new Cockpit(
            meus.Count(u => u.SuspensaEm is null && u.EncerradaEm is null),
            null,
            null,
            meus.Sum(u => u.ComandasHoje),
            RegrasDoCockpit.Serie(RegrasDoCockpit.Hoje(agora), RegrasDoCockpit.DiasDoGrafico, dias.Where(d => ids.Contains(d.OrganizacaoId))),
            RegrasDoCockpit.Atencao(meus, filas.Where(f => ids.Contains(f.OrganizacaoId)).ToDictionary(f => f.OrganizacaoId), violadas, agora),
            new PaginaDeUso([.. tabela.Skip((paginaFinal - 1) * tamanhoFinal).Take(tamanhoFinal)], tabela.Count, paginaFinal, tamanhoFinal));
    }
}
