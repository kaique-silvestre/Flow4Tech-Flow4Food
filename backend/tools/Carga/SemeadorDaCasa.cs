using System.Globalization;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using NpgsqlTypes;

namespace Flow4Tech.Carga;

/// <summary>One house, ready: the fixed catalog is in the database and the people and payment methods exist.</summary>
internal sealed record CasaSemeada(CatalogoDeVolume Catalogo, PessoasDaCasa Pessoas, IReadOnlyList<MetodoDaCasa> Metodos, string EmailDoDono, IReadOnlyList<string> UsuariosDosGarcons, IReadOnlyList<string> UsuariosDosCaixas);

/// <summary>
/// Creates the houses of the volume set. Accounts, profiles and payment methods go through the same services the server uses (password policy, Argon2 hashing, audit, RLS), so the people the load
/// scenarios sign in as are real accounts; the catalog (menu, tables, stock items, recipes) is written with deterministic ids. Idempotent: what exists is read back, not recreated.
/// </summary>
internal sealed class SemeadorDaCasa(BancoDeCarga banco, string senha) : IAsyncDisposable
{
    private static readonly string[] PermissoesDoGarcom =
    [
        "comanda:abrir", "comanda:ver", "comanda:lancar-item", "comanda:cancelar-item", "comanda:desfazer-rodada", "comanda:transferir-mesa", "comanda:alterar-item", "comanda:renomear",
        "comanda:alterar-dados", "comanda:transferir-item", "comanda:dividir", "mesa:ver", "produto:ver", "cliente:ver", "cliente:cadastrar", "cliente:vincular", "reserva:ver",
        "reserva:gerenciar", "reserva:chegou", "calendario:ver", "calendario:concluir-tarefa", "comissao:ver-proprias", "cozinha:ver-fila", "cozinha:marcar-entregue", "cozinha:reenviar-pedido", "cardapio:marcar-indisponivel",
    ];

    private static readonly string[] PermissoesDoCaixa =
    [
        "comanda:ver", "comanda:ver-comandas-de-outros", "comanda:receber-pagamento", "comanda:fechar", "comanda:remover-taxa-servico", "comanda:dividir", "comanda:reimprimir",
        "pagamento:registrar", "pagamento:ver", "pagamento:dividir", "pagamento:registrar-gorjeta", "caixa:ver", "caixa:abrir", "caixa:fechar", "caixa:suprimento", "caixa:sangria",
        "caixa:fechar-cego", "produto:ver", "mesa:ver", "cliente:ver", "cliente:cadastrar", "cliente:editar", "cliente:ver-dados-pessoais", "cliente:vincular", "reserva:ver",
        "fiado:ver", "fiado:vender", "fiado:receber", "voucher:ver", "calendario:ver", "calendario:concluir-tarefa", "cozinha:marcar-entregue", "cozinha:reenviar-pedido", "cardapio:marcar-indisponivel",
    ];

    private HospedeDaApi? _hospede;

    public static string Usuario(string papel, int numero) => string.Create(CultureInfo.InvariantCulture, $"{papel}{numero + 1:00}");

    public static string EmailDoDono(int casa) => string.Create(CultureInfo.InvariantCulture, $"dono@carga-{casa}.test");

    public ValueTask DisposeAsync() => _hospede is null ? ValueTask.CompletedTask : _hospede.DisposeAsync();

    public async Task<CasaSemeada> SemearAsync(PerfilDeVolume perfil, OrganizacaoDeVolume casa, string appUrl)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(casa);
        var catalogo = CatalogoDeVolume.Gerar(perfil, casa);
        var org = catalogo.OrganizacaoId;
        var unidade = catalogo.UnidadeId;
        await using (var tx = await banco.Tenant.BeginAsync(new OrganizationContext(org, unidade)))
        {
            _ = await Sql.ExecutarAsync(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, @n) ON CONFLICT (id) DO NOTHING", ("o", org), ("n", casa.Nome));
            _ = await Sql.ExecutarAsync(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Centro') ON CONFLICT (id) DO NOTHING", ("u", unidade), ("o", org));
            await tx.CommitAsync();
        }

        var servicos = Servicos(appUrl);
        var contas = servicos.GetRequiredService<GestaoDeContas>();
        var troca = servicos.GetRequiredService<TrocaDeSenha>();
        var perfis = servicos.GetRequiredService<GestaoDePerfis>();
        var metodos = servicos.GetRequiredService<GestaoDeMetodosDePagamento>();

        var existentes = await ContasAsync(org, unidade);
        var email = EmailDoDono(casa.Indice);
        var dono = existentes.TryGetValue(email, out var donoId) ? donoId : await CriarDonoAsync(contas, org, email, casa.Nome);
        if (!existentes.ContainsKey(email))
        {
            await VincularAsync(org, unidade, dono);
        }

        var pedido = new PedidoDeSemente(dono, new OrganizationContext(org, unidade));
        var perfilGarcom = await PerfilAsync(perfis, pedido, "Garcom da carga", PermissoesDoGarcom);
        var perfilCaixa = await PerfilAsync(perfis, pedido, "Caixa da carga", PermissoesDoCaixa);
        var garcons = await OperacionaisAsync(contas, troca, perfis, pedido, existentes, "garcom", casa.Garcons, perfilGarcom);
        var caixas = await OperacionaisAsync(contas, troca, perfis, pedido, existentes, "caixa", casa.Caixas, perfilCaixa);

        await EscreverCatalogoAsync(catalogo, dono);
        _ = await metodos.ListarAsync(pedido);
        var salvos = await MetodosAsync(org, unidade);
        var metodosDaCasa = ContextoDeGeracao.ChavesDeMetodo.Select(k => new MetodoDaCasa(k, salvos[k].Id, salvos[k].Nome)).ToList();
        return new CasaSemeada(
            catalogo,
            new PessoasDaCasa(dono, garcons, caixas),
            metodosDaCasa,
            email,
            [.. Enumerable.Range(0, casa.Garcons).Select(n => Usuario("garcom", n))],
            [.. Enumerable.Range(0, casa.Caixas).Select(n => Usuario("caixa", n))]);
    }

