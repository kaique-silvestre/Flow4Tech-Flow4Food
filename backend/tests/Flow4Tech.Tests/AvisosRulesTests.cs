using Flow4Tech.Financeiro.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Notificacoes.Domain;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0305: the pure rules of who receives a notice, the due-date stages and the body of the e-mail (no database).</summary>
public sealed class AvisosRulesTests
{
    private static readonly Guid PerfilA = Guid.NewGuid();
    private static readonly Guid PerfilB = Guid.NewGuid();
    private static readonly TipoDeAviso Livre = TiposDeAviso.Achar(TiposDeAviso.ContaVenceHoje)!;
    private static readonly TipoDeAviso Travado = TiposDeAviso.Achar(TiposDeAviso.ContaAtrasada)!;

    [Fact]
    public void Who_may_act_gets_the_action_and_the_rest_nothing_by_default()
    {
        var quem = new[] { new CandidatoAoAviso(Guid.NewGuid(), true, []), new CandidatoAoAviso(Guid.NewGuid(), false, [PerfilA]) };
        var r = RegrasDeDestinatarios.Resolver(Livre, quem, []);
        Assert.Equal([(quem[0].UsuarioId, NaturezaDoAviso.Acao)], r.Select(d => (d.UsuarioId, d.Natureza)));
    }

    [Fact]
    public void An_adjustment_can_silence_an_actor_or_give_the_notice_to_a_non_actor_but_never_the_action()
    {
        var ator = new CandidatoAoAviso(Guid.NewGuid(), true, [PerfilA]);
        var leitor = new CandidatoAoAviso(Guid.NewGuid(), false, [PerfilB]);
        var r = RegrasDeDestinatarios.Resolver(Livre, [ator, leitor], [new AjusteDeDestinatario(PerfilA, false), new AjusteDeDestinatario(PerfilB, true)]);
        Assert.Equal([(leitor.UsuarioId, NaturezaDoAviso.Aviso)], r.Select(d => (d.UsuarioId, d.Natureza)));
    }

    [Fact]
    public void A_mandatory_kind_ignores_every_adjustment()
    {
        var ator = new CandidatoAoAviso(Guid.NewGuid(), true, [PerfilA]);
        var leitor = new CandidatoAoAviso(Guid.NewGuid(), false, [PerfilB]);
        var r = RegrasDeDestinatarios.Resolver(Travado, [ator, leitor], [new AjusteDeDestinatario(PerfilA, false), new AjusteDeDestinatario(PerfilB, true)]);
        Assert.Equal([(ator.UsuarioId, NaturezaDoAviso.Acao)], r.Select(d => (d.UsuarioId, d.Natureza)));
    }

    [Fact]
    public void A_kind_that_only_informs_hands_out_the_notice_even_to_who_may_act()
    {
        var ator = new CandidatoAoAviso(Guid.NewGuid(), true, [PerfilA]);
        var calado = new CandidatoAoAviso(Guid.NewGuid(), true, [PerfilB]);
        foreach (var chave in new[] { TiposDeAviso.ContaPaga, TiposDeAviso.ContaRecebida })
        {
            var r = RegrasDeDestinatarios.Resolver(TiposDeAviso.Achar(chave)!, [ator, calado], [new AjusteDeDestinatario(PerfilB, false)]);
            Assert.Equal([(ator.UsuarioId, NaturezaDoAviso.Aviso)], r.Select(d => (d.UsuarioId, d.Natureza)));
        }
    }

    [Property]
    public Property Nobody_who_may_not_act_ever_gets_an_action(bool[] podeAgir, bool[] recebe)
    {
        var quem = podeAgir.Select(p => new CandidatoAoAviso(Guid.NewGuid(), p, [PerfilA, PerfilB])).ToList();
        var ajustes = recebe.Select((r, i) => new AjusteDeDestinatario(i % 2 == 0 ? PerfilA : PerfilB, r)).ToList();
        var pode = quem.Where(c => c.PodeAgir).Select(c => c.UsuarioId).ToHashSet();
        var saida = RegrasDeDestinatarios.Resolver(Livre, quem, ajustes);
        return saida.All(d => d.Natureza != NaturezaDoAviso.Acao || pode.Contains(d.UsuarioId)).ToProperty();
    }

    [Fact]
    public void The_stage_follows_the_due_date()
    {
        var hoje = new DateOnly(2030, 5, 10);
        Assert.Equal(TiposDoAviso.ContaAtrasada, AvisosDeVencimento.Estagio(hoje.AddDays(-1), hoje).Tipo);
        Assert.Equal(TiposDoAviso.ContaVenceHoje, AvisosDeVencimento.Estagio(hoje, hoje).Tipo);
        Assert.Equal(TiposDoAviso.ContaVenceEmBreve, AvisosDeVencimento.Estagio(hoje.AddDays(3), hoje).Tipo);
    }

