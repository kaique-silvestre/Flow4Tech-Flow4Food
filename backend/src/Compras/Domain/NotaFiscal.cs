using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Flow4Tech.Compras.Domain;

/// <summary>Why a file was not read. Nothing is written for a refused file.</summary>
public enum RecusaDaNota
{
    ArquivoGrande,

    /// <summary>Not XML, carries a DTD, is deeper or bigger than a note can be, or has a missing or impossible field.</summary>
    ArquivoInvalido,

    /// <summary>XML of something else, a consumer receipt (model 65) included.</summary>
    NaoEhNfe,

    /// <summary>No authorization protocol, or one that did not authorize it.</summary>
    NaoAutorizada,

    ItensDemais,
}

/// <summary><paramref name="ValorCentavos"/> is what the line cost in the note: product, minus discount, plus freight, insurance, other expenses, IPI and ICMS-ST.</summary>
public sealed record ItemDaNota(int Linha, string Codigo, string? CodigoDeBarras, string Descricao, string Unidade, decimal Quantidade, long ValorCentavos);

public sealed record NotaLida(string ChaveDeAcesso, long Numero, string Cnpj, string Emitente, long TotalCentavos, DateOnly? Vencimento, IReadOnlyList<ItemDaNota> Itens);

/// <summary>
/// Reads the XML of an NF-e, which is untrusted input (ADR-024): no DTD and no external entity, nothing is ever fetched, and size, depth and number of elements are limited before a tree is built.
/// The signature is not checked.
/// </summary>
public static class LeitorDeNfe
{
    public const int MaximoDeBytes = 512 * 1024;

    public const int MaximoDeElementos = 10_000;

    public const int MaximoDeItens = 100;

    private const int MaximoDeNiveis = 32;

    private const decimal MaximoDeValor = 1_000_000_000m;

    private static readonly XNamespace Ns = "http://www.portalfiscal.inf.br/nfe";

    public static (RecusaDaNota? Recusa, NotaLida? Nota) Ler(byte[] arquivo)
    {
        ArgumentNullException.ThrowIfNull(arquivo);
        if (arquivo.Length > MaximoDeBytes)
        {
            return (RecusaDaNota.ArquivoGrande, null);
        }

        XElement raiz;
        try
        {
            if (!DentroDosLimites(arquivo))
            {
                return (RecusaDaNota.ArquivoInvalido, null);
            }

            using var leitor = Abrir(arquivo);
            raiz = XDocument.Load(leitor).Root!;
        }
        catch (XmlException)
        {
            return (RecusaDaNota.ArquivoInvalido, null);
        }

        var nfe = raiz.Name == Ns + "NFe" ? raiz : raiz.Name == Ns + "nfeProc" ? raiz.Element(Ns + "NFe") : null;
        if (nfe?.Element(Ns + "infNFe") is not { } inf || Texto(inf.Element(Ns + "ide"), "mod") != "55")
        {
            return (RecusaDaNota.NaoEhNfe, null);
        }

        var id = (string?)inf.Attribute("Id");
        var protocolo = raiz.Element(Ns + "protNFe")?.Element(Ns + "infProt");
        if (id is null || Texto(protocolo, "cStat") is not ("100" or "150") || id != "NFe" + Texto(protocolo, "chNFe"))
        {
            return (RecusaDaNota.NaoAutorizada, null);
        }

        var detalhes = inf.Elements(Ns + "det").ToList();
        if (detalhes.Count > MaximoDeItens)
        {
            return (RecusaDaNota.ItensDemais, null);
        }

        return Montar(inf, id[3..], detalhes) is { } nota ? (null, nota) : (RecusaDaNota.ArquivoInvalido, null);
    }

