using System.Globalization;

namespace Flow4Tech.Legado;

/// <summary>One line of <c>nao-migrado.csv</c>: where the rows of an old table of the tenant went. <paramref name="Linhas"/> is null for a table that is not the tenant's (global) or that cannot be counted.</summary>
internal sealed record DestinoDaTabela(string Tabela, string Destino, string Motivo, long? Linhas);

/// <summary>A part of a table: <paramref name="Condicao"/> is a SQL predicate over alias <c>t</c> (null = every row that no other part took).</summary>
internal sealed record ParteDaTabela(string Destino, string Motivo, string? Condicao, string? Soma = null);

/// <summary>An old table: how to find the tenant's rows (a predicate over alias <c>t</c>, null for a global table) and where they go.</summary>
internal sealed record TabelaDoAntigo(string Nome, string? Escopo, IReadOnlyList<ParteDaTabela> Partes, string? Vinculo = null);

/// <summary>
/// Every table of the old system (models and migrations on branch main) and where its rows go, so that no row of the tenant disappears without a line. A table found in the database that is not here is listed as
/// "nao-classificada" with its row count, so a forgotten table is visible instead of silent. Counts are read in the same snapshot as the data.
/// </summary>
internal static class TabelasConhecidas
{
    private const string Tenant = "t.tenant_id = @t";

    private const string Migrado = "migrado";

    private const string Lista = "lista";

    private const string NaoMigrado = "nao-migrado";

    private const string Pendencia = "pendencia";

    private const string Global = "global";

    private const string DaComanda = "EXISTS (SELECT 1 FROM comandas c WHERE c.id = t.comanda_id AND c.tenant_id = @t)";

    private static string ViaPai(string pai, string coluna) => $"EXISTS (SELECT 1 FROM {pai} p WHERE p.id = t.{coluna} AND p.tenant_id = @t)";

    private static TabelaDoAntigo Toda(string nome, string destino, string motivo, string escopo = Tenant, string? vinculo = null) => new(nome, escopo, [new ParteDaTabela(destino, motivo, null)], vinculo);

    private static TabelaDoAntigo Global_(string nome, string motivo) => new(nome, null, [new ParteDaTabela(Global, motivo, null)]);

    private static string Aberta(string alias) =>
        $"(upper(trim({alias}.status)) = 'CONFIRMADO' OR (upper(trim({alias}.tipo_compra)) = 'AGENDADA' AND {alias}.data_real_recebimento IS NULL AND upper(trim({alias}.status)) NOT IN ('CANCELADO', 'RECEBIDO', 'PAGO')))";

