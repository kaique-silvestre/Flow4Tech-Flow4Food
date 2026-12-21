using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Plataforma.Application;

namespace Flow4Tech.Tests;

/// <summary>F4-0285: the pure rules of plans and limits (what a plan may hold, the effective limit, the refusal of a limit below the use). No database.</summary>
public sealed class PlanosRulesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static PlanoDaOrganizacao Plano(int? usuarios, int? unidades) => new(Guid.NewGuid(), "Plano", usuarios, unidades);

    private static PlanoDaPlataforma Catalogo(int? usuarios, int? unidades) => new(Guid.NewGuid(), "Plano", new Money(9900, "BRL"), usuarios, unidades, true, T0, T0);

    private static ResumoDaOrganizacao Organizacao(int usuarios, int unidades, int? proprio = null) =>
        new(Guid.NewGuid(), "Casa", null, null, null, null, null, null, proprio, unidades, usuarios, null, null, null, T0);

    [Fact]
    public void The_effective_unit_limit_is_the_own_one_then_the_plans_then_the_default_and_null_means_no_limit()
    {
        Assert.Equal(3, LimiteDeUnidades.Efetivo(3, Plano(null, 1)));
        Assert.Equal(2, LimiteDeUnidades.Efetivo(null, Plano(null, 2)));
        Assert.Null(LimiteDeUnidades.Efetivo(null, Plano(null, null)));
        Assert.Equal(LimiteDeUnidades.Padrao, LimiteDeUnidades.Efetivo(null, null));
        Assert.True(LimiteDeUnidades.Permite(1_000_000, null));
        Assert.True(LimiteDeUnidades.Permite(1, 2));
        Assert.False(LimiteDeUnidades.Permite(2, 2));
    }

    [Theory]
    [InlineData("Piloto", null, null, null, true)]
    [InlineData("Essencial", 9900L, 10, 1, true)]
    [InlineData("  ", 0L, 1, 1, false)]
    [InlineData("", null, null, null, false)]
    [InlineData("Caro", 100_000_000_001L, null, null, false)]
    [InlineData("Negativo", -1L, null, null, false)]
    [InlineData("Zero usuarios", null, 0, null, false)]
    [InlineData("Muitas unidades", null, null, 1001, false)]
    [InlineData("Maximos", 100_000_000_000L, 100_000, 1000, true)]
    public void A_plan_holds_a_name_a_price_from_zero_and_limits_from_one(string nome, long? preco, int? usuarios, int? unidades, bool valido) =>
        Assert.Equal(valido, RegrasDePlanos.Valido(nome, preco, usuarios, unidades));

    [Fact]
    public void A_name_over_eighty_characters_is_refused() => Assert.False(RegrasDePlanos.Valido(new string('a', 81), null, null, null));

    [Fact]
    public void A_user_limit_below_the_use_of_any_organization_of_the_plan_is_refused_and_a_limit_equal_to_the_use_is_accepted()
    {
        var casas = new[] { Organizacao(usuarios: 3, unidades: 1), Organizacao(usuarios: 7, unidades: 1) };

        Assert.Equal(RegrasDePlanos.UsuariosAbaixoDoUso, RegrasDePlanos.RecusaDosLimites(6, null, casas));
        Assert.Null(RegrasDePlanos.RecusaDosLimites(7, null, casas));
        Assert.Null(RegrasDePlanos.RecusaDosLimites(null, null, casas));
    }

    [Fact]
    public void The_unit_limit_of_a_plan_only_counts_for_organizations_without_an_own_limit()
    {
        var comProprio = Organizacao(usuarios: 1, unidades: 5, proprio: 5);
        var semProprio = Organizacao(usuarios: 1, unidades: 2);

        Assert.Null(RegrasDePlanos.RecusaDosLimites(null, 1, [comProprio]));
        Assert.Equal(RegrasDePlanos.UnidadesAbaixoDoUso, RegrasDePlanos.RecusaDosLimites(null, 1, [comProprio, semProprio]));
        Assert.Null(RegrasDePlanos.RecusaDosLimites(null, 2, [comProprio, semProprio]));
    }

    [Fact]
    public void Moving_one_organization_to_a_plan_follows_the_same_rule()
    {
        Assert.Equal(RegrasDePlanos.UsuariosAbaixoDoUso, RegrasDePlanos.RecusaDaTroca(Catalogo(2, null), usuarios: 3, unidades: 1, limiteProprioDeUnidades: null));
        Assert.Equal(RegrasDePlanos.UnidadesAbaixoDoUso, RegrasDePlanos.RecusaDaTroca(Catalogo(null, 1), usuarios: 1, unidades: 2, limiteProprioDeUnidades: null));
        Assert.Null(RegrasDePlanos.RecusaDaTroca(Catalogo(null, 1), usuarios: 1, unidades: 2, limiteProprioDeUnidades: 2));
        Assert.Null(RegrasDePlanos.RecusaDaTroca(Catalogo(null, null), usuarios: 500, unidades: 50, limiteProprioDeUnidades: null));
    }
}
