using System.Text.Json.Nodes;
using Flow4Tech.Financeiro.Domain;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;

namespace Flow4Tech.Financeiro.Application;

public sealed partial class GestaoDeContasAPagar
{
    /// <summary>
    /// Pays <paramref name="valorCentavos"/> of the bill on <paramref name="pagoEm"/> (default today, never in the future). The row lock comes first, then the balance is read, then the engine is asked with that amount: a refusal
    /// rolls back the reservation of the cap with everything else (403, and the refusal is audited on its own transaction).
    /// </summary>
    public async Task<RespostaDaConta> PagarAsync(IRequestContext request, Guid id, long valorCentavos, string? metodo, DateOnly? pagoEm, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var hoje = RegrasDeContaAPagar.Hoje(clock.UtcNow);
        var data = pagoEm ?? hoje;
        if (!RegrasDeContaAPagar.ValorValido(valorCentavos) || !RegrasDeContaAPagar.MetodoValido(metodo) || data > hoje)
        {
            return new RespostaDaConta(ResultadoDaConta.Invalido);
        }

        var org = request.Organization;
        try
        {
            return await unitOfWork.ExecuteAsync(
                request,
                async ct =>
                {
                    if (!await store.TravarAsync(org.OrganizationId, id, ct) || await DaUnidadeAsync(request, id, ct) is not { } antes)
                    {
                        return new RespostaDaConta(ResultadoDaConta.NaoEncontrado);
                    }

                    if (antes.Situacao == ContaAPagar.Cancelada)
                    {
                        return new RespostaDaConta(ResultadoDaConta.Encerrada);
                    }

                    if (valorCentavos > antes.SaldoCentavos)
                    {
                        return new RespostaDaConta(ResultadoDaConta.AcimaDoSaldo);
                    }

                    if (!await decisao.PodeAsync(request, valorCentavos, ct))
                    {
                        throw new PagamentoNegadoException();
                    }

                    var agora = clock.UtcNow;
                    var pago = antes.PagoCentavos + valorCentavos;
                    var pagamento = new PagamentoDaConta(EntityId.New().Value, id, valorCentavos, metodo!, data, request.UserId, agora);
                    await store.InserirPagamentoAsync(org.OrganizationId, pagamento, ct);
                    var situacao = pago == antes.ValorCentavos ? ContaAPagar.Paga : ContaAPagar.Aberta;
                    await store.AtualizarSaldoAsync(org.OrganizationId, id, pago, situacao, agora, ct);
                    if (situacao == ContaAPagar.Paga)
                    {
                        await avisos.ResolverAsync(org, AvisosDeVencimento.FatoDaConta(id), ct);
                    }

                    await audit.RecordAsync(
                        request,
                        new AuditEntry
                        {
                            Action = FinanceiroAuditActions.PagarConta,
                            ObjectType = "conta-pagar",
                            ObjectId = id.ToString("D"),
                            Before = new JsonObject { ["pagoCentavos"] = antes.PagoCentavos, ["situacao"] = antes.Situacao },
                            After = new JsonObject
                            {
                                ["pagamentoId"] = pagamento.Id.ToString("D"),
                                ["valorCentavos"] = valorCentavos,
                                ["metodo"] = metodo,
                                ["pagoEm"] = data.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                                ["pagoCentavos"] = pago,
                                ["situacao"] = situacao,
                            },
                        },
                        ct);
                    return new RespostaDaConta(ResultadoDaConta.Ok, await DetalheAsync(request, (await store.AcharAsync(org.OrganizationId, id, ct))!, ct));
                },
                cancellationToken);
        }
        catch (PagamentoNegadoException)
        {
            await audit.RecordDetachedAsync(
                request,
                new AuditEntry { Action = PlatformAuditActions.AcessoNegar, Result = AuditResult.Negado, ObjectType = "conta-pagar", ObjectId = id.ToString("D"), After = new JsonObject { ["permissao"] = FinanceiroPermissions.PagarConta } },
                cancellationToken);
            return new RespostaDaConta(ResultadoDaConta.Negado);
        }
    }

    /// <summary>Reverses a payment with a reason. The payment stays; the balance owed grows back and a paid bill opens again.</summary>
    public async Task<RespostaDaConta> EstornarAsync(IRequestContext request, Guid id, Guid pagamentoId, string? motivo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDeContaAPagar.Motivo(motivo) is not { } texto)
        {
            return new RespostaDaConta(ResultadoDaConta.Invalido);
        }

