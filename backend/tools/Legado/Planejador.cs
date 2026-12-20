using System.Globalization;

namespace Flow4Tech.Legado;

/// <summary>
/// The pure core of the extractor: the data of ONE tenant in, the sheets, the lists, the pending list and the id mapping out. Nothing here touches a database or a file. Rules in one sentence: a register
/// that does not fit a new field goes to the pending list with the reason, never rounded, cut or invented; a register that fits is in exactly one sheet.
/// </summary>
internal static partial class Planejador
{
    public static PlanoDeExtracao Planejar(DadosDoAntigo dados, Regras regras, Rotulos rotulos)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(regras);
        ArgumentNullException.ThrowIfNull(rotulos);
        var c = new Contexto(regras, rotulos, dados);
        var (_, produtos, cardapio) = Cardapio(c);
        var (insumos, estoque) = Estoque(c);
        var fichas = Fichas(c, produtos, insumos);
        var comissoes = Comissoes(c);
        var contas = Contas(c);
        var historico = Historico(c);
        return new PlanoDeExtracao(
            [cardapio, estoque, fichas, comissoes, contas, historico],
            [Equipe(c), Metodos(c), ComprasEmAberto(c)],
            c.Pendencias(),
            c.Mapa(),
            [.. c.Conversoes],
            [.. c.Arredondamentos.OrderBy(a => a.Entidade, StringComparer.Ordinal).ThenBy(a => a.LegadoId)],
            [.. c.ComandasPorStatus.OrderBy(x => x.Status, StringComparer.Ordinal)],
            [.. c.PagamentosPorDia.OrderBy(x => x.Dia)]);
    }

    private static string Sim(bool valor) => valor ? "sim" : "nao";

    private static Lista Equipe(Contexto c)
    {
        var d = c.Dados;
        var linhas = new List<string[]>();
        var garconsPorNome = d.Garcons.GroupBy(g => Texto.Chave(g.Nome)).ToDictionary(g => g.Key, g => g.First());
        var usuariosCasados = new HashSet<long>();
        foreach (var g in d.Garcons.OrderBy(x => x.Id))
        {
            var pessoa = "G" + g.Id.ToString(CultureInfo.InvariantCulture);
            var usuario = d.Usuarios.FirstOrDefault(u => Texto.Chave(u.Nome) == Texto.Chave(g.Nome) && garconsPorNome[Texto.Chave(g.Nome)].Id == g.Id);
            if (usuario is not null)
            {
                usuariosCasados.Add(usuario.Id);
            }

            linhas.Add([c.Rotulos.Pessoa(pessoa, g.Nome), usuario is null ? "garcom (sem usuario)" : "garcom e usuario", c.Rotulos.Usuario(pessoa, usuario?.Usuario), c.Rotulos.Livre(usuario?.Email) ?? string.Empty, Sim(g.Ativo && (usuario?.Ativo ?? true)), c.Rotulos.Livre(usuario?.Perfil) ?? string.Empty, Sim(usuario?.Dono ?? false)]);
        }

        foreach (var u in d.Usuarios.Where(x => !usuariosCasados.Contains(x.Id)).OrderBy(x => x.Id))
        {
            var pessoa = "U" + u.Id.ToString(CultureInfo.InvariantCulture);
            linhas.Add([c.Rotulos.Pessoa(pessoa, u.Nome), "usuario", c.Rotulos.Usuario(pessoa, u.Usuario), c.Rotulos.Livre(u.Email) ?? string.Empty, Sim(u.Ativo), c.Rotulos.Livre(u.Perfil) ?? string.Empty, Sim(u.Dono)]);
        }

        return new Lista("lista-equipe", ["pessoa", "funcao_no_antigo", "usuario", "email", "ativo", "perfil_no_antigo", "dono"], linhas);
    }

    private static Lista Metodos(Contexto c) =>
        new("lista-metodos-de-pagamento", ["metodo", "tipo", "padrao", "ativo"], [.. c.Dados.Metodos.OrderBy(m => m.Id).Select(m => new[] { c.Rotulos.Metodo(m.Id, m.Nome), Rotulos.TipoDoMetodo(m.Tipo), Sim(m.Padrao), Sim(m.Ativo) })]);

    private static Lista ComprasEmAberto(Contexto c)
    {
        var d = c.Dados;
        var fornecedores = d.Fornecedores.ToDictionary(f => f.Id);
        var insumos = d.Insumos.ToDictionary(i => i.Id);
        var itens = d.ItensDeCompra.ToLookup(i => i.CompraId);
        var linhas = new List<string[]>();
        foreach (var compra in d.Compras.OrderBy(x => x.Id).Where(x => Aberta(x)))
        {
            var fornecedor = compra.FornecedorId is { } id && fornecedores.TryGetValue(id, out var f) ? c.Rotulos.Fornecedor(f.Id, f.Nome) : "(sem fornecedor)";
            var cabecalho = new[] { compra.Id.ToString(CultureInfo.InvariantCulture), fornecedor, Texto.Data(compra.Data), Rotulos.TipoDaCompra(compra.Tipo), Rotulos.StatusDaCompra(compra.Status), compra.PrevistaRecebimento is { } previsto ? Texto.Data(previsto) : string.Empty, c.Rotulos.Livre(compra.Nota) ?? string.Empty };
            var daCompra = itens[compra.Id].ToList();
            if (daCompra.Count == 0)
            {
                linhas.Add([.. cabecalho, string.Empty, string.Empty, string.Empty, Texto.Numero(compra.Total)]);
            }

            linhas.AddRange(daCompra.Select(i => (string[])[.. cabecalho, insumos.TryGetValue(i.InsumoId, out var insumo) ? c.Rotulos.Insumo(insumo.Id, insumo.Nome) : $"insumo {i.InsumoId}", Texto.Numero(i.Quantidade), Texto.Numero(i.CustoUnitario), Texto.Numero(i.CustoTotal)]));
        }

        return new Lista("lista-compras-em-aberto", ["compra_legado", "fornecedor", "data_da_compra", "tipo", "situacao", "recebimento_previsto", "nota", "insumo", "quantidade", "custo_unitario", "custo_total"], linhas);
    }

    private static bool Aberta(CompraAntiga compra)
    {
        var situacao = Texto.Chave(compra.Status);
        return situacao == "CONFIRMADO" || (Texto.Chave(compra.Tipo) == "AGENDADA" && compra.RealRecebimento is null && situacao is not ("CANCELADO" or "RECEBIDO" or "PAGO"));
    }
}
