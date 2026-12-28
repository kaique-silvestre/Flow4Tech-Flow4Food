using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Notificacoes.Domain;

namespace Flow4Tech.Notificacoes.Application;

[PermissionCatalog]
public static class NotificacoesPermissions
{
    /// <summary>See and mark as read the person's own notices (the bell). Every account has it.</summary>
    public const string VerProprios = "notificacao:ver-proprios";

    /// <summary>Choose, per profile, who receives each kind of notice (the mandatory kinds stay locked).</summary>
    public const string DestinatariosDefinir = "notificacao:destinatarios-definir";
}

[AuditCatalog]
public static class NotificacoesAuditActions
{
    public const string DestinatariosDefinir = "notificacao:destinatarios-definir";

    public const string MarcarLida = "notificacao:marcar-lida";
}

/// <summary>The kinds other modules raise (the catalog itself is in the Domain; modules name a kind only through here).</summary>
public static class TiposDoAviso
{
    public const string ContaVenceEmBreve = TiposDeAviso.ContaVenceEmBreve;

    public const string ContaVenceHoje = TiposDeAviso.ContaVenceHoje;

    public const string ContaAtrasada = TiposDeAviso.ContaAtrasada;

    public const string RepasseAtrasado = TiposDeAviso.RepasseAtrasado;

    public const string FiadoVencido = TiposDeAviso.FiadoVencido;

    public const string ContaPaga = TiposDeAviso.ContaPaga;

    public const string ContaRecebida = TiposDeAviso.ContaRecebida;

    public const string RelatorioPronto = TiposDeAviso.RelatorioPronto;

    public const string ExportacaoIncomum = TiposDeAviso.ExportacaoIncomum;
    public const string ImportacaoConcluida = TiposDeAviso.ImportacaoConcluida;

    public const string PacoteDoContadorPronto = TiposDeAviso.PacoteDoContadorPronto;

    public const string ArquivamentoProximo = TiposDeAviso.ArquivamentoProximo;

    public const string RestauracaoPronta = TiposDeAviso.RestauracaoPronta;

    public const string LembreteDoCalendario = TiposDeAviso.LembreteDoCalendario;

    public const string PedidoPronto = TiposDeAviso.PedidoPronto;

    public const string ItemRecusado = TiposDeAviso.ItemRecusado;

    public const string ImpressaoFalhou = TiposDeAviso.ImpressaoFalhou;

    public const string PrecoDeCompraSubiu = TiposDeAviso.PrecoDeCompraSubiu;

    public const string OrcamentoPertoDoLimite = TiposDeAviso.OrcamentoPertoDoLimite;

    public const string OrcamentoEstourado = TiposDeAviso.OrcamentoEstourado;

    public const string ProdutoAbaixoDaMargem = TiposDeAviso.ProdutoAbaixoDaMargem;

    public const string AssistentePertoDoTeto = TiposDeAviso.AssistentePertoDoTeto;

    public const string AssistenteNoTeto = TiposDeAviso.AssistenteNoTeto;

    /// <summary>The kinds as other modules may list them (key and area).</summary>
    public static IReadOnlyList<TipoPublico> Catalogo { get; } = [.. TiposDeAviso.Todos.Select(t => new TipoPublico(t.Chave, t.Area))];

    public static bool Existe(string? chave) => TiposDeAviso.Achar(chave) is not null;
}

public sealed record TipoPublico(string Chave, string Area);

/// <summary>A notice of one person as the bell shows it. <c>Natureza</c>: acao or aviso.</summary>
public sealed record Aviso(Guid Id, Guid UsuarioId, Guid? UnidadeId, string Tipo, string Area, string Gravidade, string Natureza, string Chave, string Titulo, string Texto, string? Link, DateTimeOffset CriadoEm, DateTimeOffset? LidaEm, DateTimeOffset? ResolvidaEm, DateOnly? Data = null);

public sealed record ContadoresDeAvisos(int Acoes, int Avisos);

public sealed record ListaDeAvisos(ContadoresDeAvisos Contadores, IReadOnlyList<Aviso> Itens);

/// <summary>What another module asks the center to raise. <paramref name="Fato"/> names the thing that happened (it is how a later <see cref="IAvisos.ResolverAsync"/> finds the Action); the same fact and kind notify a person once. <paramref name="SomenteUsuario"/> narrows the notice to ONE person (the one who asked for something); it never widens who may receive it. <paramref name="PodeRepetir"/>: the fact can happen again after it was settled (an order that goes back and is ready once more), and then the person is told again.</summary>
public sealed record PedidoDeAviso(string Tipo, string Fato, Guid? UnidadeId, string Titulo, string Texto, string? Link, Guid? SomenteUsuario = null, DateOnly? Data = null, bool PodeRepetir = false);

