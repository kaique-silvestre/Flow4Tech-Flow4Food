namespace Flow4Tech.Legado;

/// <summary>Collects what the planning decides: the pending list (one line per register, reasons joined), the id mapping and the conversions applied.</summary>
internal sealed class Contexto(Regras regras, Rotulos rotulos, DadosDoAntigo dados)
{
    private readonly Dictionary<(string Entidade, long Id), Em> _pendencias = [];
    private readonly List<Mapeamento> _mapa = [];

    public Regras Regras { get; } = regras;

    public Rotulos Rotulos { get; } = rotulos;

    public DadosDoAntigo Dados { get; } = dados;

    public List<string> Conversoes { get; } = [];

    public List<Arredondamento> Arredondamentos { get; } = [];

    public List<ComandasDoStatus> ComandasPorStatus { get; } = [];

    public List<PagamentosDoDia> PagamentosPorDia { get; } = [];

    public bool Recusado(string entidade, long id) => _pendencias.TryGetValue((entidade, id), out var p) && p.Situacao == Situacoes.NaoEnviado;

    /// <summary>The register stays out of every sheet. Several reasons for the same register become one line.</summary>
    public void Recusar(string entidade, long id, string item, string motivo, long? valorCentavos = null) => Anotar(entidade, id, item, motivo, Situacoes.NaoEnviado, valorCentavos);

    /// <summary>The register goes in its sheet, with a note.</summary>
    public void Avisar(string entidade, long id, string item, string motivo) => Anotar(entidade, id, item, motivo, Situacoes.EnviadoComAviso, null);

    private void Anotar(string entidade, long id, string item, string motivo, string situacao, long? valor)
    {
        if (!_pendencias.TryGetValue((entidade, id), out var atual))
        {
            _pendencias[(entidade, id)] = new Em(item, [motivo], situacao, valor);
            return;
        }

        atual.Motivos.Add(motivo);
        atual.Item = item.Length > 0 ? item : atual.Item;
        atual.Valor ??= valor;
        if (situacao == Situacoes.NaoEnviado)
        {
            atual.Situacao = Situacoes.NaoEnviado;
        }
    }

    /// <summary>Records the register in the mapping once its fate is known (sent or refused).</summary>
    public void Concluir(string entidade, long id, string chave, long? valor, decimal? quantidade) =>
        _mapa.Add(new Mapeamento(entidade, id, chave, !Recusado(entidade, id), valor, quantidade));

    public IReadOnlyList<Pendencia> Pendencias() =>
        [.. _pendencias.OrderBy(p => p.Key.Entidade, StringComparer.Ordinal).ThenBy(p => p.Key.Id)
            .Select(p => new Pendencia(p.Key.Entidade, p.Key.Id, p.Value.Item, string.Join("; ", p.Value.Motivos.Distinct()), p.Value.Situacao, p.Value.Valor))];

    public IReadOnlyList<Mapeamento> Mapa() => [.. _mapa.OrderBy(m => m.Entidade, StringComparer.Ordinal).ThenBy(m => m.LegadoId)];

    private sealed class Em(string item, List<string> motivos, string situacao, long? valor)
    {
        public string Item { get; set; } = item;

        public List<string> Motivos { get; } = motivos;

        public string Situacao { get; set; } = situacao;

        public long? Valor { get; set; } = valor;
    }
}
