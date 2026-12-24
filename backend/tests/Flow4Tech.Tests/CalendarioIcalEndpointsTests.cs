using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0312: the read-only iCal address through the real routes against PostgreSQL: generated once, hashed, audited, revoked and regenerated; the public feed answers the same empty 404 for a wrong,
/// revoked, deactivated and suspended case; permissions are read again on each access; no value, description or client name leaves; the rate limit; another organization sees nothing of it.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    // The feed window is today -30/+180 days, so the items sit a few days ahead of the real clock.
    private static readonly DateOnly IcalDia = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5);

    private sealed record IcalStatusBody(bool Existe, DateTimeOffset? CriadaEm);

    private sealed record IcalNovaBody(Guid Id, string Caminho, DateTimeOffset CriadaEm);

    private async Task ExecOwnerAsync(Guid org, string sql)
    {
        await using var connection = new NpgsqlConnection(_ownerConnection);
        await connection.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using (var context = new NpgsqlCommand("SELECT set_config('app.organizacao_id', @o, true)", connection, tx))
        {
            context.Parameters.AddWithValue("o", org.ToString("D"));
            _ = await context.ExecuteScalarAsync();
        }

        await using (var command = new NpgsqlCommand(sql, connection, tx))
        {
            _ = await command.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
    }

    private static async Task<IcalNovaBody> IcalGerarAsync(HttpClient client, string token)
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/calendario/ical", token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IcalNovaBody>())!;
    }

    private static async Task<(HttpStatusCode Status, string Corpo, string? Tipo)> IcalFeedAsync(HttpClient client, string caminho)
    {
        using var response = await SendAsync(client, HttpMethod.Get, caminho, null);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_ical_address_is_hashed_audited_revocable_and_the_feed_hides_what_the_person_may_no_longer_see()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var perfis = api.Services.GetRequiredService<GestaoDePerfis>();
        var dono = new FakeRequest(DonoA, new Flow4Tech.Kernel.OrganizationContext(OrgA, UnitA));
        var exporta = await perfis.CriarAsync(dono, "Agenda ical", [new RegraDeAcesso(RuleEffect.Allow, "calendario:ver"), new RegraDeAcesso(RuleEffect.Allow, "calendario:exportar-ical"), new RegraDeAcesso(RuleEffect.Allow, "calendario:ver-de-outros")]);
        Assert.Equal(ResultadoGestao.Ok, await perfis.AtribuirAsync(dono, Mudo, exporta.Id!.Value));
        var tokenMudo = await MintAsync(api, Mudo, OrgA);

        // Without the permission the person cannot make an address (403), and the status says there is none.
        using (var negado = await SendAsync(client, HttpMethod.Post, "/calendario/ical", t.Garcom))
        {
            Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
        }

        using (var sem = await SendAsync(client, HttpMethod.Get, "/calendario/ical", tokenMudo))
        {
            Assert.False((await sem.Content.ReadFromJsonAsync<IcalStatusBody>())!.Existe);
        }

        // Items: a house event with a description that must stay out, a weekly series, and the owner's personal item.
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Show; samba, ao vivo", descricao = "Cliente Joao pagou R$ 500,00", data = IcalDia, horaInicio = "20:00", horaFim = "22:00", daOrganizacao = true, visibilidade = "organizacao" });
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Reuniao semanal", data = IcalDia, diaInteiro = true, daOrganizacao = true, visibilidade = "organizacao", recorrencia = new { frequencia = "semanal", intervalo = 1, ocorrencias = 3 } });
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Segredo do dono", data = IcalDia, diaInteiro = true, visibilidade = "pessoal" });

        var nova = await IcalGerarAsync(client, tokenMudo);
        Assert.StartsWith("/calendario/ical/", nova.Caminho, StringComparison.Ordinal);
        var tokenIcal = nova.Caminho["/calendario/ical/".Length..];
        Assert.Equal(43, tokenIcal.Length);
        using (var status = await SendAsync(client, HttpMethod.Get, "/calendario/ical", tokenMudo))
        {
            Assert.True((await status.Content.ReadFromJsonAsync<IcalStatusBody>())!.Existe);
        }

        // Only the hash is stored (never the token), and the registry names the organization for the public lookup.
        Assert.Equal(1, await CountAsync("calendario_assinaturas WHERE length(token_hash) = 32 AND revogado_em IS NULL"));
        Assert.Equal(0, await CountAsync($"calendario_assinaturas WHERE encode(token_hash, 'base64') = '{tokenIcal}'"));
        Assert.Equal(1, await CountAsync($"auditoria_registros WHERE acao = 'calendario:gerar-assinatura-ical' AND objeto_id = '{nova.Id:D}'"));

        // The feed needs no session: iCalendar text, the series expanded, no description.
        var feed = await IcalFeedAsync(client, nova.Caminho);
        Assert.Equal((HttpStatusCode.OK, "text/calendar"), (feed.Status, feed.Tipo));
        Assert.StartsWith("BEGIN:VCALENDAR\r\n", feed.Corpo, StringComparison.Ordinal);
        Assert.Equal(1 + 3 + 1, feed.Corpo.Split("BEGIN:VEVENT").Length - 1);
        Assert.Contains("SUMMARY:Show\\; samba\\, ao vivo", feed.Corpo, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Segredo do dono", feed.Corpo, StringComparison.Ordinal);
        Assert.DoesNotContain("Joao", feed.Corpo, StringComparison.Ordinal);
        Assert.DoesNotContain("500", feed.Corpo, StringComparison.Ordinal);

        // A permission removed disappears from the very next access: without ver-de-outros the owner's personal item is gone.
        Assert.Equal(ResultadoGestao.Ok, await perfis.DefinirOverridesAsync(dono, Mudo, [new RegraDeAcesso(RuleEffect.Deny, "calendario:ver-de-outros")]));
        var semOutros = await IcalFeedAsync(client, nova.Caminho);
        Assert.Equal(HttpStatusCode.OK, semOutros.Status);
        Assert.DoesNotContain("Segredo do dono", semOutros.Corpo, StringComparison.Ordinal);
        Assert.Contains("Reuniao semanal", semOutros.Corpo, StringComparison.Ordinal);

        // Without the permission to export the answer is the generic refusal.
        Assert.Equal(ResultadoGestao.Ok, await perfis.DefinirOverridesAsync(dono, Mudo, [new RegraDeAcesso(RuleEffect.Deny, "calendario:exportar-ical")]));
        var generico = await IcalFeedAsync(client, nova.Caminho);
        Assert.Equal((HttpStatusCode.NotFound, ""), (generico.Status, generico.Corpo));
        Assert.Equal(ResultadoGestao.Ok, await perfis.DefinirOverridesAsync(dono, Mudo, []));
        Assert.Equal(HttpStatusCode.OK, (await IcalFeedAsync(client, nova.Caminho)).Status);

        // Wrong, malformed and too long tokens: the same answer.
        foreach (var errado in new[] { "/calendario/ical/" + new string('A', 43), "/calendario/ical/x", "/calendario/ical/" + new string('B', 500) })
        {
            Assert.Equal((generico.Status, generico.Corpo), ((await IcalFeedAsync(client, errado)).Status, (await IcalFeedAsync(client, errado)).Corpo));
        }

        // Regenerating revokes the old address; revoking cuts the new one; both audited.
        tokenMudo = await MintAsync(api, Mudo, OrgA); // changing a person's rules ends their sessions
        var segunda = await IcalGerarAsync(client, tokenMudo);
        Assert.Equal(generico, await IcalFeedAsync(client, nova.Caminho));
        Assert.Equal(HttpStatusCode.OK, (await IcalFeedAsync(client, segunda.Caminho)).Status);
        using (var revoga = await SendAsync(client, HttpMethod.Delete, "/calendario/ical", tokenMudo))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoga.StatusCode);
        }

        using (var denovo = await SendAsync(client, HttpMethod.Delete, "/calendario/ical", tokenMudo))
        {
            Assert.Equal(HttpStatusCode.NotFound, denovo.StatusCode);
        }

        Assert.Equal(generico, await IcalFeedAsync(client, segunda.Caminho));
        Assert.Equal(2, await CountAsync("auditoria_registros WHERE acao = 'calendario:revogar-assinatura-ical'"));

        // Deactivated account and suspended organization: the same generic answer.
        var terceira = await IcalGerarAsync(client, tokenMudo);
        Assert.Equal(HttpStatusCode.OK, (await IcalFeedAsync(client, terceira.Caminho)).Status);
        await ExecOwnerAsync(OrgA, $"UPDATE organizacoes SET suspensa_em = now(), suspensao_motivo = 'teste' WHERE id = '{OrgA:D}'");
        Assert.Equal(generico, await IcalFeedAsync(client, terceira.Caminho));
        await ExecOwnerAsync(OrgA, $"UPDATE organizacoes SET suspensa_em = NULL, suspensao_motivo = NULL WHERE id = '{OrgA:D}'");
        Assert.Equal(HttpStatusCode.OK, (await IcalFeedAsync(client, terceira.Caminho)).Status);
        await ExecOwnerAsync(OrgA, $"UPDATE contas SET ativa = false, desativada_em = now() WHERE id = '{Mudo:D}'");
        Assert.Equal(generico, await IcalFeedAsync(client, terceira.Caminho));
    }

    [Fact]
    public async Task The_feed_is_limited_per_token_and_an_address_never_shows_another_organization()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        _ = await CalItemAsync(client, t.Dono, new { tipo = "evento", titulo = "Da casa A", data = IcalDia, diaInteiro = true, daOrganizacao = true, visibilidade = "organizacao" });
        _ = await CalItemAsync(client, t.DonoB, new { tipo = "evento", titulo = "Da casa B", data = IcalDia, diaInteiro = true, daOrganizacao = true, visibilidade = "organizacao" });

        var a = await IcalGerarAsync(client, t.Dono);
        var b = await IcalGerarAsync(client, t.DonoB);
        var feedA = (await IcalFeedAsync(client, a.Caminho)).Corpo;
        var feedB = (await IcalFeedAsync(client, b.Caminho)).Corpo;
        Assert.True(feedA.Contains("Da casa A", StringComparison.Ordinal) && !feedA.Contains("Da casa B", StringComparison.Ordinal));
        Assert.True(feedB.Contains("Da casa B", StringComparison.Ordinal) && !feedB.Contains("Da casa A", StringComparison.Ordinal));

        // Two accesses were made above; the limit is per address, so the other one is untouched.
        for (var i = 0; i < Flow4Tech.Calendario.Application.AssinaturaIcal.AcessosPorHora - 1; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await IcalFeedAsync(client, a.Caminho)).Status);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await IcalFeedAsync(client, a.Caminho)).Status);
        Assert.Equal(HttpStatusCode.OK, (await IcalFeedAsync(client, b.Caminho)).Status);
    }
}
