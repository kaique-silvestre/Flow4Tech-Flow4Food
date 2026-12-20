using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Flow4Tech.Comandas.Domain;

namespace Flow4Tech.Carga;

/// <summary>Who works in the house. The ids come from the database (accounts are created through the real services, which hash the password); the day only draws ordinals.</summary>
internal sealed record PessoasDaCasa(Guid DonoId, IReadOnlyList<Guid> Garcons, IReadOnlyList<Guid> Caixas);

internal sealed record MetodoDaCasa(string Chave, Guid? Id, string Nome);

/// <summary>Everything the generator needs about one house.</summary>
internal sealed class ContextoDeGeracao(PerfilDeVolume perfil, CatalogoDeVolume catalogo, PessoasDaCasa pessoas, IReadOnlyList<MetodoDaCasa> metodos)
{
    public static readonly string[] ChavesDeMetodo = ["pix", "credito", "debito", "dinheiro"];

    private static readonly double[] PesosDeMetodo = [0.38, 0.27, 0.20, 0.15];

    public PerfilDeVolume Perfil { get; } = perfil;

    public CatalogoDeVolume Catalogo { get; } = catalogo;

    public PessoasDaCasa Pessoas { get; } = pessoas;

    public IReadOnlyList<MetodoDaCasa> Metodos { get; } = metodos;

    public IReadOnlyList<double> PesosDeProduto { get; } = [.. catalogo.Produtos.Select(p => p.Popularidade)];

    internal static IReadOnlyList<double> PesosDosMetodos => PesosDeMetodo;
}

internal sealed record ItemGerado(Guid Id, int Posicao, int ProdutoIndice, int Quantidade, bool Cancelado, DateTimeOffset? CanceladoEm);

internal sealed record RodadaGerada(Guid Id, DateTimeOffset EnviadaEm, int ComandaVersao, IReadOnlyList<ItemGerado> Itens);

internal sealed record PagamentoGerado(Guid Id, int CaixaIndice, Guid TurnoId, string Metodo, long Recebido, long Aplicado, long Troco, long Gorjeta, DateTimeOffset Em, long SaldoApos, int ComandaVersao);

internal sealed record ComandaGerada(
    Guid Id,
    int Numero,
    string Identificacao,
    int? MesaIndice,
    int GarcomIndice,
    int Pessoas,
    string Estado,
    DateTimeOffset AbertaEm,
    DateTimeOffset EncerradaEm,
    bool TaxaRemovida,
    int Versao,
    int? FechadaPorCaixa,
    IReadOnlyList<RodadaGerada> Rodadas,
    IReadOnlyList<PagamentoGerado> Pagamentos,
    long Consumo,
    long Taxa,
    long Total)
{
    public const decimal TaxaPercentual = 10m;

    public bool Fechada => Estado == "fechada";
}

internal sealed record TurnoGerado(Guid Id, int CaixaIndice, DateTimeOffset AbertoEm, DateTimeOffset FechadoEm, long Fundo, long RecebidoDinheiro, long Esperado);

/// <summary>One domain event as the outbox stores it: the real event record, serialized the way the writer does.</summary>
internal sealed record EventoGerado(Guid Id, string Tipo, string Payload, DateTimeOffset OcorridoEm);

internal sealed record DiaGerado(
    DateOnly Dia,
    IReadOnlyList<TurnoGerado> Turnos,
    IReadOnlyList<ComandaGerada> Comandas,
    IReadOnlyList<EventoGerado> Eventos,
    IReadOnlyDictionary<int, decimal> ConsumoPorInsumo)
{
    /// <summary>Fingerprint of the facts of the day by ordinal (never by a database id), so two runs with the same seed can be compared.</summary>
    public string Digest()
    {
        var texto = new StringBuilder();
        foreach (var c in Comandas)
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"{c.Numero}|{c.Estado}|{c.AbertaEm:O}|{c.EncerradaEm:O}|{c.GarcomIndice}|{c.MesaIndice}|{c.Total}|{c.Versao};");
            foreach (var i in c.Rodadas.SelectMany(r => r.Itens))
            {
                _ = texto.Append(CultureInfo.InvariantCulture, $"i{i.ProdutoIndice}x{i.Quantidade}{(i.Cancelado ? "c" : string.Empty)};");
            }

            foreach (var p in c.Pagamentos)
            {
                _ = texto.Append(CultureInfo.InvariantCulture, $"p{p.CaixaIndice}{p.Metodo}{p.Aplicado}/{p.Recebido}/{p.Gorjeta};");
            }
        }

        foreach (var t in Turnos)
        {
            _ = texto.Append(CultureInfo.InvariantCulture, $"t{t.CaixaIndice}{t.Esperado};");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }
}

