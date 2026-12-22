using Flow4Tech.Identidade.Application;

namespace Flow4Tech.Api;

/// <summary>
/// The token issuer of the operator console (F4-0289): the console runs commands with its own database credential and never issues nor reads an access token, so it must start without the
/// signing keys of the API. Any use is a bug and fails loudly.
/// </summary>
internal sealed class EmissorDoConsoleDeOperacao : IEmissorDeTokens
{
    private const string Mensagem = "the operator console issues and reads no access token";

    public TimeSpan ValidadeDoAcesso => throw new InvalidOperationException(Mensagem);

    public string EmitirAcesso(RealmDeToken realm, ClaimsDeAcesso claims) => throw new InvalidOperationException(Mensagem);

    public ClaimsDeAcesso? ValidarAcesso(RealmDeToken realm, string token) => throw new InvalidOperationException(Mensagem);
}
