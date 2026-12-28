using System.Net;
using System.Net.Http.Json;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Infrastructure;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Tests;

/// <summary>
/// F4-0382: a versioned write of a comanda is accepted only against the version THIS request read. The row lock compares the stored version with the one the client sent, so a request sent with the NEXT
/// version that reached the lock right after a concurrent write committed used to pass the comparison and go on with what it had read before the lock (a comanda closed with consumption and no payment). Each test lets another write commit
/// between the request's reads and its lock, sends the request with the next version and expects it refused, with nothing written.
/// </summary>
public sealed partial class ComandasEndpointsTests
{
    /// <summary>
    /// Runs <paramref name="chamada"/> against a host whose store lets another write of the comanda commit (its version advances) after the request read the comanda and right before it takes the row
    /// lock. Returns what the call answered.
    /// </summary>
    private async Task<(HttpStatusCode Status, string? Codigo)> ComOutraEscritaAntesDaTravaAsync(Guid comanda, Func<HttpClient, Task<HttpResponseMessage>> chamada)
    {
        async Task OutraEscritaAsync()
        {
            await using var source = NpgsqlDataSource.Create(_appConnection);
            await using var tx = await new TenantDatabase(source).BeginAsync(new OrganizationContext(OrgA, UnitA));
            await Exec(tx, $"UPDATE comandas SET versao = versao + 1 WHERE id = '{comanda:D}'");
            await tx.CommitAsync();
        }

        await using var api = new Api(_appConnection, configure: services =>
        {
            services.Remove(services.Single(d => d.ServiceType == typeof(IComandasStore)));
            services.AddSingleton(p => ComandasComEscritaAntesDaTrava.Criar(ActivatorUtilities.CreateInstance<PostgresComandasStore>(p), OutraEscritaAsync));
        });
        using var client = api.CreateClient();
        using var resposta = await chamada(client);
        var codigo = resposta.IsSuccessStatusCode ? null : (await resposta.Content.ReadFromJsonAsync<Erro>())?.Codigo;
        return (resposta.StatusCode, codigo);
    }

    private async Task<(string Estado, int Versao)> EstadoEVersaoAsync(Guid comanda) =>
        (await QueryAsync(OrgA, UnitA, $"SELECT estado, versao FROM comandas WHERE id = '{comanda:D}'", r => (r.GetString(0), r.GetInt32(1)))).Single();

    [Fact]
    public async Task A_close_sent_with_the_next_version_does_not_close_over_a_write_it_did_not_read()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var vazia = await OpenAsync(client, t.Garcom);

        var resposta = await ComOutraEscritaAntesDaTravaAsync(vazia.Id, outro => CloseAsync(outro, t.Dono, vazia.Id, vazia.Versao + 1));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(("aberta", vazia.Versao), await EstadoEVersaoAsync(vazia.Id));
    }

    [Fact]
    public async Task A_receipt_sent_with_the_next_version_is_refused_and_records_no_payment()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        await OpenShiftAsync(client, t.Dono, 0);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 1, "VLREC");

        var resposta = await ComOutraEscritaAntesDaTravaAsync(comanda, outro => PayAsync(outro, t.Dono, comanda, 1000, versao + 1));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(("aberta", versao), await EstadoEVersaoAsync(comanda));
        Assert.Equal(0L, await CountAsync($"pagamentos WHERE comanda_id = '{comanda:D}'"));
    }

    [Fact]
    public async Task A_launch_sent_with_the_next_version_is_refused_and_adds_no_item()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (comanda, versao, produto) = await ComandaWithConsumoAsync(client, t, 1000, 1, "VLLAN");

        var resposta = await ComOutraEscritaAntesDaTravaAsync(comanda, outro => LaunchAsync(outro, t.Garcom, comanda, versao + 1, produto.Id));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(("aberta", versao), await EstadoEVersaoAsync(comanda));
        Assert.Equal(1L, await CountAsync($"itens_comanda WHERE comanda_id = '{comanda:D}'"));
    }

    [Fact]
    public async Task An_item_cancellation_sent_with_the_next_version_is_refused_and_the_item_stays()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 1, "VLCAN");
        var item = (await ItemsAsync(client, t.Garcom, comanda)).Itens.Single();

        var resposta = await ComOutraEscritaAntesDaTravaAsync(comanda, outro => CancelAsync(outro, t.Dono, comanda, item.Id, versao + 1, "cliente-desistiu"));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(("aberta", versao), await EstadoEVersaoAsync(comanda));
        Assert.Equal(1L, await CountAsync($"itens_comanda WHERE comanda_id = '{comanda:D}' AND estado = 'lancado'"));
    }

    [Fact]
    public async Task A_discount_sent_with_the_next_version_is_refused_and_records_no_discount()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 1, "VLDES");

        var resposta = await ComOutraEscritaAntesDaTravaAsync(comanda, outro => PercentAsync(outro, t.Dono, comanda, versao + 1, 10m));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(("aberta", versao), await EstadoEVersaoAsync(comanda));
        Assert.Equal(0L, await CountAsync($"descontos_comanda WHERE comanda_id = '{comanda:D}'"));
    }

    [Fact]
    public async Task A_cancellation_of_the_comanda_sent_with_the_next_version_is_refused_and_the_comanda_stays_open()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var (comanda, versao, _) = await ComandaWithConsumoAsync(client, t, 1000, 1, "VLCCO");

        var resposta = await ComOutraEscritaAntesDaTravaAsync(comanda, outro => CancelComandaAsync(outro, t.Dono, comanda, versao + 1));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(("aberta", versao), await EstadoEVersaoAsync(comanda));
    }

    [Fact]
    public async Task A_rename_sent_with_the_next_version_is_refused_and_the_name_stays()
    {
        await using var api = new Api(_appConnection);
        using var client = api.CreateClient();
        var t = await SeedAsync(api);
        var comanda = await OpenAsync(client, t.Garcom);

        var resposta = await ComOutraEscritaAntesDaTravaAsync(comanda.Id, outro => RenameAsync(outro, t.Dono, comanda.Id, comanda.Versao + 1, "Outro nome"));

        Assert.Equal((HttpStatusCode.Conflict, "versao-desatualizada"), resposta);
        Assert.Equal(comanda.Identificacao, (await QueryAsync(OrgA, UnitA, $"SELECT identificacao FROM comandas WHERE id = '{comanda.Id:D}'", r => r.GetString(0))).Single());
    }
}
