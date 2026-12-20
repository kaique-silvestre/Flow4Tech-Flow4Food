using System.Globalization;
using System.Text.Json;
using Flow4Tech.Kernel;

namespace Flow4Tech.Carga;

/// <summary>
/// Samples the outbox backlog (events not yet consumed, and the age of the oldest) of every house every few seconds and appends one JSON line per sample: the "before, during and after" of a load run.
/// Reads only through the partial index of pending events, so the sampling itself costs the database next to nothing. Stops when the file <c>parar</c> appears in the output folder.
/// </summary>
internal static class FilaDoOutbox
{
    public static async Task<int> AmostrarAsync(ConfiguracaoDeCarga configuracao, int intervaloSegundos)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        await using var banco = BancoDeCarga.Abrir(configuracao.DonoUrl, configuracao.AppUrl);
        var casas = configuracao.Perfil.Organizacoes.Select(o => CatalogoDeVolume.Gerar(configuracao.Perfil, o)).ToList();
        Directory.CreateDirectory(configuracao.Saida);
        var arquivo = Path.Combine(configuracao.Saida, "fila.jsonl");
        var parar = Path.Combine(configuracao.Saida, "parar");
        while (!File.Exists(parar))
        {
            var linhas = new List<string>();
            foreach (var casa in casas)
            {
                await using var tx = await banco.Tenant.BeginAsync(new OrganizationContext(casa.OrganizacaoId, casa.UnidadeId));
                var pendentes = await Sql.EscalarAsync(tx, "SELECT count(*) FROM outbox_eventos WHERE processado_em IS NULL AND falhou_em IS NULL");
                var maisAntigo = await Sql.EscalarAsync(tx, "SELECT COALESCE(EXTRACT(epoch FROM now() - min(ocorrido_em))::bigint, 0) FROM outbox_eventos WHERE processado_em IS NULL AND falhou_em IS NULL");
                linhas.Add(JsonSerializer.Serialize(new { t = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture), casa = casa.Casa.Indice, pendentes, maisAntigoSegundos = maisAntigo }));
            }

            await File.AppendAllLinesAsync(arquivo, linhas);
            await Task.Delay(TimeSpan.FromSeconds(intervaloSegundos));
        }

        return 0;
    }
}
