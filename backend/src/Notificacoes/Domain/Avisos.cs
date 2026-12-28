namespace Flow4Tech.Notificacoes.Domain;

public static class GravidadeDoAviso
{
    public const string Info = "info";

    public const string Atencao = "atencao";

    public const string Critico = "critico";
}

public static class NaturezaDoAviso
{
    /// <summary>Asks something the person can do; stays open until the fact is resolved.</summary>
    public const string Acao = "acao";

    /// <summary>Only informs.</summary>
    public const string Aviso = "aviso";
}

/// <summary>
/// A kind of notice. <paramref name="PermissaoParaAgir"/> is the permission that makes a person a recipient of the Action. <paramref name="Obrigatorio"/>: the owner's adjustment per profile cannot
/// turn it off. <paramref name="AssuntoDoEmail"/> is the whole e-mail: generic on purpose (no amount, no customer name, no description); null for a kind that is over before an e-mail would be read. <paramref name="SoInforma"/>: the kind asks nothing, so everybody it reaches gets the Notice, never the Action.
/// </summary>
public sealed record TipoDeAviso(string Chave, string Area, string Gravidade, string PermissaoParaAgir, bool Obrigatorio, string? AssuntoDoEmail, bool SoInforma = false);

public static class TiposDeAviso
{
    public const string ContaVenceEmBreve = "conta-pagar-vence-em-breve";

    public const string ContaVenceHoje = "conta-pagar-vence-hoje";

    public const string ContaAtrasada = "conta-pagar-atrasada";

    public const string RepasseAtrasado = "repasse-atrasado";

    public const string FiadoVencido = "fiado-vencido";

    public const string ContaPaga = "conta-paga";

    public const string ContaRecebida = "conta-recebida";

    public const string RelatorioPronto = "relatorio-longo-pronto";

    public const string ExportacaoIncomum = "exportacao-volume-incomum";
    public const string ImportacaoConcluida = "importacao-concluida";

    public const string ArquivamentoProximo = "arquivamento-proximo";

    public const string RestauracaoPronta = "restauracao-de-arquivo-pronta";

    public const string LembreteDoCalendario = "calendario-lembrete";

    public const string PacoteDoContadorPronto = "pacote-contador-pronto";

    public const string PedidoPronto = "cozinha.pedido-pronto";

    public const string ItemRecusado = "cozinha.item-recusado";

    public const string ImpressaoFalhou = "cozinha-impressao-falhou";

    public const string PrecoDeCompraSubiu = "compra.preco-subiu";

    public const string OrcamentoPertoDoLimite = "orcamento.perto-do-limite";

    public const string OrcamentoEstourado = "orcamento.estourado";

    public const string ProdutoAbaixoDaMargem = "margem.produto-abaixo";

    public const string AssistentePertoDoTeto = "assistente.perto-do-teto";

    public const string AssistenteNoTeto = "assistente.no-teto";

