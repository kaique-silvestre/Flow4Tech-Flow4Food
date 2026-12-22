namespace Flow4Tech.Plataforma.Application;

/// <summary>What the audit screen filters by. Null means "no filter". <see cref="Texto"/> is plain text (the query escapes it), <see cref="Tipo"/> the part of the action before the colon.</summary>
public sealed record FiltroDaAuditoria(string? Texto, Guid? AdministradorId, string? Tipo, DateTimeOffset? De, DateTimeOffset? Ate, int Pagina, int Tamanho);

/// <summary>One record of the platform trail as the screen shows it. The hashes are the stored ones: the screen only displays them, the verification is what judges them.</summary>
public sealed record LinhaDaAuditoria(
    Guid Id,
    long Sequencia,
    DateTimeOffset Em,
    Guid? AdministradorId,
    string? AdministradorNome,
    string? Ip,
    string Acao,
    string Tipo,
    string Resultado,
    string? ObjetoTipo,
    string? ObjetoId,
    string? Antes,
    string? Depois,
    string HashAnterior,
    string Hash);

public sealed record TipoDaAuditoria(string Tipo, long Total);

public sealed record AdministradorDaAuditoria(Guid Id, string Nome);

/// <summary>A page (newest first), the total under the filters, the count per type under every filter but the type (the chips) and who may be picked as the person.</summary>
public sealed record PaginaDaAuditoria(IReadOnlyList<LinhaDaAuditoria> Itens, long Total, IReadOnlyList<TipoDaAuditoria> Tipos, IReadOnlyList<AdministradorDaAuditoria> Administradores);

/// <summary>Read side of the platform trail (the write side and the chain verification are <see cref="IAuditoriaDaPlataforma"/>).</summary>
public interface IConsultaDaAuditoria
{
    Task<PaginaDaAuditoria> ListarAsync(FiltroDaAuditoria filtro, CancellationToken cancellationToken);
}
