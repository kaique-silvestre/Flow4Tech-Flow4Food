using Flow4Tech.Compras.Application;
using Flow4Tech.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Compras.Infrastructure;

/// <summary>
/// The imported notes and their files on PostgreSQL (migrations 0099 and 0100). Joins the caller's unit of work; never filters on <c>organizacao_id</c> (RLS does). SQL only: no entity is mapped.
/// </summary>
public sealed class PostgresNotaStore : INotaStore, IArquivosDeNota
{
    public async Task TravarChaveAsync(Guid organizationId, string chaveDeAcesso, CancellationToken cancellationToken)
    {
        await using var context = new ComprasDbContext(TenantUnitOfWork.Require(organizationId));
        var nome = $"nfe:{organizationId:N}:{chaveDeAcesso}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({nome}, 0))", cancellationToken);
    }

    public async Task<NotaImportada?> AtivaAsync(Guid organizationId, string chaveDeAcesso, CancellationToken cancellationToken)
    {
        await using var context = new ComprasDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database
            .SqlQuery<LinhaAtiva>($"SELECT n.compra_id AS \"CompraId\", c.numero AS \"Numero\", n.chave_pedido AS \"ChavePedido\" FROM compra_notas n JOIN compras c ON c.id = n.compra_id WHERE n.chave_acesso = {chaveDeAcesso} AND n.ativa")
            .ToListAsync(cancellationToken);
        return linhas.Select(l => new NotaImportada(l.CompraId, l.Numero, l.ChavePedido)).SingleOrDefault();
    }

    public async Task InserirAsync(Guid organizationId, NotaGuardada nota, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nota);
        await using var context = new ComprasDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO compra_notas (id, organizacao_id, chave_acesso, numero, compra_id, chave_pedido, usuario_id, importada_em) VALUES ({nota.Id}, {organizationId}, {nota.ChaveDeAcesso}, {nota.Numero}, {nota.CompraId}, {nota.ChaveDoPedido}, {nota.UsuarioId}, {nota.Quando})",
            cancellationToken);
    }

    public async Task GuardarAsync(Guid organizationId, Guid notaId, byte[] conteudo, CancellationToken cancellationToken)
    {
        await using var context = new ComprasDbContext(TenantUnitOfWork.Require(organizationId));
        await context.Database.ExecuteSqlAsync($"INSERT INTO compra_nota_arquivos (organizacao_id, nota_id, conteudo) VALUES ({organizationId}, {notaId}, {conteudo})", cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, Casamento>> CasamentosAsync(Guid organizationId, Guid fornecedorId, CancellationToken cancellationToken)
    {
        await using var context = new ComprasDbContext(TenantUnitOfWork.Require(organizationId));
        var linhas = await context.Database
            .SqlQuery<LinhaLembrada>($"SELECT codigo AS \"Codigo\", insumo_id AS \"InsumoId\", medida AS \"Medida\", fator AS \"Fator\" FROM compra_nfe_casamentos WHERE fornecedor_id = {fornecedorId}")
            .ToListAsync(cancellationToken);
        return linhas.ToDictionary(l => l.Codigo, l => new Casamento(l.Codigo, l.InsumoId, l.Medida, l.Fator), StringComparer.Ordinal);
    }

    public async Task LembrarAsync(Guid organizationId, Guid fornecedorId, IReadOnlyList<Casamento> casamentos, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(casamentos);
        await using var context = new ComprasDbContext(TenantUnitOfWork.Require(organizationId));
        // Stable order: two notes of the same supplier never wait for each other in a circle.
        foreach (var c in casamentos.OrderBy(c => c.Codigo, StringComparer.Ordinal))
        {
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO compra_nfe_casamentos (organizacao_id, fornecedor_id, codigo, insumo_id, medida, fator, atualizado_em) VALUES ({organizationId}, {fornecedorId}, {c.Codigo}, {c.InsumoId}, {c.Medida}, {c.Fator}, {now}) ON CONFLICT (organizacao_id, fornecedor_id, codigo) DO UPDATE SET insumo_id = excluded.insumo_id, medida = excluded.medida, fator = excluded.fator, atualizado_em = excluded.atualizado_em",
                cancellationToken);
        }
    }

    private sealed record LinhaAtiva(Guid CompraId, long Numero, Guid ChavePedido);

    private sealed record LinhaLembrada(string Codigo, Guid? InsumoId, string? Medida, decimal? Fator);
}
