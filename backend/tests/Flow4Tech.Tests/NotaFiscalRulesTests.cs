using System.Text;
using Flow4Tech.Compras.Domain;

namespace Flow4Tech.Tests;

/// <summary>F4-0208: reading the XML of an NF-e, which is untrusted input.</summary>
public sealed class NotaFiscalRulesTests
{
    [Fact]
    public void A_note_is_read_with_supplier_items_value_with_charges_and_due_date()
    {
        var xml = NfeDeExemplo.Xml(itens:
        [
            new("F-1", "FARINHA 25KG", "SC", 2.5m, 100m, "7891234567895", "<vFrete>10.00</vFrete><vSeg>1.00</vSeg><vDesc>5.00</vDesc><vOutro>2.00</vOutro>", "<ICMS><ICMS10><vICMSST>3.00</vICMSST><vFCPST>0.50</vFCPST></ICMS10></ICMS><IPI><IPITrib><vIPI>4.00</vIPI></IPITrib></IPI>"),
            new("S-2", "SAL", "UN", 1, 3.5m),
        ]);

        var (recusa, nota) = LeitorDeNfe.Ler(NfeDeExemplo.Bytes(xml));

        Assert.Null(recusa);
        Assert.Equal((NfeDeExemplo.Chave(48213), 48213L, NfeDeExemplo.Cnpj, "Distribuidora Exemplo Ltda", 10350L, new DateOnly(2027, 1, 8)), (nota!.ChaveDeAcesso, nota.Numero, nota.Cnpj, nota.Emitente, nota.TotalCentavos, nota.Vencimento!.Value));
        Assert.Equal(new ItemDaNota(1, "F-1", "7891234567895", "FARINHA 25KG", "SC", 2.5m, 11550), nota.Itens[0]);
        Assert.Equal(new ItemDaNota(2, "S-2", null, "SAL", "UN", 1m, 350), nota.Itens[1]);
    }

    [Fact]
    public void A_latin1_file_keeps_its_accents()
    {
        var xml = NfeDeExemplo.Xml(itens: [new("A", "AÇÚCAR", "KG", 1, 1)]).Replace("UTF-8", "ISO-8859-1", StringComparison.Ordinal);

        var (_, nota) = LeitorDeNfe.Ler(Encoding.Latin1.GetBytes(xml));

        Assert.Equal("AÇÚCAR", nota!.Itens[0].Descricao);
    }

    [Theory]
    [InlineData("<!DOCTYPE nfeProc [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>")]
    [InlineData("<!DOCTYPE nfeProc SYSTEM \"http://127.0.0.1:1/x.dtd\">")]
    [InlineData("<!DOCTYPE nfeProc [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]>")]
    [InlineData("<!DOCTYPE nfeProc>")]
    public void Any_dtd_is_refused(string dtd)
    {
        var xml = NfeDeExemplo.Xml().Replace("?>", "?>" + dtd, StringComparison.Ordinal);

        Assert.Equal(RecusaDaNota.ArquivoInvalido, Recusa(xml));
    }

    [Fact]
    public void A_file_too_big_too_deep_or_with_too_many_elements_is_refused()
    {
        Assert.Equal(RecusaDaNota.ArquivoGrande, LeitorDeNfe.Ler(new byte[LeitorDeNfe.MaximoDeBytes + 1]).Recusa);
        var fundo = string.Concat(Enumerable.Repeat("<a>", 20_000)) + string.Concat(Enumerable.Repeat("</a>", 20_000));
        Assert.Equal(RecusaDaNota.ArquivoInvalido, Recusa(NfeDeExemplo.Xml().Replace("<ide>", fundo + "<ide>", StringComparison.Ordinal)));
        var muitos = string.Concat(Enumerable.Repeat("<a/>", LeitorDeNfe.MaximoDeElementos + 1));
        Assert.Equal(RecusaDaNota.ArquivoInvalido, Recusa(NfeDeExemplo.Xml().Replace("<ide>", muitos + "<ide>", StringComparison.Ordinal)));
        var itens = Enumerable.Range(0, 101).Select(i => new NfeDeExemplo.Item($"c{i}", "X", "UN", 1, 1)).ToList();
        Assert.Equal(RecusaDaNota.ItensDemais, Recusa(NfeDeExemplo.Xml(itens: itens)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("nao e xml")]
    [InlineData("<nfeProc")]
    [InlineData("%PDF-1.7")]
    public void Something_that_is_not_xml_is_refused(string conteudo) => Assert.Equal(RecusaDaNota.ArquivoInvalido, Recusa(conteudo));

    [Fact]
    public void Another_kind_of_document_is_refused()
    {
        Assert.Equal(RecusaDaNota.NaoEhNfe, Recusa("<?xml version=\"1.0\"?><html><body/></html>"));
        Assert.Equal(RecusaDaNota.NaoEhNfe, Recusa(NfeDeExemplo.Xml().Replace("http://www.portalfiscal.inf.br/nfe", "urn:outra", StringComparison.Ordinal)));
        // A consumer receipt (model 65) is not a supplier's note.
        Assert.Equal(RecusaDaNota.NaoEhNfe, Recusa(NfeDeExemplo.Xml(modelo: "65")));
    }

    [Fact]
    public void A_note_not_authorized_or_without_protocol_is_refused()
    {
        Assert.Equal(RecusaDaNota.NaoAutorizada, Recusa(NfeDeExemplo.Xml(cStat: "101")));
        var xml = NfeDeExemplo.Xml();
        var semProtocolo = xml[..xml.IndexOf("<protNFe", StringComparison.Ordinal)] + "</nfeProc>";
        Assert.Equal(RecusaDaNota.NaoAutorizada, Recusa(semProtocolo));
    }

    [Theory]
    [InlineData("<qCom>2.0000</qCom>", "<qCom>-2</qCom>")]
    [InlineData("<qCom>2.0000</qCom>", "<qCom>1e400</qCom>")]
    [InlineData("<qCom>2.0000</qCom>", "<qCom>99999999999999999999999999999</qCom>")]
    [InlineData("<vProd>180.00</vProd>", "<vProd>99999999999999999999.00</vProd>")]
    [InlineData("<vProd>180.00</vProd>", "<vProd>180,00</vProd>")]
    [InlineData("<vProd>180.00</vProd>", "<vProd>180.00</vProd><vDesc>999.00</vDesc>")]
    [InlineData("<cProd>F-1</cProd>", "")]
    [InlineData("<nNF>48213</nNF>", "<nNF>abc</nNF>")]
    [InlineData("<CNPJ>11222333000181</CNPJ>", "<CNPJ>99999999000191</CNPJ>")]
    public void A_note_with_a_broken_field_is_refused(string trecho, string troca) =>
        Assert.Equal(RecusaDaNota.ArquivoInvalido, Recusa(NfeDeExemplo.Xml().Replace(trecho, troca, StringComparison.Ordinal)));

    [Fact]
    public void An_access_key_with_a_wrong_check_digit_is_refused()
    {
        var chave = NfeDeExemplo.Chave(48213);
        var errada = chave[..43] + (char)('0' + ((chave[43] - '0' + 1) % 10));

        Assert.Equal(RecusaDaNota.ArquivoInvalido, Recusa(NfeDeExemplo.Xml(chave: errada)));
    }

    private static RecusaDaNota? Recusa(string xml) => LeitorDeNfe.Ler(NfeDeExemplo.Bytes(xml)).Recusa;
}