/// <summary>
/// One operating day of one house, from the seed. Pure: no clock, no database. The money rules are the product's own (<c>RegrasDeComanda.TaxaDeServico</c>), so a bill here is the bill the server would compute.
/// </summary>
internal static class GeradorDeDia
{
    private static readonly double[] PesosDeRodadas = [30, 30, 22, 12, 6];
    private static readonly double[] PesosDeLinhas = [35, 35, 20, 10];
    private static readonly double[] PesosDeQuantidade = [55, 30, 10, 5];
    private static readonly double[] PesosDePagamentos = [72, 23, 5];

    /// <summary>Cancelled comandas share of all comandas, and cancelled items share of all items.</summary>
    public const double TaxaDeComandaCancelada = 0.025;

    public const double TaxaDeItemCancelado = 0.02;

    private const double UltimaHoraDeFechamento = 28.4;

    public static DiaGerado Gerar(ContextoDeGeracao contexto, int diaIndice)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var perfil = contexto.Perfil;
        var catalogo = contexto.Catalogo;
        var casa = catalogo.Casa;
        var dia = perfil.PrimeiroDia.AddDays(diaIndice);
        var prng = Prng.Para(perfil.Semente, casa.Indice, diaIndice);
        var unidade = catalogo.UnidadeId;
        var eventos = new List<EventoGerado>();

        var turnos = new List<TurnoGerado>();
        for (var c = 0; c < contexto.Pessoas.Caixas.Count; c++)
        {
            var abertura = Segundos(CurvaDeVolume.Instante(dia, 10.5 + (prng.Proximo(20) / 60.0)));
            var fechamento = Segundos(CurvaDeVolume.Instante(dia, 28.5 + (prng.Proximo(25) / 60.0)));
            turnos.Add(new TurnoGerado(prng.ProximoGuid(abertura), c, abertura, fechamento, 20_000, 0, 0));
        }

        var quantas = CurvaDeVolume.ComandasDoDia(casa.ComandasPorDia, dia, prng);
        var aberturas = Enumerable.Range(0, quantas).Select(_ => CurvaDeVolume.HoraDeAbertura(prng)).Order().ToList();
        var comandas = new List<ComandaGerada>(quantas);
        var consumoPorInsumo = new Dictionary<int, decimal>();
        for (var n = 0; n < quantas; n++)
        {
            var comanda = NovaComanda(contexto, prng, dia, n + 1, aberturas[n], turnos);
            comandas.Add(comanda);
            if (comanda.Fechada)
            {
                foreach (var item in comanda.Rodadas.SelectMany(r => r.Itens).Where(i => !i.Cancelado))
                {
                    foreach (var linha in catalogo.Produtos[item.ProdutoIndice].Ficha)
                    {
                        consumoPorInsumo[linha.InsumoIndice] = consumoPorInsumo.GetValueOrDefault(linha.InsumoIndice) + (linha.Quantidade * item.Quantidade);
                    }
                }
            }
        }

        // The shift totals follow the payments they received, so the expected cash is the sum of what the cash payments applied (no change, no tips).
        var fechados = turnos.Select(t =>
        {
            var dinheiro = comandas.SelectMany(c => c.Pagamentos).Where(p => p.TurnoId == t.Id && p.Metodo == "dinheiro").Sum(p => p.Aplicado);
            return t with { RecebidoDinheiro = dinheiro, Esperado = t.Fundo + dinheiro };
        }).ToList();

        foreach (var t in fechados)
        {
            eventos.Add(Evento(new Caixa.Application.CaixaAberto(prng.ProximoGuid(t.AbertoEm), t.Id, unidade, contexto.Pessoas.Caixas[t.CaixaIndice], t.Fundo), t.AbertoEm));
            eventos.Add(Evento(new Caixa.Application.CaixaFechado(prng.ProximoGuid(t.FechadoEm), t.Id, unidade, contexto.Pessoas.Caixas[t.CaixaIndice], t.Esperado, t.Esperado, 0), t.FechadoEm));
        }

        foreach (var c in comandas)
        {
            EventosDaComanda(contexto, prng, c, eventos);
        }

