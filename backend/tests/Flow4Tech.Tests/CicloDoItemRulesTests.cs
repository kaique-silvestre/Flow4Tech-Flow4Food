using Flow4Tech.Cozinha.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0326: the state machine of an item in the kitchen.</summary>
public sealed class CicloDoItemRulesTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 26, 20, 0, 0, TimeSpan.Zero);

    private static readonly EtapaDoItem[] DoCaminho = [EtapaDoItem.Novo, EtapaDoItem.EmPreparo, EtapaDoItem.Pronto, EtapaDoItem.Entregue];

    private static EtapaDoItem? Proxima(EtapaDoItem de, AcaoDePreparo acao, bool curta = false, double minutos = 0) => CicloDoItem.Proxima(de, acao, curta, Agora.AddMinutes(-minutos), Agora);

    /// <summary>Whatever people touch, in whatever order, an item never leaves the way of a dish, and with the short steps it never enters "em preparo".</summary>
    [Property]
    public bool No_sequence_of_touches_leaves_the_way(byte[] toques, bool curta)
    {
        var etapa = EtapaDoItem.Novo;
        foreach (var toque in toques ?? [])
        {
            etapa = Proxima(etapa, (AcaoDePreparo)(toque % 4), curta) ?? etapa;
            if (!DoCaminho.Contains(etapa) || (curta && etapa == EtapaDoItem.EmPreparo))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Going back undoes going forward, from any step of the way.</summary>
    [Property]
    public bool Going_back_undoes_going_forward(byte etapa, byte acao, bool curta)
    {
        var (de, frente) = (DoCaminho[etapa % 4], (AcaoDePreparo)(acao % 3));
        return (curta && de == EtapaDoItem.EmPreparo) || Proxima(de, frente, curta) is not { } para || Proxima(para, AcaoDePreparo.Voltar, curta) == de;
    }

    [Fact]
    public void A_cancelled_item_takes_no_step_and_a_refused_one_only_comes_back()
    {
        Assert.All(Enum.GetValues<AcaoDePreparo>(), a => Assert.Null(Proxima(EtapaDoItem.Cancelado, a)));
        Assert.All(Enum.GetValues<AcaoDePreparo>(), a => Assert.Equal(a == AcaoDePreparo.Voltar ? EtapaDoItem.Novo : (EtapaDoItem?)null, Proxima(EtapaDoItem.Recusado, a)));
    }

    [Fact]
    public void Only_what_is_still_to_be_made_can_be_refused() =>
        Assert.Equal([EtapaDoItem.Recusado, EtapaDoItem.Recusado, null, null], DoCaminho.Select(e => Proxima(e, AcaoDePreparo.Recusar)));

    [Theory]
    [InlineData("acabou", null, true)]
    [InlineData("problema", "  ", true)]
    [InlineData("outro", "queimou", true)]
    [InlineData("outro", " ", false)]
    [InlineData("preguica", "x", false)]
    [InlineData(null, "x", false)]
    public void A_refusal_has_a_reason_of_the_list_and_says_what_the_other_one_is(string? motivo, string? texto, bool vale) =>
        Assert.Equal(vale, Recusa.Tentar(motivo, texto) is not null);

    [Fact]
    public void Each_step_exists_only_where_it_belongs()
    {
        Assert.Null(Proxima(EtapaDoItem.Novo, AcaoDePreparo.Pronto));
        Assert.Null(Proxima(EtapaDoItem.Novo, AcaoDePreparo.Comecar, curta: true));
        Assert.Null(Proxima(EtapaDoItem.Novo, AcaoDePreparo.Voltar));
        Assert.Null(Proxima(EtapaDoItem.EmPreparo, AcaoDePreparo.Entregue));
        // The unit changed to the short steps with the item half way: it still goes on.
        Assert.Equal(EtapaDoItem.Pronto, Proxima(EtapaDoItem.EmPreparo, AcaoDePreparo.Pronto, curta: true));
        Assert.Equal(EtapaDoItem.Pronto, Proxima(EtapaDoItem.Entregue, AcaoDePreparo.Voltar, minutos: 5));
        Assert.Null(Proxima(EtapaDoItem.Entregue, AcaoDePreparo.Voltar, minutos: 5.1));
    }

    /// <summary>F4-0330: the badge is one of the steps, none of the items is behind it, and neither the order of the items nor a cancelled or refused one changes it.</summary>
    [Property]
    public bool The_badge_is_the_step_of_the_item_furthest_behind(byte[] itens, bool avesso)
    {
        var etapas = (itens ?? []).Select(i => (EtapaDoItem)(i % 6)).ToList();
        var contam = etapas.Where(DoCaminho.Contains).ToList();
        var outros = avesso ? contam.AsEnumerable().Reverse() : contam.Order();
        var selo = CicloDoItem.Menor(etapas);
        return selo == CicloDoItem.Menor([EtapaDoItem.Cancelado, .. outros, EtapaDoItem.Recusado])
            && (selo is { } menor ? contam.Contains(menor) && contam.TrueForAll(e => e >= menor) : contam.Count == 0);
    }

    [Fact]
    public void An_order_is_at_the_step_of_its_item_furthest_behind_and_cancelled_ones_do_not_count()
    {
        Assert.Equal(EtapaDoItem.EmPreparo, CicloDoItem.Menor([EtapaDoItem.Pronto, EtapaDoItem.EmPreparo, EtapaDoItem.Cancelado]));
        Assert.Equal(EtapaDoItem.Entregue, CicloDoItem.Menor([EtapaDoItem.Entregue, EtapaDoItem.Recusado]));
        Assert.Null(CicloDoItem.Menor([EtapaDoItem.Cancelado]));
    }
}
