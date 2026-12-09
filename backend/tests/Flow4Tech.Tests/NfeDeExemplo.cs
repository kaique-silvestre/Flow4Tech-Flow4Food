using System.Globalization;
using System.Text;

namespace Flow4Tech.Tests;

/// <summary>A synthetic NF-e 4.00 (nfeProc), with the shape suppliers send. Every name and number is invented.</summary>
internal static class NfeDeExemplo
{
    public const string Cnpj = "11222333000181";

    public sealed record Item(string Codigo, string Descricao, string Unidade, decimal Quantidade, decimal Valor, string Ean = "SEM GTIN", string Extra = "", string Imposto = "");

    /// <summary>A valid access key for <paramref name="numero"/>, check digit included.</summary>
    public static string Chave(long numero, string cnpj = Cnpj, string modelo = "55")
    {
        var corpo = $"352612{cnpj}{modelo}001{numero:D9}1{12345678:D8}";
        var soma = 0;
        for (var i = 0; i < corpo.Length; i++)
        {
            soma += (corpo[corpo.Length - 1 - i] - '0') * (2 + (i % 8));
        }

        var resto = soma % 11;
        return corpo + (resto < 2 ? 0 : 11 - resto).ToString(CultureInfo.InvariantCulture);
    }

    public static string Xml(long numero = 48213, IReadOnlyList<Item>? itens = null, string cnpj = Cnpj, string modelo = "55", string cStat = "100", string? chave = null, string vencimento = "2027-01-08")
    {
        itens ??= [new Item("F-1", "FARINHA DE TRIGO 25KG", "SC", 2, 180m)];
        chave ??= Chave(numero, cnpj, modelo);
        var det = new StringBuilder();
        for (var i = 0; i < itens.Count; i++)
        {
            var item = itens[i];
            det.Append(CultureInfo.InvariantCulture, $"<det nItem=\"{i + 1}\"><prod><cProd>{item.Codigo}</cProd><cEAN>{item.Ean}</cEAN><xProd>{item.Descricao}</xProd><uCom>{item.Unidade}</uCom><qCom>{item.Quantidade:0.0000}</qCom><vProd>{item.Valor:0.00}</vProd>{item.Extra}</prod><imposto>{item.Imposto}</imposto></det>");
        }

        var cobranca = vencimento.Length == 0 ? "" : $"<cobr><dup><nDup>001</nDup><dVenc>{vencimento}</dVenc><vDup>1.00</vDup></dup></cobr>";
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?><nfeProc versao=\"4.00\" xmlns=\"http://www.portalfiscal.inf.br/nfe\">"
            + $"<NFe><infNFe Id=\"NFe{chave}\" versao=\"4.00\"><ide><mod>{modelo}</mod><serie>1</serie><nNF>{numero}</nNF><dhEmi>2026-12-08T10:15:00-03:00</dhEmi></ide>"
            + $"<emit><CNPJ>{cnpj}</CNPJ><xNome>Distribuidora Exemplo Ltda</xNome></emit>{det}"
            + string.Create(CultureInfo.InvariantCulture, $"<total><ICMSTot><vNF>{itens.Sum(i => i.Valor):0.00}</vNF></ICMSTot></total>{cobranca}</infNFe></NFe>")
            + $"<protNFe versao=\"4.00\"><infProt><chNFe>{chave}</chNFe><cStat>{cStat}</cStat></infProt></protNFe></nfeProc>";
    }

    public static byte[] Bytes(string xml) => Encoding.UTF8.GetBytes(xml);
}
