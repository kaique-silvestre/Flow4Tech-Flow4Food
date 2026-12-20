using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Identidade.Application;

/// <summary>Audit actions of the operator console (F4-0250). Every record carries the operator's name in <c>depois.operador</c>; never a credential.</summary>
[AuditCatalog]
public static class OperacaoAuditActions
{
    public const string CriarOrganizacao = "operacao:criar-organizacao";

    public const string SuspenderOrganizacao = "operacao:suspender-organizacao";

    public const string ReativarOrganizacao = "operacao:reativar-organizacao";
}

public enum StatusDaOperacao
{
    /// <summary>Done now.</summary>
    Feito,

    /// <summary>Nothing to do: it was already in the wanted state (a repeated command is harmless).</summary>
    JaEstava,

    /// <summary>The organization (or the account) does not exist.</summary>
    NaoEncontrada,

    /// <summary>An argument was refused before anything was written.</summary>
    DadosInvalidos,

    /// <summary>The key was used before with other values: the stored ones were kept and nothing was written (the result names the differing arguments).</summary>
    ArgumentosDiferentes,

    /// <summary>Some organizations could not be processed (the others were); the result lists them.</summary>
    FalhaParcial,

    /// <summary>The account is not one the command may touch (it already signed in or changed its credential, is inactive, or has no temporary credential).</summary>
    Recusada,

    /// <summary>The organization was made but the owner could not be (e-mail already used by another organization, password service down).</summary>
    FalhaNoDono,
}

public sealed record ComandoCriarOrganizacao(string Operador, string Chave, string Nome, string NomeDaUnidade, string EmailDoDono, string NomeDoDono);

/// <summary>The temporary credential is present ONLY when the owner was made by this very call (<see cref="StatusDaOperacao.Feito"/>); a repeat gets <see cref="StatusDaOperacao.JaEstava"/> and none.</summary>
public sealed record ResultadoCriacaoDeOrganizacao(StatusDaOperacao Status, Guid? OrganizacaoId, Guid? UnidadeId, Guid? DonoId, CredencialTemporaria? Credencial, IReadOnlyList<string>? Divergencias = null);

/// <summary>What a creation already stored under a key; a part that was not made yet is null.</summary>
public sealed record CadastroDaOrganizacao(string? Nome, string? Unidade, string? DonoEmail);

public sealed record ResultadoDaRevogacao(StatusDaOperacao Status, int Organizacoes, int Sessoes, IReadOnlyList<Guid>? Falhas = null);

/// <summary>The new temporary credential is present ONLY when <see cref="Status"/> is <see cref="StatusDaOperacao.Feito"/>; <see cref="StatusDaOperacao.Recusada"/> means the account is not one that never signed in.</summary>
public sealed record ResultadoDaReemissao(StatusDaOperacao Status, CredencialTemporaria? Credencial);

public sealed record EstadoDaOrganizacao(string Nome, DateTimeOffset? SuspensaEm);

