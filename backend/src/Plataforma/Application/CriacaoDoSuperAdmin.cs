using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

public enum StatusDaCriacaoDoSuper
{
    /// <summary>Created now: the temporary credential is in the result, ONCE.</summary>
    Criado,

    /// <summary>The platform already has THIS super admin: nothing written, no credential shown.</summary>
    JaEstava,

    /// <summary>The platform already has a DIFFERENT super admin (there is only one): nothing written.</summary>
    OutroSuperJaExiste,

    DadosInvalidos,
}

public sealed record ResultadoDaCriacaoDoSuper(StatusDaCriacaoDoSuper Status, Guid? Id, CredencialTemporaria? Credencial);

/// <summary>
/// The ONLY way a super admin comes to exist: the operator console (<c>operar criar-super-admin</c>), never a public route (story 2). Idempotent: repeating it for the same e-mail writes nothing and shows no
/// credential; another e-mail while a super admin exists is refused (single, protected). The temporary credential is generated here, hashed, shown ONCE to the operator and must be changed at the first
/// login. The act is audited in the platform trail in the same unit of work.
/// </summary>
public sealed class CriacaoDoSuperAdmin(
    IAdministradores administradores,
    IUnidadeDaPlataforma unidade,
    IAuditoriaDaPlataforma auditoria,
    IPasswordHasher hasher,
    ITemporaryCredentialGenerator geradora,
    ValidadeDaCredencialTemporaria validade,
    IClock clock)
{
    public async Task<ResultadoDaCriacaoDoSuper> CriarAsync(string operador, string? nome, string? emailDigitado, CancellationToken cancellationToken)
    {
        if (!OperacaoDePlataforma.OperadorEhValido(operador) || nome?.Trim() is not { Length: >= 1 and <= 120 } nomeLimpo || !EmailDeAdministrador.TryNormalize(emailDigitado, out var email))
        {
            return new ResultadoDaCriacaoDoSuper(StatusDaCriacaoDoSuper.DadosInvalidos, null, null);
        }

        var credencial = new CredencialTemporaria(geradora.Generate());
        var hash = await hasher.HashAsync(SenhaDeAdministrador.Normalizar(credencial.Valor), cancellationToken);
        var agora = clock.UtcNow;
        var novo = new NovoAdministrador(EntityId.New().Value, nomeLimpo, email, PerfisDaPlataforma.Super, SuperAdmin: true, hash, agora + validade.Valor, agora);
        return await unidade.ExecutarAsync(
            async ct =>
            {
                if (await administradores.InserirAsync(novo, ct))
                {
                    await auditoria.RegistrarAsync(
                        new AuditEntry
                        {
                            Action = PlataformaAuditActions.CriarSuper,
                            ObjectType = "administrador",
                            ObjectId = novo.Id.ToString("D"),
                            After = new JsonObject { ["operador"] = operador, ["perfil"] = PerfisDaPlataforma.Super },
                        },
                        null,
                        ct);
                    return new ResultadoDaCriacaoDoSuper(StatusDaCriacaoDoSuper.Criado, novo.Id, credencial);
                }

                var existente = await administradores.ObterSuperAsync(ct);
                return existente is not null && string.Equals(existente.Email, email, StringComparison.Ordinal)
                    ? new ResultadoDaCriacaoDoSuper(StatusDaCriacaoDoSuper.JaEstava, existente.Id, null)
                    : new ResultadoDaCriacaoDoSuper(StatusDaCriacaoDoSuper.OutroSuperJaExiste, null, null);
            },
            cancellationToken);
    }
}
