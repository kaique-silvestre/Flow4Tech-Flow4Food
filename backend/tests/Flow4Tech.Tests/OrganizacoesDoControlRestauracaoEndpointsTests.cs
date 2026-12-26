using System.Net;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>F4-0319: the support asks an archived month back through the Control Tower: the permission of the platform, the scope, the reason, both trails, and the same register the owner's request writes. Same fixture as the organizations tests.</summary>
public sealed partial class OrganizacoesDoControlEndpointsTests
{
    private async Task<List<string>> ComoDonaAsync(Guid organizacao, string sql)
    {
        await using var source = NpgsqlDataSource.Create(db.OwnerConnection);
        await using var connection = await source.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var contexto = new NpgsqlCommand("SELECT set_config('app.organizacao_id', @o, true)", connection, transaction))
        {
            contexto.Parameters.AddWithValue("o", organizacao.ToString());
            await contexto.ExecuteNonQueryAsync();
        }

        var linhas = new List<string>();
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                linhas.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
            }
        }

        await transaction.CommitAsync();
        return linhas;
    }

    [Fact]
    public async Task The_support_request_of_an_archived_month_needs_the_platform_permission_a_reason_and_an_archived_month_and_leaves_both_trails()
    {
        var (_, super) = await SuperAsync();
        var (_, suporte) = await AdministradorAsync("suporte");
        var (criada, _, _) = await CriarOrganizacaoAsync(super);
        var org = criada.OrganizacaoId;
        var rota = $"/control/api/organizacoes/{org}/arquivos/restauracoes";
        var corpo = new { mes = "2026-01", motivo = "Fiscalizacao pediu o mes" };

        // No month archived yet: refused, nothing written.
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarAsync(HttpMethod.Post, rota, super, corpo)).StatusCode);
        _ = await ComoDonaAsync(org, "INSERT INTO arquivamentos (organizacao_id, categoria, mes, estado, arquivos, exportado_em, apagado_em) VALUES (current_setting('app.organizacao_id')::uuid, 'vendas', '2026-01-01', 'apagado', '[]'::jsonb, now(), now()) RETURNING 1");

        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(HttpMethod.Post, rota, null, corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(HttpMethod.Post, rota, suporte, corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(HttpMethod.Post, rota, super, new { mes = "2026-01", motivo = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(HttpMethod.Post, rota, super, new { mes = "janeiro", motivo = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarAsync(HttpMethod.Post, $"/control/api/organizacoes/{Guid.NewGuid()}/arquivos/restauracoes", super, corpo)).StatusCode);
        Assert.Equal(["0"], await ComoDonaAsync(org, "SELECT count(*) FROM restauracoes_arquivo"));

        // Allowed: one request (a repeat is the same request), the organization trail names the origin and the platform trail the reason.
        Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(HttpMethod.Post, rota, super, corpo)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(HttpMethod.Post, rota, super, corpo)).StatusCode);
        Assert.Equal(["pedida|suporte"], await ComoDonaAsync(org, "SELECT estado || '|' || origem FROM restauracoes_arquivo WHERE mes = '2026-01-01'"));
        Assert.Equal(["1"], await ComoDonaAsync(org, "SELECT count(*) FROM auditoria_registros WHERE acao = 'arquivamento:restauracao-pedida'"));
        Assert.Equal(["Fiscalizacao pediu o mes"], await ConsultarAsync(db.OwnerConnection, "SELECT (depois::jsonb)->>'motivo' FROM plataforma_auditoria WHERE acao = 'arquivo:restauracao-pedir' AND objeto_id = @o", ("o", org.ToString("D"))));
    }
}
