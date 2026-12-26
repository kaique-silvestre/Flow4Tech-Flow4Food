using System.Net;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Application;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0280: the rules of the global parameters (defaults, ranges, the allow list protections) and the service over in-memory ports (version check, restore, the subscription permission).</summary>
public sealed class PlataformaParametrosRulesTests
{
    private static readonly IPAddress Eu = IPAddress.Parse("203.0.113.7");

    private static ParametrosDaPlataforma ComIps(params string[] ips) =>
        new() { Acesso = new ParametrosDeAcesso { Ips = [.. ips.Select(ip => new IpPermitido { Endereco = ip })] } };

    [Fact]
    public void The_defaults_are_the_approved_ones_and_the_seed_is_the_host_list()
    {
        var p = ParametrosDaPlataforma.Padrao(["10.0.0.0/8", "::1"]);
        Assert.Equal((30, 5, "suspensa", "somente-leitura", 90), (p.Assinaturas.TesteDias, p.Assinaturas.ToleranciaDias, p.Assinaturas.FimDoTeste, p.Assinaturas.AcessoDaSuspensa, p.Assinaturas.JanelaDeLeituraDias));
        var l = p.Assinaturas.Limites;
        Assert.Equal((30, 15, 60, 15, 20), (l.ProrrogarTesteFinanceiroDias, l.ProrrogarTesteOperacoesDias, l.CortesiaDias, l.ExcecaoDias, l.AjustePercentual));
        Assert.Equal(["10.0.0.0/8", "::1"], p.Acesso.Ips.Select(i => i.Endereco));
    }

    [Fact]
    public void A_document_with_the_defaults_and_the_callers_address_is_valid()
    {
        Assert.Empty(RegrasDeParametros.Validar(ParametrosDaPlataforma.Padrao(["203.0.113.0/24"]), Eu));
    }

    [Theory]
    [InlineData("203.0.113.7")]
    [InlineData("203.0.113.0/24")]
    [InlineData("::ffff:203.0.113.7")]
    public void The_callers_own_address_or_a_range_that_holds_it_keeps_the_list_valid(string entrada)
    {
        Assert.Empty(RegrasDeParametros.Validar(ComIps(entrada, "198.51.100.1"), Eu));
    }

    [Fact]
    public void Leaving_out_the_callers_own_address_is_refused()
    {
        var problemas = RegrasDeParametros.Validar(ComIps("198.51.100.1", "10.0.0.0/8"), Eu);
        Assert.Contains(new ProblemaDeParametro("acesso.ips", "remove-o-proprio-ip"), problemas);
    }

    [Fact]
    public void An_unknown_callers_address_cannot_be_proved_and_is_refused()
    {
        Assert.Contains(new ProblemaDeParametro("acesso.ips", "remove-o-proprio-ip"), RegrasDeParametros.Validar(ComIps("203.0.113.7"), null));
    }

    [Fact]
    public void An_empty_list_is_refused()
    {
        Assert.Contains(new ProblemaDeParametro("acesso.ips", "lista-vazia"), RegrasDeParametros.Validar(ComIps(), Eu));
    }

    [Fact]
    public void An_invalid_or_repeated_address_is_refused_with_its_position()
    {
        var problemas = RegrasDeParametros.Validar(ComIps("203.0.113.7", "nao-e-ip", "203.0.113.7", "10.0.0.0/99"), Eu);
        Assert.Contains(new ProblemaDeParametro("acesso.ips[1].endereco", "invalido"), problemas);
        Assert.Contains(new ProblemaDeParametro("acesso.ips[2].endereco", "duplicado"), problemas);
        Assert.Contains(new ProblemaDeParametro("acesso.ips[3].endereco", "invalido"), problemas);
    }

    [Fact]
    public void More_than_the_maximum_of_addresses_is_refused()
    {
        var muitos = Enumerable.Range(0, RegrasDeParametros.MaximoDeIps + 1).Select(i => $"198.51.100.{i}").Append("203.0.113.7").ToArray();
        Assert.Contains(new ProblemaDeParametro("acesso.ips", "excede-o-maximo"), RegrasDeParametros.Validar(ComIps(muitos), Eu));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(365, true)]
    [InlineData(366, false)]
    public void The_trial_length_has_its_range(int dias, bool valido)
    {
        var p = ParametrosDaPlataforma.Padrao(["203.0.113.7"]);
        var problemas = RegrasDeParametros.Validar(p with { Assinaturas = p.Assinaturas with { TesteDias = dias } }, Eu);
        Assert.Equal(valido, problemas.Count == 0);
        Assert.Equal(!valido, problemas.Any(x => x is { Campo: "assinaturas.testeDias", Codigo: "fora-da-faixa" }));
    }