    public static readonly IReadOnlyList<TipoDeAviso> Todos =
    [
        new(ContaVenceEmBreve, "financeiro", GravidadeDoAviso.Info, "conta-pagar:pagar", false, "Há uma conta a pagar perto do vencimento"),
        new(ContaVenceHoje, "financeiro", GravidadeDoAviso.Atencao, "conta-pagar:pagar", false, "Há uma conta a pagar que vence hoje"),
        new(ContaAtrasada, "financeiro", GravidadeDoAviso.Critico, "conta-pagar:pagar", true, "Há uma conta a pagar atrasada"),
        new(RepasseAtrasado, "financeiro", GravidadeDoAviso.Atencao, "conta-receber:baixar", true, "Há um repasse de operadora atrasado"),
        new(FiadoVencido, "financeiro", GravidadeDoAviso.Atencao, "fiado:receber", true, "Há um fiado vencido"),
        new(ContaPaga, "financeiro", GravidadeDoAviso.Info, "conta-pagar:ver", false, "Uma conta que você registrou foi paga", SoInforma: true),
        new(ContaRecebida, "financeiro", GravidadeDoAviso.Info, "conta-receber:ver", false, "Uma conta que você registrou foi recebida", SoInforma: true),
        new(RelatorioPronto, "relatorios", GravidadeDoAviso.Info, "relatorio:ver-vendas", false, "Seu relatório está pronto"),
        new(ExportacaoIncomum, "relatorios", GravidadeDoAviso.Critico, "notificacao:destinatarios-definir", true, "Houve uma exportação em volume incomum"),
        new(ImportacaoConcluida, "importacao", GravidadeDoAviso.Info, "importacao:executar", false, "Sua importação terminou"),
        new(PacoteDoContadorPronto, "financeiro", GravidadeDoAviso.Info, "financeiro:exportar", false, "O pacote do contador está pronto"),
        new(ArquivamentoProximo, "dados", GravidadeDoAviso.Atencao, "notificacao:destinatarios-definir", true, "Um mês de dados será arquivado em breve"),
        new(RestauracaoPronta, "dados", GravidadeDoAviso.Info, "dados:restaurar-arquivo", true, "Um mês arquivado foi restaurado"),
        new(LembreteDoCalendario, "calendario", GravidadeDoAviso.Info, "calendario:ver", false, "Você tem um lembrete no calendário"),
        new(PedidoPronto, "salao", GravidadeDoAviso.Info, "comanda:ver", false, null, SoInforma: true),
        new(ItemRecusado, "salao", GravidadeDoAviso.Atencao, "comanda:ver", false, null),
        new(ImpressaoFalhou, "cozinha", GravidadeDoAviso.Atencao, "impressora:gerenciar", false, "Uma impressora da cozinha parou de confirmar os pedidos"),
        new(PrecoDeCompraSubiu, "compras", GravidadeDoAviso.Atencao, "compra:ver-precos", false, null, SoInforma: true),
        new(OrcamentoPertoDoLimite, "financeiro", GravidadeDoAviso.Atencao, "orcamento:ver", false, null, SoInforma: true),
        new(OrcamentoEstourado, "financeiro", GravidadeDoAviso.Critico, "orcamento:ver", false, null, SoInforma: true),
        new(ProdutoAbaixoDaMargem, "cardapio", GravidadeDoAviso.Atencao, "margem:ver", false, null),
        new(AssistentePertoDoTeto, "assistente", GravidadeDoAviso.Atencao, "ia:ver-consumo", false, null, SoInforma: true),
        new(AssistenteNoTeto, "assistente", GravidadeDoAviso.Critico, "ia:ver-consumo", false, null, SoInforma: true),
    ];

    public static TipoDeAviso? Achar(string? chave) => Todos.FirstOrDefault(t => string.Equals(t.Chave, chave, StringComparison.Ordinal));
}

/// <summary>A person who could receive a notice: whether they may act on it, and the custom profiles they hold (the unit of the notice already filtered them).</summary>
public sealed record CandidatoAoAviso(Guid UsuarioId, bool PodeAgir, IReadOnlyList<Guid> Perfis);

/// <summary>An owner's adjustment: the profile receives (or not) the kind.</summary>
public sealed record AjusteDeDestinatario(Guid PerfilId, bool Recebe);

public sealed record DestinoDoAviso(Guid UsuarioId, string Natureza);

public static class RegrasDeDestinatarios
{
    /// <summary>
    /// Who gets what. Whoever may act gets the Action; whoever may not gets nothing, unless a profile of theirs was set to receive, and then only the Notice (never the Action). A profile set NOT to receive
    /// removes the person (an explicit "receive" of another profile of the same person wins over it). A mandatory kind ignores every adjustment: whoever may act gets the Action, nobody else gets anything.
    /// A kind that only informs follows the same rules, but what it hands out is always the Notice.
    /// </summary>
    public static IReadOnlyList<DestinoDoAviso> Resolver(TipoDeAviso tipo, IReadOnlyList<CandidatoAoAviso> candidatos, IReadOnlyList<AjusteDeDestinatario> ajustes)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        ArgumentNullException.ThrowIfNull(candidatos);
        ArgumentNullException.ThrowIfNull(ajustes);
        var saida = new List<DestinoDoAviso>();
        foreach (var c in candidatos)
        {
            var meus = tipo.Obrigatorio ? [] : ajustes.Where(a => c.Perfis.Contains(a.PerfilId)).ToList();
            var querReceber = meus.Exists(a => a.Recebe);
            var querSilencio = meus.Exists(a => !a.Recebe);
            if (c.PodeAgir && (querReceber || !querSilencio))
            {
                saida.Add(new DestinoDoAviso(c.UsuarioId, tipo.SoInforma ? NaturezaDoAviso.Aviso : NaturezaDoAviso.Acao));
            }
            else if (!c.PodeAgir && querReceber)
            {
                saida.Add(new DestinoDoAviso(c.UsuarioId, NaturezaDoAviso.Aviso));
            }
        }

        return saida;
    }
}
