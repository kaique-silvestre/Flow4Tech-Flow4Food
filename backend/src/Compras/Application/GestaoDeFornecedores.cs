using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Compras.Domain;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Compras.Application;

[PermissionCatalog]
public static class ComprasPermissions
{
    /// <summary>See the suppliers and the purchases.</summary>
    public const string VerFornecedores = "fornecedor:ver";

    public const string GerenciarFornecedores = "fornecedor:gerenciar";

    public const string Criar = "compra:criar";

    public const string Receber = "compra:receber";

    /// <summary>See what was paid (sensitive).</summary>
    public const string VerPrecos = "compra:ver-precos";

    /// <summary>Cancel a purchase not received and reverse a received one.</summary>
    public const string Cancelar = "compra:cancelar";

    /// <summary>Read and import the XML of a note; buying or receiving still needs its own permission.</summary>
    public const string ImportarNfe = "compra:importar-nfe";

    /// <summary>Write an order to a supplier and change it.</summary>
    public const string CriarPedido = "pedido-compra:criar";

    /// <summary>Say that the order was sent to the supplier, and that the supplier confirmed it.</summary>
    public const string EnviarPedido = "pedido-compra:enviar";
}

[AuditCatalog]
public static class ComprasAuditActions
{
    public const string FornecedorCriar = "fornecedor:criar";

    public const string FornecedorAlterar = "fornecedor:alterar";

    /// <summary>The preferred supplier of a stock item was chosen, changed or cleared.</summary>
    public const string FornecedorPreferir = "fornecedor:preferir";

    public const string FornecedorImportar = "fornecedor:importar";

    public const string FornecedorDesfazerImportacao = "fornecedor:desfazer-importacao";

    public const string Registrar = "compra:registrar";

    public const string Receber = "compra:receber";

    public const string Cancelar = "compra:cancelar";

    public const string Estornar = "compra:estornar";

    public const string ImportarNfe = "compra:importar-nfe";

    public const string PedidoCriar = "pedido-compra:criar";

    /// <summary>The contents changed; an order already sent went back to draft.</summary>
    public const string PedidoAlterar = "pedido-compra:alterar";

    public const string PedidoEnviar = "pedido-compra:enviar";

    public const string PedidoConfirmar = "pedido-compra:confirmar";

    /// <summary>A draft that never left the house was thrown away.</summary>
    public const string PedidoDescartar = "pedido-compra:descartar";
}