    [Fact]
    public void Options_texts_and_contact_are_checked()
    {
        var p = ParametrosDaPlataforma.Padrao(["203.0.113.7"]);
        var ruim = p with
        {
            Assinaturas = p.Assinaturas with { FimDoTeste = "outro", Limites = p.Assinaturas.Limites with { AjustePercentual = 101 } },
            Plataforma = p.Plataforma with { ContatoEmail = "sem-arroba", TextoSuspensa = "  ", LimiteUsuarios = 0 },
        };
        var campos = RegrasDeParametros.Validar(ruim, Eu).Select(x => x.Campo).ToList();
        Assert.Contains("assinaturas.fimDoTeste", campos);
        Assert.Contains("assinaturas.limites.ajustePercentual", campos);
        Assert.Contains("plataforma.contatoEmail", campos);
        Assert.Contains("plataforma.textoSuspensa", campos);
        Assert.Contains("plataforma.limiteUsuarios", campos);
    }

    [Fact]
    public void Texts_sent_as_null_are_refused_as_missing_and_never_break_the_rules()
    {
        var semTextos = ComIps("203.0.113.7") with
        {
            Assinaturas = new ParametrosDeAssinatura { FimDoTeste = null!, AcessoDaSuspensa = null! },
            Plataforma = new ParametrosDaPlataformaGeral { ContatoEmail = null!, ContatoTelefone = null!, TextoSuspensa = null!, TextoBloqueada = null!, TextoEncerrada = null! },
        };
        Assert.Equal(
            [("assinaturas.fimDoTeste", "invalido"), ("assinaturas.acessoDaSuspensa", "invalido"), ("plataforma.contatoEmail", "invalido"), ("plataforma.textoSuspensa", "obrigatorio"), ("plataforma.textoBloqueada", "obrigatorio"), ("plataforma.textoEncerrada", "obrigatorio")],
            RegrasDeParametros.Validar(semTextos, Eu).Select(x => (x.Campo, x.Codigo)));
        var normal = RegrasDeParametros.Normalizar(semTextos).Plataforma;
        Assert.All(new[] { normal.ContatoEmail, normal.ContatoTelefone, normal.TextoSuspensa, normal.TextoBloqueada, normal.TextoEncerrada }, t => Assert.Equal("", t));

        var ips = new ParametrosDaPlataforma { Acesso = new ParametrosDeAcesso { Ips = [new IpPermitido { Endereco = null!, Descricao = null! }, new IpPermitido { Endereco = "203.0.113.7", Descricao = new string('d', 121) }] } };
        Assert.Equal([("acesso.ips[0].endereco", "invalido"), ("acesso.ips[1].descricao", "tamanho")], RegrasDeParametros.Validar(ips, Eu).Select(x => (x.Campo, x.Codigo)));
        Assert.Equal(new IpPermitido(), RegrasDeParametros.Normalizar(ips).Acesso.Ips[0]);
    }

    [Fact]
    public void The_differences_name_the_fields_that_changed()
    {
        var a = ParametrosDaPlataforma.Padrao(["203.0.113.7"]);
        var b = a with { Assinaturas = a.Assinaturas with { TesteDias = 45 }, Acesso = ComIps("203.0.113.7", "10.0.0.1").Acesso };
        Assert.Equal(["assinaturas.testeDias", "acesso.ips"], RegrasDeParametros.Diferencas(a, b));
        Assert.Empty(RegrasDeParametros.Diferencas(a, a with { }));
    }

    // ---- the service over in-memory ports ----

    private sealed class Memoria : IVersoesDeParametros, IUnidadeDaPlataforma, IAuditoriaDaPlataforma, IAdministradores
    {
        public List<VersaoDeParametros> Linhas { get; } = [];

        public List<AuditEntry> Trilha { get; } = [];

        public string Perfil { get; set; } = PerfisDaPlataforma.Super;

