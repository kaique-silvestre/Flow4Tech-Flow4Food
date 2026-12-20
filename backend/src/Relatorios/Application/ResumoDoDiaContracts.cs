using System.Text.Json.Serialization;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Relatorios.Application;

[PermissionCatalog]
public static class ResumoDoDiaPermissions
{
    /// <summary>Read the daily summary in the central and receive it. Each section also needs the permission of what it shows (sales, cash, stock, cost).</summary>
    public const string Ver = "relatorio:ver-resumo-do-dia";

    /// <summary>Choose who receives the summary of the unit and what it shows (sensitive: it decides who sees the figures of the house).</summary>
    public const string Configurar = "relatorio:configurar-resumo-do-dia";
}

[AuditCatalog]
public static class ResumoDoDiaAuditActions
{
    public const string DefinirDestinatario = "relatorio:resumo-destinatario-definir";

    public const string RemoverDestinatario = "relatorio:resumo-destinatario-remover";
}

/// <summary>One day of the summary compared with. <c>VariacaoDoLiquidoPontosBase</c> is how much the day moved from it (2500 = +25%); absent when it had no sales.</summary>
public sealed record ComparativoDoResumo(
    long LiquidoCentavos,
    int Comandas,
    long? TicketMedioCentavos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VariacaoDoLiquidoPontosBase);

/// <summary>The sales of the day with the same weekday of the week before and the average of the four weeks before (a week with nothing counts as zero).</summary>
public sealed record VendasDoResumo(long LiquidoCentavos, int Comandas, long? TicketMedioCentavos, ComparativoDoResumo SemanaAnterior, ComparativoDoResumo MediaDeQuatroSemanas);

public sealed record FormaDoResumo(string Metodo, long LiquidoCentavos, int Pagamentos);

/// <summary>The cost of what was sold. Only for whoever holds <c>relatorio:ver-custos</c>; the share is absent while the cost is incomplete.</summary>
public sealed record CmvDoResumo(
    long CustoCentavos,
    bool CustoCompleto,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvPontosBase,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CmvDaSemanaAnteriorPontosBase);

/// <summary>The shifts closed on the day: expected and counted cash, the difference, and how many wait for an approval.</summary>
public sealed record CaixaDoResumo(int Turnos, long EsperadoCentavos, long ContadoCentavos, long DiferencaCentavos, int DiferencasAAprovar);

public sealed record ItemCriticoDoResumo(string Nome, string UnidadeBase, decimal Disponivel, decimal Limite);

public sealed record EstoqueDoResumo(int Total, IReadOnlyList<ItemCriticoDoResumo> Itens);

/// <summary>
/// The summary of one operating day of one unit. A section is present only when the reader chose it and may see it, so an absent section is "not for you", never zero. It carries no personal data of customers
/// (no names, no phones): only totals, payment methods, cash and stock items.
/// </summary>
public sealed record ResumoDoDia(
    DateOnly Dia,
    Guid UnidadeId,
    DateTimeOffset GeradoEm,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] VendasDoResumo? Vendas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FormaDoResumo>? FormasDePagamento,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CmvDoResumo? Cmv,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaixaDoResumo? Caixa,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EstoqueDoResumo? Estoque);

/// <summary>The days that have a summary, newest first, and the summary of the day asked (the newest by default); the summary is absent when there is none.</summary>
/// <summary><c>Origem</c>: the comparisons of the summary (same weekday of the 4 weeks before) fall on imported days of the old system, whose sales are not in it and would read as zero, so such a period is declared incomplete.</summary>
public sealed record ResumoDoDiaLido(IReadOnlyList<DateOnly> Dias, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResumoDoDia? Resumo, OrigemDoPeriodo Origem);

/// <summary>Someone who receives the summary of the unit: the sections they chose and whether it also goes by e-mail. The central shows it to anyone who may see it.</summary>
public sealed record DestinatarioDoResumo(Guid ContaId, IReadOnlyList<string> Secoes, bool PorEmail, DateTimeOffset AtualizadoEm);

