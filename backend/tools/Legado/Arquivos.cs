using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Flow4Tech.Legado;

internal sealed record ArquivoGerado(string Nome, string Tipo, int Linhas, int Bytes, string Sha256);

/// <summary>CSV the product's reader accepts: UTF-8 without BOM, ";" as the separator, CRLF, quotes only when a cell needs them. Splitting never breaks a block (a whole recipe, a whole day) across two files.</summary>
internal static class Csv
{
    public static string Celula(string valor)
    {
        ArgumentNullException.ThrowIfNull(valor);
        return valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal) || valor.Contains('\r', StringComparison.Ordinal) || valor != valor.Trim()
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
    }

    /// <summary>Reads a file this tool wrote (";" separator, quotes, CRLF) back into rows of cells.</summary>
    public static List<string[]> Ler(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var linhas = new List<string[]>();
        var celulas = new List<string>();
        var atual = new StringBuilder();
        var entreAspas = false;
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreAspas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    atual.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreAspas = false;
                }
                else
                {
                    atual.Append(c);
                }
            }
            else if (c == '"')
            {
                entreAspas = true;
            }
            else if (c == ';')
            {
                celulas.Add(atual.ToString());
                atual.Clear();
            }
            else if (c == '\n')
            {
                celulas.Add(atual.ToString());
                atual.Clear();
                linhas.Add([.. celulas]);
                celulas.Clear();
            }
            else if (c != '\r')
            {
                atual.Append(c);
            }
        }

        if (atual.Length > 0 || celulas.Count > 0)
        {
            celulas.Add(atual.ToString());
            linhas.Add([.. celulas]);
        }

        return linhas;
    }

    public static string Linha(IEnumerable<string> celulas) => string.Join(';', celulas.Select(Celula)) + "\r\n";

    /// <summary>The files of one sheet: each has the header, at most <paramref name="maximoDeLinhas"/> data rows and <paramref name="maximoDeBytes"/> bytes. A block that alone does not fit is returned in <paramref name="semLugar"/>.</summary>
    public static List<string> Dividir(IReadOnlyList<string> colunas, IReadOnlyList<IReadOnlyList<string[]>> blocos, int maximoDeLinhas, int maximoDeBytes, out List<int> semLugar)
    {
        ArgumentNullException.ThrowIfNull(colunas);
        ArgumentNullException.ThrowIfNull(blocos);
        var cabecalho = Linha(colunas);
        var arquivos = new List<string>();
        semLugar = [];
        var atual = new StringBuilder(cabecalho);
        var linhas = 0;
        var bytes = Encoding.UTF8.GetByteCount(cabecalho);
        for (var i = 0; i < blocos.Count; i++)
        {
            var texto = string.Concat(blocos[i].Select(Linha));
            var tamanho = Encoding.UTF8.GetByteCount(texto);
            if (blocos[i].Count > maximoDeLinhas || Encoding.UTF8.GetByteCount(cabecalho) + tamanho > maximoDeBytes)
            {
                semLugar.Add(i);
                continue;
            }

            if (linhas > 0 && (linhas + blocos[i].Count > maximoDeLinhas || bytes + tamanho > maximoDeBytes))
            {
                arquivos.Add(atual.ToString());
                atual = new StringBuilder(cabecalho);
                linhas = 0;
                bytes = Encoding.UTF8.GetByteCount(cabecalho);
            }

            atual.Append(texto);
            linhas += blocos[i].Count;
            bytes += tamanho;
        }

        if (linhas > 0)
        {
            arquivos.Add(atual.ToString());
        }

        return arquivos;
    }
}

