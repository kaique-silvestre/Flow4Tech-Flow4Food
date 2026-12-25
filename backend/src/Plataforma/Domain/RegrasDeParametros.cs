using System.Net;

namespace Flow4Tech.Plataforma.Domain;

/// <summary>A refusal of a parameter: <see cref="Campo"/> is the path in the document (<c>assinaturas.testeDias</c>) and <see cref="Codigo"/> a stable word the screen translates.</summary>
public sealed record ProblemaDeParametro(string Campo, string Codigo);

/// <summary>
/// The rules of the global parameters: ranges, lengths and the two protections of the allow list: it is never empty and it never leaves out the address of the administrator who is saving (the
/// administrator would lock themselves, and everyone else, out of the Control Tower).
/// </summary>
public static class RegrasDeParametros
{
    public const int MaximoDeIps = 50;

    public static IReadOnlyList<ProblemaDeParametro> Validar(ParametrosDaPlataforma parametros, IPAddress? ipDoChamador)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        var problemas = new List<ProblemaDeParametro>();
        var a = parametros.Assinaturas;
        Faixa(problemas, "assinaturas.testeDias", a.TesteDias, 1, 365);
        Faixa(problemas, "assinaturas.toleranciaDias", a.ToleranciaDias, 0, 30);
        Opcao(problemas, "assinaturas.fimDoTeste", a.FimDoTeste, OpcoesFimDoTeste.Suspensa, OpcoesFimDoTeste.AtivaComTolerancia);
        Opcao(problemas, "assinaturas.acessoDaSuspensa", a.AcessoDaSuspensa, OpcoesAcessoDaSuspensa.SomenteLeitura, OpcoesAcessoDaSuspensa.Nenhum);
        Faixa(problemas, "assinaturas.janelaDeLeituraDias", a.JanelaDeLeituraDias, 0, 365);
        Faixa(problemas, "assinaturas.retencaoMeses", a.RetencaoMeses, 1, 120);
        var l = a.Limites;
        Faixa(problemas, "assinaturas.limites.prorrogarTesteFinanceiroDias", l.ProrrogarTesteFinanceiroDias, 0, 365);
        Faixa(problemas, "assinaturas.limites.prorrogarTesteOperacoesDias", l.ProrrogarTesteOperacoesDias, 0, 365);
        Faixa(problemas, "assinaturas.limites.cortesiaDias", l.CortesiaDias, 0, 365);
        Faixa(problemas, "assinaturas.limites.excecaoDias", l.ExcecaoDias, 0, 365);
        Faixa(problemas, "assinaturas.limites.ajustePercentual", l.AjustePercentual, 0, 100);

        var p = parametros.Plataforma;
        var email = p.ContatoEmail?.Trim() ?? "";
        if (email.Length is < 3 or > 254 || !email.Contains('@', StringComparison.Ordinal))
        {
            problemas.Add(new ProblemaDeParametro("plataforma.contatoEmail", "invalido"));
        }

        Tamanho(problemas, "plataforma.contatoTelefone", p.ContatoTelefone, 0, 40);
        Faixa(problemas, "plataforma.limiteUsuarios", p.LimiteUsuarios, 1, 1000);
        Faixa(problemas, "plataforma.limiteUnidades", p.LimiteUnidades, 1, 100);
        Tamanho(problemas, "plataforma.textoSuspensa", p.TextoSuspensa, 1, 1000);
        Tamanho(problemas, "plataforma.textoBloqueada", p.TextoBloqueada, 1, 1000);
        Tamanho(problemas, "plataforma.textoEncerrada", p.TextoEncerrada, 1, 1000);

