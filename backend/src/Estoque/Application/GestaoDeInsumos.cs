using System.Text.Json.Nodes;
using Flow4Tech.Estoque.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Estoque.Application;

[PermissionCatalog]
public static class EstoquePermissions
{
    /// <summary>See the stock items.</summary>
    public const string Ver = "estoque:ver";

    /// <summary>See average cost and stock value (sensitive).</summary>
    public const string VerCusto = "estoque:ver-custo";

    public const string CriarInsumo = "insumo:criar";

    public const string EditarInsumo = "insumo:editar";

    /// <summary>Deactivate and reactivate an item.</summary>
    public const string DesativarInsumo = "insumo:desativar";

    /// <summary>Stock entry typed by hand, with a reason.</summary>
    public const string EntradaManual = "estoque:entrada-manual";

    /// <summary>Reverse a manual movement, with a reason.</summary>
    public const string EstornarMovimento = "estoque:estornar-movimento";

    /// <summary>Take a blind stock count.</summary>
    public const string ContarInventario = "estoque:inventario-contar";

    /// <summary>Approve or refuse the differences of a count.</summary>
    public const string AprovarInventario = "estoque:inventario-aprovar";

    /// <summary>Adjust the balance, limited by the value moved. Asked by the approval of a count.</summary>
    public const string Ajustar = "estoque:ajustar";

    /// <summary>Move stock to another unit of the organization. Asked in the unit that sends and in the one that receives.</summary>
    public const string Transferir = "estoque:transferir";

    /// <summary>Import supplies, suppliers and opening balances from a spreadsheet (module Compras). Each kind of row also asks its own permission: create supply, manage suppliers, manual entry.</summary>
    public const string Importar = "estoque:importar";

    /// <summary>Register a loss or breakage.</summary>
    public const string RegistrarPerda = "estoque:registrar-perda";

    /// <summary>Register internal consumption; limited by cost and daily cap, so the handler asks it with the value.</summary>
    public const string ConsumoInterno = "estoque:consumo-interno";

    public const string EstornarConsumo = "estoque:consumo-interno-estornar";
}

[AuditCatalog]
public static class EstoqueAuditActions
{
    public const string SaldoInicialImportar = "saldo-inicial:importar";

    public const string SaldoInicialDesfazerImportacao = "saldo-inicial:desfazer-importacao";

    public const string InsumoCriar = "insumo:criar";

    public const string InsumoAlterar = "insumo:alterar";

    public const string InsumoDesativar = "insumo:desativar";

    public const string InsumoReativar = "insumo:reativar";

    public const string EntradaManual = "estoque:entrada-manual";

    public const string EstornarMovimento = "estoque:estornar-movimento";

    public const string Transferir = "estoque:transferir";

    /// <summary>One record per import that changed something, with counts only.</summary>
    public const string Importar = "estoque:importar";

    public const string RegistrarPerda = "estoque:registrar-perda";

    public const string EstornarPerda = "estoque:estornar-perda";

    public const string ConsumoInterno = "estoque:consumo-interno";

    public const string EstornarConsumo = "estoque:consumo-interno-estornar";
}

/// <summary>Port: asks the one authorization engine whether the caller holds a permission, so the module reads no profile.</summary>
public interface IPermissaoDoEstoque
{
    Task<bool> PodeAsync(IRequestContext request, string permission, CancellationToken cancellationToken);
}

/// <summary>What the unit holds of one item: the stored pair the average cost is computed from.</summary>
public sealed record Saldo(decimal Quantidade, long ValorCentavos, decimal Reservado = 0, bool Divergente = false);

