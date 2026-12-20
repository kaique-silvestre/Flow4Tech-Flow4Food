using System.Globalization;
using System.Text.Json.Nodes;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Audit;
using Flow4Tech.Pagamentos.Domain;

namespace Flow4Tech.Pagamentos.Application;

/// <summary>
/// The vouchers of the organization's customers (ADR-021): issuing and listing them (spending one is a payment line). Issuing moves no money: it is a credit the house gives, with its reason. The route
/// has already asked the engine for the permission of the action. The issue is ONE unit of work: the voucher, its first history row and the audit record.
/// </summary>
public sealed class GestaoDeVouchers(IUnitOfWork unitOfWork, ICreditoStore store, IConsultaDeVinculo clientes, IDiaDeValidade dia, IAuditLog audit, IClock clock)
{
    public Task<ResultadoDeVoucher> ListarAsync(IRequestContext request, Guid clienteId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                var org = request.Organization;
                if (await clientes.SituacaoAsync(org.OrganizationId, clienteId, ct) == SituacaoParaVinculo.NaoEncontrado)
                {
                    return new ResultadoDeVoucher(ResultadoDoVoucher.ClienteNaoEncontrado);
                }

                var hoje = await dia.HojeAsync(org, ct);
                return new ResultadoDeVoucher(ResultadoDoVoucher.Ok, Vouchers: [.. (await store.ListarVouchersAsync(org.OrganizationId, clienteId, ct)).Select(v => VoucherLido.De(v, hoje))]);
            },
            cancellationToken);
    }

    public Task<ResultadoDeVoucher> EmitirAsync(IRequestContext request, Guid clienteId, PedidoDeVoucher pedido, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pedido);
        return unitOfWork.ExecuteAsync(
            request,
            async ct =>
            {
                if (pedido.VoucherId == Guid.Empty || !RegrasDeCredito.ValorValido(pedido.ValorCentavos) || !RegrasDeEstorno.TentarMotivo(pedido.Motivo, out var motivo))
                {
                    return new ResultadoDeVoucher(ResultadoDoVoucher.Invalido);
                }

                var org = request.Organization;
                var hoje = await dia.HojeAsync(org, ct);
                if (await store.AcharVoucherAsync(org.OrganizationId, pedido.VoucherId, ct) is { } existente)
                {
                    return Repetido(existente, clienteId, pedido, motivo, hoje);
                }

                var situacao = await clientes.SituacaoAsync(org.OrganizationId, clienteId, ct);
                if (situacao != SituacaoParaVinculo.Disponivel)
                {
                    return new ResultadoDeVoucher(situacao == SituacaoParaVinculo.NaoEncontrado ? ResultadoDoVoucher.ClienteNaoEncontrado : ResultadoDoVoucher.ClienteIndisponivel);
                }

                if (pedido.Validade < hoje)
                {
                    return new ResultadoDeVoucher(ResultadoDoVoucher.ValidadePassada);
                }

                var agora = RegrasDoInstante.Microssegundos(clock.UtcNow);
                var voucher = new Voucher(pedido.VoucherId, org.UnitId, clienteId, pedido.ValorCentavos, pedido.ValorCentavos, pedido.Validade, motivo, request.UserId, agora);
                if (!await store.TentarInserirVoucherAsync(org.OrganizationId, voucher, ct))
                {
                    // A concurrent repeat committed first (it is answered). The key is (organizacao_id, id) since F4-0271, so an id of another organization never lands here: the row found is always this organization's, and the IdEmUso answer is only for a same-id voucher with other content (see Repetido).
                    return await store.AcharVoucherAsync(org.OrganizationId, pedido.VoucherId, ct) is { } outro ? Repetido(outro, clienteId, pedido, motivo, hoje) : new ResultadoDeVoucher(ResultadoDoVoucher.IdEmUso);
                }

                await store.InserirLancamentoDeVoucherAsync(org.OrganizationId, new LancamentoDeVoucher(EntityId.New().Value, org.UnitId, voucher.Id, LancamentoDeVoucher.Emissao, voucher.EmitidoCentavos, voucher.SaldoCentavos, null, null, null, request.UserId, agora), ct);
                var depois = new JsonObject
                {
                    ["clienteId"] = clienteId.ToString("D"),
                    ["valorCentavos"] = voucher.EmitidoCentavos,
                    ["validade"] = voucher.Validade?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["motivo"] = motivo,
                };
                await audit.RecordAsync(request, new AuditEntry { Action = VoucherAuditActions.Emitir, ObjectType = "voucher", ObjectId = voucher.Id.ToString("D"), After = depois }, ct);
                return new ResultadoDeVoucher(ResultadoDoVoucher.Ok, VoucherLido.De(voucher, hoje));
            },
            cancellationToken);
    }

    private static ResultadoDeVoucher Repetido(Voucher existente, Guid clienteId, PedidoDeVoucher pedido, string motivo, DateOnly hoje) =>
        existente.ClienteId == clienteId && existente.EmitidoCentavos == pedido.ValorCentavos && existente.Validade == pedido.Validade && existente.Motivo == motivo
            ? new ResultadoDeVoucher(ResultadoDoVoucher.Repetido, VoucherLido.De(existente, hoje))
            : new ResultadoDeVoucher(ResultadoDoVoucher.IdEmUso);
}