/// <summary>Port: asks the one authorization engine whether the caller holds a permission, so the module reads no profile.</summary>
public interface IPermissaoDeCompras
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>Port: the suppliers of the current organization. Runs inside a unit of work.</summary>
public interface IFornecedorStore
{
    /// <summary>All of them, active or not, by name.</summary>
    Task<IReadOnlyList<Fornecedor>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<Fornecedor?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Ignores case and accents.</summary>
    Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, Guid? exceto, CancellationToken cancellationToken);

    Task<bool> CnpjEmUsoAsync(Guid organizationId, string cnpj, Guid? exceto, CancellationToken cancellationToken);

    /// <summary>Inserts them all in one statement, in the order of the unique name, so two writers of the same names wait for each other instead of deadlocking.</summary>
    Task InserirAsync(Guid organizationId, IReadOnlyList<Fornecedor> fornecedores, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Optimistic update: false when the stored version is not <paramref name="versaoEsperada"/>. The choices of the items stay, except those of a supplier now inactive or no longer linked to the item.</summary>
    Task<bool> AlterarAsync(Guid organizationId, Fornecedor novo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>One supplier, locked until the unit of work ends: choosing it and deactivating it wait for each other.</summary>
    Task<Fornecedor?> TravarAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Writes the choice of the item (the supplier must be linked to it) or, with null, removes it. Whom it replaced, if anyone.</summary>
    Task<Guid?> PreferirAsync(Guid organizationId, Guid insumoId, Guid? fornecedorId, CancellationToken cancellationToken);
}

/// <summary>The store's refusal of a value another write took after the lookup. It aborts the unit of work.</summary>
public sealed class RegistroRepetidoException : Exception
{
    public RegistroRepetidoException()
    {
    }

    public RegistroRepetidoException(string message)
        : base(message)
    {
    }

    public RegistroRepetidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public enum ResultadoDoFornecedor
{
    Ok,

    /// <summary>Unknown id, or one of another organization (RLS makes both the same).</summary>
    NaoEncontrado,

    Invalido,

    NomeEmUso,

    CnpjEmUso,

    VersaoDesatualizada,

    /// <summary>An inactive supplier cannot be the preferred one.</summary>
    Inativo,
}

public sealed record RespostaDoPreferido(ResultadoDoFornecedor Resultado, FornecedorPreferido? Preferido = null);

public sealed record RespostaDoFornecedor(ResultadoDoFornecedor Resultado, Fornecedor? Fornecedor = null);

public sealed record DadosDoFornecedor(string? Nome, string? Cnpj, string? Contato, string? Telefone, string? Email, bool Ativo, IReadOnlyList<Guid>? InsumoIds)
{
    /// <summary>Null: none given, so a change keeps what is stored (an older app does not know the routine).</summary>
    public RotinaInformada? Rotina { get; init; }
}

/// <summary>The routine as typed. <paramref name="DiasDeEntrega"/>: 0 Sunday to 6 Saturday; <paramref name="HorarioLimite"/>: "HH:mm".</summary>
public sealed record RotinaInformada(IReadOnlyList<int>? DiasDeEntrega, string? HorarioLimite, int? AntecedenciaDias, string? CondicaoDePagamento, bool MostraPrecosNoPedido);

/// <summary>A supplier created with others; <paramref name="Retrato"/> is what the caller puts in its audit record (what a single creation records).</summary>
public sealed record FornecedorCriado(Guid Id, JsonObject Retrato);

/// <summary>Registering and changing suppliers. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeFornecedores(IUnitOfWork unitOfWork, IFornecedorStore store, CatalogoDeInsumos insumos, IAuditLog audit, IClock clock)
{
    public Task<IReadOnlyList<Fornecedor>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(request, ct => store.ListarAsync(request.Organization.OrganizationId, ct), cancellationToken);
    }

    public Task<RespostaDoFornecedor> CriarAsync(IRequestContext request, DadosDoFornecedor dados, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        return Novo(dados) is { } novo
            ? GravarAsync(request, novo, null, false, cancellationToken)
            : Task.FromResult(new RespostaDoFornecedor(ResultadoDoFornecedor.Invalido));
    }

    /// <summary>
    /// Creates many suppliers in the caller's unit of work, in the order given, by the rules of a single creation; null when one of them is invalid. It links no stock item. A name or CNPJ in use throws
    /// <see cref="RegistroRepetidoException"/>, which aborts the unit. It checks no permission and writes NO audit record: the caller audits <see cref="FornecedorCriado.Retrato"/> at the end, after its
    /// last business write (ADR-003, "Lock order").
    /// </summary>
    public Task<IReadOnlyList<FornecedorCriado>?> CriarVariosAsync(IRequestContext request, IReadOnlyList<DadosDoFornecedor> novos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(novos);
        var fornecedores = novos.Select(Novo).OfType<Fornecedor>().Where(f => f.InsumoIds.Count == 0).ToList();
        if (fornecedores.Count != novos.Count)
        {
            return Task.FromResult<IReadOnlyList<FornecedorCriado>?>(null);
        }

        return unitOfWork.ExecuteAsync<IReadOnlyList<FornecedorCriado>?>(
            request,
            async ct =>
            {
                await store.InserirAsync(request.Organization.OrganizationId, fornecedores, clock.UtcNow, ct);
                return [.. fornecedores.Select(f => new FornecedorCriado(f.Id, Retrato(f)))];
            },
            cancellationToken);
    }

    public Task<RespostaDoFornecedor> AlterarAsync(IRequestContext request, Guid id, DadosDoFornecedor dados, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        return Montar(id, versao + 1, dados) is { } novo
            ? GravarAsync(request, novo, versao, dados.Rotina is null, cancellationToken)
            : Task.FromResult(new RespostaDoFornecedor(ResultadoDoFornecedor.Invalido));
    }

    /// <summary>Whom the item is bought from; null: unknown item.</summary>
    public Task<FornecedorPreferido?> PreferidoAsync(IRequestContext request, Guid insumoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => (await insumos.TodosAsync(request, ct)).ContainsKey(insumoId)
                ? FornecedorPreferido.Resolver(insumoId, await store.ListarAsync(request.Organization.OrganizationId, ct))
                : null,
            cancellationToken);
    }

    /// <summary>Chooses the supplier of an item (one not linked to it yet becomes linked) or, with null, clears the choice.</summary>
    public Task<RespostaDoPreferido> PreferirAsync(IRequestContext request, Guid insumoId, Guid? fornecedorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!(await insumos.TodosAsync(request, ct)).ContainsKey(insumoId))
                {
                    return new RespostaDoPreferido(ResultadoDoFornecedor.NaoEncontrado);
                }

                var ligou = false;
                if (fornecedorId is { } id)
                {
                    if (await store.TravarAsync(org, id, ct) is not { } fornecedor)
                    {
                        return new RespostaDoPreferido(ResultadoDoFornecedor.NaoEncontrado);
                    }

                    if (!fornecedor.Ativo)
                    {
                        return new RespostaDoPreferido(ResultadoDoFornecedor.Inativo);
                    }

                    if (!fornecedor.InsumoIds.Contains(insumoId))
                    {
                        if (fornecedor.InsumoIds.Count >= RegrasDeFornecedor.MaximoDeInsumos)
                        {
                            return new RespostaDoPreferido(ResultadoDoFornecedor.Invalido);
                        }

                        // A new version, so a supplier form opened before does not take the link back unnoticed.
                        ligou = await store.AlterarAsync(org, fornecedor with { InsumoIds = [.. fornecedor.InsumoIds, insumoId], Versao = fornecedor.Versao + 1 }, fornecedor.Versao, clock.UtcNow, ct);
                    }
                }

                var antes = await store.PreferirAsync(org, insumoId, fornecedorId, ct);
                if (antes != fornecedorId)
                {
                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = ComprasAuditActions.FornecedorPreferir,
                            ObjectType = "insumo",
                            ObjectId = insumoId.ToString("D"),
                            Before = new JsonObject { ["fornecedorId"] = antes?.ToString("D") },
                            After = new JsonObject { ["fornecedorId"] = fornecedorId?.ToString("D"), ["passouAFornecer"] = ligou },
                        },
                        ct);
                }

                return new RespostaDoPreferido(ResultadoDoFornecedor.Ok, FornecedorPreferido.Resolver(insumoId, await store.ListarAsync(org, ct)));
            },
            cancellationToken);
    }

    private static Fornecedor? Novo(DadosDoFornecedor dados) => Montar(EntityId.New().Value, 1, dados with { Ativo = true });

    private static Fornecedor? Montar(Guid id, int versao, DadosDoFornecedor dados)
    {
        var insumoIds = (dados.InsumoIds ?? []).Distinct().ToList();
        var rotina = dados.Rotina is { } r ? RotinaDoFornecedor.Ler(r.DiasDeEntrega, r.HorarioLimite, r.AntecedenciaDias, r.CondicaoDePagamento, r.MostraPrecosNoPedido) : RotinaDoFornecedor.Vazia;
        return RegrasDeFornecedor.Nome(dados.Nome) is { } nome
            && RegrasDeFornecedor.Cnpj(dados.Cnpj, out var cnpj)
            && RegrasDeFornecedor.Opcional(dados.Contato, 80, out var contato)
            && RegrasDeFornecedor.Opcional(dados.Telefone, 30, out var telefone)
            && RegrasDeFornecedor.Opcional(dados.Email, 120, out var email)
            && insumoIds.Count <= RegrasDeFornecedor.MaximoDeInsumos
            && rotina is not null
                ? new Fornecedor(id, nome, cnpj, contato, telefone, email, dados.Ativo, versao, insumoIds) { Rotina = rotina }
                : null;
    }

    private async Task<RespostaDoFornecedor> GravarAsync(IRequestContext request, Fornecedor pedido, int? versaoEsperada, bool manterRotina, CancellationToken cancellationToken)
    {
        var org = request.Organization.OrganizationId;
        var novo = pedido;
        var exceto = versaoEsperada is null ? (Guid?)null : novo.Id;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    Fornecedor? antes = null;
                    if (versaoEsperada is not null && (antes = await store.AcharAsync(org, novo.Id, ct)) is null)
                    {
                        return new RespostaDoFornecedor(ResultadoDoFornecedor.NaoEncontrado);
                    }

                    if (antes is not null)
                    {
                        novo = pedido with
                        {
                            Rotina = manterRotina ? antes.Rotina : pedido.Rotina,
                            PreferidoDe = pedido.Ativo ? [.. antes.PreferidoDe.Intersect(pedido.InsumoIds)] : [],
                        };
                    }

                    var catalogo = await insumos.TodosAsync(request, ct);
                    if (!novo.InsumoIds.All(catalogo.ContainsKey))
                    {
                        return new RespostaDoFornecedor(ResultadoDoFornecedor.Invalido);
                    }

                    if (await RepetidoAsync(org, novo, exceto, ct) is { } repetido)
                    {
                        return new RespostaDoFornecedor(repetido);
                    }

                    if (versaoEsperada is { } versao)
                    {
                        if (!await store.AlterarAsync(org, novo, versao, clock.UtcNow, ct))
                        {
                            return new RespostaDoFornecedor(ResultadoDoFornecedor.VersaoDesatualizada);
                        }
                    }
                    else
                    {
                        await store.InserirAsync(org, [novo], clock.UtcNow, ct);
                    }

                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = antes is null ? ComprasAuditActions.FornecedorCriar : ComprasAuditActions.FornecedorAlterar,
                            ObjectType = "fornecedor",
                            ObjectId = novo.Id.ToString("D"),
                            Before = antes is null ? null : Retrato(antes),
                            After = Retrato(novo),
                        },
                        ct);
                    return new RespostaDoFornecedor(ResultadoDoFornecedor.Ok, novo);
                },
                cancellationToken);
        }
        catch (RegistroRepetidoException)
        {
            var repetido = await unitOfWork.ExecuteAsync(request, ct => RepetidoAsync(org, novo, exceto, ct), cancellationToken);
            return new RespostaDoFornecedor(repetido ?? ResultadoDoFornecedor.VersaoDesatualizada);
        }
    }

    private async Task<ResultadoDoFornecedor?> RepetidoAsync(Guid org, Fornecedor fornecedor, Guid? exceto, CancellationToken ct)
    {
        if (await store.NomeEmUsoAsync(org, fornecedor.Nome, exceto, ct))
        {
            return ResultadoDoFornecedor.NomeEmUso;
        }

        return fornecedor.Cnpj is { } cnpj && await store.CnpjEmUsoAsync(org, cnpj, exceto, ct) ? ResultadoDoFornecedor.CnpjEmUso : null;
    }

    // The contact of a person stays out of the audit trail (it cannot be erased from there): only whether there is one.
    private static JsonObject Retrato(Fornecedor f) => new()
    {
        ["nome"] = f.Nome,
        ["cnpj"] = f.Cnpj,
        ["temContato"] = f.Contato is not null || f.Telefone is not null || f.Email is not null,
        ["ativo"] = f.Ativo,
        ["versao"] = f.Versao,
        ["insumoIds"] = new JsonArray([.. f.InsumoIds.Select(i => (JsonNode)i.ToString("D"))]),
        ["preferidoDe"] = new JsonArray([.. f.PreferidoDe.Select(i => (JsonNode)i.ToString("D"))]),
        ["rotina"] = new JsonObject
        {
            ["diasDeEntrega"] = new JsonArray([.. f.Rotina.Dias.Select(d => (JsonNode)d)]),
            ["horarioLimite"] = f.Rotina.HorarioLimite?.ToString("HH:mm", CultureInfo.InvariantCulture),
            ["antecedenciaDias"] = f.Rotina.AntecedenciaDias,
            ["condicaoDePagamento"] = f.Rotina.CondicaoDePagamento,
            ["mostraPrecosNoPedido"] = f.Rotina.MostraPrecosNoPedido,
        },
    };
}
