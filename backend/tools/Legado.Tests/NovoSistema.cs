using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Isolation.Tests;
using Flow4Tech.Kernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Flow4Tech.Legado.Tests;

/// <summary>
/// The new system as it runs: a migrated PostgreSQL, the real API in process (the API's entry point is internal, so it is reached by reflection like the volume tool does) and an owner session. The sheets are
/// sent exactly as a person would send them, through the product's own importer routes.
/// </summary>
internal sealed class NovoSistema : IAsyncDisposable
{
    private readonly object _fabrica;
    private readonly HttpClient _cliente;

    public static readonly Guid Organizacao = Guid.Parse("0197c000-0000-7000-8000-00000000000a");
    public static readonly Guid Unidade = Guid.Parse("0197c000-0000-7000-8000-0000000000a1");
    private static readonly Guid Dono = Guid.Parse("0197c000-0000-7000-8000-0000000000d1");

    private NovoSistema(TestDatabase banco, object fabrica, HttpClient cliente, string token)
    {
        Banco = banco;
        _fabrica = fabrica;
        _cliente = cliente;
        _cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public TestDatabase Banco { get; }

    public string UrlDoApp => Banco.AppConnectionString;

    public static async Task<NovoSistema> CriarAsync(PostgresFixture postgres)
    {
        ArgumentNullException.ThrowIfNull(postgres);
        var banco = await postgres.CreateDatabaseAsync();
        await using (var fonte = NpgsqlDataSource.Create(banco.OwnerConnectionString))
        {
            await using var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(Organizacao, Unidade));
            await Executar(tx, "INSERT INTO organizacoes (id, nome) VALUES (@o, 'Matchpoint (novo)')", ("o", Organizacao));
            await Executar(tx, "INSERT INTO unidades (id, organizacao_id, nome) VALUES (@u, @o, 'Centro')", ("u", Unidade), ("o", Organizacao));
            await Executar(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, email, dono, criada_em) VALUES (@i, @o, 'email', 'Dono', 'dono@novo.test', true, now())", ("i", Dono), ("o", Organizacao));
            await Executar(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @i, @u)", ("o", Organizacao), ("i", Dono), ("u", Unidade));
            await tx.CommitAsync();
        }

        if (Environment.GetEnvironmentVariable("PORT") is null && Environment.GetEnvironmentVariable("ASPNETCORE_URLS") is null)
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_URLS", "http://127.0.0.1:0");
        }