    private static XmlReader Abrir(byte[] arquivo) => XmlReader.Create(
        new MemoryStream(arquivo, writable: false),
        new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximoDeBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        });

    /// <summary>One forward pass, without recursion, before any tree exists.</summary>
    private static bool DentroDosLimites(byte[] arquivo)
    {
        using var leitor = Abrir(arquivo);
        var elementos = 0;
        while (leitor.Read())
        {
            if (leitor.Depth > MaximoDeNiveis || (leitor.NodeType == XmlNodeType.Element && ++elementos > MaximoDeElementos))
            {
                return false;
            }
        }

        return true;
    }

    private static NotaLida? Montar(XElement inf, string chave, List<XElement> detalhes)
    {
        var emit = inf.Element(Ns + "emit");
        var cnpj = Texto(emit, "CNPJ");
        if (!ChaveValida(chave)
            || cnpj is null
            || !RegrasDeFornecedor.Cnpj(cnpj, out var limpo)
            || limpo is null
            || chave.Substring(6, 14) != limpo
            || !long.TryParse(Texto(inf.Element(Ns + "ide"), "nNF"), NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
            || numero is < 1 or > 999_999_999
            || Curto(emit, "xNome", 120) is not { } emitente
            || Centavos(Numero(inf.Element(Ns + "total")?.Element(Ns + "ICMSTot"), "vNF")) is not { } total
            || detalhes.Count == 0)
        {
            return null;
        }

        var itens = new List<ItemDaNota>(detalhes.Count);
        foreach (var det in detalhes)
        {
            if (Item(det, itens.Count + 1) is not { } item)
            {
                return null;
            }

            itens.Add(item);
        }

        var vencimentos = (inf.Element(Ns + "cobr")?.Elements(Ns + "dup") ?? [])
            .Select(d => DateOnly.TryParseExact(Texto(d, "dVenc"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) && dia.Year is >= 2000 and <= 2100 ? dia : (DateOnly?)null);
        return new NotaLida(chave, numero, limpo, emitente, total, vencimentos.Min(), itens);
    }

    private static ItemDaNota? Item(XElement det, int linha)
    {
        var prod = det.Element(Ns + "prod");
        var imposto = det.Element(Ns + "imposto");
        var icms = imposto?.Element(Ns + "ICMS")?.Elements().FirstOrDefault();
        var ipi = imposto?.Element(Ns + "IPI")?.Element(Ns + "IPITrib");
        if (Curto(prod, "cProd", 60) is not { } codigo
            || Curto(prod, "xProd", 120) is not { } descricao
            || Curto(prod, "uCom", 10) is not { } unidade
            || Numero(prod, "qCom") is not { } quantidade
            || quantidade <= 0
            || quantidade > MaximoDeValor
            || Numero(prod, "vProd") is not { } produto
            || produto > MaximoDeValor)
        {
            return null;
        }

        var valor = produto;
        foreach (var (pai, nome, sinal) in new[] { (prod, "vDesc", -1), (prod, "vFrete", 1), (prod, "vSeg", 1), (prod, "vOutro", 1), (ipi, "vIPI", 1), (icms, "vICMSST", 1), (icms, "vFCPST", 1) })
        {
            if (pai?.Element(Ns + nome) is null)
            {
                continue;
            }

            if (Numero(pai, nome) is not { } parcela || parcela > MaximoDeValor)
            {
                return null;
            }

            valor += sinal * parcela;
        }

        if (Centavos(valor) is not { } centavos)
        {
            return null;
        }

        var ean = Texto(prod, "cEAN");
        return new ItemDaNota(linha, codigo, ean is { Length: >= 8 and <= 14 } && ean.All(char.IsAsciiDigit) ? ean : null, descricao, unidade, quantidade, centavos);
    }

    private static string? Texto(XElement? pai, string nome) => pai?.Element(Ns + nome)?.Value.Trim();

    private static string? Curto(XElement? pai, string nome, int maximo) =>
        Texto(pai, nome) is { Length: > 0 } texto ? texto[..Math.Min(texto.Length, maximo)] : null;

    /// <summary>Digits and one point only, never negative, as the schema of the note writes numbers.</summary>
    private static decimal? Numero(XElement? pai, string nome) =>
        Texto(pai, nome) is { Length: > 0 and <= 24 } texto && decimal.TryParse(texto, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var numero) ? numero : null;

    private static long? Centavos(decimal? valor) =>
        valor is >= 0 and <= MaximoDeValor ? (long)Math.Round(valor.Value * 100, MidpointRounding.AwayFromZero) : null;

    /// <summary>44 characters with the mod 11 check digit; the 12 of the CNPJ root may be letters.</summary>
    private static bool ChaveValida(string chave)
    {
        if (chave.Length != 44 || !chave.All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c)))
        {
            return false;
        }

        var soma = 0;
        for (var i = 0; i < 43; i++)
        {
            soma += (chave[42 - i] - '0') * (2 + (i % 8));
        }

        var resto = soma % 11;
        return chave[43] == (char)('0' + (resto < 2 ? 0 : 11 - resto));
    }
}