/// <summary>
/// The door other modules use (ADR of the center). Both calls join the unit of work in progress of <paramref name="organization"/>: they never open one. Publishing is idempotent per person, fact and kind
/// (a repeated call, a restart of the round, two servers: still one notice).
/// </summary>
public interface IAvisos
{
    Task PublicarAsync(OrganizationContext organization, PedidoDeAviso pedido, CancellationToken cancellationToken);

    /// <summary>The fact is settled (the bill was paid or cancelled): every open Action about it is resolved for everybody. <paramref name="manterTipo"/> keeps the Action of that kind open (the stage that just superseded the others).</summary>
    Task ResolverAsync(OrganizationContext organization, string fato, CancellationToken cancellationToken, string? manterTipo = null);

    /// <summary>The fact is settled and nobody needs to hear of it any more: its notice of that kind leaves the center, an Action or a Notice.</summary>
    Task EncerrarAsync(OrganizationContext organization, string tipo, string fato, CancellationToken cancellationToken);

    /// <summary>The fact still stands but its words changed (a count went down): the open notice of that kind says the new text, and nobody is told again.</summary>
    Task AtualizarTextoAsync(OrganizationContext organization, string tipo, string fato, string texto, CancellationToken cancellationToken);

    /// <summary>For a round that knows every fact of a kind still standing in the unit: the open Actions of <paramref name="tipo"/> there about any other fact are resolved for everybody.</summary>
    Task ResolverAusentesAsync(OrganizationContext organization, string tipo, IReadOnlyCollection<string> fatosDePe, CancellationToken cancellationToken);
}

/// <summary>Port: the people who may be told about something in a unit. The host adapts the authorization engine (who may do <paramref name="permissaoParaAgir"/> there). With <c>somente</c>, only that person is looked at. Runs inside the unit of work in progress.</summary>
public interface ICandidatosAoAviso
{
    Task<IReadOnlyList<CandidatoAoAviso>> ListarAsync(OrganizationContext organization, Guid? unidadeId, string permissaoParaAgir, Guid? somente, CancellationToken cancellationToken);
}

/// <summary>Port: the e-mail channel. Best effort: false when the person has no usable address or the provider failed. The subject and body are built by the center and carry no sensitive data.</summary>
public interface IEmailDeAviso
{
    Task<bool> EnviarAsync(OrganizationContext organization, Guid usuarioId, string assunto, string texto, CancellationToken cancellationToken);
}

public interface IAvisoStore
{
    /// <summary>False when the person already has this notice (same key). With <paramref name="podeRepetir"/>, one already resolved comes back as new.</summary>
    Task<bool> InserirAsync(Guid organizationId, Aviso aviso, bool podeRepetir, CancellationToken cancellationToken);