        return new DiaGerado(dia, fechados, comandas, [.. eventos.OrderBy(e => e.OcorridoEm).ThenBy(e => e.Id)], consumoPorInsumo);
    }

    private static ComandaGerada NovaComanda(ContextoDeGeracao contexto, Prng prng, DateOnly dia, int numero, double horaDeAbertura, List<TurnoGerado> turnos)
    {
        var catalogo = contexto.Catalogo;
        var abertaEm = Segundos(CurvaDeVolume.Instante(dia, horaDeAbertura));
        var cancelada = prng.ProximoDouble() < TaxaDeComandaCancelada;
        var duracao = TimeSpan.FromMinutes(cancelada ? prng.Entre(5, 40) : prng.Entre(30, 150));
        var limite = Segundos(CurvaDeVolume.Instante(dia, UltimaHoraDeFechamento));
        var encerradaEm = Segundos(abertaEm + duracao);
        if (encerradaEm > limite)
        {
            encerradaEm = limite;
        }

        var mesaIndice = prng.ProximoDouble() < 0.8 ? prng.Proximo(catalogo.Mesas.Count) : (int?)null;
        var garcom = prng.Proximo(contexto.Pessoas.Garcons.Count);
        var id = prng.ProximoGuid(abertaEm);
        var identificacao = mesaIndice is { } m ? catalogo.Mesas[m].Identificacao : string.Create(CultureInfo.InvariantCulture, $"Balcao {numero}");

        var quantasRodadas = cancelada ? 1 : prng.Ponderado(PesosDeRodadas) + 1;
        var momentos = new List<DateTimeOffset> { Segundos(abertaEm + TimeSpan.FromMinutes(prng.Entre(1, 4))) };
        var janela = Math.Max(1, (int)((encerradaEm - abertaEm).TotalMinutes) - 10);
        for (var r = 1; r < quantasRodadas; r++)
        {
            momentos.Add(Segundos(abertaEm + TimeSpan.FromMinutes(prng.Entre(5, Math.Max(5, janela)))));
        }

        momentos.Sort();
        var rodadas = new List<RodadaGerada>();
        var posicaoGlobal = 0;
        for (var r = 0; r < quantasRodadas; r++)
        {
            var itens = new List<ItemGerado>();
            var linhas = prng.Ponderado(PesosDeLinhas) + 1;
            for (var l = 0; l < linhas; l++)
            {
                var produto = prng.Ponderado(contexto.PesosDeProduto);
                var quantidade = prng.Ponderado(PesosDeQuantidade) + 1;
                var cancelado = cancelada || prng.ProximoDouble() < TaxaDeItemCancelado;
                var canceladoEm = cancelado ? Segundos(cancelada ? encerradaEm : momentos[r] + TimeSpan.FromMinutes(prng.Entre(1, 10))) : (DateTimeOffset?)null;
                posicaoGlobal++;
                itens.Add(new ItemGerado(prng.ProximoGuid(momentos[r]), l + 1, produto, quantidade, cancelado, canceladoEm));
            }

            rodadas.Add(new RodadaGerada(prng.ProximoGuid(momentos[r]), momentos[r], r + 2, itens));
        }

        if (!cancelada && rodadas.SelectMany(r => r.Itens).All(i => i.Cancelado))
        {
            var primeira = rodadas[0].Itens[0];
            rodadas[0] = rodadas[0] with { Itens = [primeira with { Cancelado = false, CanceladoEm = null }, .. rodadas[0].Itens.Skip(1)] };
        }

        var consumo = rodadas.SelectMany(r => r.Itens).Where(i => !i.Cancelado).Sum(i => i.Quantidade * catalogo.Produtos[i.ProdutoIndice].PrecoCentavos);
        var removida = !cancelada && prng.ProximoDouble() < 0.02;
        var taxa = removida ? 0 : RegrasDeComanda.TaxaDeServico(consumo, ComandaGerada.TaxaPercentual);
        var total = consumo + taxa;
        var pessoas = prng.Entre(1, 8);
        if (cancelada)
        {
            return new ComandaGerada(id, numero, identificacao, mesaIndice, garcom, pessoas, "cancelada", abertaEm, encerradaEm, false, 1 + quantasRodadas + 1, null, rodadas, [], 0, 0, 0);
        }

        var pagamentos = NovosPagamentos(contexto, prng, turnos, total, quantasRodadas, encerradaEm);
        var fechadaPor = pagamentos[^1].CaixaIndice;
        return new ComandaGerada(id, numero, identificacao, mesaIndice, garcom, pessoas, "fechada", abertaEm, encerradaEm, removida, 1 + quantasRodadas + pagamentos.Count + 1, fechadaPor, rodadas, pagamentos, consumo, taxa, total);
    }

    private static List<PagamentoGerado> NovosPagamentos(ContextoDeGeracao contexto, Prng prng, List<TurnoGerado> turnos, long total, int rodadas, DateTimeOffset encerradaEm)
    {
        var partes = Math.Min(prng.Ponderado(PesosDePagamentos) + 1, (int)Math.Max(1, Math.Min(3, total)));
        var pagamentos = new List<PagamentoGerado>(partes);
        var restante = total;
        for (var p = 0; p < partes; p++)
        {
            var aplicado = p == partes - 1 ? restante : Math.Max(1, Math.Min(restante - (partes - 1 - p), (long)(restante * (0.25 + (0.35 * prng.ProximoDouble())))));
            restante -= aplicado;
            var metodo = ContextoDeGeracao.ChavesDeMetodo[prng.Ponderado(ContextoDeGeracao.PesosDosMetodos)];
            var recebido = aplicado;
            if (metodo == "dinheiro" && prng.ProximoDouble() < 0.5)
            {
                recebido = (long)Math.Ceiling(aplicado / 1000.0) * 1000;
            }

            var gorjeta = prng.ProximoDouble() < 0.08 ? Math.Max(1, aplicado / 12) : 0;
            var caixa = prng.Proximo(contexto.Pessoas.Caixas.Count);
            var em = Segundos(encerradaEm - TimeSpan.FromSeconds(30 * (partes - p)));
            pagamentos.Add(new PagamentoGerado(prng.ProximoGuid(em), caixa, turnos[caixa].Id, metodo, recebido, aplicado, recebido - aplicado, gorjeta, em, restante, 1 + rodadas + p + 1));
        }

        return pagamentos;
    }

    private static void EventosDaComanda(ContextoDeGeracao contexto, Prng prng, ComandaGerada c, List<EventoGerado> eventos)
    {
        var catalogo = contexto.Catalogo;
        var unidade = catalogo.UnidadeId;
        var garcom = contexto.Pessoas.Garcons[c.GarcomIndice];
        var mesa = c.MesaIndice is { } m ? catalogo.Mesas[m].Id : (Guid?)null;
        eventos.Add(Evento(new Comandas.Application.ComandaAberta(prng.ProximoGuid(c.AbertaEm), c.Id, unidade, c.Numero, c.Identificacao, mesa, garcom), c.AbertaEm));
        if (!c.Fechada)
        {
            var itens = c.Rodadas.Sum(r => r.Itens.Count);
            eventos.Add(Evento(new Comandas.Application.ComandaCancelada(prng.ProximoGuid(c.EncerradaEm), c.Id, unidade, c.Numero, "Cliente desistiu", itens, garcom), c.EncerradaEm));
            return;
        }

        foreach (var p in c.Pagamentos)
        {
            eventos.Add(Evento(new Pagamentos.Application.PagamentoRegistrado(prng.ProximoGuid(p.Em), p.Id, c.Id, unidade, p.TurnoId, p.Recebido, p.Aplicado, p.Troco, contexto.Pessoas.Caixas[p.CaixaIndice], p.Metodo, p.Gorjeta), p.Em));
        }

        var fechadaPor = contexto.Pessoas.Caixas[c.FechadaPorCaixa!.Value];
        eventos.Add(Evento(new Comandas.Application.ComandaFechada(prng.ProximoGuid(c.EncerradaEm), c.Id, unidade, c.Numero, c.Total, fechadaPor, garcom, c.Consumo, 0, c.Taxa), c.EncerradaEm));
        var linhas = c.Rodadas.SelectMany(r => r.Itens).Where(i => !i.Cancelado).Select(i =>
        {
            var produto = catalogo.Produtos[i.ProdutoIndice];
            return new Comandas.Application.LinhaVendida(i.Id, produto.Id, produto.Nome, i.Quantidade, "normal", i.Quantidade * produto.PrecoCentavos, produto.TemFicha ? i.Quantidade * produto.CustoCentavos : null, produto.TemFicha);
        }).ToList();
        eventos.Add(Evento(new Comandas.Application.ComandaItensVendidos(prng.ProximoGuid(c.EncerradaEm), c.Id, unidade, linhas), c.EncerradaEm));
    }

    private static EventoGerado Evento<T>(T evento, DateTimeOffset em)
        where T : Kernel.Events.IDomainEvent =>
        new(evento.EventId, evento.EventType, System.Text.Json.JsonSerializer.Serialize(evento), em);

    private static DateTimeOffset Segundos(DateTimeOffset instante) => new(instante.Ticks - (instante.Ticks % TimeSpan.TicksPerSecond), instante.Offset);
}
