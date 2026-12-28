using System.Globalization;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Kernel.Exportacao;

namespace Flow4Tech.Compras.Application;

/// <summary>The order to the supplier on paper (F4-0369): who orders, from whom, the day, the items and the note.</summary>
public static class PdfDoPedido
{
    private const double Esquerda = 48;

    private const double Direita = EscritorDePdf.Largura - Esquerda;

    private const double Fim = EscritorDePdf.Altura - 72;

    private const double Entrelinha = 14;

    private const double ColunaDaQuantidade = 300;

    /// <summary>Between two cells.</summary>
    private const double Vao = 12;

    private static readonly CultureInfo Brasil = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>The file, ready to be downloaded or shared.</summary>
    /// <param name="pedido">One order, as <see cref="GestaoDeCompras.ParaOFornecedorAsync"/> answers it: without <c>VePrecos</c> no price is written.</param>
    /// <param name="organizacao">The company that orders.</param>
    /// <param name="unidade">The place that receives.</param>
    /// <param name="fuso">Of the unit: the expected day is the one on its calendar.</param>
    public static byte[] Gerar(ComprasComNomes pedido, string organizacao, string unidade, TimeZoneInfo fuso)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var compra = pedido.Itens[0];
        var nome = $"Pedido #{compra.Numero}";
        var casa = organizacao == unidade ? organizacao : $"{organizacao} · {unidade}";
        var pdf = new EscritorDePdf($"{nome}, {casa}");
        var y = 64.0;

        void Escrever(string texto, double tamanho, bool negrito = false)
        {
            foreach (var linha in EscritorDePdf.Quebrar(texto, Direita - Esquerda, tamanho, negrito))
            {
                if (y > Fim)
                {
                    pdf.NovaPagina();
                    y = 64;
                }

                pdf.Texto(Esquerda, y, linha, tamanho, negrito);
                y += tamanho * 1.4;
            }
        }

        void Cabecalho()
        {
            pdf.Texto(Esquerda, y, "Item", 9, negrito: true);
            pdf.Texto(ColunaDaQuantidade, y, "Quantidade", 9, negrito: true);
            if (pedido.VePrecos)
            {
                pdf.Texto(Direita, y, "Valor", 9, negrito: true, aDireita: true);
            }

            pdf.Linha(Esquerda, y + 6, Direita);
            y += 22;
        }

        Escrever(casa, 16, negrito: true);
        Escrever(nome, 13);
        y += 8;
        Escrever($"Fornecedor: {pedido.Fornecedores[compra.FornecedorId]}", 11);
        Escrever($"Entrega prevista: {(compra.PrevistoPara is { } previsto ? TimeZoneInfo.ConvertTime(previsto, fuso).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "a combinar")}", 11);
        y += 12;
        Cabecalho();

        // The value of a line never reaches the quantity: the largest one the system accepts is narrower than this.
        var fimDaQuantidade = pedido.VePrecos ? Direita - 90 - Vao : Direita;
        foreach (var item in compra.Itens)
        {
            var insumo = pedido.Insumos[item.InsumoId];
            var nomes = EscritorDePdf.Quebrar(insumo.Nome, ColunaDaQuantidade - Vao - Esquerda, 11);
            var quantidades = EscritorDePdf.Quebrar(Quantidade(item, insumo), fimDaQuantidade - ColunaDaQuantidade, 11);
            var altura = Entrelinha * Math.Max(nomes.Count, quantidades.Count);
            if (y + altura > Fim)
            {
                pdf.NovaPagina();
                y = 64;
                Cabecalho();
            }

            for (var i = 0; i < nomes.Count; i++)
            {
                pdf.Texto(Esquerda, y + (i * Entrelinha), nomes[i], 11);
            }

            for (var i = 0; i < quantidades.Count; i++)
            {
                pdf.Texto(ColunaDaQuantidade, y + (i * Entrelinha), quantidades[i], 11);
            }

            if (pedido.VePrecos)
            {
                pdf.Texto(Direita, y, compra.SemPreco(item) ? "a combinar" : Reais(item.ValorTotalCentavos), 11, aDireita: true);
            }

            y += altura + 6;
        }

        pdf.Linha(Esquerda, y - 10, Direita);
        y += 8;
        if (pedido.VePrecos && compra.TotalCentavos > 0)
        {
            Escrever($"Total: {Reais(compra.TotalCentavos)}{(compra.Itens.Any(compra.SemPreco) ? ", fora os itens a combinar" : "")}", 11, negrito: true);
        }

        if (compra.Observacao is { } observacao)
        {
            y += 8;
            Escrever("Observação", 9, negrito: true);
            y += 3;
            Escrever(observacao, 11);
        }

        for (var pagina = 1; pagina <= pdf.Paginas; pagina++)
        {
            pdf.Texto(Esquerda, EscritorDePdf.Altura - 36, nome, 9, pagina: pagina);
            pdf.Texto(Direita, EscritorDePdf.Altura - 36, $"Página {pagina} de {pdf.Paginas}", 9, aDireita: true, pagina: pagina);
        }

        return pdf.Gerar();
    }

    private static string Reais(long centavos) => string.Create(Brasil, $"R$\u00A0{centavos / 100m:N2}");

    /// <summary>As the screen says it: "3 × Fardo (36 un)" in a package, "2,5 kg" without one.</summary>
    private static string Quantidade(LinhaDaCompra item, InsumoDoCatalogo insumo)
    {
        var multiplo = insumo.UnidadeBase switch { "g" => "kg", "ml" => "L", _ => null };
        var total = multiplo is not null && item.QuantidadeNaBase >= 1000 && item.QuantidadeNaBase % 1 == 0
            ? $"{Numero(item.QuantidadeNaBase / 1000)} {multiplo}"
            : $"{Numero(item.QuantidadeNaBase)} {insumo.UnidadeBase}";
        return item.Medida is null || item.Medida == insumo.UnidadeBase || item.Medida == multiplo ? total : $"{Numero(item.Quantidade)} × {item.Medida} ({total})";
    }

    private static string Numero(decimal valor) => valor.ToString("#,##0.###", Brasil);
}