        var org = request.Organization;
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarAsync(org.OrganizationId, id, ct) || await DaUnidadeAsync(request, id, ct) is not { } antes)
                {
                    return new RespostaDaConta(ResultadoDaConta.NaoEncontrado);
                }

                if ((await store.PagamentosAsync(org.OrganizationId, id, ct)).FirstOrDefault(p => p.Id == pagamentoId) is not { } pagamento)
                {
                    return new RespostaDaConta(ResultadoDaConta.NaoEncontrado);
                }

                if (pagamento.Estorno is not null)
                {
                    return new RespostaDaConta(ResultadoDaConta.JaEstornado);
                }

                var agora = clock.UtcNow;
                var pago = antes.PagoCentavos - pagamento.ValorCentavos;
                await store.InserirEstornoAsync(org.OrganizationId, pagamentoId, new EstornoDoPagamento(texto, request.UserId, agora), ct);
                await store.AtualizarSaldoAsync(org.OrganizationId, id, pago, ContaAPagar.Aberta, agora, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.EstornarPagamento,
                        ObjectType = "conta-pagar",
                        ObjectId = id.ToString("D"),
                        Before = new JsonObject { ["pagoCentavos"] = antes.PagoCentavos, ["situacao"] = antes.Situacao },
                        After = new JsonObject { ["pagamentoId"] = pagamentoId.ToString("D"), ["valorCentavos"] = pagamento.ValorCentavos, ["motivo"] = texto, ["pagoCentavos"] = pago, ["situacao"] = ContaAPagar.Aberta },
                    },
                    ct);
                return new RespostaDaConta(ResultadoDaConta.Ok, await DetalheAsync(request, (await store.AcharAsync(org.OrganizationId, id, ct))!, ct));
            },
            cancellationToken);
    }

    /// <summary>Attaches a PDF, PNG or JPEG (by content) of up to 512 KiB, five per bill at most. Allowed on a paid bill too (a receipt arrives late); not on a cancelled one.</summary>
    public async Task<RespostaDoAnexo> AnexarAsync(IRequestContext request, Guid id, string? nome, byte[]? conteudo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (RegrasDeContaAPagar.NomeDoAnexo(nome) is not { } limpo
            || conteudo is not { Length: >= 1 and <= RegrasDeContaAPagar.MaximoDoAnexo }
            || RegrasDeContaAPagar.TipoDoAnexo(conteudo) is not { } tipo)
        {
            return new RespostaDoAnexo(ResultadoDaConta.Invalido);
        }

        var org = request.Organization;
        return await unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (!await store.TravarAsync(org.OrganizationId, id, ct) || await DaUnidadeAsync(request, id, ct) is not { } conta)
                {
                    return new RespostaDoAnexo(ResultadoDaConta.NaoEncontrado);
                }

                if (conta.Situacao == ContaAPagar.Cancelada)
                {
                    return new RespostaDoAnexo(ResultadoDaConta.Encerrada);
                }

                if ((await store.AnexosAsync(org.OrganizationId, id, ct)).Count >= RegrasDeContaAPagar.MaximoDeAnexos)
                {
                    return new RespostaDoAnexo(ResultadoDaConta.AnexosDemais);
                }

                var anexo = new AnexoDaConta(EntityId.New().Value, id, limpo, tipo, conteudo.Length, clock.UtcNow);
                await store.InserirAnexoAsync(org.OrganizationId, anexo, conteudo, request.UserId, ct);
                await audit.RecordAsync(
                    request,
                    new AuditEntry
                    {
                        Action = FinanceiroAuditActions.AnexarArquivo,
                        ObjectType = "conta-pagar",
                        ObjectId = id.ToString("D"),
                        After = new JsonObject { ["anexoId"] = anexo.Id.ToString("D"), ["nome"] = limpo, ["tipo"] = tipo, ["tamanho"] = anexo.Tamanho },
                    },
                    ct);
                return new RespostaDoAnexo(ResultadoDaConta.Ok, anexo);
            },
            cancellationToken);
    }

    /// <summary>The file and its description; null when the bill or the file is not there for this caller.</summary>
    public Task<(AnexoDaConta Anexo, byte[] Conteudo)?> LerAnexoAsync(IRequestContext request, Guid id, Guid anexoId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var org = request.Organization.OrganizationId;
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (await DaUnidadeAsync(request, id, ct) is null || (await store.AnexosAsync(org, id, ct)).FirstOrDefault(a => a.Id == anexoId) is not { } anexo)
                {
                    return ((AnexoDaConta, byte[])?)null;
                }

                return await store.LerAnexoAsync(org, id, anexoId, ct) is { } bytes ? (anexo, bytes) : null;
            },
            cancellationToken);
    }
}
