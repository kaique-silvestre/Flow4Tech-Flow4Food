using System.Text.Json.Nodes;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Plataforma.Application;

/// <summary>Audit action of the PLATFORM trail for the support asking an archived month back (F4-0319). Stable name: never rename it once published.</summary>
[AuditCatalog]
public static class PlataformaArquivoAuditActions
{
    public const string RestauracaoPedir = "arquivo:restauracao-pedir";
}

public enum ResultadoDoPedidoDeArquivo
{
    Pedida,
    JaPedida,
    JaRestaurada,
    NaoArquivado,
}

/// <summary>Port: records, inside the unit of work already open for the organization, that a month was asked back (the host adapts the archiving). The organization's own audit record joins that unit.</summary>
public interface IPedidoDeRestauracaoDeArquivo
{
    Task<ResultadoDoPedidoDeArquivo> PedirAsync(OrganizationContext organizacao, DateOnly mes, string solicitante, string motivo, CancellationToken cancellationToken);
}

/// <summary>
/// The support asks for an archived month of an organization to be restored (F4-0319, decision 6). Scope first (outside it and nonexistent answer the same), then the attempt, the request in the organization and
/// the platform record only when something was asked. The restoration itself is the routine of the organization's host, like the owner's request: the support never reads the organization's rows.
/// </summary>
public sealed class RestauracoesDasOrganizacoes(
    OrganizacoesDaPlataforma organizacoes,
    OperacaoDePlataforma operacao,
    IPedidoDeRestauracaoDeArquivo pedidos,
    IOperadorDaPlataforma operador,
    IUnidadeDaPlataforma unidadeDaPlataforma,
    IAuditoriaDaPlataforma auditoria)
{
    public async Task<ResultadoDaAcao<string>> PedirAsync(AtorDaPlataforma ator, Guid organizacaoId, DateOnly mes, string? motivo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ator);
        var porque = OrganizacoesDaPlataforma.Motivo(motivo);
        if (porque is null)
        {
            return new ResultadoDaAcao<string>(StatusDaAcao.Invalida);
        }

        if (!(await organizacoes.EscopoAsync(ator.AdministradorId, cancellationToken)).Permite(organizacaoId) || await organizacoes.LerDadosAsync(organizacaoId, cancellationToken) is not { } dados)
        {
            return new ResultadoDaAcao<string>(StatusDaAcao.NaoEncontrada);
        }

        if (dados.EncerradaEm is not null)
        {
            return new ResultadoDaAcao<string>(StatusDaAcao.Recusada, Codigo: "organizacao-encerrada");
        }

        var primeiro = new DateOnly(mes.Year, mes.Month, 1);
        var quem = await organizacoes.QuemAsync(ator, cancellationToken);
        var (status, codigo, registro) = await organizacoes.ComTentativaAsync(
            ator,
            organizacaoId,
            PlataformaArquivoAuditActions.RestauracaoPedir,
            ct => operador.ExecutarAsync(
                () => operacao.NaOrganizacaoAsync<(StatusDaAcao, string?, AuditEntry?)>(
                    organizacaoId,
                    async (contexto, inner) =>
                    {
                        var r = await pedidos.PedirAsync(contexto, primeiro, $"suporte:{quem}", porque, inner);
                        return r switch
                        {
                            ResultadoDoPedidoDeArquivo.Pedida => (StatusDaAcao.Feito, null, OrganizacoesDaPlataforma.Entrada(ator, PlataformaArquivoAuditActions.RestauracaoPedir, organizacaoId, null, new JsonObject { ["mes"] = $"{primeiro:yyyy-MM}", ["motivo"] = porque })),
                            ResultadoDoPedidoDeArquivo.NaoArquivado => (StatusDaAcao.Recusada, "mes-nao-arquivado", null),
                            _ => (StatusDaAcao.JaEstava, null, null),
                        };
                    },
                    ct)),
            cancellationToken);
        if (status == StatusDaAcao.Feito && registro is not null)
        {
            await unidadeDaPlataforma.ExecutarAsync(
                async ct =>
                {
                    await auditoria.RegistrarAsync(registro, ator.Ip, ct);
                    return true;
                },
                cancellationToken);
        }

        return new ResultadoDaAcao<string>(status, null, codigo);
    }
}