/// <summary>Registry of the platform (migration 0270): reaches every organization without a context. Only the console credential can use it.</summary>
public interface IRegistroDePlataforma
{
    Task<(Guid OrganizationId, bool Reservada)> ReservarAsync(string chave, Guid candidata, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>The organization row and its first unit. EVERY member runs inside a unit of work of that organization (RLS filters; nothing filters on the organization by hand).</summary>
public interface IOrganizacoesDaPlataforma
{
    /// <summary>Inserts the organization when it does not exist yet. True when it was inserted now.</summary>
    Task<bool> CriarSeAusenteAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken);

    /// <summary>The first unit of the organization; created with <paramref name="nome"/> when there is none.</summary>
    Task<Guid> GarantirUnidadeAsync(Guid organizacaoId, string nome, CancellationToken cancellationToken);

    Task VincularAsync(Guid organizacaoId, Guid contaId, Guid unidadeId, CancellationToken cancellationToken);

    /// <summary>
    /// Repairs a creation that was interrupted before the owner was linked. The guard is in the statement: it links only when the organization has exactly one account, that account is an owner, and
    /// the organization has no link at all. It does NOT tell an interrupted creation from an owner unlinked on purpose in an organization with that same shape: that owner would be linked again.
    /// </summary>
    Task ReporVinculoDoDonoUnicoAsync(Guid organizacaoId, Guid unidadeId, CancellationToken cancellationToken);

    /// <summary>The name, first unit name and first owner e-mail stored for the organization (null for what does not exist yet).</summary>
    Task<CadastroDaOrganizacao> ObterCadastroAsync(Guid organizacaoId, CancellationToken cancellationToken);

    Task<EstadoDaOrganizacao?> ObterAsync(Guid organizacaoId, CancellationToken cancellationToken);

    /// <summary>False (nothing written) when it was already suspended.</summary>
    Task<bool> SuspenderAsync(Guid organizacaoId, string motivo, DateTimeOffset agora, CancellationToken cancellationToken);

    /// <summary>False (nothing written) when it was not suspended.</summary>
    Task<bool> ReativarAsync(Guid organizacaoId, CancellationToken cancellationToken);
}

/// <summary>
/// Commands of the platform operator (F4-0250): create an organization with its first unit and owner, suspend and reactivate an organization, revoke sessions. Run by the operator console,
/// never by an HTTP route; the future Control Tower (phase 6) calls the same methods. The operator's identity is a required argument and goes into every audit record, written in the same
/// unit of work as the change. A suspended organization is refused by the server on every request, login and refresh (the session check reads the row each time), loses no data and
/// comes back with <see cref="ReativarAsync"/>. Creating is idempotent by an explicit key chosen by the operator: the key is reserved first and every later step is repeatable.
/// </summary>
public sealed partial class OperacaoDePlataforma(
    IUnitOfWork unitOfWork,
    IRegistroDePlataforma registro,
    IOrganizacoesDaPlataforma organizacoes,
    GestaoDeContas contas,
    OperacaoDeSessoes sessoes,
    IAuditLog audit,
    IClock clock)
{
    private const int MaximoNome = 200;
    private const int MaximoMotivo = 500;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._@-]{2,79}$")]
    private static partial Regex OperadorValido();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{2,99}$")]
    private static partial Regex ChaveValida();

    public static bool OperadorEhValido(string? operador) => operador is not null && OperadorValido().IsMatch(operador);

    public async Task<ResultadoCriacaoDeOrganizacao> CriarOrganizacaoAsync(ComandoCriarOrganizacao comando, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!OperadorEhValido(comando.Operador) || comando.Chave is null || !ChaveValida().IsMatch(comando.Chave) || !NomeValido(comando.Nome) || !NomeValido(comando.NomeDaUnidade) || !NomeValido(comando.NomeDoDono) || !GestaoDeContas.EmailEhValido(comando.EmailDoDono))
        {
            return new ResultadoCriacaoDeOrganizacao(StatusDaOperacao.DadosInvalidos, null, null, null, null);
        }

        var (organizacaoId, reservada) = await registro.ReservarAsync(comando.Chave, EntityId.New().Value, cancellationToken);
        var context = OrganizationContext.WithoutUnit(organizacaoId);
        if (!reservada)
        {
            // The key was used before: a repeat is only harmless with the SAME values. Anything that differs from what is already stored is reported and nothing is written.
            var guardado = await unitOfWork.ExecuteAsync(context, ct => organizacoes.ObterCadastroAsync(organizacaoId, ct), cancellationToken);
            var divergencias = new List<string>();
            if (guardado.Nome is not null && !string.Equals(guardado.Nome, comando.Nome.Trim(), StringComparison.Ordinal))
            {
                divergencias.Add($"--nome (stored '{guardado.Nome}')");
            }

            if (guardado.Unidade is not null && !string.Equals(guardado.Unidade, comando.NomeDaUnidade.Trim(), StringComparison.Ordinal))
            {
                divergencias.Add($"--unidade (stored '{guardado.Unidade}')");
            }

            if (guardado.DonoEmail is not null && !GestaoDeContas.MesmoEmail(guardado.DonoEmail, comando.EmailDoDono))
            {
                divergencias.Add($"--dono-email (stored '{guardado.DonoEmail}')");
            }

            if (divergencias.Count > 0)
            {
                return new ResultadoCriacaoDeOrganizacao(StatusDaOperacao.ArgumentosDiferentes, organizacaoId, null, null, null, divergencias);
            }
        }

