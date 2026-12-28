using Flow4Tech.Caixa.Application;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Permissoes.Application;

namespace Flow4Tech.Api;

/// <summary>What the caller may do in the salão and in the management screens, so the app can HIDE what it would refuse (an absent action, not a disabled one). It only reads: every action is still decided by the server on its own route.</summary>
internal sealed record PermissoesDoUsuarioResponse(List<string> Permissoes);

internal static class PermissoesDoUsuarioEndpoints
{
    /// <summary>The permissions of the salão and of the management screens. A screen the app gates on a prefix missing here says "sem permissão" to everyone.</summary>
    private static readonly string[] Prefixos = ["comanda:", "caixa:", "mesa:", "produto:", "pagamento:", "fiado:", "voucher:", "cliente:", "reserva:", "promocao:", "estoque:", "insumo:", "fornecedor:", "compra:", "pedido-compra:", "equipe:", "comissao:", "relatorio:", "dashboard:", "painel-ao-vivo:", "conta-pagar:", "conta-financeira:", "conta-receber:", "financeiro:", "orcamento:", "calendario:", "evento:", "cozinha:", "margem:", "impressora:", "notificacao:", "ia:"];

    /// <summary>Offered by exact name: what the users screen, the agenda and the recipe sheet need (the other <c>cardapio:</c>/<c>perfil:</c>/<c>permissao:</c>/<c>organizacao:</c> entries stay hidden).</summary>
    private static readonly string[] Exatas = [PerfisPermissions.Ver, PerfisPermissions.Gerir, PerfisPermissions.Atribuir, ImportacaoPermissions.Importar, CardapioPermissions.MarcarIndisponivel, OrganizacaoPermissions.Configurar, OrganizacaoPermissions.RestaurarArquivo, UsuarioPermissions.RedefinirAcesso, FichaPermissions.Ver, FichaPermissions.Editar, FichaPermissions.VerCusto, FichaPermissions.Importar];

    public static void MapPermissoesDoUsuario(this IEndpointRouteBuilder app, IEnumerable<string> catalog)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(catalog);
        var oferecidas = catalog.Where(p => Exatas.Contains(p) || Prefixos.Any(prefixo => p.StartsWith(prefixo, StringComparison.Ordinal))).Order(StringComparer.Ordinal).ToList();

        app.MapGet("/sessao/permissoes", async (RequestContextAccessor request, IPermissaoDoOperador permissoes, IDecisaoDePreco preco, IDecisaoDeConsumo consumo, IDecisaoDePagamento pagamento, IDecisaoDeTransferencia transferencia, IDecisaoDeAjusteDeComissao ajuste, IDecisaoDeEstorno estorno, IUnitOfWork unitOfWork, CancellationToken cancellationToken) =>
            {
                var permitidas = new List<string>();
                foreach (var permissao in oferecidas)
                {
                    if (await permissoes.PodeAsync(request, permissao, cancellationToken))
                    {
                        permitidas.Add(permissao);
                    }
                }

                // The price change is limited, and a limit with nothing measured denies: ask with a zero change, which fits any limit, so the answer is "may change a price at all".
                // A daily cap reserves that zero, which needs a unit of work; this is a read, so it is always rolled back. The route that changes a price still decides with the real numbers.
                // Internal consumption, paying a bill, adjusting a commission and refunding a payment are limited the same way.
                bool? podePreco = null;
                var podeConsumo = false;
                var podePagar = false;
                var podeTransferir = false;
                var podeAjustar = false;
                var podeEstornar = false;
                try
                {
                    await unitOfWork.ExecuteAsync<bool>(
                        request.Organization,
                        async ct =>
                        {
                            podeConsumo = await consumo.PodeAsync(request, 0, ct);
                            podePagar = await pagamento.PodeAsync(request, 0, ct);
                            podeTransferir = await transferencia.PodeAsync(request, 0, ct);
                            podeAjustar = await ajuste.PodeAsync(request, 0, ct);
                            podeEstornar = await estorno.PodeAsync(request, 0, 0, ct);
                            podePreco = await preco.PodeAlterarAsync(request, 0m, 0, ct);
                            throw new OperationCanceledException("Answered: roll back.");
                        },
                        cancellationToken);
                }
                catch (OperationCanceledException) when (podePreco is not null)
                {
                    // The rollback asked for above.
                }

                if (podePreco == true)
                {
                    permitidas.Add(CardapioPermissions.AlterarPreco);
                }

                if (podeConsumo && !permitidas.Contains(EstoquePermissions.ConsumoInterno))
                {
                    permitidas.Add(EstoquePermissions.ConsumoInterno);
                }

                if (podePagar && !permitidas.Contains(FinanceiroPermissions.PagarConta))
                {
                    permitidas.Add(FinanceiroPermissions.PagarConta);
                }

                if (podeTransferir && !permitidas.Contains(FinanceiroPermissions.TransferirEntreContas))
                {
                    permitidas.Add(FinanceiroPermissions.TransferirEntreContas);
                }

                if (podeAjustar && !permitidas.Contains(EquipePermissions.AjustarComissao))
                {
                    permitidas.Add(EquipePermissions.AjustarComissao);
                }

                // The refund is limited by value too: holding any rule of it lets the app offer the window; each refund is still decided with its real cents.
                if (podeEstornar && !permitidas.Contains(PagamentosPermissions.Estornar))
                {
                    permitidas.Add(PagamentosPermissions.Estornar);
                }

                permitidas.Sort(StringComparer.Ordinal);

                return Results.Ok(new PermissoesDoUsuarioResponse(permitidas));
            })
            .WithName("getPermissoesDoUsuario")
            .RequireSession()
            .RequirePermission(SessaoPermissions.VerProprias)
            .Produces<PermissoesDoUsuarioResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);
    }
}