        public Task<VersaoDeParametros?> UltimaAsync(CancellationToken ct) => Task.FromResult(Linhas.Count == 0 ? null : Linhas[^1]);

        public Task<VersaoDeParametros?> PorNumeroAsync(int versao, CancellationToken ct) => Task.FromResult(Linhas.Find(l => l.Versao == versao));

        public Task<IReadOnlyList<VersaoDeParametros>> HistoricoAsync(int limite, CancellationToken ct) => Task.FromResult<IReadOnlyList<VersaoDeParametros>>([.. Enumerable.Reverse(Linhas).Take(limite)]);

        public Task TravarAsync(CancellationToken ct) => Task.CompletedTask;

        public Task InserirAsync(VersaoDeParametros versao, CancellationToken ct)
        {
            Linhas.Add(versao);
            return Task.CompletedTask;
        }

        public Task<T> ExecutarAsync<T>(Func<CancellationToken, Task<T>> trabalho, CancellationToken cancellationToken = default) => trabalho(cancellationToken);

        public Task RegistrarAsync(AuditEntry entrada, string? ip, CancellationToken ct)
        {
            Trilha.Add(entrada);
            return Task.CompletedTask;
        }

        public Task RegistrarIsoladoAsync(AuditEntry entrada, string? ip, CancellationToken ct) => RegistrarAsync(entrada, ip, ct);

        public Task<ResultadoDaVerificacao> VerificarAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<Administrador?> PorIdAsync(Guid id, CancellationToken ct) => Task.FromResult<Administrador?>(new Administrador(id, "Adm", "a@b.c", Perfil, Perfil == PerfisDaPlataforma.Super, true, "x", false, null, 1));

        public Task<Administrador?> PorEmailAsync(string emailNormalizado, CancellationToken ct) => throw new NotSupportedException();

        public Task<Administrador?> ObterSuperAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> InserirAsync(NovoAdministrador administrador, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> TrocarSenhaAsync(Guid id, string novoHash, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<ResumoDeAdministrador>> ListarAsync(CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }

        public Task<FichaDeAdministrador?> ObterFichaAsync(Guid id, DateTimeOffset agora, CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }

        public Task<bool> DesativarAsync(Guid id, Guid por, DateTimeOffset agora, CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }

        public Task<bool> MudarPerfilAsync(Guid id, string perfil, CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }
    }

    private sealed class RelogioFixo : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    }

    private static (ConfiguracaoDaPlataforma Servico, Memoria Memoria) Montar(string perfil = PerfisDaPlataforma.Super)
    {
        var memoria = new Memoria { Perfil = perfil };
        var servico = new ConfiguracaoDaPlataforma(memoria, memoria, memoria, new AutorizacaoDaPlataforma(memoria, memoria), new OpcoesDoControl { IpsIniciais = ["203.0.113.0/24"] }, new RelogioFixo());
        return (servico, memoria);
    }

    [Fact]
    public async Task Without_a_saved_version_the_parameters_are_the_defaults_with_the_host_list()
    {
        var (servico, _) = Montar();
        var vigentes = await servico.LerAsync();
        Assert.Equal(0, vigentes.Versao);
        Assert.Equal(["203.0.113.0/24"], vigentes.Parametros.Acesso.Ips.Select(i => i.Endereco));
        Assert.True((await servico.IpsAsync()).Permite(Eu));
    }

    [Fact]
    public async Task A_save_needs_a_reason_and_a_restore_copies_an_old_version_as_a_new_one()
    {
        var (servico, memoria) = Montar();
        var adm = Guid.NewGuid();
        var v0 = (await servico.LerAsync()).Parametros;
        var semMotivo = await servico.SalvarAsync(adm, 0, " ", v0 with { Plataforma = v0.Plataforma with { LimiteUsuarios = 20 } }, Eu);
        Assert.Equal(StatusDaConfiguracao.Invalida, semMotivo.Status);
        Assert.Contains(new ProblemaDeParametro("motivo", "obrigatorio"), semMotivo.Problemas);

        var v1 = await servico.SalvarAsync(adm, 0, "Mais usuarios", v0 with { Plataforma = v0.Plataforma with { LimiteUsuarios = 20 } }, Eu);
        Assert.Equal(1, v1.Vigentes!.Versao);
        var v2 = await servico.SalvarAsync(adm, 1, "Menos usuarios", v1.Vigentes.Parametros with { Plataforma = v1.Vigentes.Parametros.Plataforma with { LimiteUsuarios = 5 } }, Eu);
        Assert.Equal(2, v2.Vigentes!.Versao);
        var v3 = await servico.RestaurarAsync(adm, 1, 2, "Voltar ao anterior", Eu);
        Assert.Equal(3, v3.Vigentes!.Versao);
        Assert.Equal(20, v3.Vigentes.Parametros.Plataforma.LimiteUsuarios);
        Assert.Equal(1, memoria.Linhas[^1].RestauraVersao);
        Assert.Equal(3, memoria.Linhas.Count);
        Assert.Equal(["configuracao-plataforma:salvar", "configuracao-plataforma:salvar", "configuracao-plataforma:restaurar"], memoria.Trilha.Select(t => t.Action));
    }