    internal IServiceProvider Servicos(string appUrl) => (_hospede ??= HospedeDaApi.Criar(appUrl)).Servicos;

    private async Task<Dictionary<string, Guid>> ContasAsync(Guid org, Guid unidade)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(org, unidade));
        var linhas = await Sql.LerAsync(tx, "SELECT COALESCE(usuario, email), id FROM contas");
        return linhas.ToDictionary(l => (string)l[0]!, l => (Guid)l[1]!, StringComparer.Ordinal);
    }

    private async Task<Dictionary<string, (Guid Id, string Nome)>> MetodosAsync(Guid org, Guid unidade)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(org, unidade));
        var linhas = await Sql.LerAsync(tx, "SELECT chave, id, nome FROM metodos_pagamento WHERE chave IS NOT NULL");
        return linhas.ToDictionary(l => (string)l[0]!, l => ((Guid)l[1]!, (string)l[2]!), StringComparer.Ordinal);
    }

    private async Task VincularAsync(Guid org, Guid unidade, Guid usuario)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(org, unidade));
        _ = await Sql.ExecutarAsync(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @u, @n) ON CONFLICT DO NOTHING", ("o", org), ("u", usuario), ("n", unidade));
        await tx.CommitAsync();
    }

    private async Task<Guid> CriarDonoAsync(GestaoDeContas contas, Guid org, string email, string nome)
    {
        var resultado = await contas.CriarDonoAsync(org, email, $"Dono de {nome}", senha);
        return resultado.Status == StatusCriacao.Criada && resultado.ContaId is { } id ? id : throw new InvalidOperationException($"owner {email}: {resultado.Status}");
    }

    private static async Task<Guid> PerfilAsync(GestaoDePerfis perfis, PedidoDeSemente pedido, string nome, string[] permissoes)
    {
        var resultado = await perfis.CriarAsync(pedido, nome, [.. permissoes.Select(p => new RegraDeAcesso(RuleEffect.Allow, p))]);
        if (resultado.Resultado == ResultadoGestao.Ok && resultado.Id is { } criado)
        {
            return criado;
        }

        var existente = (await perfis.ListarAsync(pedido)).Perfis.FirstOrDefault(p => p.Nome == nome);
        return existente?.Id ?? throw new InvalidOperationException($"profile {nome}: {resultado.Resultado}");
    }

    private async Task<IReadOnlyList<Guid>> OperacionaisAsync(GestaoDeContas contas, TrocaDeSenha troca, GestaoDePerfis perfis, PedidoDeSemente pedido, Dictionary<string, Guid> existentes, string papel, int quantos, Guid perfil)
    {
        var org = pedido.Organization.OrganizationId;
        var unidade = pedido.Organization.UnitId;
        var ids = new List<Guid>(quantos);
        for (var n = 0; n < quantos; n++)
        {
            var usuario = Usuario(papel, n);
            if (existentes.TryGetValue(usuario, out var id))
            {
                ids.Add(id);
                continue;
            }

            var criada = await contas.CriarOperacionalAsync(pedido, usuario, string.Create(CultureInfo.InvariantCulture, $"{papel} {n + 1:00}"));
            if (criada.Status != StatusCriacao.Criada || criada.ContaId is not { } conta || criada.Credencial is null)
            {
                throw new InvalidOperationException($"account {usuario}: {criada.Status}");
            }

            var trocada = await troca.TrocarAsync(org, conta, criada.Credencial.Valor, senha);
            if (trocada.Status != StatusTrocaDeSenha.Trocada)
            {
                throw new InvalidOperationException($"password of {usuario}: {trocada.Status}");
            }

            await VincularAsync(org, unidade, conta);
            if (await perfis.AtribuirAsync(pedido, conta, perfil) != ResultadoGestao.Ok)
            {
                throw new InvalidOperationException($"profile of {usuario}");
            }

            ids.Add(conta);
        }

        return ids;
    }

    private async Task EscreverCatalogoAsync(CatalogoDeVolume c, Guid dono)
    {
        await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(c.OrganizacaoId, c.UnidadeId));
        if (await Sql.EscalarAsync(tx, "SELECT count(*) FROM produtos") > 0)
        {
            return;
        }

        var org = c.OrganizacaoId;
        var agora = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _ = await Copia.EscreverAsync(
            tx,
            "categorias",
            [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("nome", NpgsqlDbType.Text), ("ativa", NpgsqlDbType.Boolean), ("versao", NpgsqlDbType.Integer), ("criada_em", NpgsqlDbType.TimestampTz), ("atualizada_em", NpgsqlDbType.TimestampTz)],
            c.Categorias.Select(x => new object?[] { x.Id, org, x.Nome, true, 1, agora, agora }));
        _ = await Copia.EscreverAsync(
            tx,
            "produtos",
            [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("categoria_id", NpgsqlDbType.Uuid), ("codigo", NpgsqlDbType.Text), ("nome", NpgsqlDbType.Text), ("preco_centavos", NpgsqlDbType.Bigint), ("moeda", NpgsqlDbType.Text), ("ativo", NpgsqlDbType.Boolean), ("versao", NpgsqlDbType.Integer), ("criado_em", NpgsqlDbType.TimestampTz), ("atualizado_em", NpgsqlDbType.TimestampTz), ("indisponivel", NpgsqlDbType.Boolean)],
            c.Produtos.Select(p => new object?[] { p.Id, org, c.Categorias[p.CategoriaIndice].Id, p.Codigo, p.Nome, p.PrecoCentavos, "BRL", true, 1, agora, agora, false }));
        _ = await Copia.EscreverAsync(
            tx,
            "mesas",
            [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("unidade_id", NpgsqlDbType.Uuid), ("identificacao", NpgsqlDbType.Text), ("capacidade", NpgsqlDbType.Integer), ("ativa", NpgsqlDbType.Boolean), ("criada_em", NpgsqlDbType.TimestampTz)],
            c.Mesas.Select(m => new object?[] { m.Id, org, c.UnidadeId, m.Identificacao, 4, true, agora }));
        _ = await Copia.EscreverAsync(
            tx,
            "insumos",
            [("id", NpgsqlDbType.Uuid), ("organizacao_id", NpgsqlDbType.Uuid), ("nome", NpgsqlDbType.Text), ("categoria", NpgsqlDbType.Text), ("unidade_base", NpgsqlDbType.Text), ("controla_estoque", NpgsqlDbType.Boolean), ("ativo", NpgsqlDbType.Boolean), ("versao", NpgsqlDbType.Integer), ("criado_em", NpgsqlDbType.TimestampTz), ("atualizado_em", NpgsqlDbType.TimestampTz)],
            c.Insumos.Select(i => new object?[] { i.Id, org, i.Nome, i.Categoria, i.UnidadeBase, true, true, 1, agora, agora }));
        var comFicha = c.Produtos.Where(p => p.TemFicha).ToList();
        _ = await Copia.EscreverAsync(
            tx,
            "fichas",
            [("organizacao_id", NpgsqlDbType.Uuid), ("id", NpgsqlDbType.Uuid), ("tipo", NpgsqlDbType.Text), ("rendimento", NpgsqlDbType.Numeric), ("versao", NpgsqlDbType.Integer), ("atualizado_em", NpgsqlDbType.TimestampTz)],
            comFicha.Select(p => new object?[] { org, p.Id, "produto", 1m, 1, agora }));
        _ = await Copia.EscreverAsync(
            tx,
            "ficha_itens",
            [("organizacao_id", NpgsqlDbType.Uuid), ("ficha_id", NpgsqlDbType.Uuid), ("posicao", NpgsqlDbType.Integer), ("insumo_id", NpgsqlDbType.Uuid), ("quantidade", NpgsqlDbType.Numeric), ("perda_percentual", NpgsqlDbType.Numeric)],
            comFicha.SelectMany(p => p.Ficha.Select((l, n) => new object?[] { org, p.Id, n + 1, c.Insumos[l.InsumoIndice].Id, l.Quantidade, 0m })));
        await tx.CommitAsync();
        _ = dono;
    }

    internal sealed class PedidoDeSemente(Guid usuario, OrganizationContext organizacao) : IRequestContext
    {
        public Guid UserId => usuario;

        public Guid SessionId => Guid.NewGuid();

        public OrganizationContext Organization => organizacao;
    }
}