    /// <summary>Resolves the notice with that key for everybody, whatever its nature.</summary>
    Task<int> EncerrarAsync(Guid organizationId, string chave, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Rewrites the text of the open notices with that key, whoever has them; read or not, they stay as they were.</summary>
    Task<int> AtualizarTextoAsync(Guid organizationId, string chave, string texto, CancellationToken cancellationToken);

    Task<int> ResolverAsync(Guid organizationId, string fato, string? manterTipo, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Resolves the open Actions of the kind in the unit whose key is not in <paramref name="chavesDePe"/>.</summary>
    Task<int> ResolverAusentesAsync(Guid organizationId, Guid unidadeId, string tipo, IReadOnlyCollection<string> chavesDePe, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<Aviso>> ListarAsync(Guid organizationId, Guid usuarioId, string? natureza, int limite, CancellationToken cancellationToken);

    /// <summary>The person's notices of the given kinds whose date falls in [<paramref name="de"/>, <paramref name="ate"/>]; a notice without a date, or already resolved, never comes.</summary>
    Task<IReadOnlyList<Aviso>> MarcadoresAsync(Guid organizationId, Guid usuarioId, DateOnly de, DateOnly ate, IReadOnlyCollection<string> tipos, CancellationToken cancellationToken);

    Task<ContadoresDeAvisos> ContarAsync(Guid organizationId, Guid usuarioId, CancellationToken cancellationToken);

    /// <summary>Marks as read the person's own notices (the given ones, or all when <paramref name="ids"/> is null); only unread ones count.</summary>
    Task<int> MarcarLidosAsync(Guid organizationId, Guid usuarioId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<AjusteDeDestinatario>> AjustesAsync(Guid organizationId, string tipo, CancellationToken cancellationToken);

    /// <summary>True when every profile exists in the organization.</summary>
    Task<bool> PerfisExistemAsync(Guid organizationId, IReadOnlyCollection<Guid> perfis, CancellationToken cancellationToken);

    Task SubstituirAjustesAsync(Guid organizationId, string tipo, IReadOnlyList<AjusteDeDestinatario> ajustes, Guid por, DateTimeOffset now, CancellationToken cancellationToken);
}

public enum ResultadoDosAvisos
{
    Ok,

    TipoInvalido,

    /// <summary>The kind is mandatory: its recipients cannot be adjusted.</summary>
    Obrigatorio,

    PerfilInexistente,
}

public sealed record TipoComAjustes(string Chave, string Area, string Gravidade, bool Obrigatorio, IReadOnlyList<AjusteDeDestinatario> Ajustes);

public sealed record RespostaDosAvisos(ResultadoDosAvisos Resultado, IReadOnlyList<TipoComAjustes>? Tipos = null);

public sealed class CentralDeAvisos(
    IUnitOfWork unitOfWork,
    IAvisoStore store,
    ICandidatosAoAviso candidatos,
    IEmailDeAviso email,
    IAuditLog audit,
    IClock clock) : IAvisos
{
    public const int LimiteDaLista = 100;

    private const string TextoDoEmail = "Há um novo aviso para você na central do Flow4Tech. Entre no sistema para ver os detalhes.";

    public async Task PublicarAsync(OrganizationContext organization, PedidoDeAviso pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(pedido);
        var tipo = TiposDeAviso.Achar(pedido.Tipo) ?? throw new ArgumentException("Unknown notice kind.", nameof(pedido));
        var quem = await candidatos.ListarAsync(organization, pedido.UnidadeId, tipo.PermissaoParaAgir, pedido.SomenteUsuario, cancellationToken);
        var ajustes = await store.AjustesAsync(organization.OrganizationId, tipo.Chave, cancellationToken);
        var agora = clock.UtcNow;
        foreach (var destino in RegrasDeDestinatarios.Resolver(tipo, quem, ajustes).Where(d => pedido.SomenteUsuario is null || d.UsuarioId == pedido.SomenteUsuario))
        {
            var aviso = new Aviso(EntityId.New().Value, destino.UsuarioId, pedido.UnidadeId, tipo.Chave, tipo.Area, tipo.Gravidade, destino.Natureza, ChaveDoAviso(pedido.Fato, tipo.Chave), pedido.Titulo, pedido.Texto, pedido.Link, agora, null, null, pedido.Data);
            if (await store.InserirAsync(organization.OrganizationId, aviso, pedido.PodeRepetir, cancellationToken) && destino.Natureza == NaturezaDoAviso.Acao && tipo.AssuntoDoEmail is { } assunto)
            {
                _ = await email.EnviarAsync(organization, destino.UsuarioId, assunto, TextoDoEmail, cancellationToken);
            }
        }
    }

    public Task ResolverAsync(OrganizationContext organization, string fato, CancellationToken cancellationToken, string? manterTipo = null)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return store.ResolverAsync(organization.OrganizationId, fato, manterTipo, clock.UtcNow, cancellationToken);
    }

    public Task EncerrarAsync(OrganizationContext organization, string tipo, string fato, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return store.EncerrarAsync(organization.OrganizationId, ChaveDoAviso(fato, tipo), clock.UtcNow, cancellationToken);
    }

    public Task AtualizarTextoAsync(OrganizationContext organization, string tipo, string fato, string texto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return store.AtualizarTextoAsync(organization.OrganizationId, ChaveDoAviso(fato, tipo), texto, cancellationToken);
    }

    public Task ResolverAusentesAsync(OrganizationContext organization, string tipo, IReadOnlyCollection<string> fatosDePe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(fatosDePe);
        return store.ResolverAusentesAsync(organization.OrganizationId, organization.UnitId, tipo, [.. fatosDePe.Select(f => ChaveDoAviso(f, tipo))], clock.UtcNow, cancellationToken);
    }

    /// <summary>The bell of the caller: the counters and the notices of one tab (acoes, avisos; anything else = both), newest first, open Actions before resolved ones.</summary>
    public Task<ListaDeAvisos> ListarAsync(IRequestContext request, string? aba, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var natureza = aba switch
        {
            "acoes" => NaturezaDoAviso.Acao,
            "avisos" => NaturezaDoAviso.Aviso,
            _ => null,
        };
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct => new ListaDeAvisos(await store.ContarAsync(org, request.UserId, ct), await store.ListarAsync(org, request.UserId, natureza, LimiteDaLista, ct)),
            cancellationToken);
    }

    /// <summary>The caller's own dated notices of the kinds the organization marked to show on the calendar, inside the window (the "avisos" layer).</summary>
    public Task<IReadOnlyList<Aviso>> MarcadoresAsync(IRequestContext request, DateOnly de, DateOnly ate, IReadOnlyCollection<string> tipos, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(tipos);
        return tipos.Count == 0
            ? Task.FromResult<IReadOnlyList<Aviso>>([])
            : unitOfWork.ExecuteAsync(request, ct => store.MarcadoresAsync(request.Organization.OrganizationId, request.UserId, de, ate, tipos, ct), cancellationToken);
    }

    public Task<ContadoresDeAvisos> ContarAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => store.ContarAsync(request.Organization.OrganizationId, request.UserId, ct), cancellationToken);
    }

