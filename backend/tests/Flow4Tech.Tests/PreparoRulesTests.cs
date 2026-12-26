using Flow4Tech.Cozinha.Domain;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0325: the pure rule that brings the kitchen up to date with a comanda.</summary>
public sealed class PreparoRulesTests
{
    private static readonly Guid Comanda = Guid.CreateVersion7();

    private static readonly Guid Rodada = Guid.CreateVersion7();

    private static ItemPedido Pedido(int quantidade = 1, string? observacao = null, bool cancelado = false, bool desfeito = false) => new(Guid.CreateVersion7(), Rodada, quantidade, observacao, cancelado, desfeito);

    private static ItemNaCozinha NaCozinha(EtapaDoItem etapa = EtapaDoItem.Novo, bool iniciado = false) => new(Guid.CreateVersion7(), Rodada, Comanda, etapa, 1, null, iniciado);

    [Fact]
    public void An_item_the_kitchen_does_not_have_is_created_unless_it_was_already_cancelled()
    {
        Assert.Equal(AcaoNoItem.Criar, ReconciliacaoDePreparo.Decidir(Pedido(), null));
        Assert.Equal(AcaoNoItem.Nada, ReconciliacaoDePreparo.Decidir(Pedido(cancelado: true), null));
        Assert.Equal(AcaoNoItem.Nada, ReconciliacaoDePreparo.Decidir(Pedido(cancelado: true, desfeito: true), null));
    }

    [Theory]
    [InlineData(EtapaDoItem.Novo, false, true, AcaoNoItem.Retirar)]
    [InlineData(EtapaDoItem.Cancelado, false, true, AcaoNoItem.Nada)]
    [InlineData(EtapaDoItem.EmPreparo, true, true, AcaoNoItem.Cancelar)]
    [InlineData(EtapaDoItem.Novo, true, true, AcaoNoItem.Cancelar)]
    [InlineData(EtapaDoItem.Recusado, false, true, AcaoNoItem.Cancelar)]
    [InlineData(EtapaDoItem.Entregue, false, true, AcaoNoItem.Cancelar)]
    [InlineData(EtapaDoItem.Cancelado, true, true, AcaoNoItem.Nada)]
    [InlineData(EtapaDoItem.Novo, false, false, AcaoNoItem.Cancelar)]
    [InlineData(EtapaDoItem.Pronto, true, false, AcaoNoItem.Cancelar)]
    [InlineData(EtapaDoItem.Cancelado, false, false, AcaoNoItem.Nada)]
    public void What_was_undone_before_it_started_leaves_and_any_other_cancellation_stays_to_be_acknowledged(EtapaDoItem etapa, bool iniciado, bool desfeito, AcaoNoItem esperada) =>
        Assert.Equal(esperada, ReconciliacaoDePreparo.Decidir(Pedido(cancelado: true, desfeito: desfeito), NaCozinha(etapa, iniciado)));

    [Fact]
    public void Another_quantity_or_note_updates_the_item_and_the_same_ones_change_nothing()
    {
        Assert.Equal(AcaoNoItem.Nada, ReconciliacaoDePreparo.Decidir(Pedido(), NaCozinha()));
        Assert.Equal(AcaoNoItem.Atualizar, ReconciliacaoDePreparo.Decidir(Pedido(quantidade: 2), NaCozinha()));
        Assert.Equal(AcaoNoItem.Atualizar, ReconciliacaoDePreparo.Decidir(Pedido(observacao: "sem sal"), NaCozinha(EtapaDoItem.EmPreparo, true)));
    }

    [Fact]
    public void An_item_changed_place_when_its_comanda_or_its_round_is_another_one()
    {
        Assert.False(ReconciliacaoDePreparo.MudouDeLugar(Comanda, Pedido(), NaCozinha()));
        Assert.True(ReconciliacaoDePreparo.MudouDeLugar(Guid.CreateVersion7(), Pedido(), NaCozinha()));
        Assert.True(ReconciliacaoDePreparo.MudouDeLugar(Comanda, Pedido(), NaCozinha() with { RodadaId = Guid.CreateVersion7() }));
        // It does not pass by a station: only its comanda counts.
        Assert.False(ReconciliacaoDePreparo.MudouDeLugar(Comanda, Pedido(), NaCozinha() with { RodadaId = null }));
    }

    /// <summary>Applying the decision and deciding again has nothing left to do: a repeated event is harmless in any state.</summary>
    [Property]
    public bool Deciding_again_after_applying_the_decision_does_nothing(byte quantidade, bool cancelado, bool desfeito, byte etapa, bool iniciado, bool existe)
    {
        var pedido = Pedido(1 + quantidade, null, cancelado || desfeito, desfeito);
        ItemNaCozinha? atual = existe ? NaCozinha((EtapaDoItem)(etapa % 6), iniciado) : null;
        ItemNaCozinha? depois = ReconciliacaoDePreparo.Decidir(pedido, atual) switch
        {
            AcaoNoItem.Criar => NaCozinha() with { Quantidade = pedido.Quantidade },
            AcaoNoItem.Atualizar => atual! with { Quantidade = pedido.Quantidade, Observacao = pedido.Observacao },
            AcaoNoItem.Cancelar => atual! with { Etapa = EtapaDoItem.Cancelado },
            AcaoNoItem.Retirar => null,
            _ => atual,
        };

        return ReconciliacaoDePreparo.Decidir(pedido, depois) == AcaoNoItem.Nada;
    }
}