        var programa = Assembly.Load("Flow4Tech.Api").GetType("Program", throwOnError: true)!;
        var tipoDaFabrica = typeof(WebApplicationFactory<>).MakeGenericType(programa);
        var baseDaFabrica = Activator.CreateInstance(tipoDaFabrica)!;
        var configurar = (Action<IWebHostBuilder>)(builder =>
        {
            _ = builder.UseEnvironment("Testing");
            _ = builder.UseContentRoot(Path.GetDirectoryName(programa.Assembly.Location)!);
            _ = builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = banco.AppConnectionString,
                    ["Flow4Tech:Tokens:AppKey"] = "legado-teste-chave-nao-usar-em-producao-0123456789",
                    ["Flow4Tech:Identidade:TempoMinimoDeLoginMs"] = "0",
                }));
        });
        var fabrica = tipoDaFabrica.GetMethod("WithWebHostBuilder", [typeof(Action<IWebHostBuilder>)])!.Invoke(baseDaFabrica, [configurar])!;
        var cliente = (HttpClient)tipoDaFabrica.GetMethod("CreateClient", Type.EmptyTypes)!.Invoke(fabrica, null)!;
        var servicos = (IServiceProvider)tipoDaFabrica.GetProperty("Services")!.GetValue(fabrica)!;
        var versao = await EscalarAsync(banco, $"SELECT versao_credencial FROM contas WHERE id = '{Dono:D}'");
        var sessao = await servicos.GetRequiredService<Sessoes>().IniciarAsync(Dono, Organizacao, (int)versao, false, new ClienteDaSessao("127.0.0.1", "testes"));
        return new NovoSistema(banco, fabrica, cliente, sessao.AccessToken);
    }

    public async ValueTask DisposeAsync()
    {
        _cliente.Dispose();
        await ((IAsyncDisposable)_fabrica).DisposeAsync();
    }

    /// <summary>Sends one sheet to the import route of the product and answers the status code and the body. The preview route is called first and must accept the sheet.</summary>
    public async Task<(HttpStatusCode Status, string Corpo)> ImportarAsync(string rota, string csv, bool comId)
    {
        ArgumentNullException.ThrowIfNull(csv);
        var conteudo = Convert.ToBase64String(new UTF8Encoding(false).GetBytes(csv));
        object corpo = comId ? new { importacaoId = Guid.NewGuid(), formato = "csv", conteudoBase64 = conteudo } : new { formato = "csv", conteudoBase64 = conteudo };
        using (var previa = await _cliente.PostAsJsonAsync(new Uri(rota + "/previa", UriKind.Relative), new { formato = "csv", conteudoBase64 = conteudo }))
        {
            var texto = await previa.Content.ReadAsStringAsync();
            Assert.True(previa.StatusCode == HttpStatusCode.OK && !texto.Contains("\"valida\":false", StringComparison.Ordinal), $"prévia de {rota}: {(int)previa.StatusCode} {texto}");
        }

        using var resposta = await _cliente.PostAsJsonAsync(new Uri(rota, UriKind.Relative), corpo);
        return (resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
    }

    /// <summary>What a person does in the Equipe screen: a collaborator with a linked account, named as the staff list says.</summary>
    public async Task CriarColaboradorAsync(string nome)
    {
        var conta = Guid.NewGuid();
        await using (var fonte = NpgsqlDataSource.Create(Banco.OwnerConnectionString))
        {
            await using var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(Organizacao, Unidade));
            await Executar(tx, "INSERT INTO contas (id, organizacao_id, tipo, nome, usuario, criada_em) VALUES (@i, @o, 'operacional', @n, @s, now())", ("i", conta), ("o", Organizacao), ("n", nome), ("s", "u" + conta.ToString("N")));
            await Executar(tx, "INSERT INTO usuario_unidades (organizacao_id, usuario_id, unidade_id) VALUES (@o, @i, @u)", ("o", Organizacao), ("i", conta), ("u", Unidade));
            await tx.CommitAsync();
        }

        using var resposta = await _cliente.PostAsJsonAsync(new Uri("/equipe/colaboradores", UriKind.Relative), new { nome, funcao = "garcom", usuarioId = conta, unidadeIds = new[] { Unidade } });
        Assert.True(resposta.StatusCode == HttpStatusCode.Created, $"colaborador {nome}: {(int)resposta.StatusCode} {await resposta.Content.ReadAsStringAsync()}");
    }

    public async Task<long> ContarAsync(string tabela)
    {
        await using var fonte = NpgsqlDataSource.Create(Banco.AppConnectionString);
        await using var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(Organizacao, Unidade));
        await using var comando = Sql.Comando(tx.Connection, $"SELECT count(*) FROM {tabela}", tx.Transaction);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A change made behind the product's back (what a planted divergence is): through the owner credential, inside the organization's context.</summary>
    public async Task AlterarPorForaAsync(string sql)
    {
        await using var fonte = NpgsqlDataSource.Create(Banco.OwnerConnectionString);
        await using var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(Organizacao, Unidade));
        await using var comando = Sql.Comando(tx.Connection, sql, tx.Transaction);
        _ = await comando.ExecuteNonQueryAsync();
        await tx.CommitAsync();
    }

    private static async Task Executar(TenantTransaction tx, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = Sql.Comando(tx.Connection, sql, tx.Transaction);
        foreach (var (nome, valor) in parametros)
        {
            _ = comando.Parameters.AddWithValue(nome, valor);
        }

        _ = await comando.ExecuteNonQueryAsync();
    }

    private static async Task<long> EscalarAsync(TestDatabase banco, string sql)
    {
        await using var fonte = NpgsqlDataSource.Create(banco.OwnerConnectionString);
        await using var tx = await new TenantDatabase(fonte).BeginAsync(new OrganizationContext(Organizacao, Unidade));
        await using var comando = Sql.Comando(tx.Connection, sql, tx.Transaction);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