    [Fact]
    public async Task The_email_is_generic_and_goes_only_to_who_got_a_new_action()
    {
        var email = new EmailGravador();
        var ator = Guid.NewGuid();
        var central = new CentralDeAvisos(null!, new LojaEmMemoria(), new CandidatosFixos([new CandidatoAoAviso(ator, true, []), new CandidatoAoAviso(Guid.NewGuid(), false, [])]), email, null!, new RelogioFixo());
        var org = new OrganizationContext(Guid.NewGuid(), Guid.NewGuid());
        var pedido = new PedidoDeAviso(TiposDeAviso.ContaAtrasada, "conta-pagar:1", org.UnitId, "Conta a pagar atrasada", "Fornecedor Zé da Silva: R$ 1.234,56 em 01/01/2030", "/financeiro");

        await central.PublicarAsync(org, pedido, CancellationToken.None);
        await central.PublicarAsync(org, pedido, CancellationToken.None);

        var enviado = Assert.Single(email.Enviados);
        Assert.Equal(ator, enviado.Usuario);
        var tudo = enviado.Assunto + " " + enviado.Texto;
        Assert.DoesNotContain("1.234", tudo, StringComparison.Ordinal);
        Assert.DoesNotContain("Silva", tudo, StringComparison.Ordinal);
        Assert.DoesNotContain("R$", tudo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_kind_without_a_subject_never_sends_an_email()
    {
        var email = new EmailGravador();
        var garcom = Guid.NewGuid();
        var central = new CentralDeAvisos(null!, new LojaEmMemoria(), new CandidatosFixos([new CandidatoAoAviso(garcom, true, [])]), email, null!, new RelogioFixo());
        var org = new OrganizationContext(Guid.NewGuid(), Guid.NewGuid());

        await central.PublicarAsync(org, new PedidoDeAviso(TiposDoAviso.ItemRecusado, "item:1", org.UnitId, "Item recusado", "Picanha", null, garcom), CancellationToken.None);

        Assert.Empty(email.Enviados);
    }

    private sealed class EmailGravador : IEmailDeAviso
    {
        public List<(Guid Usuario, string Assunto, string Texto)> Enviados { get; } = [];

        public Task<bool> EnviarAsync(OrganizationContext organization, Guid usuarioId, string assunto, string texto, CancellationToken cancellationToken)
        {
            Enviados.Add((usuarioId, assunto, texto));
            return Task.FromResult(true);
        }
    }

    private sealed class CandidatosFixos(IReadOnlyList<CandidatoAoAviso> lista) : ICandidatosAoAviso
    {
        public Task<IReadOnlyList<CandidatoAoAviso>> ListarAsync(OrganizationContext organization, Guid? unidadeId, string permissaoParaAgir, Guid? somente, CancellationToken cancellationToken) => Task.FromResult(lista);
    }

    private sealed class RelogioFixo : IClock
    {
        public DateTimeOffset UtcNow => new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class LojaEmMemoria : IAvisoStore
    {
        private readonly HashSet<(Guid, string)> _chaves = [];

        public Task<int> AtualizarTextoAsync(Guid organizationId, string chave, string texto, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> InserirAsync(Guid organizationId, Aviso aviso, bool podeRepetir, CancellationToken cancellationToken) => Task.FromResult(_chaves.Add((aviso.UsuarioId, aviso.Chave)));

        public Task<int> ResolverAsync(Guid organizationId, string fato, string? manterTipo, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<int> EncerrarAsync(Guid organizationId, string chave, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<int> ResolverAusentesAsync(Guid organizationId, Guid unidadeId, string tipo, IReadOnlyCollection<string> chavesDePe, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<IReadOnlyList<Aviso>> ListarAsync(Guid organizationId, Guid usuarioId, string? natureza, int limite, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Aviso>>([]);

        public Task<IReadOnlyList<Aviso>> MarcadoresAsync(Guid organizationId, Guid usuarioId, DateOnly de, DateOnly ate, IReadOnlyCollection<string> tipos, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Aviso>>([]);

        public Task<ContadoresDeAvisos> ContarAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken) => Task.FromResult(new ContadoresDeAvisos(0, 0));

        public Task<int> MarcarLidosAsync(Guid organizationId, Guid usuarioId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<IReadOnlyList<AjusteDeDestinatario>> AjustesAsync(Guid organizationId, string tipo, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AjusteDeDestinatario>>([]);

        public Task<bool> PerfisExistemAsync(Guid organizationId, IReadOnlyCollection<Guid> perfis, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task SubstituirAjustesAsync(Guid organizationId, string tipo, IReadOnlyList<AjusteDeDestinatario> ajustes, Guid por, DateTimeOffset now, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