    /// <summary>Marks as read the caller's own notices (<paramref name="ids"/> null = all). Another person's id changes nothing. Returns how many changed.</summary>
    public Task<int> MarcarLidosAsync(IRequestContext request, IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var n = await store.MarcarLidosAsync(request.Organization.OrganizationId, request.UserId, ids, clock.UtcNow, ct);
                if (n > 0)
                {
                    await audit.RecordAsync(request, new AuditEntry { Action = NotificacoesAuditActions.MarcarLida, ObjectType = "aviso", ObjectId = request.UserId.ToString("D"), After = new JsonObject { ["quantidade"] = n } }, ct);
                }

                return n;
            },
            cancellationToken);
    }

    public Task<RespostaDosAvisos> DestinatariosAsync(IRequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, async ct => new RespostaDosAvisos(ResultadoDosAvisos.Ok, await TiposAsync(request, ct)), cancellationToken);
    }

    public Task<RespostaDosAvisos> DefinirDestinatariosAsync(IRequestContext request, string? tipo, IReadOnlyList<AjusteDeDestinatario> ajustes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ajustes);
        if (TiposDeAviso.Achar(tipo) is not { } t)
        {
            return Task.FromResult(new RespostaDosAvisos(ResultadoDosAvisos.TipoInvalido));
        }

        if (t.Obrigatorio)
        {
            return Task.FromResult(new RespostaDosAvisos(ResultadoDosAvisos.Obrigatorio));
        }

        var unicos = ajustes.GroupBy(a => a.PerfilId).Select(g => g.Last()).ToList();
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.PerfisExistemAsync(org, [.. unicos.Select(a => a.PerfilId)], ct))
                {
                    return new RespostaDosAvisos(ResultadoDosAvisos.PerfilInexistente);
                }

                var antes = await store.AjustesAsync(org, t.Chave, ct);
                await store.SubstituirAjustesAsync(org, t.Chave, unicos, request.UserId, clock.UtcNow, ct);
                await audit.RecordAsync(request, new AuditEntry { Action = NotificacoesAuditActions.DestinatariosDefinir, ObjectType = "aviso-tipo", ObjectId = t.Chave, Before = Retrato(antes), After = Retrato(unicos) }, ct);
                return new RespostaDosAvisos(ResultadoDosAvisos.Ok, await TiposAsync(request, ct));
            },
            cancellationToken);
    }

    private static string ChaveDoAviso(string fato, string tipo) => $"{fato}|{tipo}";

    private static JsonObject Retrato(IReadOnlyList<AjusteDeDestinatario> ajustes) =>
        new() { ["ajustes"] = new JsonArray([.. ajustes.OrderBy(a => a.PerfilId).Select(a => (JsonNode)new JsonObject { ["perfil"] = a.PerfilId.ToString("D"), ["recebe"] = a.Recebe })]) };

    private async Task<IReadOnlyList<TipoComAjustes>> TiposAsync(IRequestContext request, CancellationToken ct)
    {
        var lista = new List<TipoComAjustes>();
        foreach (var t in TiposDeAviso.Todos)
        {
            lista.Add(new TipoComAjustes(t.Chave, t.Area, t.Gravidade, t.Obrigatorio, await store.AjustesAsync(request.Organization.OrganizationId, t.Chave, ct)));
        }

        return lista;
    }
}
