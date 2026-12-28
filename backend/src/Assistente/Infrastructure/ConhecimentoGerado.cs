using System.Text.Json;
using Flow4Tech.Assistente.Application;

namespace Flow4Tech.Assistente.Infrastructure;

/// <summary>
/// Reads <c>conhecimento.gerado.json</c>, shipped inside this assembly: the screens of the app and the team's guides. The file is generated from their only sources (<c>shell/abas.ts</c> and <c>docs/guias</c>) by
/// <c>conhecimento-do-assistente.test.ts</c> of the app, which fails in CI when the copy is behind.
/// </summary>
internal static class ConhecimentoGerado
{
    public static ConhecimentoDoSistema Ler()
    {
        using var arquivo = typeof(ConhecimentoGerado).Assembly.GetManifestResourceStream("conhecimento.gerado.json") ?? throw new InvalidOperationException("conhecimento.gerado.json is not in the assembly.");
        return JsonSerializer.Deserialize<ConhecimentoDoSistema>(arquivo, JsonSerializerOptions.Web) ?? throw new InvalidOperationException("conhecimento.gerado.json is empty.");
    }
}