        var unidadeId = await unitOfWork.ExecuteAsync(
            context,
            async ct =>
            {
                if (await organizacoes.CriarSeAusenteAsync(organizacaoId, comando.Nome.Trim(), ct))
                {
                    await audit.RecordAsync(
                        context,
                        new AuditEntry
                        {
                            Action = OperacaoAuditActions.CriarOrganizacao,
                            ObjectType = "organizacao",
                            ObjectId = organizacaoId.ToString("D"),
                            After = new JsonObject { ["operador"] = comando.Operador, ["chave"] = comando.Chave, ["nome"] = comando.Nome.Trim() },
                        },
                        ct);
                }

                return await organizacoes.GarantirUnidadeAsync(organizacaoId, comando.NomeDaUnidade.Trim(), ct);
            },
            cancellationToken);

        // The owner and the link to the first unit are ONE unit of work: there is no owner without the link. A repeated command continues what is missing.
        var dono = await contas.CriarDonoComCredencialTemporariaAsync(
            organizacaoId,
            comando.EmailDoDono,
            comando.NomeDoDono,
            comando.Operador,
            (contaId, ct) => organizacoes.VincularAsync(organizacaoId, contaId, unidadeId, ct),
            cancellationToken);
        if (dono.Status == StatusCriacao.OrganizacaoJaIniciada)
        {
            await unitOfWork.ExecuteAsync(context, ct => organizacoes.ReporVinculoDoDonoUnicoAsync(organizacaoId, unidadeId, ct), cancellationToken);
            return new ResultadoCriacaoDeOrganizacao(StatusDaOperacao.JaEstava, organizacaoId, unidadeId, null, null);
        }

        if (dono.Status != StatusCriacao.Criada || dono.ContaId is not { } donoId)
        {
            return new ResultadoCriacaoDeOrganizacao(dono.Status == StatusCriacao.IdentificadorInvalido ? StatusDaOperacao.DadosInvalidos : StatusDaOperacao.FalhaNoDono, organizacaoId, unidadeId, null, null);
        }

