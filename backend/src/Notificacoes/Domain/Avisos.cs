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
/// turn it off. <paramref name="AssuntoDoEmail"/> is the whole e-mail: generic on purpose (no amount, no customer name, no description).
/// </summary>
public sealed record TipoDeAviso(string Chave, string Area, string Gravidade, string PermissaoParaAgir, bool Obrigatorio, string AssuntoDoEmail);

public static class TiposDeAviso
{
    public const string ContaVenceEmBreve = "conta-pagar-vence-em-breve";

    public const string ContaVenceHoje = "conta-pagar-vence-hoje";

    public const string ContaAtrasada = "conta-pagar-atrasada";

    public const string RelatorioPronto = "relatorio-longo-pronto";

    public const string ExportacaoIncomum = "exportacao-volume-incomum";
    public const string ImportacaoConcluida = "importacao-concluida";

    public const string ArquivamentoProximo = "arquivamento-proximo";

    public const string RestauracaoPronta = "restauracao-de-arquivo-pronta";

    public const string PacoteDoContadorPronto = "pacote-contador-pronto";

    public static readonly IReadOnlyList<TipoDeAviso> Todos =
    [
        new(ContaVenceEmBreve, "financeiro", GravidadeDoAviso.Info, "conta-pagar:pagar", false, "Há uma conta a pagar perto do vencimento"),
        new(ContaVenceHoje, "financeiro", GravidadeDoAviso.Atencao, "conta-pagar:pagar", false, "Há uma conta a pagar que vence hoje"),
        new(ContaAtrasada, "financeiro", GravidadeDoAviso.Critico, "conta-pagar:pagar", true, "Há uma conta a pagar atrasada"),
        new(RelatorioPronto, "relatorios", GravidadeDoAviso.Info, "relatorio:ver-vendas", false, "Seu relatório está pronto"),
        new(ExportacaoIncomum, "relatorios", GravidadeDoAviso.Critico, "notificacao:destinatarios-definir", true, "Houve uma exportação em volume incomum"),
        new(ImportacaoConcluida, "importacao", GravidadeDoAviso.Info, "importacao:executar", false, "Sua importação terminou"),
        new(PacoteDoContadorPronto, "financeiro", GravidadeDoAviso.Info, "financeiro:exportar", false, "O pacote do contador está pronto"),
        new(ArquivamentoProximo, "dados", GravidadeDoAviso.Atencao, "notificacao:destinatarios-definir", true, "Um mês de dados será arquivado em breve"),
        new(RestauracaoPronta, "dados", GravidadeDoAviso.Info, "dados:restaurar-arquivo", true, "Um mês arquivado foi restaurado"),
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
                saida.Add(new DestinoDoAviso(c.UsuarioId, NaturezaDoAviso.Acao));
            }
            else if (!c.PodeAgir && querReceber)
            {
                saida.Add(new DestinoDoAviso(c.UsuarioId, NaturezaDoAviso.Aviso));
            }
        }

        return saida;
    }
}
