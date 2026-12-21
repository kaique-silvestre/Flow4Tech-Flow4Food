using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Plataforma.Application;
using Microsoft.EntityFrameworkCore;

namespace Flow4Tech.Plataforma.Infrastructure;

internal sealed class LinhaRow
{
    public Guid Id { get; set; }

    public long Sequencia { get; set; }

    public DateTimeOffset Em { get; set; }

    public Guid? AdministradorId { get; set; }

    public string? AdministradorNome { get; set; }

    public string? Ip { get; set; }

    public string Acao { get; set; } = "";

    public string Resultado { get; set; } = "";

    public string? ObjetoTipo { get; set; }

    public string? ObjetoId { get; set; }

    public string? Antes { get; set; }

    public string? Depois { get; set; }

    public string HashAnterior { get; set; } = "";

    public string Hash { get; set; } = "";
}

internal sealed class ContagemRow
{
    public string Chave { get; set; } = "";

    public long Total { get; set; }
}

internal sealed class AdministradorNomeRow
{
    public Guid Id { get; set; }

    public string Nome { get; set; } = "";
}

/// <summary>The platform trail read on PostgreSQL. Every filter is a bound parameter (never concatenated); the text is escaped so <c>%</c> and <c>_</c> search themselves.</summary>
internal sealed class PostgresConsultaDaAuditoria(PlatformUnitOfWork unidade) : IConsultaDaAuditoria
{
    public Task<PaginaDaAuditoria> ListarAsync(FiltroDaAuditoria filtro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var padrao = string.IsNullOrWhiteSpace(filtro.Texto) ? null : "%" + Escapar(filtro.Texto.Trim()) + "%";
        var tipo = string.IsNullOrWhiteSpace(filtro.Tipo) ? null : filtro.Tipo;
        var adm = filtro.AdministradorId;
        var de = filtro.De;
        var ate = filtro.Ate;
        var pular = (filtro.Pagina - 1) * filtro.Tamanho;
        var tamanho = filtro.Tamanho;

        return unidade.ExecuteAsync(
            async ct =>
            {
                await using var context = new PlataformaDbContext(PlatformUnitOfWork.Require());
                var linhas = await context.Database.SqlQuery<LinhaRow>(
                    $"""
                    SELECT a.id AS "Id", a.sequencia AS "Sequencia", a.em AS "Em", a.administrador_id AS "AdministradorId", adm.nome AS "AdministradorNome", a.ip AS "Ip", a.acao AS "Acao",
                           a.resultado AS "Resultado", a.objeto_tipo AS "ObjetoTipo", a.objeto_id AS "ObjetoId", a.antes AS "Antes", a.depois AS "Depois", a.hash_anterior AS "HashAnterior", a.hash AS "Hash"
                      FROM plataforma_auditoria a LEFT JOIN plataforma_administradores adm ON adm.id = a.administrador_id
                     WHERE ({padrao}::text IS NULL OR a.acao ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.objeto_tipo, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.objeto_id, '') ILIKE {padrao}::text ESCAPE '\'
                            OR coalesce(adm.nome, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(adm.email, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.ip, '') ILIKE {padrao}::text ESCAPE '\'
                            OR coalesce(a.depois, '') ILIKE {padrao}::text ESCAPE '\')
                       AND ({adm}::uuid IS NULL OR a.administrador_id = {adm}::uuid)
                       AND ({tipo}::text IS NULL OR split_part(a.acao, ':', 1) = {tipo}::text)
                       AND ({de}::timestamptz IS NULL OR a.em >= {de}::timestamptz)
                       AND ({ate}::timestamptz IS NULL OR a.em < {ate}::timestamptz)
                     ORDER BY a.sequencia DESC LIMIT {tamanho} OFFSET {pular}
                    """).ToListAsync(ct);
                var total = (await context.Database.SqlQuery<ContagemRow>(
                    $"""
                    SELECT '' AS "Chave", count(*) AS "Total"
                      FROM plataforma_auditoria a LEFT JOIN plataforma_administradores adm ON adm.id = a.administrador_id
                     WHERE ({padrao}::text IS NULL OR a.acao ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.objeto_tipo, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.objeto_id, '') ILIKE {padrao}::text ESCAPE '\'
                            OR coalesce(adm.nome, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(adm.email, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.ip, '') ILIKE {padrao}::text ESCAPE '\'
                            OR coalesce(a.depois, '') ILIKE {padrao}::text ESCAPE '\')
                       AND ({adm}::uuid IS NULL OR a.administrador_id = {adm}::uuid)
                       AND ({tipo}::text IS NULL OR split_part(a.acao, ':', 1) = {tipo}::text)
                       AND ({de}::timestamptz IS NULL OR a.em >= {de}::timestamptz)
                       AND ({ate}::timestamptz IS NULL OR a.em < {ate}::timestamptz)
                    """).ToListAsync(ct)).Single().Total;
                var tipos = await context.Database.SqlQuery<ContagemRow>(
                    $"""
                    SELECT split_part(a.acao, ':', 1) AS "Chave", count(*) AS "Total"
                      FROM plataforma_auditoria a LEFT JOIN plataforma_administradores adm ON adm.id = a.administrador_id
                     WHERE ({padrao}::text IS NULL OR a.acao ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.objeto_tipo, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.objeto_id, '') ILIKE {padrao}::text ESCAPE '\'
                            OR coalesce(adm.nome, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(adm.email, '') ILIKE {padrao}::text ESCAPE '\' OR coalesce(a.ip, '') ILIKE {padrao}::text ESCAPE '\'
                            OR coalesce(a.depois, '') ILIKE {padrao}::text ESCAPE '\')
                       AND ({adm}::uuid IS NULL OR a.administrador_id = {adm}::uuid)
                       AND ({de}::timestamptz IS NULL OR a.em >= {de}::timestamptz)
                       AND ({ate}::timestamptz IS NULL OR a.em < {ate}::timestamptz)
                     GROUP BY 1 ORDER BY 1
                    """).ToListAsync(ct);
                var pessoas = await context.Database.SqlQuery<AdministradorNomeRow>($"""SELECT id AS "Id", nome AS "Nome" FROM plataforma_administradores ORDER BY nome, id""").ToListAsync(ct);
                return new PaginaDaAuditoria(
                    [.. linhas.Select(l => new LinhaDaAuditoria(l.Id, l.Sequencia, l.Em, l.AdministradorId, l.AdministradorNome, l.Ip, l.Acao, TipoDe(l.Acao), l.Resultado, l.ObjetoTipo, l.ObjetoId, l.Antes, l.Depois, l.HashAnterior, l.Hash))],
                    total,
                    [.. tipos.Select(t => new TipoDaAuditoria(t.Chave, t.Total))],
                    [.. pessoas.Select(p => new AdministradorDaAuditoria(p.Id, p.Nome))]);
            },
            cancellationToken);
    }

    private static string TipoDe(string acao) => acao.Split(':', 2)[0];

    private static string Escapar(string texto) => texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