        return new ResultadoCriacaoDeOrganizacao(StatusDaOperacao.Feito, organizacaoId, unidadeId, donoId, dono.Credencial);
    }

    /// <summary>A new temporary credential for an account that must still change it and has never signed in. Shown once by the caller; refused for every other account.</summary>
    public async Task<ResultadoDaReemissao> ReemitirCredencialAsync(string operador, Guid organizacaoId, Guid contaId, CancellationToken cancellationToken = default)
    {
        if (!OperadorEhValido(operador))
        {
            return new ResultadoDaReemissao(StatusDaOperacao.DadosInvalidos, null);
        }

        var r = await contas.ReemitirCredencialInicialAsync(organizacaoId, contaId, operador, cancellationToken);
        return r.Status switch
        {
            StatusRedefinicao.Redefinida => new ResultadoDaReemissao(StatusDaOperacao.Feito, r.Credencial),
            StatusRedefinicao.NaoEncontrada => new ResultadoDaReemissao(StatusDaOperacao.NaoEncontrada, null),
            _ => new ResultadoDaReemissao(StatusDaOperacao.Recusada, null),
        };
    }

    public Task<StatusDaOperacao> SuspenderAsync(string operador, Guid organizacaoId, string motivo, CancellationToken cancellationToken = default)
    {
        if (!OperadorEhValido(operador) || string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > MaximoMotivo)
        {
            return Task.FromResult(StatusDaOperacao.DadosInvalidos);
        }

        return MudarAsync(operador, organizacaoId, OperacaoAuditActions.SuspenderOrganizacao, motivo.Trim(), (ct) => organizacoes.SuspenderAsync(organizacaoId, motivo.Trim(), clock.UtcNow, ct), cancellationToken);
    }

    public Task<StatusDaOperacao> ReativarAsync(string operador, Guid organizacaoId, CancellationToken cancellationToken = default) =>
        OperadorEhValido(operador)
            ? MudarAsync(operador, organizacaoId, OperacaoAuditActions.ReativarOrganizacao, null, ct => organizacoes.ReativarAsync(organizacaoId, ct), cancellationToken)
            : Task.FromResult(StatusDaOperacao.DadosInvalidos);

    public async Task<ResultadoDaRevogacao> RevogarDaContaAsync(string operador, Guid organizacaoId, Guid contaId, CancellationToken cancellationToken = default)
    {
        if (!OperadorEhValido(operador))
        {
            return new ResultadoDaRevogacao(StatusDaOperacao.DadosInvalidos, 0, 0);
        }

        return await ExisteAsync(organizacaoId, cancellationToken)
            ? new ResultadoDaRevogacao(StatusDaOperacao.Feito, 1, await sessoes.RevogarDaContaAsync(organizacaoId, contaId, operador, cancellationToken))
            : new ResultadoDaRevogacao(StatusDaOperacao.NaoEncontrada, 0, 0);
    }

    public async Task<ResultadoDaRevogacao> RevogarDaOrganizacaoAsync(string operador, Guid organizacaoId, CancellationToken cancellationToken = default)
    {
        if (!OperadorEhValido(operador))
        {
            return new ResultadoDaRevogacao(StatusDaOperacao.DadosInvalidos, 0, 0);
        }

        return await ExisteAsync(organizacaoId, cancellationToken)
            ? new ResultadoDaRevogacao(StatusDaOperacao.Feito, 1, await sessoes.RevogarDaOrganizacaoAsync(organizacaoId, operador, cancellationToken))
            : new ResultadoDaRevogacao(StatusDaOperacao.NaoEncontrada, 0, 0);
    }

    /// <summary>Every live session of every organization. The console demands an explicit confirmation before calling it.</summary>
    public async Task<ResultadoDaRevogacao> RevogarTudoAsync(string operador, CancellationToken cancellationToken = default)
    {
        if (!OperadorEhValido(operador))
        {
            return new ResultadoDaRevogacao(StatusDaOperacao.DadosInvalidos, 0, 0);
        }

        var todas = await registro.ListarAsync(cancellationToken);
        var total = 0;
        var visitadas = 0;
        var falhas = new List<Guid>();
        foreach (var organizacaoId in todas)
        {
            try
            {
                // An id reserved by a creation that never made its organization has nothing to revoke: skipped, not an error.
                if (!await ExisteAsync(organizacaoId, cancellationToken))
                {
                    continue;
                }

                total += await sessoes.RevogarDaOrganizacaoAsync(organizacaoId, operador, cancellationToken);
                visitadas++;
            }
            catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
            {
                // One organization failing must not stop an emergency command halfway: keep going and report which ones failed.
                falhas.Add(organizacaoId);
            }
        }

        return new ResultadoDaRevogacao(falhas.Count == 0 ? StatusDaOperacao.Feito : StatusDaOperacao.FalhaParcial, visitadas, total, falhas);
    }

    private Task<bool> ExisteAsync(Guid organizacaoId, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteAsync(OrganizationContext.WithoutUnit(organizacaoId), async ct => await organizacoes.ObterAsync(organizacaoId, ct) is not null, cancellationToken);

    private async Task<StatusDaOperacao> MudarAsync(string operador, Guid organizacaoId, string acao, string? motivo, Func<CancellationToken, Task<bool>> mudar, CancellationToken cancellationToken)
    {
        var context = OrganizationContext.WithoutUnit(organizacaoId);
        return await unitOfWork.ExecuteAsync(
            context,
            async ct =>
            {
                if (await organizacoes.ObterAsync(organizacaoId, ct) is null)
                {
                    return StatusDaOperacao.NaoEncontrada;
                }

                if (!await mudar(ct))
                {
                    return StatusDaOperacao.JaEstava;
                }

                var depois = new JsonObject { ["operador"] = operador };
                if (motivo is not null)
                {
                    depois["motivo"] = motivo;
                }

                await audit.RecordAsync(context, new AuditEntry { Action = acao, ObjectType = "organizacao", ObjectId = organizacaoId.ToString("D"), After = depois }, ct);
                return StatusDaOperacao.Feito;
            },
            cancellationToken);
    }

    private static bool NomeValido(string? nome) => !string.IsNullOrWhiteSpace(nome) && nome.Trim().Length <= MaximoNome;
}