    public static readonly IReadOnlyList<TabelaDoAntigo> Todas =
    [
        Toda("categorias", Migrado, "planilha de cardápio ou pendência (ver mapeamento.csv e pendencias.csv)"),
        Toda("produtos", Migrado, "planilha de cardápio ou pendência"),
        Toda("insumos", Migrado, "planilha de estoque ou pendência; saldo inicial vem de estoque_atual"),
        Toda("ficha_tecnica", Migrado, "planilha de fichas ou pendência", Tenant, "EXISTS (SELECT 1 FROM produtos p WHERE p.id = t.produto_id AND p.tenant_id = @t)"),
        Toda("fornecedores", Migrado, "planilha de estoque ou pendência"),
        Toda("garcons", Lista, "lista-equipe.csv (digitar na tela de Equipe)"),
        Toda("system_users", Lista, "lista-equipe.csv; o hash de senha nunca é lido"),
        Toda("metodos_pagamento", Lista, "lista-metodos-de-pagamento.csv"),
        new("comandas", Tenant,
        [
            new ParteDaTabela(Migrado, "fechadas: histórico resumido por dia (ou pendência quando faltam total/data)", "upper(trim(t.status)) = 'FECHADA'"),
            new ParteDaTabela(NaoMigrado, "canceladas: declaradas por contagem e soma, não migram", "upper(trim(t.status)) = 'CANCELADA'", "t.total"),
            new ParteDaTabela(Pendencia, "abertas ou reabertas: feche ou cancele antes da virada", "upper(trim(t.status)) IN ('ABERTA', 'REABERTA')"),
            new ParteDaTabela(Pendencia, "status desconhecido: decidir antes da virada", null),
        ]),
        Toda("itens_comanda", Migrado, "somados no histórico por produto (só somas)", Tenant, DaComanda),
        Toda("pagamentos", Migrado, "somados no histórico por método (só somas)", Tenant, DaComanda),
        Toda("eventos_comanda", NaoMigrado, "trilha de eventos das comandas: não migra"),
        new("comissoes_garcom", Tenant,
        [
            new ParteDaTabela(Migrado, "não pagas: planilha de comissões ou pendência", "NOT t.pago"),
            new ParteDaTabela(NaoMigrado, "já pagas: histórico fechado, não migra", null),
        ],
        DaComanda),
        new("compras", Tenant,
        [
            new ParteDaTabela(Lista, "em aberto: lista-compras-em-aberto.csv", Aberta("t")),
            new ParteDaTabela(NaoMigrado, "recebidas, pagas, canceladas ou rascunhos: não migram", null),
        ]),
        new("itens_compra", Tenant,
        [
            new ParteDaTabela(Lista, "itens de compras em aberto: lista-compras-em-aberto.csv", $"EXISTS (SELECT 1 FROM compras t2 WHERE t2.id = t.compra_id AND t2.tenant_id = @t AND {Aberta("t2")})"),
            new ParteDaTabela(NaoMigrado, "itens de compras já recebidas, pagas ou canceladas: não migram", null),
        ],
        "EXISTS (SELECT 1 FROM compras t2 WHERE t2.id = t.compra_id AND t2.tenant_id = @t)"),
        new("contas_pagar", Tenant,
        [
            new ParteDaTabela(Migrado, "em aberto: planilha de contas a pagar ou pendência", "upper(trim(t.status)) NOT IN ('PAGO', 'CANCELADO')"),
            new ParteDaTabela(NaoMigrado, "pagas ou canceladas: não migram", null),
        ]),
        Toda("movimentos_estoque", NaoMigrado, "histórico de movimentos: o saldo inicial vem de insumos.estoque_atual"),
        new("caixa_sessoes", Tenant,
        [
            new ParteDaTabela(Pendencia, "abertas: feche antes da virada", "upper(trim(t.status)) = 'ABERTA'"),
            new ParteDaTabela(NaoMigrado, "fechadas: histórico de caixa, não migra", null),
        ]),
        Toda("caixa_movimentos", NaoMigrado, "movimentos de caixa: não migram"),
        Toda("promocoes", NaoMigrado, "promoções: recriar no novo se ainda valerem"),
        Toda("promocao_produtos", NaoMigrado, "produtos das promoções: não migram", ViaPai("promocoes", "promocao_id")),
        Toda("itens_consumo_interno", NaoMigrado, "consumo interno: não migra"),
        Toda("notificacoes", NaoMigrado, "notificações do antigo: não migram"),
        Toda("tenant_eventos", NaoMigrado, "eventos do cliente: não migram"),
        Toda("audit_logs", NaoMigrado, "trilha de auditoria do antigo: guarde a cópia restaurada se precisar consultar"),
        Toda("profiles", NaoMigrado, "perfis e permissões não migram: configurar no novo"),
        Toda("profile_permissions", NaoMigrado, "permissões de perfil: configurar no novo"),
        Toda("user_permissions", NaoMigrado, "permissões por usuário: configurar no novo"),
        Toda("permission_templates", NaoMigrado, "modelos de permissão do cliente: não migram"),
        Toda("assinaturas", NaoMigrado, "assinatura da plataforma antiga"),
        Toda("assinatura_history", NaoMigrado, "histórico da assinatura da plataforma antiga", ViaPai("assinaturas", "assinatura_id")),
        Toda("pagamentos_assinatura", NaoMigrado, "cobrança da plataforma antiga"),
        Toda("tenant_features", NaoMigrado, "recursos liberados na plataforma antiga"),
        Toda("announcement_targets", NaoMigrado, "avisos da plataforma antiga"),
        Toda("announcement_reads", NaoMigrado, "avisos da plataforma antiga"),
        Toda("refresh_tokens", NaoMigrado, "tokens de sessão: nunca lidos, só contados", ViaPai("system_users", "user_id")),
        Toda("password_resets", NaoMigrado, "redefinições de senha: nunca lidas, só contadas", ViaPai("system_users", "user_id")),
        Global_("revoked_tokens", "tokens revogados: não pertencem a um cliente"),
        Global_("planos", "planos da plataforma antiga: não pertencem a um cliente"),
        Global_("platform_admins", "administradores da plataforma antiga: nunca lidos"),
        Global_("platform_announcements", "avisos da plataforma: não pertencem a um cliente"),
        Global_("platform_settings", "configuração da plataforma antiga"),
        Global_("config_seguranca", "configuração de segurança da plataforma antiga"),
        Global_("template_permissions", "modelos de permissão globais"),
        Global_("tenants", "cadastro do cliente: não lido (o tenant é informado na linha de comando)"),
        Global_("alembic_version", "controle de versão do esquema do antigo"),
    ];