    [Fact]
    public async Task A_write_over_a_newer_version_and_an_unknown_version_are_refused_and_nothing_is_written()
    {
        var (servico, memoria) = Montar();
        var p = (await servico.LerAsync()).Parametros;
        var mudado = p with { Plataforma = p.Plataforma with { LimiteUnidades = 3 } };
        Assert.Equal(StatusDaConfiguracao.Salva, (await servico.SalvarAsync(Guid.NewGuid(), 0, "Primeira", mudado, Eu)).Status);
        var velho = await servico.SalvarAsync(Guid.NewGuid(), 0, "Atrasada", p, Eu);
        Assert.Equal((StatusDaConfiguracao.VersaoDesatualizada, 1), (velho.Status, velho.VersaoAtual));
        Assert.Equal(StatusDaConfiguracao.VersaoInexistente, (await servico.RestaurarAsync(Guid.NewGuid(), 9, 1, "Nao existe", Eu)).Status);
        Assert.Equal(StatusDaConfiguracao.SemMudanca, (await servico.SalvarAsync(Guid.NewGuid(), 1, "Igual", mudado, Eu)).Status);
        Assert.Single(memoria.Linhas);
    }

    [Fact]
    public async Task Restoring_a_version_that_leaves_out_the_callers_address_is_refused()
    {
        var (servico, memoria) = Montar();
        var p = (await servico.LerAsync()).Parametros;
        Assert.Equal(StatusDaConfiguracao.Salva, (await servico.SalvarAsync(Guid.NewGuid(), 0, "So a rede nova", p with { Acesso = ComIps("198.51.100.0/24", "203.0.113.7").Acesso }, Eu)).Status);
        Assert.Equal(StatusDaConfiguracao.Salva, (await servico.SalvarAsync(Guid.NewGuid(), 1, "Volta para a rede", p with { Acesso = ComIps("203.0.113.7").Acesso, Plataforma = p.Plataforma with { LimiteUnidades = 2 } }, Eu)).Status);
        var recusa = await servico.RestaurarAsync(Guid.NewGuid(), 1, 2, "Restaurar de outro lugar", IPAddress.Parse("192.0.2.9"));
        Assert.Equal(StatusDaConfiguracao.Invalida, recusa.Status);
        Assert.Contains(new ProblemaDeParametro("acesso.ips", "remove-o-proprio-ip"), recusa.Problemas);
        Assert.Equal(2, memoria.Linhas.Count);
    }

    [Fact]
    public async Task Changing_the_subscription_policy_needs_its_own_permission()
    {
        var (servico, memoria) = Montar(PerfisDaPlataforma.Financeiro);
        var p = (await servico.LerAsync()).Parametros;
        var recusa = await servico.SalvarAsync(Guid.NewGuid(), 0, "Mudar o teste", p with { Assinaturas = p.Assinaturas with { TesteDias = 14 } }, Eu);
        Assert.Equal(StatusDaConfiguracao.SemPermissao, recusa.Status);
        Assert.Empty(memoria.Linhas);
        // The same profile may change the other groups through the service (the route decides configuracao_plataforma:editar).
        var ok = await servico.SalvarAsync(Guid.NewGuid(), 0, "Mudar o contato", p with { Plataforma = p.Plataforma with { ContatoTelefone = "(48) 99999-0000" } }, Eu);
        Assert.Equal(StatusDaConfiguracao.Salva, ok.Status);
    }
}
