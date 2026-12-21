using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Plataforma;
using Flow4Tech.Plataforma.Domain;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit actions of the PLATFORM trail for the billing (F4-0287). The payment is named <c>assinatura:</c> so the history of the Assinatura tab (the trail filtered to <c>assinatura:%</c>) shows it. Stable names.</summary>
[AuditCatalog]
public static class PlataformaCobrancaAuditActions
{
    public const string RegistrarPagamento = "assinatura:registrar-pagamento";
    public const string Ajustar = "cobranca:ajustar";
}

/// <summary>A payment confirmed to the billing door: who, how much, when the money arrived, the reference of the Pix or the boleto, and the subscription it expects to find.</summary>
public sealed record PagamentoConfirmado(
    Guid Id,
    Guid OrganizacaoId,
    Money Valor,
    DateOnly PagoEm,
    string Referencia,
    string? Observacao,
    AssinaturaDaOrganizacao Antes,
    Guid AdministradorId,
    DateTimeOffset RegistradoEm);

/// <summary>A payment as it was recorded.</summary>
public sealed record PagamentoRegistrado(Guid Id, Guid OrganizacaoId, Money Valor, DateOnly PagoEm, string Referencia, string? Observacao, DateTimeOffset? PeriodoAntes, DateTimeOffset PeriodoDepois, Guid AdministradorId, DateTimeOffset RegistradoEm);

/// <summary>The answer of the door to a payment: <c>feito</c>, <c>referencia-ja-registrada</c> or <c>estado-mudou</c>.</summary>
public static class RespostasDaPortaDeCobranca
{
    public const string Feito = "feito";
    public const string EstadoMudou = "estado-mudou";
}

/// <summary>
/// The billing door (decision 4 of the spec): where a payment becomes a renewed paid period. Today it is MANUAL (the administrator records the Pix or the boleto that arrived outside the system); a provider (Asaas,
/// Pagar.me) implements the same door later and its webhook calls the same service. No card data ever passes here. Not inside a unit of work.
/// </summary>
public interface IPortaDeCobranca
{
    /// <summary>The name of the implementation (<c>manual</c>), shown on the screen.</summary>
    string Provedor { get; }

    /// <summary>Records the payment and writes <paramref name="nova"/> on the organization in ONE transaction, if the subscription is still <see cref="PagamentoConfirmado.Antes"/>.</summary>
    Task<string> ConfirmarAsync(PagamentoConfirmado pagamento, AssinaturaDaOrganizacao nova, CancellationToken cancellationToken);

    /// <summary>The most recent payments, newest first.</summary>
    Task<IReadOnlyList<PagamentoRegistrado>> RecentesAsync(int maximo, CancellationToken cancellationToken);
}

/// <summary>A one-off discount of ONE charge: the one due at <see cref="Vencimento"/> (the paid-until date when it was given).</summary>
public sealed record AjusteDeCobranca(Guid Id, Guid OrganizacaoId, DateTimeOffset Vencimento, long PrecoEmCentavos, long ValorEmCentavos, int Percentual, string Motivo, Guid AdministradorId, DateTimeOffset CriadoEm);

/// <summary>The adjustments on the platform tables. Every member runs INSIDE a platform unit of work.</summary>
public interface IAjustesDeCobranca
{
    Task<IReadOnlyList<AjusteDeCobranca>> ListarAsync(CancellationToken cancellationToken);

    /// <summary>Inserts; false when that charge already has an adjustment.</summary>
    Task<bool> InserirAsync(AjusteDeCobranca ajuste, CancellationToken cancellationToken);
}

/// <summary>What the screen sends to record a payment. <see cref="Reativar"/>: a suspended organization comes back to active (the default).</summary>
public sealed record ComandoDePagamento(long? ValorEmCentavos, DateOnly? PagoEm, string? Referencia, string? Observacao, bool Reativar = true);

/// <summary>A recent payment on the panel, with the organization's name.</summary>
public sealed record PagamentoDoPainel(PagamentoRegistrado Pagamento, string Nome, string Por);

/// <summary>The billing screen: the pure panel, the recent payments, the door in use and how far THIS administrator may adjust (null = no limit).</summary>
public sealed record PainelDaCobranca(PainelDeCobranca Painel, IReadOnlyList<PagamentoDoPainel> Recentes, string Provedor, int? LimiteDoAjustePercentual, DateTimeOffset Agora);

