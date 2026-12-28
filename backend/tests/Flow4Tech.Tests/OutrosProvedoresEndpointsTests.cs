using System.Net;
using System.Text.Json;

namespace Flow4Tech.Tests;

/// <summary>F4-0378 through the real routes: the key of OpenAI and of Google saved, used and never seen again, and a conversation that goes on after the house changes its provider.</summary>
public sealed partial class AssistenteEndpointsTests
{
    [Theory]
    [InlineData("openai", "OpenAI")]
    [InlineData("google", "Google")]
    public async Task With_another_provider_the_key_is_saved_and_the_conversation_begun_before_goes_on(string id, string nome)
    {
        await using var api = Host();
        using var dono = await ClienteAsync(api, DonoA, OrgA, UnitA);
        await SalvaAsync(dono, Chave);
        Responder(Fala("Resposta antiga."));
        var conversa = Guid.Parse(Campo((await PerguntarAsync(dono, null, "primeira"))[0], "conversaId")!);

        var fala = FalaDoProvedor.De(id);
        var passos = new Queue<string[]>([fala.PedeTela("Vou te levar."), fala.Fala("Pronto.")]);
        var chaves = new List<string?>();
        _provedor.Roteiro = async r =>
        {
            chaves.Add(fala.ChaveEm(r));
            Assert.Equal(fala.Host, r.RequestUri!.Host);
            var corpo = r.Content is null ? "" : await r.Content.ReadAsStringAsync();
            return corpo.Contains("Guia do caixa", StringComparison.Ordinal)
                ? Sse(passos.Dequeue())
                : ProvedorSimulado.Json(HttpStatusCode.OK, r.Method == HttpMethod.Get ? fala.Modelos() : new { ok = true });
        };

        // Another company, another notice, with its own name in it.
        Assert.Contains(nome, (await LerAsync(dono)).Provedores.Single(p => p.Id == id).Aviso[0], StringComparison.Ordinal);
        await RecusaAsync(HttpStatusCode.Conflict, "aceite-necessario", await SalvarAsync(dono, OutraChave, provedor: id, modelo: fala.Modelo, aviso: null));
        using (var salva = await SalvarAsync(dono, OutraChave, provedor: id, modelo: fala.Modelo))
        {
            Assert.Equal(HttpStatusCode.NoContent, salva.StatusCode);
        }

        var atual = (await LerAsync(dono)).DaOrganizacao!;
        Assert.Equal((id, "5678", fala.Modelo), (atual.Provedor, atual.Final, atual.Modelo));

        var eventos = await PerguntarAsync(dono, conversa, "segunda");
        Assert.Equal(["inicio", "texto", "tela", "texto", "fim"], eventos.Where(e => e.Nome.Length > 0).Select(e => e.Nome));
        Assert.Equal("Vou te levar.\n\nPronto.", Texto(eventos));
        Assert.Equal(["Resposta antiga.", "Vou te levar.\n\nPronto."], (await ConversaAsync(dono, conversa)).Trocas.Select(t => t.Resposta));
        Assert.Equal((2, 15L + (2 * 150)), ((await ConsumoAsync(dono)).Mensagens, (await ConsumoAsync(dono)).Tokens)); // what each of the two said it used
        var enviado = JsonDocument.Parse(_provedor.Pedidos.Last().Corpo).RootElement.GetRawText();
        Assert.Contains("Resposta antiga.", enviado, StringComparison.Ordinal);

        Assert.All(chaves, c => Assert.Equal(OutraChave, c));
        Assert.DoesNotContain(OutraChave, _registro.Tudo + string.Concat(_provedor.Pedidos.Select(p => p.Endereco + p.Corpo)), StringComparison.Ordinal);
    }
}