public sealed record DestinatarioComNome(Guid ContaId, string? Nome, IReadOnlyList<string> Secoes, bool PorEmail, DateTimeOffset AtualizadoEm);

public sealed record DestinatariosDoResumo(IReadOnlyList<string> Secoes, IReadOnlyList<DestinatarioComNome> Destinatarios);

/// <summary>An e-mail still to send: the summary of <c>Dia</c> to <c>ContaId</c>.</summary>
public sealed record EnvioDoResumo(Guid UnidadeId, DateOnly Dia, Guid ContaId);

public enum ResultadoDoResumo
{
    Ok,

    Invalido,

    NaoEncontrado,
}

public sealed record RespostaDoResumo(ResultadoDoResumo Resultado, ResumoDoDiaLido? Lido = null);

public sealed record RespostaDoDestinatario(ResultadoDoResumo Resultado, DestinatarioDoResumo? Destinatario = null);

/// <summary>Port: the stored summaries, the recipients and the e-mails to send. Runs inside a unit of work; RLS filters, nothing here names the organization except to pick the context.</summary>
public interface IResumoDoDiaStore
{
    Task<bool> ExisteAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken);

    /// <summary>False, and nothing written, when the unit already has the summary of that day.</summary>
    Task<bool> InserirAsync(Guid organizationId, ResumoDoDia resumo, CancellationToken cancellationToken);

    Task<ResumoDoDia?> ObterAsync(Guid organizationId, Guid unitId, DateOnly dia, CancellationToken cancellationToken);

    /// <summary>The days that have a summary, newest first.</summary>
    Task<IReadOnlyList<DateOnly>> DiasAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken);

    Task<IReadOnlyList<DestinatarioDoResumo>> DestinatariosAsync(Guid organizationId, Guid unitId, CancellationToken cancellationToken);

    Task<DestinatarioDoResumo?> DestinatarioAsync(Guid organizationId, Guid unitId, Guid contaId, CancellationToken cancellationToken);

    Task DefinirDestinatarioAsync(Guid organizationId, Guid unitId, DestinatarioDoResumo destinatario, Guid porUsuario, CancellationToken cancellationToken);

    /// <summary>False when the account was not a recipient.</summary>
    Task<bool> RemoverDestinatarioAsync(Guid organizationId, Guid unitId, Guid contaId, CancellationToken cancellationToken);

    Task AgendarEnviosAsync(Guid organizationId, Guid unitId, DateOnly dia, IReadOnlyCollection<Guid> contas, CancellationToken cancellationToken);

    /// <summary>Locks the e-mail line for the rest of the unit of work; false when it is already sent or another runner holds it (skip it). Two overlapping runners never send the same e-mail.</summary>
    Task<bool> ReivindicarEnvioAsync(Guid organizationId, EnvioDoResumo envio, CancellationToken cancellationToken);

    Task<IReadOnlyList<EnvioDoResumo>> EnviosPendentesAsync(Guid organizationId, Guid unitId, int limite, CancellationToken cancellationToken);

    Task MarcarEnviadoAsync(Guid organizationId, EnvioDoResumo envio, DateTimeOffset agora, CancellationToken cancellationToken);
}

/// <summary>Port: the units the job visits (the ones that ever sold), found without an organization context; each comes as the context of its organization and unit.</summary>
public interface IUnidadesDoResumo
{
    Task<IReadOnlyList<OrganizationContext>> ListarAsync(CancellationToken cancellationToken);
}

/// <summary>Port: sends the text to the account by e-mail; false when the account has no e-mail (nothing to retry). Runs inside a unit of work of the organization.</summary>
public interface IEntregaDoResumo
{
    Task<bool> EnviarAsync(OrganizationContext organization, Guid contaId, string assunto, string texto, CancellationToken cancellationToken);
}