/// <summary>
/// The manual billing of the Control Tower (F4-0287, stories 43 to 45): the panel (MRR, delays with the tolerance left, next due dates), the payment (renews the paid period and takes the organization out of the
/// delay and of the suspension, by <see cref="MaquinaDaAssinatura.RegistrarPagamento"/>) and the one-off adjustment within the limit [L] of the profile. The payment follows the order of every platform act on
/// an organization: attempt confirmed first, the act (the door writes the payment and the paid period in one transaction; the organization's own trail), the record in the platform trail; a failure leaves
/// <c>organizacao:falhar-ato</c>. The scope of the administrator applies: outside it the organization does not exist.
/// </summary>
public sealed class CobrancaDaPlataforma(
    OrganizacoesDaPlataforma organizacoes,
    AssinaturasDaPlataforma assinaturasDaPlataforma,
    IAssinaturasDaOrganizacao assinaturas,
    IPortaDeCobranca porta,
    IAjustesDeCobranca ajustes,
    ICatalogoDePlanos catalogo,
    IConsultaDeOrganizacoes consulta,
    IOperadorDaPlataforma operador,
    OperacaoDePlataforma operacao,
    ILeitorDeParametros parametros,
    IAdministradores administradores,
    IUnidadeDaPlataforma unidade,
    IAuditoriaDaPlataforma auditoria,
    IAuditLog auditLog,
    IClock clock)
{
    public const string Moeda = RegrasDePlanos.Moeda;
    public const int PagamentosRecentes = 20;

    // ---- the panel ----

    public async Task<PainelDaCobranca> PainelAsync(Guid administradorId, CancellationToken cancellationToken)
    {
        var agora = clock.UtcNow;
        var meu = await organizacoes.EscopoAsync(administradorId, cancellationToken);
        var linhas = await CobrancasAsync(meu, cancellationToken);
        var nomes = linhas.ToDictionary(l => l.OrganizacaoId, l => l.Nome);
        var (admin, autores) = await unidade.ExecutarAsync(async ct => (await administradores.PorIdAsync(administradorId, ct), await NomesAsync(ct)), cancellationToken);
        var recentes = (await porta.RecentesAsync(PagamentosRecentes * 4, cancellationToken))
            .Where(p => nomes.ContainsKey(p.OrganizacaoId))
            .Take(PagamentosRecentes)
            .Select(p => new PagamentoDoPainel(p, nomes[p.OrganizacaoId], autores.GetValueOrDefault(p.AdministradorId, "")))
            .ToList();
        var politica = (await parametros.LerAsync(cancellationToken)).Parametros.Assinaturas;
        return new PainelDaCobranca(RegrasDeCobranca.Painel(linhas, agora), recentes, porta.Provedor, politica.Limites.PercentualDoAjuste(admin?.Perfil), agora);
    }

    /// <summary>The revenue for the cockpit (F4-0282): the MRR and the money in delay, under the scope of the administrator.</summary>
    public async Task<PainelDeCobranca> ReceitaAsync(Guid administradorId, CancellationToken cancellationToken) =>
        RegrasDeCobranca.Painel(await CobrancasAsync(await organizacoes.EscopoAsync(administradorId, cancellationToken), cancellationToken), clock.UtcNow);

    // ---- the payment ----

    public async Task<ResultadoDaAcao<FichaDaAssinatura>> RegistrarPagamentoAsync(AtorDaPlataforma ator, Guid organizacaoId, ComandoDePagamento comando, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        ArgumentNullException.ThrowIfNull(comando);
        var agora = clock.UtcNow;
        var referencia = comando.Referencia?.Trim();
        var observacao = string.IsNullOrWhiteSpace(comando.Observacao) ? null : comando.Observacao.Trim();
        var invalido = comando.ValorEmCentavos is not { } valor || !RegrasDeCobranca.ValorValido(valor) ? RecusasDaCobranca.ValorInvalido
            : comando.PagoEm is not { } data || !RegrasDeCobranca.DataValida(data, agora) ? RecusasDaCobranca.DataInvalida
            : referencia is not { Length: > 0 and <= RegrasDeCobranca.MaximoReferencia } || observacao?.Length > RegrasDeCobranca.MaximoObservacao ? RecusasDaCobranca.ReferenciaInvalida
            : null;
        if (invalido is not null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Invalida, Codigo: invalido);
        }

        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var lida = (await assinaturas.LerAsync(organizacaoId, cancellationToken)).SingleOrDefault();
        if (lida is null)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.NaoEncontrada);
        }

        var primeira = MaquinaDaAssinatura.RegistrarPagamento(lida.Assinatura, agora, lida.TravaDeEmergencia, comando.Reativar);
        if (!primeira.Feita)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(StatusDaAcao.Recusada, Codigo: primeira.Recusa);
        }

        var dinheiro = new Money(comando.ValorEmCentavos!.Value, Moeda);
        var quem = await organizacoes.QuemAsync(ator, cancellationToken);
        var acao = PlataformaCobrancaAuditActions.RegistrarPagamento;
        var (status, codigo, registro, nova) = await organizacoes.ComTentativaAsync(
            ator,
            organizacaoId,
            acao,
            async ct =>
            {
                // Read again inside the attempt: a routine or another click may have moved it since the first look.
                var fresca = (await assinaturas.LerAsync(organizacaoId, ct)).SingleOrDefault();
                if (fresca is null)
                {
                    return (StatusDaAcao.NaoEncontrada, (string?)null, (AuditEntry?)null, (AssinaturaDaOrganizacao?)null);
                }

                var instante = clock.UtcNow;
                var mudanca = MaquinaDaAssinatura.RegistrarPagamento(fresca.Assinatura, instante, fresca.TravaDeEmergencia, comando.Reativar);
                if (!mudanca.Feita)
                {
                    return (StatusDaAcao.Recusada, mudanca.Recusa, null, null);
                }

                var depois = Com(AssinaturasDaPlataforma.Documento(mudanca.Nova!), dinheiro, comando.PagoEm!.Value, referencia!, observacao);
                var resposta = await operacao.NaOrganizacaoAsync(
                    organizacaoId,
                    async (contexto, inner) =>
                    {
                        var r = await porta.ConfirmarAsync(
                            new PagamentoConfirmado(EntityId.New().Value, organizacaoId, dinheiro, comando.PagoEm!.Value, referencia!, observacao, fresca.Assinatura, ator.AdministradorId, instante),
                            mudanca.Nova!,
                            inner);
                        if (r == RespostasDaPortaDeCobranca.Feito)
                        {
                            var paraODono = (JsonObject)depois.DeepClone();
                            paraODono["acao"] = acao;
                            paraODono["operador"] = quem;
                            await auditLog.RecordAsync(
                                contexto,
                                new AuditEntry
                                {
                                    Action = OperacaoAssinaturaAuditActions.Alterar,
                                    ObjectType = "organizacao",
                                    ObjectId = organizacaoId.ToString("D"),
                                    Before = AssinaturasDaPlataforma.Documento(fresca.Assinatura),
                                    After = paraODono,
                                },
                                inner);
                        }

                        return r;
                    },
                    ct);
                if (resposta != RespostasDaPortaDeCobranca.Feito)
                {
                    return (StatusDaAcao.Recusada, resposta, null, null);
                }

                var entrada = AssinaturasDaPlataforma.Registro(ator.AdministradorId, acao, organizacaoId, fresca.Assinatura, mudanca.Nova!, referencia!);
                entrada = entrada with { After = Com(entrada.After!, dinheiro, comando.PagoEm!.Value, referencia!, observacao) };
                return (StatusDaAcao.Feito, (string?)null, entrada, mudanca.Nova);
            },
            cancellationToken);
        if (status != StatusDaAcao.Feito)
        {
            return new ResultadoDaAcao<FichaDaAssinatura>(status, Codigo: codigo);
        }

        await assinaturasDaPlataforma.RegistrarNaPlataformaAsync(registro!, ator.Ip, cancellationToken);
        await assinaturasDaPlataforma.AvisarODonoAsync(
            organizacaoId,
            $"Recebemos o pagamento de {Reais(dinheiro.Cents)} da assinatura de {{nome}}; o período pago vai até {nova!.PeriodoPagoAte!.Value.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy}.",
            referencia!,
            cancellationToken);
        return await assinaturasDaPlataforma.LerAsync(ator.AdministradorId, organizacaoId, cancellationToken);
    }

    // ---- the adjustment ----

    /// <summary>
    /// Lowers the charge now due (the one at the paid-until date) to <paramref name="valorEmCentavos"/>, with a reason (story 45). The plan price is the base; the discount stays within the limit [L] of the profile
    /// read from the server's parameters (the super admin has none): above it, 409 <c>acima-do-limite</c> with the limit, nothing written. One adjustment per charge. Platform data only: the adjustment and its
    /// record in the platform trail are one platform unit of work.
    /// </summary>
    public async Task<ResultadoDaAcao<AjusteDeCobranca>> AjustarAsync(AtorDaPlataforma ator, Guid organizacaoId, long? valorEmCentavos, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null || valorEmCentavos is not { } novo)
        {
            return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Invalida, Codigo: porque is null ? "motivo-obrigatorio" : RecusasDaCobranca.ValorInvalido);
        }

        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId))
        {
            return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.NaoEncontrada);
        }

        var lida = (await assinaturas.LerAsync(organizacaoId, cancellationToken)).SingleOrDefault();
        var resumo = (await operador.ExecutarAsync(() => consulta.ResumosAsync(organizacaoId, cancellationToken))).SingleOrDefault();
        if (lida is null || resumo is null)
        {
            return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.NaoEncontrada);
        }

        if (lida.Assinatura.Estado is not (EstadosDaAssinatura.Ativa or EstadosDaAssinatura.Suspensa) || lida.Assinatura.PeriodoPagoAte is not { } vencimento)
        {
            return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Recusada, Codigo: RecusasDaCobranca.SemVencimento);
        }

        var politica = (await parametros.LerAsync(cancellationToken)).Parametros.Assinaturas;
        return await unidade.ExecutarAsync(
            async ct =>
            {
                var admin = await administradores.PorIdAsync(ator.AdministradorId, ct);
                var plano = resumo.Plano is { } p ? await catalogo.ObterAsync(p.Id, ct) : null;
                if (admin is null)
                {
                    return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.NaoEncontrada);
                }

                if (plano?.PrecoMensal is not { Cents: > 0 } preco)
                {
                    return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Recusada, Codigo: RecusasDaCobranca.SemPreco);
                }

                var limite = politica.Limites.PercentualDoAjuste(admin.Perfil);
                switch (RegrasDeCobranca.Ajuste(preco.Cents, novo, limite))
                {
                    case RecusasDaCobranca.ValorInvalido:
                        return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Invalida, Codigo: RecusasDaCobranca.ValorInvalido);
                    case RecusasDaCobranca.AcimaDoLimite:
                        return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Recusada, Codigo: RecusasDaCobranca.AcimaDoLimite, Detalhes: new Dictionary<string, object?> { ["limite"] = limite });
                }

                var ajuste = new AjusteDeCobranca(EntityId.New().Value, organizacaoId, vencimento, preco.Cents, novo, RegrasDeCobranca.Percentual(preco.Cents, novo), porque, ator.AdministradorId, clock.UtcNow);
                if (!await ajustes.InserirAsync(ajuste, ct))
                {
                    return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Recusada, Codigo: RecusasDaCobranca.JaAjustada);
                }

                await auditoria.RegistrarAsync(
                    OrganizacoesDaPlataforma.Entrada(
                        ator,
                        PlataformaCobrancaAuditActions.Ajustar,
                        organizacaoId,
                        new JsonObject { ["vencimento"] = Instante(vencimento), ["valorEmCentavos"] = preco.Cents, ["moeda"] = Moeda },
                        new JsonObject { ["vencimento"] = Instante(vencimento), ["valorEmCentavos"] = novo, ["moeda"] = Moeda, ["percentual"] = ajuste.Percentual, ["limite"] = limite, ["motivo"] = porque }),
                    ator.Ip,
                    ct);
                return new ResultadoDaAcao<AjusteDeCobranca>(StatusDaAcao.Feito, ajuste);
            },
            cancellationToken);
    }

    // ---- shared ----

    /// <summary>Every organization of the scope with its subscription, the price of its plan and the adjustment of the charge now due.</summary>
    private async Task<IReadOnlyList<CobrancaDaOrganizacao>> CobrancasAsync(EscopoDoAdministrador meu, CancellationToken cancellationToken)
    {
        var lidas = (await assinaturas.LerAsync(null, cancellationToken)).ToDictionary(a => a.OrganizacaoId, a => a.Assinatura);
        var resumos = await operador.ExecutarAsync(() => consulta.ResumosAsync(null, cancellationToken));
        var (planos, todosOsAjustes) = await unidade.ExecutarAsync(async ct => (await catalogo.ListarAsync(ct), await ajustes.ListarAsync(ct)), cancellationToken);
        var precos = planos.ToDictionary(p => p.Id, p => p.PrecoMensal?.Cents);
        var porCobranca = todosOsAjustes.ToDictionary(a => (a.OrganizacaoId, a.Vencimento.ToUniversalTime()), a => a.ValorEmCentavos);
        return [.. resumos
            .Where(r => meu.Permite(r.Id) && lidas.ContainsKey(r.Id))
            .Select(r =>
            {
                var a = lidas[r.Id];
                long? ajuste = a.PeriodoPagoAte is { } v && porCobranca.TryGetValue((r.Id, v.ToUniversalTime()), out var valor) ? valor : null;
                return new CobrancaDaOrganizacao(r.Id, r.Nome, a, r.Plano is { } p ? precos.GetValueOrDefault(p.Id) : null, ajuste, r.Plano?.Nome);
            })];
    }

    private async Task<IReadOnlyDictionary<Guid, string>> NomesAsync(CancellationToken cancellationToken) =>
        (await administradores.ListarAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.Nome);

    private static JsonObject Com(JsonObject documento, Money valor, DateOnly pagoEm, string referencia, string? observacao)
    {
        var copia = (JsonObject)documento.DeepClone();
        copia["valorEmCentavos"] = valor.Cents;
        copia["moeda"] = valor.Currency;
        copia["pagoEm"] = pagoEm.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        copia["referencia"] = referencia;
        copia["observacao"] = observacao;
        return copia;
    }

    private static string Instante(DateTimeOffset valor) => valor.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static string Reais(long centavos) => (centavos / 100m).ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}