/// <summary>Writes the output folder. Everything is derived from the plan, so the same data gives the same bytes (running twice rewrites identical files).</summary>
internal static class Escritor
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    internal static readonly UTF8Encoding Utf8 = new(false);

    public static List<ArquivoGerado> Escrever(string pasta, PlanoDeExtracao plano, Regras regras, IReadOnlyList<DestinoDaTabela> naoMigrado)
    {
        ArgumentNullException.ThrowIfNull(plano);
        ArgumentNullException.ThrowIfNull(regras);
        ArgumentNullException.ThrowIfNull(naoMigrado);
        PrepararPasta(pasta);

        var gerados = new List<ArquivoGerado>();
        foreach (var folha in plano.Planilhas)
        {
            var arquivos = Csv.Dividir(folha.Colunas, folha.Blocos, regras.MaximoDeLinhas, regras.MaximoDeBytes, out var semLugar);
            if (semLugar.Count > 0)
            {
                throw new ErroDeUsoException($"{folha.Nome}: {semLugar.Count} bloco(s) não cabem em um arquivo (limite {regras.MaximoDeLinhas} linhas, {regras.MaximoDeBytes} bytes).");
            }

            for (var n = 0; n < arquivos.Count; n++)
            {
                gerados.Add(Gravar(pasta, string.Create(CultureInfo.InvariantCulture, $"{folha.Nome}-{n + 1:000}.csv"), "planilha", arquivos[n]));
            }
        }

        foreach (var lista in plano.Listas)
        {
            gerados.Add(Gravar(pasta, lista.Nome + ".csv", "lista", Linha(lista.Colunas, lista.Linhas, segura: true)));
        }

        gerados.Add(Gravar(
            pasta,
            "pendencias.csv",
            "pendencias",
            Linha(["entidade", "legado_id", "item", "motivo", "situacao", "valor_centavos"], plano.Pendencias.Select(p => new[] { p.Entidade, p.LegadoId.ToString(CultureInfo.InvariantCulture), p.Item, p.Motivo, p.Situacao, p.ValorCentavos?.ToString(CultureInfo.InvariantCulture) ?? string.Empty }), segura: true)));
        gerados.Add(Gravar(
            pasta,
            "nao-migrado.csv",
            "nao-migrado",
            Linha(["tabela", "destino", "motivo", "linhas"], naoMigrado.Select(n => new[] { n.Tabela, n.Destino, n.Motivo, TabelasConhecidas.Linhas(n.Linhas) }), segura: true)));
        gerados.Add(Gravar(
            pasta,
            "historico-pagamentos-por-dia.csv",
            "informacao",
            Linha(["dia", "soma_dos_totais", "soma_dos_pagamentos", "diferenca"], plano.PagamentosPorDia.Select(x => new[] { Texto.Data(x.Dia), Texto.Reais(x.SomaDosTotais), Texto.Reais(x.SomaDosPagamentos), Texto.Reais(x.SomaDosPagamentos - x.SomaDosTotais) }), segura: true)));
        gerados.Add(Gravar(
            pasta,
            "arredondamentos.csv",
            "arredondamentos",
            Linha(["entidade", "legado_id", "item", "valor_exato", "valor_enviado", "diferenca"], plano.Arredondamentos.Select(a => new[] { a.Entidade, a.LegadoId.ToString(CultureInfo.InvariantCulture), a.Item, Texto.Numero(a.Exato), Texto.Numero(a.Enviado), Texto.Numero(a.Diferenca) }), segura: true)));
        gerados.Add(Gravar(
            pasta,
            "mapeamento.csv",
            "mapeamento",
            Linha(["entidade", "legado_id", "chave", "enviado", "valor", "quantidade", "novo_id"], plano.Mapa.Select(m => new[] { m.Entidade, m.LegadoId.ToString(CultureInfo.InvariantCulture), m.Chave, m.Enviado ? "sim" : "nao", m.Valor?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, m.Quantidade is { } q ? Texto.Numero(q) : string.Empty, string.Empty }), segura: true)));
        return gerados;
    }

    public static void EscreverResumo(string pasta, long tenant, bool anonimizado, Regras regras, PlanoDeExtracao plano, IReadOnlyList<ArquivoGerado> arquivos)
    {
        ArgumentNullException.ThrowIfNull(plano);
        ArgumentNullException.ThrowIfNull(regras);
        ArgumentNullException.ThrowIfNull(arquivos);
        var porEntidade = Entidades.Todas.ToDictionary(
            e => e,
            e => new
            {
                candidatos = plano.Mapa.Count(m => m.Entidade == e),
                enviados = plano.Mapa.Count(m => m.Entidade == e && m.Enviado),
                naoEnviados = plano.Mapa.Count(m => m.Entidade == e && !m.Enviado),
                comAviso = plano.Pendencias.Count(p => p.Entidade == e && p.Situacao == Situacoes.EnviadoComAviso),
            },
            StringComparer.Ordinal);
        var resumo = new
        {
            versao = 1,
            tenant,
            anonimizado,
            regras = new { fusoDoBanco = regras.FusoDoBanco, fuso = regras.Fuso, virada = regras.Virada.ToString("HH:mm", CultureInfo.InvariantCulture), hoje = regras.Hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), maximoDeLinhas = regras.MaximoDeLinhas, maximoDeBytes = regras.MaximoDeBytes },
            ordemDeCarga = arquivos.Where(a => a.Tipo == "planilha").Select(a => a.Nome).ToList(),
            listasParaDigitar = arquivos.Where(a => a.Tipo == "lista").Select(a => a.Nome).ToList(),
            entidades = porEntidade,
            conversoes = plano.Conversoes,
            comandasPorStatus = plano.ComandasPorStatus.Select(x => new { status = x.Status, quantidade = x.Quantidade, totalCentavos = x.TotalCentavos, destino = x.Destino }).ToList(),
            arredondamentos = new { casos = plano.Arredondamentos.Count, diferencaEmReais = Texto.Numero(plano.Arredondamentos.Sum(a => a.Diferenca)) },
            arquivos,
        };
        File.WriteAllText(Path.Combine(pasta, "resumo.json"), JsonSerializer.Serialize(resumo, Json) + "\n", Utf8);
    }

    /// <summary>A folder with other things in it is refused (the tool never deletes what it did not write); a folder of a previous extraction is cleaned of exactly the files that extraction listed.</summary>
    private static void PrepararPasta(string pasta)
    {
        if (!Directory.Exists(pasta) || !Directory.EnumerateFileSystemEntries(pasta).Any())
        {
            _ = Directory.CreateDirectory(pasta);
            return;
        }

        var resumo = Path.Combine(pasta, "resumo.json");
        if (!File.Exists(resumo))
        {
            throw new ErroDeUsoException("A pasta de saída não está vazia e não é de uma extração anterior: escolha uma pasta nova ou vazia.");
        }

        using (var anterior = JsonDocument.Parse(File.ReadAllText(resumo)))
        {
            foreach (var arquivo in anterior.RootElement.GetProperty("arquivos").EnumerateArray().Select(a => a.GetProperty("nome").GetString()!).Where(n => n.IndexOfAny(['/', '\\']) < 0))
            {
                File.Delete(Path.Combine(pasta, arquivo));
            }
        }

        File.Delete(resumo);
    }

    private static string Linha(IReadOnlyList<string> colunas, IEnumerable<string[]> linhas, bool segura) =>
        Csv.Linha(colunas) + string.Concat(linhas.Select(l => Csv.Linha(segura ? l.Select(Texto.Segura) : l)));

    private static ArquivoGerado Gravar(string pasta, string nome, string tipo, string texto)
    {
        File.WriteAllText(Path.Combine(pasta, nome), texto, Utf8);
        var bytes = Utf8.GetBytes(texto);
        return new ArquivoGerado(nome, tipo, texto.Split('\n').Length - 2, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }
}
