using System.Net;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0275: the pure rules of the Control Tower entry (catalog, factory profiles, login lock, address list, audit chain). No database.</summary>
public sealed class PlataformaRulesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    // ---- the catalog and the five factory profiles (02d section 4) ----

    [Fact]
    public void The_platform_catalog_has_35_distinct_permissions_in_resource_action_form()
    {
        Assert.Equal(35, PermissoesDaPlataforma.Todas.Count);
        Assert.Equal(PermissoesDaPlataforma.Todas.Count, PermissoesDaPlataforma.Todas.Distinct(StringComparer.Ordinal).Count());
        Assert.All(PermissoesDaPlataforma.Todas, p => Assert.Matches("^[a-z][a-z_]*:[a-z][a-z_]*$", p));
    }

    [Theory]
    [InlineData(PerfisDaPlataforma.Super, 35)]
    [InlineData(PerfisDaPlataforma.Suporte, 8)]
    [InlineData(PerfisDaPlataforma.Financeiro, 18)]
    [InlineData(PerfisDaPlataforma.Operacoes, 15)]
    [InlineData(PerfisDaPlataforma.Leitura, 5)]
    public void Each_factory_profile_has_the_permissions_of_the_catalog_table(string perfil, int quantas)
    {
        var permissoes = PerfisDaPlataforma.PermissoesDe(perfil);
        Assert.Equal(quantas, permissoes.Count);
        Assert.All(permissoes, p => Assert.Contains(p, PermissoesDaPlataforma.Todas));
    }

    [Fact]
    public void The_profiles_differ_where_the_catalog_says_so()
    {
        Assert.True(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Suporte, PermissoesDaPlataforma.SuporteImpersonar));
        Assert.False(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Suporte, PermissoesDaPlataforma.SuporteImpersonarEscrita)); // write impersonation only by individual grant of the super admin
        Assert.True(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Financeiro, PermissoesDaPlataforma.AssinaturaRegistrarPagamento));
        Assert.False(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Financeiro, PermissoesDaPlataforma.AssinaturaBloquear));
        Assert.True(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Operacoes, PermissoesDaPlataforma.AssinaturaBloquear));
        Assert.False(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Leitura, PermissoesDaPlataforma.OrganizacaoCriar));
        Assert.True(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Leitura, PermissoesDaPlataforma.CobrancaVer));
        Assert.False(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Operacoes, PermissoesDaPlataforma.SegurancaEmergencia)); // only the super admin
    }

    [Fact]
    public void An_unknown_profile_or_permission_is_denied()
    {
        Assert.Empty(PerfisDaPlataforma.PermissoesDe("inventado"));
        Assert.Empty(PerfisDaPlataforma.PermissoesDe(null));
        Assert.False(PerfisDaPlataforma.Concede(PerfisDaPlataforma.Super, "nada:disso"));
        Assert.False(PerfisDaPlataforma.Existe("dono"));
    }

    // ---- login lock: five wrong attempts ----

    [Fact]
    public void The_fifth_wrong_attempt_starts_the_lock_and_it_ends_after_the_time()
    {
        var tentativas = new TentativasDeLogin(5, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30));
        for (var i = 0; i < 4; i++)
        {
            tentativas.RegistrarFalha("a@b.test", T0.AddSeconds(i));
            Assert.False(tentativas.Bloqueada("a@b.test", T0.AddSeconds(i)));
        }

        tentativas.RegistrarFalha("a@b.test", T0.AddSeconds(4));
        Assert.True(tentativas.Bloqueada("a@b.test", T0.AddSeconds(5)));
        Assert.False(tentativas.Bloqueada("outro@b.test", T0.AddSeconds(5)));
        Assert.False(tentativas.Bloqueada("a@b.test", T0.AddMinutes(16)));
    }

    [Fact]
    public void A_right_password_clears_the_failures_and_failures_far_apart_do_not_add_up()
    {
        var tentativas = new TentativasDeLogin(3, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30));
        tentativas.RegistrarFalha("a@b.test", T0);
        tentativas.RegistrarFalha("a@b.test", T0.AddSeconds(1));
        tentativas.RegistrarSucesso("a@b.test");
        tentativas.RegistrarFalha("a@b.test", T0.AddSeconds(2));
        Assert.False(tentativas.Bloqueada("a@b.test", T0.AddSeconds(3)));

        tentativas.RegistrarFalha("b@b.test", T0);
        tentativas.RegistrarFalha("b@b.test", T0.AddSeconds(1));
        tentativas.RegistrarFalha("b@b.test", T0.AddHours(2)); // outside the window: starts over
        Assert.False(tentativas.Bloqueada("b@b.test", T0.AddHours(2)));
    }

    [Fact]
    public void A_full_map_never_frees_a_locked_key_and_closes_when_every_key_is_locked()
    {
        var tentativas = new TentativasDeLogin(1, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), maximoDeChaves: 3);
        tentativas.RegistrarFalha("a@b.test", T0); // limit 1: locked at once
        tentativas.RegistrarFalha("b@b.test", T0.AddSeconds(1));
        Assert.True(tentativas.Bloqueada("a@b.test", T0.AddSeconds(2)));

        // Room for one more, so the map is full of locked keys: the new key is refused (closed), not free.
        tentativas.RegistrarFalha("c@b.test", T0.AddSeconds(2));
        tentativas.RegistrarFalha("d@b.test", T0.AddSeconds(3));
        Assert.True(tentativas.Bloqueada("d@b.test", T0.AddSeconds(4)));
        Assert.True(tentativas.Bloqueada("qualquer@b.test", T0.AddSeconds(4)));
        Assert.True(tentativas.Bloqueada("a@b.test", T0.AddSeconds(4))); // none of the locked ones was dropped

        // Once the locks end the map frees itself.
        Assert.False(tentativas.Bloqueada("d@b.test", T0.AddMinutes(16)));
    }

    [Fact]
    public void A_full_map_drops_the_oldest_unlocked_key_to_count_a_new_one()
    {
        var tentativas = new TentativasDeLogin(2, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), maximoDeChaves: 2);
        tentativas.RegistrarFalha("velha@b.test", T0);
        tentativas.RegistrarFalha("nova@b.test", T0.AddSeconds(1));
        tentativas.RegistrarFalha("terceira@b.test", T0.AddSeconds(2)); // drops velha
        tentativas.RegistrarFalha("terceira@b.test", T0.AddSeconds(3));
        Assert.True(tentativas.Bloqueada("terceira@b.test", T0.AddSeconds(4))); // the failures of the new key were counted
        Assert.False(tentativas.Bloqueada("velha@b.test", T0.AddSeconds(4)));
    }

    // ---- the address list ----

    [Theory]
    [InlineData("203.0.113.7", true)]
    [InlineData("203.0.113.8", false)]
    [InlineData("10.1.2.3", true)]
    [InlineData("11.0.0.1", false)]
    [InlineData("::1", true)]
    [InlineData("::2", false)]
    [InlineData("::ffff:203.0.113.7", true)] // IPv4 behind a dual-stack socket
    public void The_list_allows_single_addresses_and_ranges(string endereco, bool permitido)
    {
        var lista = new ListaDeIps(["203.0.113.7", "10.0.0.0/8", " ::1 "]);
        Assert.Equal(permitido, lista.Permite(IPAddress.Parse(endereco)));
    }

    [Fact]
    public void An_empty_list_allows_nobody_an_unknown_address_is_never_allowed_and_a_bad_entry_stops_the_host()
    {
        Assert.False(new ListaDeIps([]).Permite(IPAddress.Loopback));
        Assert.False(new ListaDeIps(["0.0.0.0/0"]).Permite(null));
        Assert.Throws<FormatException>(() => new ListaDeIps(["não é endereço"]));
        Assert.Throws<FormatException>(() => new ListaDeIps(["10.0.0.0/40"]));
    }

    // ---- the audit chain ----

    private static List<RegistroDeAuditoriaDaPlataforma> Cadeia(int quantos)
    {
        var lista = new List<RegistroDeAuditoriaDaPlataforma>();
        var anterior = CadeiaDeAuditoria.Genesis;
        for (var i = 1; i <= quantos; i++)
        {
            var semHash = new RegistroDeAuditoriaDaPlataforma(Guid.NewGuid(), i, Guid.NewGuid(), "administrador:entrar", "sucesso", "administrador", "x", null, "{\"a\":1}", "10.0.0.1", "corr", T0.AddSeconds(i), anterior, "");
            var registro = semHash with { Hash = CadeiaDeAuditoria.CalcularHash(semHash) };
            lista.Add(registro);
            anterior = registro.Hash;
        }

        return lista;
    }

    [Fact]
    public void An_untouched_chain_verifies()
    {
        var resultado = CadeiaDeAuditoria.Verificar(Cadeia(5));
        Assert.True(resultado.Integra);
        Assert.Equal(5, resultado.Registros);
        Assert.True(CadeiaDeAuditoria.Verificar([]).Integra);
    }

    [Fact]
    public void An_altered_record_is_found_at_its_sequence()
    {
        var cadeia = Cadeia(5);
        cadeia[2] = cadeia[2] with { Depois = "{\"a\":2}" };
        var resultado = CadeiaDeAuditoria.Verificar(cadeia);
        Assert.Equal(3, resultado.PrimeiraSequenciaViolada);
        Assert.Equal(ViolacaoDaCadeia.Alterado, resultado.Tipo);
    }

    [Fact]
    public void A_removed_record_and_a_relinked_one_are_found()
    {
        var removido = Cadeia(5);
        removido.RemoveAt(2);
        Assert.Equal(ViolacaoDaCadeia.Removido, CadeiaDeAuditoria.Verificar(removido).Tipo);

        var religado = Cadeia(5);
        religado[3] = religado[3] with { HashAnterior = "abc" };
        var resultado = CadeiaDeAuditoria.Verificar(religado);
        Assert.Equal(ViolacaoDaCadeia.Religado, resultado.Tipo);
        Assert.Equal(4, resultado.PrimeiraSequenciaViolada);
    }

    [Fact]
    public void Values_cannot_shift_into_their_neighbour_field()
    {
        var a = new RegistroDeAuditoriaDaPlataforma(Guid.Empty, 1, null, "x:y", "sucesso", "ab", "c", null, null, null, null, T0, "", "");
        var b = a with { ObjetoTipo = "a", ObjetoId = "bc" };
        Assert.NotEqual(CadeiaDeAuditoria.CalcularHash(a), CadeiaDeAuditoria.CalcularHash(b));
    }

    // ---- e-mail and password of an administrator ----

    [Theory]
    [InlineData(" Ana@Flow4.Test ", "ana@flow4.test", true)]
    [InlineData("sem-arroba", "", false)]
    [InlineData("a@@b", "", false)]
    [InlineData("com espaco@b.test", "", false)]
    [InlineData(null, "", false)]
    public void The_login_key_is_the_normalized_email(string? digitado, string esperado, bool valido)
    {
        Assert.Equal(valido, EmailDeAdministrador.TryNormalize(digitado, out var normalizado));
        Assert.Equal(esperado, normalizado);
        Assert.False(string.IsNullOrEmpty(EmailDeAdministrador.Chave(digitado)));
    }

    [Theory]
    [InlineData("curta", false)]
    [InlineData("uma-senha-de-dez", true)]
    public void The_password_rule_is_ten_characters_at_least(string senha, bool valida) => Assert.Equal(valida, SenhaDeAdministrador.Valida(senha));
}