    public static IEnumerable<string> Nomes => Todas.Select(t => t.Nome);

    /// <summary>Counts, in the snapshot already open, the rows of the tenant of every known table and lists the tables the database has that the tool does not know.</summary>
    public static async Task<List<DestinoDaTabela>> ContarAsync(BancoAntigo banco)
    {
        ArgumentNullException.ThrowIfNull(banco);
        var existentes = await banco.LerAsync(
            "SELECT c.table_name, bool_or(col.column_name = 'tenant_id') FROM information_schema.tables c LEFT JOIN information_schema.columns col ON col.table_schema = c.table_schema AND col.table_name = c.table_name "
            + "WHERE c.table_schema = 'public' AND c.table_type = 'BASE TABLE' GROUP BY c.table_name ORDER BY c.table_name",
            l => (Nome: l.GetString(0), TemTenant: !l.IsDBNull(1) && l.GetBoolean(1)));
        var conhecidas = Todas.ToDictionary(t => t.Nome, StringComparer.Ordinal);
        var resultado = new List<DestinoDaTabela>();
        foreach (var existente in existentes)
        {
            if (!conhecidas.TryGetValue(existente.Nome, out var tabela))
            {
                long? linhas = existente.TemTenant ? await banco.EscalarAsync($"SELECT count(*) FROM {Citar(existente.Nome)} t WHERE t.tenant_id = @t") : null;
                resultado.Add(new DestinoDaTabela(existente.Nome, "nao-classificada", existente.TemTenant ? "tabela que a ferramenta não conhece: decida se migra" : "tabela que a ferramenta não conhece e que não tem tenant_id: não foi lida", linhas));
                continue;
            }

            if (tabela.Escopo is null)
            {
                resultado.AddRange(tabela.Partes.Select(p => new DestinoDaTabela(tabela.Nome, p.Destino, p.Motivo, null)));
                continue;
            }

            var escopo = tabela.Vinculo is null ? tabela.Escopo : $"{tabela.Escopo} AND {tabela.Vinculo}";
            var total = await banco.EscalarAsync($"SELECT count(*) FROM {Citar(tabela.Nome)} t WHERE {escopo}");
            var contado = 0L;
            foreach (var parte in tabela.Partes)
            {
                var linhas = parte.Condicao is null ? total - contado : await banco.EscalarAsync($"SELECT count(*) FROM {Citar(tabela.Nome)} t WHERE {escopo} AND {parte.Condicao}");
                contado += linhas;
                var motivo = parte.Soma is null ? parte.Motivo : $"{parte.Motivo} (soma R$ {Texto.Reais(await Soma(banco, tabela, parte, escopo))})";
                resultado.Add(new DestinoDaTabela(tabela.Nome, parte.Destino, motivo, linhas));
            }

            if (tabela.Vinculo is not null)
            {
                var orfas = await banco.EscalarAsync($"SELECT count(*) FROM {Citar(tabela.Nome)} t WHERE {tabela.Escopo} AND NOT {tabela.Vinculo}");
                resultado.Add(new DestinoDaTabela(tabela.Nome, "nao-lido", "aponta para outro cliente: não lido (só contado, sem ids)", orfas));
            }
        }

        foreach (var tabela in Todas.Where(t => existentes.All(e => e.Nome != t.Nome)))
        {
            resultado.Add(new DestinoDaTabela(tabela.Nome, "ausente", "a tabela não existe nesta cópia", 0));
        }

        return [.. resultado.OrderBy(r => r.Tabela, StringComparer.Ordinal)];
    }

    private static async Task<long> Soma(BancoAntigo banco, TabelaDoAntigo tabela, ParteDaTabela parte, string escopo) =>
        await banco.EscalarAsync($"SELECT (coalesce(sum({parte.Soma}), 0) * 100)::bigint FROM {Citar(tabela.Nome)} t WHERE {escopo} AND {parte.Condicao}");

    private static string Citar(string nome) => "\"" + nome.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    public static string Linhas(long? valor) => valor?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
}
