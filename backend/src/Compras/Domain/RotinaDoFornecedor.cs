using System.Globalization;

namespace Flow4Tech.Compras.Domain;

/// <summary>
/// How a supplier works (F4-0366); every part is optional. <paramref name="DiasDeEntrega"/> is a bitmask (bit 0 = Sunday .. bit 6 = Saturday; 0: no fixed days, so no deadline). <paramref name="HorarioLimite"/>
/// is the unit's wall clock; null: the whole day counts. <paramref name="AntecedenciaDias"/> counts back from the delivery day (0: order on the same day).
/// </summary>
public sealed record RotinaDoFornecedor(int DiasDeEntrega, TimeOnly? HorarioLimite, int AntecedenciaDias, string? CondicaoDePagamento, bool MostraPrecosNoPedido)
{
    public const int AntecedenciaPadrao = 1;

    public const int AntecedenciaMaxima = 30;

    public static RotinaDoFornecedor Vazia { get; } = new(0, null, AntecedenciaPadrao, null, false);

    /// <summary>0 (Sunday) to 6 (Saturday), in order.</summary>
    public IEnumerable<int> Dias => Enumerable.Range(0, 7).Where(d => (DiasDeEntrega & (1 << d)) != 0);

    /// <summary>The routine as typed, or null when a part of it is not valid.</summary>
    public static RotinaDoFornecedor? Ler(IReadOnlyList<int>? dias, string? horarioLimite, int? antecedenciaDias, string? condicaoDePagamento, bool mostraPrecosNoPedido)
    {
        TimeOnly? horario = null;
        if (!string.IsNullOrWhiteSpace(horarioLimite))
        {
            if (!TimeOnly.TryParseExact(horarioLimite.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lido))
            {
                return null;
            }

            horario = lido;
        }

        var antecedencia = antecedenciaDias ?? AntecedenciaPadrao;
        return (dias ?? []).All(d => d is >= 0 and <= 6)
            && antecedencia is >= 0 and <= AntecedenciaMaxima
            && RegrasDeFornecedor.Opcional(condicaoDePagamento, 80, out var condicao)
                ? new RotinaDoFornecedor((dias ?? []).Aggregate(0, (mascara, d) => mascara | (1 << d)), horario, antecedencia, condicao, mostraPrecosNoPedido)
                : null;
    }

    /// <summary>The first deadline still ahead of <paramref name="agora"/> and the delivery it is for, on the wall clock of <paramref name="fuso"/>; null without fixed days.</summary>
    public ProximoPedido? Proximo(DateTimeOffset agora, TimeZoneInfo fuso)
    {
        ArgumentNullException.ThrowIfNull(fuso);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(agora, fuso).DateTime);

        // Eight days: today's deadline may have passed, and then the same weekday comes again in a week.
        for (var emDias = 0; emDias <= 7; emDias++)
        {
            var pedirAte = hoje.AddDays(emDias);
            var entrega = pedirAte.AddDays(AntecedenciaDias);
            if ((DiasDeEntrega & (1 << (int)entrega.DayOfWeek)) == 0)
            {
                continue;
            }

            var prazo = Instante(HorarioLimite is { } hora ? pedirAte.ToDateTime(hora) : pedirAte.AddDays(1).ToDateTime(default), fuso);
            if (prazo > agora)
            {
                return new ProximoPedido(prazo, pedirAte, HorarioLimite, emDias, entrega);
            }
        }

        return null;
    }

    // A wall-clock time the change to summer time skips becomes the first one that exists after it.
    private static DateTimeOffset Instante(DateTime local, TimeZoneInfo fuso)
    {
        while (fuso.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        return new DateTimeOffset(local, fuso.GetUtcOffset(local)).ToUniversalTime();
    }
}

/// <summary>Order before <paramref name="PrazoEm"/>, which on the unit's calendar is <paramref name="PedirAte"/> (<paramref name="EmDias"/> days from today), to receive on <paramref name="EntregaEm"/>.</summary>
public sealed record ProximoPedido(DateTimeOffset PrazoEm, DateOnly PedirAte, TimeOnly? HorarioLimite, int EmDias, DateOnly EntregaEm);

public enum OrigemDoPreferido
{
    /// <summary>No active supplier is linked to the item.</summary>
    Nenhum,

    /// <summary>Nobody chose, but only one active supplier brings the item.</summary>
    Unico,

    /// <summary>Several bring the item and nobody chose: "sem fornecedor preferido".</summary>
    Varios,

    Escolhido,
}

public sealed record FornecedorPreferido(OrigemDoPreferido Origem, Fornecedor? Fornecedor)
{
    /// <summary>Whom to buy the item from: the choice, else the only active supplier linked to it. An inactive supplier never counts.</summary>
    public static FornecedorPreferido Resolver(Guid insumoId, IEnumerable<Fornecedor> fornecedores)
    {
        ArgumentNullException.ThrowIfNull(fornecedores);
        var ligados = fornecedores.Where(f => f.Ativo && f.InsumoIds.Contains(insumoId)).ToList();
        return ligados.Find(f => f.PreferidoDe.Contains(insumoId)) is { } escolhido
            ? new(OrigemDoPreferido.Escolhido, escolhido)
            : ligados.Count switch
            {
                0 => new(OrigemDoPreferido.Nenhum, null),
                1 => new(OrigemDoPreferido.Unico, ligados[0]),
                _ => new(OrigemDoPreferido.Varios, null),
            };
    }
}
