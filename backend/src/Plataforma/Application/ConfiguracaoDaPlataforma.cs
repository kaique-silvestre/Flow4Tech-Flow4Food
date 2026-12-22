using System.Net;
using System.Text.Json.Nodes;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

public enum StatusDaConfiguracao
{
    Salva,
    Invalida,
    VersaoDesatualizada,
    SemMudanca,
    SemPermissao,
    VersaoInexistente,
}

public sealed record ResultadoDaConfiguracao(StatusDaConfiguracao Status, ParametrosVigentes? Vigentes, int VersaoAtual, IReadOnlyList<ProblemaDeParametro> Problemas);

/// <summary>A line of the history: the version, who and why, which fields it changed against the version before it, and the document it holds (so a restore can be previewed).</summary>
public sealed record EntradaDoHistorico(int Versao, string Motivo, Guid AdministradorId, string AdministradorNome, DateTimeOffset CriadaEm, int? RestauraVersao, IReadOnlyList<string> Alterados, ParametrosDaPlataforma Parametros);

/// <summary>
/// The global parameters of the platform (F4-0280): save with a reason (a new version), restore an old version (another new version that copies it), history, and the allow list of the Control Tower.
/// Never saved: the defaults and the addresses the host was started with (<see cref="OpcoesDoControl.IpsIniciais"/>) are version 0, and the first save makes version 1. Each write is ONE unit of
/// work with its audit record. The version the caller read travels with the write: a save over a newer version is refused, never merged. The subscription policy (the first group) also needs its own permission.
/// </summary>
public sealed class ConfiguracaoDaPlataforma(
    IUnidadeDaPlataforma unidade,
    IVersoesDeParametros versoes,
    IAuditoriaDaPlataforma auditoria,
    AutorizacaoDaPlataforma autorizacao,
    OpcoesDoControl opcoes,
    IClock clock) : ILeitorDeParametros
{
    public const int LimiteDoHistorico = 100;

    public Task<ParametrosVigentes> LerAsync(CancellationToken cancellationToken = default) =>
        unidade.ExecutarAsync(async ct => Vigentes(await versoes.UltimaAsync(ct)), cancellationToken);

    /// <summary>The allow list in force NOW. Read from the database on every call, so a change applies on the next request.</summary>
    public async Task<ListaDeIps> IpsAsync(CancellationToken cancellationToken = default)
    {
        var atuais = await LerAsync(cancellationToken);
        return new ListaDeIps(atuais.Parametros.Acesso.Ips.Select(ip => ip.Endereco));
    }

    public Task<IReadOnlyList<EntradaDoHistorico>> HistoricoAsync(CancellationToken cancellationToken = default) =>
        unidade.ExecutarAsync<IReadOnlyList<EntradaDoHistorico>>(
            async ct =>
            {
                // One more than the page, so the oldest line of the page still has the version before it to compare with.
                var linhas = await versoes.HistoricoAsync(LimiteDoHistorico + 1, ct);
                var entradas = new List<EntradaDoHistorico>();
                for (var i = 0; i < Math.Min(linhas.Count, LimiteDoHistorico); i++)
                {
                    var v = linhas[i];
                    var anterior = i + 1 < linhas.Count ? linhas[i + 1].Parametros : Padrao();
                    entradas.Add(new EntradaDoHistorico(v.Versao, v.Motivo, v.AdministradorId, v.AdministradorNome, v.CriadaEm, v.RestauraVersao, RegrasDeParametros.Diferencas(anterior, v.Parametros), v.Parametros));
                }

                return entradas;
            },
            cancellationToken);

    public Task<ResultadoDaConfiguracao> SalvarAsync(Guid administradorId, int versaoBase, string? motivo, ParametrosDaPlataforma novos, IPAddress? ipDoChamador, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(novos);
        return GravarAsync(administradorId, versaoBase, motivo, () => novos, null, ipDoChamador, cancellationToken);
    }

    public Task<ResultadoDaConfiguracao> RestaurarAsync(Guid administradorId, int versao, int versaoBase, string? motivo, IPAddress? ipDoChamador, CancellationToken cancellationToken = default) =>
        GravarAsync(administradorId, versaoBase, motivo, null, versao, ipDoChamador, cancellationToken);

    private async Task<ResultadoDaConfiguracao> GravarAsync(
        Guid administradorId,
        int versaoBase,
        string? motivo,
        Func<ParametrosDaPlataforma>? novos,
        int? restaura,
        IPAddress? ip,
        CancellationToken cancellationToken)
    {
        var porque = motivo?.Trim() ?? "";
        return await unidade.ExecutarAsync(
            async ct =>
            {
                await versoes.TravarAsync(ct);
                var ultima = await versoes.UltimaAsync(ct);
                var atual = Vigentes(ultima);
                if (versaoBase != atual.Versao)
                {
                    return new ResultadoDaConfiguracao(StatusDaConfiguracao.VersaoDesatualizada, atual, atual.Versao, []);
                }

                ParametrosDaPlataforma alvo;
                if (restaura is { } numero)
                {
                    var origem = await versoes.PorNumeroAsync(numero, ct);
                    if (origem is null)
                    {
                        return new ResultadoDaConfiguracao(StatusDaConfiguracao.VersaoInexistente, atual, atual.Versao, []);
                    }

                    alvo = origem.Parametros;
                }
                else
                {
                    alvo = novos!();
                }

                alvo = RegrasDeParametros.Normalizar(alvo);
                var problemas = new List<ProblemaDeParametro>(RegrasDeParametros.Validar(alvo, ip));
                if (porque.Length is < 5 or > 500)
                {
                    problemas.Add(new ProblemaDeParametro("motivo", porque.Length == 0 ? "obrigatorio" : porque.Length < 5 ? "curto" : "tamanho"));
                }

                if (problemas.Count > 0)
                {
                    return new ResultadoDaConfiguracao(StatusDaConfiguracao.Invalida, atual, atual.Versao, problemas);
                }

                var alterados = RegrasDeParametros.Diferencas(atual.Parametros, alvo);
                if (alterados.Count == 0)
                {
                    return new ResultadoDaConfiguracao(StatusDaConfiguracao.SemMudanca, atual, atual.Versao, []);
                }

                if (RegrasDeParametros.MudaAssinaturas(atual.Parametros, alvo)
                    && !(await autorizacao.DecidirAsync(new Subject(administradorId, []), PermissoesDaPlataforma.AssinaturaConfigurarPoliticas, new Scope(Guid.Empty), new DecisionContext(), ct)).IsAllowed)
                {
                    return new ResultadoDaConfiguracao(StatusDaConfiguracao.SemPermissao, atual, atual.Versao, []);
                }

                var agora = clock.UtcNow;
                var nova = new VersaoDeParametros(atual.Versao + 1, alvo, porque, administradorId, "", agora, restaura);
                await versoes.InserirAsync(nova, ct);
                await auditoria.RegistrarAsync(
                    new AuditEntry
                    {
                        Action = restaura is null ? ConfiguracaoDaPlataformaAuditActions.Salvar : ConfiguracaoDaPlataformaAuditActions.Restaurar,
                        UserId = administradorId,
                        ObjectType = "configuracao",
                        ObjectId = nova.Versao.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Before = Documento(atual.Versao, atual.Parametros, null, null, []),
                        After = Documento(nova.Versao, alvo, porque, restaura, alterados),
                    },
                    ip?.ToString(),
                    ct);
                return new ResultadoDaConfiguracao(StatusDaConfiguracao.Salva, new ParametrosVigentes(nova.Versao, alvo), nova.Versao, []);
            },
            cancellationToken);
    }

    private static JsonObject Documento(int versao, ParametrosDaPlataforma parametros, string? motivo, int? restaura, IReadOnlyList<string> alterados)
    {
        var no = new JsonObject { ["versao"] = versao, ["parametros"] = ParametrosJson.ParaNo(parametros) };
        if (motivo is not null)
        {
            no["motivo"] = motivo;
            no["alterados"] = new JsonArray([.. alterados.Select(a => (JsonNode?)JsonValue.Create(a))]);
        }

        if (restaura is { } origem)
        {
            no["restauraVersao"] = origem;
        }

        return no;
    }

    private ParametrosVigentes Vigentes(VersaoDeParametros? ultima) => ultima is null ? new ParametrosVigentes(0, Padrao()) : new ParametrosVigentes(ultima.Versao, ultima.Parametros);

    private ParametrosDaPlataforma Padrao() => ParametrosDaPlataforma.Padrao(opcoes.IpsIniciais);
}