/// <summary>Port: the stock rows of the current organization. Runs inside a unit of work (RLS filters; nothing here names the organization in a filter).</summary>
public interface IInsumoStore
{
    /// <summary>All items, active or not, by name.</summary>
    Task<IReadOnlyList<Insumo>> ListarAsync(Guid organizationId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, Saldo>> SaldosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task<Insumo?> AcharAsync(Guid organizationId, Guid id, CancellationToken cancellationToken);

    /// <summary>Ignores case and accents.</summary>
    Task<bool> NomeEmUsoAsync(Guid organizationId, string nome, Guid? exceto, CancellationToken cancellationToken);

    Task<bool> CodigoDeBarrasEmUsoAsync(Guid organizationId, string codigo, Guid? exceto, CancellationToken cancellationToken);

    /// <summary>Inserts them all in one statement, in the order of the unique name, so two writers of the same names wait for each other instead of deadlocking.</summary>
    Task InserirAsync(Guid organizationId, IReadOnlyList<Insumo> insumos, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Keeps the items from being renamed until the unit of work ends (the lock a movement's foreign key takes), in id order. A change of anything but the name or barcode is not blocked.</summary>
    Task TravarAsync(Guid organizationId, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Optimistic update of the item and its packages: false when the stored version is not <paramref name="versaoEsperada"/>.</summary>
    Task<bool> AlterarAsync(Guid organizationId, Insumo novo, int versaoEsperada, DateTimeOffset now, CancellationToken cancellationToken);
}

public enum ResultadoDoInsumo
{
    Ok,

    /// <summary>Unknown id, or one of another organization (RLS makes both the same).</summary>
    NaoEncontrado,

    Invalido,

    NomeEmUso,

    CodigoDeBarrasEmUso,

    VersaoDesatualizada,
}

public sealed record RespostaDoInsumo(ResultadoDoInsumo Resultado, Insumo? Insumo = null);

/// <summary>The store's refusal of a name or barcode another write took after the lookup. It aborts the unit of work.</summary>
public sealed class InsumoRepetidoException : Exception
{
    public InsumoRepetidoException()
    {
    }

    public InsumoRepetidoException(string message)
        : base(message)
    {
    }

    public InsumoRepetidoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>An item and its balance in the unit (null while it has none). Without <paramref name="VeCusto"/> the value of the balance must not leave the server.</summary>
public sealed record InsumoNaUnidade(Insumo Insumo, Saldo? Saldo, bool VeCusto);

public sealed record DadosDoInsumo(string? Nome, string? Categoria, string? CodigoDeBarras, bool ControlaEstoque, IReadOnlyList<NovaEmbalagem>? Embalagens);

/// <summary>An item to create with others, by <see cref="GestaoDeInsumos.CriarVariosAsync"/>.</summary>
public sealed record NovoInsumo(DadosDoInsumo Dados, string UnidadeBase);

/// <summary>An item created with others; <paramref name="Retrato"/> is what the caller puts in its audit record (what a single creation records).</summary>
public sealed record InsumoCriado(Guid Id, JsonObject Retrato);

/// <summary>Registering and changing stock items. Who may call is the route's job; each change and its audit record are ONE unit of work.</summary>
public sealed class GestaoDeInsumos(IUnitOfWork unitOfWork, IInsumoStore store, IAuditLog audit, IPermissaoDoEstoque permissoes, DisponibilidadeDosProdutos disponibilidade, IEventosDoEstoque eventos, IClock clock)
{
    public Task<IReadOnlyList<InsumoNaUnidade>> ListarAsync(IRequestContext request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync<IReadOnlyList<InsumoNaUnidade>>(
            request,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                var insumos = await store.ListarAsync(org, ct);
                var saldos = await store.SaldosAsync(org, request.Organization.UnitId, ct);
                var veCusto = await permissoes.PodeAsync(request, EstoquePermissions.VerCusto, ct);
                return [.. insumos.Select(i => new InsumoNaUnidade(i, saldos.GetValueOrDefault(i.Id), veCusto))];
            },
            cancellationToken);
    }

    public Task<RespostaDoInsumo> CriarAsync(IRequestContext request, DadosDoInsumo dados, string? unidadeBase, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        if (Novo(dados, unidadeBase) is not { } insumo)
        {
            return Task.FromResult(new RespostaDoInsumo(ResultadoDoInsumo.Invalido));
        }

        return SemRepetirAsync(
            request,
            insumo,
            null,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await RepetidoAsync(org, insumo, null, ct) is { } repetido)
                {
                    return new RespostaDoInsumo(repetido);
                }

                await store.InserirAsync(org, [insumo], clock.UtcNow, ct);
                await RegistrarAsync(request, EstoqueAuditActions.InsumoCriar, null, insumo, ct);
                return new RespostaDoInsumo(ResultadoDoInsumo.Ok, insumo);
            },
            cancellationToken);
    }

    /// <summary>
    /// Creates many items in the caller's unit of work, in the order given, by the rules of a single creation; null when one of them is invalid. A name or barcode in use throws
    /// <see cref="InsumoRepetidoException"/>, which aborts the unit. It checks no permission and writes NO audit record: the caller audits <see cref="InsumoCriado.Retrato"/> at the end, after its last
    /// business write (ADR-003, "Lock order").
    /// </summary>
    public Task<IReadOnlyList<InsumoCriado>?> CriarVariosAsync(IRequestContext request, IReadOnlyList<NovoInsumo> novos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(novos);
        var insumos = novos.Select(n => Novo(n.Dados, n.UnidadeBase)).OfType<Insumo>().ToList();
        if (insumos.Count != novos.Count)
        {
            return Task.FromResult<IReadOnlyList<InsumoCriado>?>(null);
        }

        return unitOfWork.ExecuteAsync<IReadOnlyList<InsumoCriado>?>(
            request,
            async ct =>
            {
                await store.InserirAsync(request.Organization.OrganizationId, insumos, clock.UtcNow, ct);
                return [.. insumos.Select(i => new InsumoCriado(i.Id, Retrato(i)))];
            },
            cancellationToken);
    }

    /// <summary>Everything but the base unit (stored quantities are in it) and the active flag (its own permission).</summary>
    public Task<RespostaDoInsumo> AlterarAsync(IRequestContext request, Guid id, DadosDoInsumo dados, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(dados);
        // The values another write may take: what is compared if the store refuses.
        var pretendido = Montar(id, "un", true, versao, dados with { Embalagens = [] });
        return SemRepetirAsync(
            request,
            pretendido,
            id,
            async ct =>
            {
                var org = request.Organization.OrganizationId;
                if (await store.AcharAsync(org, id, ct) is not { } atual)
                {
                    return new RespostaDoInsumo(ResultadoDoInsumo.NaoEncontrado);
                }

                if (Montar(id, atual.UnidadeBase, atual.Ativo, versao + 1, dados) is not { } novo)
                {
                    return new RespostaDoInsumo(ResultadoDoInsumo.Invalido);
                }

                if (await RepetidoAsync(org, novo, id, ct) is { } repetido)
                {
                    return new RespostaDoInsumo(repetido);
                }

                return await GravarAsync(request, EstoqueAuditActions.InsumoAlterar, atual, novo, versao, ct);
            },
            cancellationToken);
    }

    public Task<RespostaDoInsumo> DefinirAtivoAsync(IRequestContext request, Guid id, bool ativo, int versao, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct => await store.AcharAsync(request.Organization.OrganizationId, id, ct) is { } atual
                ? await GravarAsync(request, ativo ? EstoqueAuditActions.InsumoReativar : EstoqueAuditActions.InsumoDesativar, atual, atual with { Ativo = ativo, Versao = versao + 1 }, versao, ct)
                : new RespostaDoInsumo(ResultadoDoInsumo.NaoEncontrado),
            cancellationToken);
    }

    /// <summary>Runs the write; if the unique constraint refused it, asks again in a new unit of work which value is taken.</summary>
    private async Task<RespostaDoInsumo> SemRepetirAsync(IRequestContext request, Insumo? insumo, Guid? exceto, Func<CancellationToken, Task<RespostaDoInsumo>> gravar, CancellationToken cancellationToken)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(request, gravar, cancellationToken);
        }
        catch (InsumoRepetidoException) when (insumo is not null)
        {
            var repetido = await unitOfWork.ExecuteAsync(request, ct => RepetidoAsync(request.Organization.OrganizationId, insumo, exceto, ct), cancellationToken);
            return new RespostaDoInsumo(repetido ?? ResultadoDoInsumo.VersaoDesatualizada);
        }
    }

    private static Insumo? Novo(DadosDoInsumo dados, string? unidadeBase) =>
        RegrasDeInsumo.UnidadeValida(unidadeBase) ? Montar(EntityId.New().Value, unidadeBase!, true, 1, dados) : null;

    private static Insumo? Montar(Guid id, string unidadeBase, bool ativo, int versao, DadosDoInsumo dados) =>
        RegrasDeInsumo.Nome(dados.Nome) is { } nome
        && RegrasDeInsumo.Categoria(dados.Categoria) is { } categoria
        && RegrasDeInsumo.CodigoDeBarras(dados.CodigoDeBarras, out var codigo)
        && RegrasDeInsumo.Embalagens(unidadeBase, dados.Embalagens) is { } embalagens
            ? new Insumo(id, nome, categoria, unidadeBase, codigo, dados.ControlaEstoque, ativo, versao, embalagens)
            : null;

    private async Task<ResultadoDoInsumo?> RepetidoAsync(Guid org, Insumo insumo, Guid? exceto, CancellationToken ct)
    {
        if (await store.NomeEmUsoAsync(org, insumo.Nome, exceto, ct))
        {
            return ResultadoDoInsumo.NomeEmUso;
        }

        return insumo.CodigoDeBarras is { } codigo && await store.CodigoDeBarrasEmUsoAsync(org, codigo, exceto, ct) ? ResultadoDoInsumo.CodigoDeBarrasEmUso : null;
    }

    private async Task<RespostaDoInsumo> GravarAsync(IRequestContext request, string acao, Insumo antes, Insumo depois, int versaoEsperada, CancellationToken ct)
    {
        if (!await store.AlterarAsync(request.Organization.OrganizationId, depois, versaoEsperada, clock.UtcNow, ct))
        {
            return new RespostaDoInsumo(ResultadoDoInsumo.VersaoDesatualizada);
        }

        if (antes.ControlaEstoque != depois.ControlaEstoque)
        {
            await disponibilidade.AposMudancaNoInsumoAsync(request.Organization.OrganizationId, depois.Id, ct);
            await eventos.PublicarAsync(request.Organization, new MargemAReavaliar(EntityId.New().Value), ct); // it costs nothing now, or started to cost
        }

        await RegistrarAsync(request, acao, antes, depois, ct);
        return new RespostaDoInsumo(ResultadoDoInsumo.Ok, depois);
    }

    private Task RegistrarAsync(IRequestContext request, string acao, Insumo? antes, Insumo depois, CancellationToken ct) =>
        audit.RecordAsync(request, new AuditEntry { Action = acao, ObjectType = "insumo", ObjectId = depois.Id.ToString("D"), Before = antes is null ? null : Retrato(antes), After = Retrato(depois) }, ct);

    private static JsonObject Retrato(Insumo insumo) => new()
    {
        ["nome"] = insumo.Nome,
        ["categoria"] = insumo.Categoria,
        ["unidadeBase"] = insumo.UnidadeBase,
        ["codigoDeBarras"] = insumo.CodigoDeBarras,
        ["controlaEstoque"] = insumo.ControlaEstoque,
        ["ativo"] = insumo.Ativo,
        ["versao"] = insumo.Versao,
        ["embalagens"] = new JsonArray([.. insumo.Embalagens.Select(e => (JsonNode)new JsonObject { ["nome"] = e.Nome, ["quantidade"] = e.Quantidade })]),
    };
}
