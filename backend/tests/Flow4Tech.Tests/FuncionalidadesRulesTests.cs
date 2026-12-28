using Flow4Tech.Api;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0283: the pure resolution of the feature switches and the one table that maps a route to its area. No database.</summary>
public sealed class FuncionalidadesRulesTests
{
    private static readonly Guid Org = Guid.NewGuid();
    private static readonly Guid Outra = Guid.NewGuid();
    private static readonly Guid Unidade = Guid.NewGuid();

    private static RegraDeFuncionalidade Regra(string chave, Guid? org, Guid? unidade, bool ligada) =>
        new(chave, org, unidade, ligada, "motivo de teste", Guid.NewGuid(), DateTimeOffset.UnixEpoch);

    [Fact]
    public void Without_rules_every_area_is_on_except_the_optional_ones_which_are_born_off()
    {
        var ligadas = ResolucaoDeFuncionalidades.Ligadas([], Org, Unidade);
        Assert.Equal(CatalogoDeFuncionalidades.Todas.Where(f => f.LigadaPorPadrao).Select(f => f.Chave).Order(), ligadas.Order());
        Assert.DoesNotContain("orcamento", ligadas);
        Assert.Contains("financeiro", ligadas);
    }

    [Fact]
    public void An_area_born_off_is_switched_on_by_a_rule_and_goes_back_off_without_it()
    {
        var regras = new[] { Regra("orcamento", Org, null, true) };
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("orcamento", regras, Org, Unidade));
        Assert.False(ResolucaoDeFuncionalidades.Efetiva("orcamento", regras, Outra, null));
        var todas = new Dictionary<Guid, Guid?> { [Org] = null, [Outra] = null };
        Assert.Equal(1, ResolucaoDeFuncionalidades.Afetadas(regras, "orcamento", Org, null, null, todas));
        Assert.Equal(1, ResolucaoDeFuncionalidades.Afetadas(regras, "orcamento", null, null, true, todas));
    }

    [Fact]
    public void An_area_that_is_born_off_is_turned_on_by_any_rule_and_counts_who_changes()
    {
        const string area = CatalogoDeFuncionalidades.ResultadoDeEvento;
        var organizacoes = new Dictionary<Guid, Guid?> { [Org] = null, [Outra] = null };
        Assert.True(ResolucaoDeFuncionalidades.Efetiva(area, [Regra(area, Org, null, true)], Org, Unidade));
        Assert.False(ResolucaoDeFuncionalidades.Efetiva(area, [Regra(area, Org, null, true)], Outra, null));
        Assert.Equal(1, ResolucaoDeFuncionalidades.Afetadas([], area, Org, null, true, organizacoes));
        Assert.Equal(0, ResolucaoDeFuncionalidades.Afetadas([], area, Org, null, false, organizacoes));
    }

    [Fact]
    public void The_money_of_an_event_belongs_to_its_own_area_and_the_rest_of_the_calendar_does_not()
    {
        Assert.Equal(CatalogoDeFuncionalidades.ResultadoDeEvento, FuncionalidadesDasRotas.De("GET", "/calendario/itens/{id:guid}/financeiro"));
        Assert.Equal(CatalogoDeFuncionalidades.ResultadoDeEvento, FuncionalidadesDasRotas.De("PUT", "/calendario/itens/{id:guid}/financeiro"));
        Assert.Equal(CatalogoDeFuncionalidades.Calendario, FuncionalidadesDasRotas.De("GET", "/calendario/itens/{id:guid}"));
        Assert.Equal(CatalogoDeFuncionalidades.ResultadoDeEvento, FuncionalidadesDasRotas.De("GET", "/relatorios/eventos"));
        Assert.Equal(CatalogoDeFuncionalidades.ResultadoDeEvento, FuncionalidadesDasRotas.De("GET", "/relatorios/eventos/exportar"));
    }

    [Fact]
    public void The_unit_exception_beats_the_organization_which_beats_all()
    {
        var regras = new[]
        {
            Regra("estoque", null, null, false),
            Regra("estoque", Org, null, true),
            Regra("estoque", Org, Unidade, false),
            Regra("compras", null, null, false),
            Regra("compras", Org, Unidade, true),
        };

        Assert.False(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Org, Unidade));
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Org, Guid.NewGuid()));
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Org, null));
        Assert.False(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Outra, null));
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("compras", regras, Org, Unidade));
        Assert.False(ResolucaoDeFuncionalidades.Efetiva("compras", regras, Org, Guid.NewGuid()));
    }

    [Fact]
    public void The_count_of_affected_organizations_is_the_ones_whose_answer_changes()
    {
        var antes = new[] { Regra("estoque", Org, null, false) };
        var todas = new Dictionary<Guid, Guid?> { [Org] = null, [Outra] = null, [Guid.NewGuid()] = null };

        // Turning it off for all: the one already off does not change.
        Assert.Equal(2, ResolucaoDeFuncionalidades.Afetadas(antes, "estoque", null, null, false, todas));
        // Removing the rule of Org: it goes back to on.
        Assert.Equal(1, ResolucaoDeFuncionalidades.Afetadas(antes, "estoque", Org, null, null, todas));
        // Repeating what is already so: nothing.
        Assert.Equal(0, ResolucaoDeFuncionalidades.Afetadas(antes, "estoque", Org, null, false, todas));
        // A unit exception that turns it on inside an organization that has it off.
        Assert.Equal(1, ResolucaoDeFuncionalidades.Afetadas(antes, "estoque", Org, Unidade, true, todas));
    }

    [Fact]
    public void The_rule_of_a_plan_is_below_the_organization_and_above_the_rule_for_all()
    {
        var basico = Guid.NewGuid();
        var pro = Guid.NewGuid();
        var regras = new[]
        {
            new RegraDeFuncionalidade("estoque", null, null, true, "m", Guid.Empty, DateTimeOffset.MinValue),
            new RegraDeFuncionalidade("estoque", null, null, false, "m", Guid.Empty, DateTimeOffset.MinValue, basico),
            Regra("estoque", Outra, null, true),
        };

        Assert.False(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Org, null, basico));
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Org, null, pro));
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Org, null));
        // The organization's own rule beats its plan's.
        Assert.True(ResolucaoDeFuncionalidades.Efetiva("estoque", regras, Outra, null, basico));
        Assert.DoesNotContain("estoque", ResolucaoDeFuncionalidades.Ligadas(regras, Org, Unidade, basico));

        // Turning it on again for the plan changes only the organizations of the plan that follow it.
        var mapa = new Dictionary<Guid, Guid?> { [Org] = basico, [Outra] = basico, [Guid.NewGuid()] = pro, [Guid.NewGuid()] = null };
        Assert.Equal(1, ResolucaoDeFuncionalidades.Afetadas(regras, "estoque", null, null, true, mapa, basico));
        // Turning it off for all leaves the plan rule and Outra's rule alone: the organizations of pro and the one without a plan change.
        Assert.Equal(2, ResolucaoDeFuncionalidades.Afetadas(regras, "estoque", null, null, false, mapa));
    }

    [Theory]
    [InlineData("GET", "/estoque/insumos", "estoque")]
    [InlineData("POST", "/estoque/baixas", "estoque")]
    [InlineData("GET", "/relatorios/dashboard/widgets", "dashboard")]
    [InlineData("GET", "/relatorios/ao-vivo/fluxo", "painel-ao-vivo")]
    [InlineData("GET", "/relatorios/resumo-do-dia", "relatorios")]
    [InlineData("GET", "/comandas/{comandaId:guid}", "comandas")]
    [InlineData("GET", "/cardapio/produtos/gestao", "cardapio")]
    [InlineData("GET", "/cozinha/fila", "cozinha")]
    [InlineData("GET", "/assistente/configuracao", "assistente")]
    [InlineData("POST", "/financeiro/orcamento/copia", "orcamento")]
    [InlineData("GET", "/financeiro/categorias", "financeiro")]
    [InlineData("GET", "/cardapio/margem", "margem")]
    [InlineData("PUT", "/cardapio/margem/alvos/produtos/{id:guid}", "margem")]
    [InlineData("POST", "/cardapio/produtos", "cardapio")]
    public void A_route_belongs_to_the_area_of_its_prefix(string metodo, string padrao, string area) =>
        Assert.Equal(area, FuncionalidadesDasRotas.De(metodo, padrao));

    [Theory]
    [InlineData("GET", "/cardapio/produtos/busca")]
    [InlineData("GET", "/cardapio/categorias")]
    [InlineData("GET", "/pagamentos/metodos")]
    [InlineData("GET", "/sessao/permissoes")]
    [InlineData("GET", "/funcionalidades")]
    [InlineData("GET", "/comunicados")]
    [InlineData("GET", "/estoquefalso")]
    public void The_reads_the_screens_share_and_the_session_routes_belong_to_no_switchable_area(string metodo, string padrao) =>
        Assert.Null(FuncionalidadesDasRotas.De(metodo, padrao));

    [Fact]
    public void Every_area_of_the_route_table_is_in_the_closed_catalog()
    {
        Assert.All(FuncionalidadesDasRotas.Areas, area => Assert.True(CatalogoDeFuncionalidades.Existe(area), area));
    }
}