        var r = parametros.Retencao;
        Faixa(problemas, "retencao.quenteMeses", r.QuenteMeses, 1, 120);
        Faixa(problemas, "retencao.financeiroMeses", r.FinanceiroMeses, 12, 240);
        Faixa(problemas, "retencao.vendasMeses", r.VendasMeses, 12, 240);
        Faixa(problemas, "retencao.auditoriaMeses", r.AuditoriaMeses, 12, 240);
        Faixa(problemas, "retencao.anexosMeses", r.AnexosMeses, 12, 240);
        Faixa(problemas, "retencao.notificacoesDias", r.NotificacoesDias, 7, 3650);
        Faixa(problemas, "retencao.logTecnicoDias", r.LogTecnicoDias, 7, 3650);
        Faixa(problemas, "retencao.avisoDias", r.AvisoDias, 1, 60);

        ValidarIps(problemas, parametros.Acesso.Ips, ipDoChamador);
        return problemas;
    }

    /// <summary>The trimmed copy that is stored: addresses and texts without the blanks around them.</summary>
    public static ParametrosDaPlataforma Normalizar(ParametrosDaPlataforma parametros)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        var p = parametros.Plataforma;
        return parametros with
        {
            Plataforma = p with
            {
                ContatoEmail = p.ContatoEmail?.Trim() ?? "",
                ContatoTelefone = p.ContatoTelefone?.Trim() ?? "",
                TextoSuspensa = p.TextoSuspensa?.Trim() ?? "",
                TextoBloqueada = p.TextoBloqueada?.Trim() ?? "",
                TextoEncerrada = p.TextoEncerrada?.Trim() ?? "",
            },
            Acesso = new ParametrosDeAcesso { Ips = [.. parametros.Acesso.Ips.Select(ip => new IpPermitido { Endereco = ip.Endereco?.Trim() ?? "", Descricao = ip.Descricao?.Trim() ?? "" })] },
        };
    }

    /// <summary>The names of the fields that differ between two documents (the dotted path of each), for the history and the audit.</summary>
    public static IReadOnlyList<string> Diferencas(ParametrosDaPlataforma antes, ParametrosDaPlataforma depois)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);
        var campos = new List<string>();
        void Se<T>(string campo, T a, T b)
        {
            if (!EqualityComparer<T>.Default.Equals(a, b))
            {
                campos.Add(campo);
            }
        }

        var (x, y) = (antes.Assinaturas, depois.Assinaturas);
        Se("assinaturas.testeDias", x.TesteDias, y.TesteDias);
        Se("assinaturas.toleranciaDias", x.ToleranciaDias, y.ToleranciaDias);
        Se("assinaturas.fimDoTeste", x.FimDoTeste, y.FimDoTeste);
        Se("assinaturas.acessoDaSuspensa", x.AcessoDaSuspensa, y.AcessoDaSuspensa);
        Se("assinaturas.janelaDeLeituraDias", x.JanelaDeLeituraDias, y.JanelaDeLeituraDias);
        Se("assinaturas.retencaoMeses", x.RetencaoMeses, y.RetencaoMeses);
        Se("assinaturas.limites", x.Limites, y.Limites);
        var (m, n) = (antes.Plataforma, depois.Plataforma);
        Se("plataforma.contatoEmail", m.ContatoEmail, n.ContatoEmail);
        Se("plataforma.contatoTelefone", m.ContatoTelefone, n.ContatoTelefone);
        Se("plataforma.limiteUsuarios", m.LimiteUsuarios, n.LimiteUsuarios);
        Se("plataforma.limiteUnidades", m.LimiteUnidades, n.LimiteUnidades);
        Se("plataforma.textoSuspensa", m.TextoSuspensa, n.TextoSuspensa);
        Se("plataforma.textoBloqueada", m.TextoBloqueada, n.TextoBloqueada);
        Se("plataforma.textoEncerrada", m.TextoEncerrada, n.TextoEncerrada);
        var (c, d) = (antes.Retencao, depois.Retencao);
        Se("retencao.quenteMeses", c.QuenteMeses, d.QuenteMeses);
        Se("retencao.financeiroMeses", c.FinanceiroMeses, d.FinanceiroMeses);
        Se("retencao.vendasMeses", c.VendasMeses, d.VendasMeses);
        Se("retencao.auditoriaMeses", c.AuditoriaMeses, d.AuditoriaMeses);
        Se("retencao.anexosMeses", c.AnexosMeses, d.AnexosMeses);
        Se("retencao.notificacoesDias", c.NotificacoesDias, d.NotificacoesDias);
        Se("retencao.logTecnicoDias", c.LogTecnicoDias, d.LogTecnicoDias);
        Se("retencao.avisoDias", c.AvisoDias, d.AvisoDias);
        if (!antes.Acesso.Ips.SequenceEqual(depois.Acesso.Ips))
        {
            campos.Add("acesso.ips");
        }

        return campos;
    }

    /// <summary>True when the two documents differ in anything the subscription policy owns (it needs its own permission to change).</summary>
    public static bool MudaAssinaturas(ParametrosDaPlataforma antes, ParametrosDaPlataforma depois)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);
        return antes.Assinaturas != depois.Assinaturas;
    }

    private static void ValidarIps(List<ProblemaDeParametro> problemas, IReadOnlyList<IpPermitido> ips, IPAddress? ipDoChamador)
    {
        const string campo = "acesso.ips";
        if (ips.Count == 0)
        {
            problemas.Add(new ProblemaDeParametro(campo, "lista-vazia"));
            return;
        }

        if (ips.Count > MaximoDeIps)
        {
            problemas.Add(new ProblemaDeParametro(campo, "excede-o-maximo"));
            return;
        }

        var validos = new List<string>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ips.Count; i++)
        {
            var endereco = ips[i].Endereco?.Trim() ?? "";
            var descricao = ips[i].Descricao?.Trim() ?? "";
            if (endereco.Length == 0 || !EnderecoValido(endereco))
            {
                problemas.Add(new ProblemaDeParametro($"{campo}[{i}].endereco", "invalido"));
                continue;
            }

            if (!vistos.Add(endereco))
            {
                problemas.Add(new ProblemaDeParametro($"{campo}[{i}].endereco", "duplicado"));
                continue;
            }

            if (descricao.Length > 120)
            {
                problemas.Add(new ProblemaDeParametro($"{campo}[{i}].descricao", "tamanho"));
            }

            validos.Add(endereco);
        }

        if (problemas.Any(x => x.Campo.StartsWith(campo, StringComparison.Ordinal)))
        {
            return;
        }

        // The caller's own address (or the range that holds it) must stay: an unknown address cannot be proved, so it is refused too.
        if (!new ListaDeIps(validos).Permite(ipDoChamador))
        {
            problemas.Add(new ProblemaDeParametro(campo, "remove-o-proprio-ip"));
        }
    }

    private static bool EnderecoValido(string endereco)
    {
        try
        {
            return new ListaDeIps([endereco]).Quantidade == 1;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static void Faixa(List<ProblemaDeParametro> problemas, string campo, int valor, int minimo, int maximo)
    {
        if (valor < minimo || valor > maximo)
        {
            problemas.Add(new ProblemaDeParametro(campo, "fora-da-faixa"));
        }
    }

    private static void Opcao(List<ProblemaDeParametro> problemas, string campo, string? valor, params string[] aceitos)
    {
        if (valor is null || !aceitos.Contains(valor, StringComparer.Ordinal))
        {
            problemas.Add(new ProblemaDeParametro(campo, "invalido"));
        }
    }

    private static void Tamanho(List<ProblemaDeParametro> problemas, string campo, string? valor, int minimo, int maximo)
    {
        var tamanho = valor?.Trim().Length ?? 0;
        if (tamanho < minimo || tamanho > maximo)
        {
            problemas.Add(new ProblemaDeParametro(campo, tamanho < minimo ? "obrigatorio" : "tamanho"));
        }
    }
}
