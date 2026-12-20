namespace Flow4Tech.Plataforma.Domain;

/// <summary>
/// The login lock of the Control Tower (S13): after <see cref="Limite"/> wrong attempts for the same e-mail typed (known or not) the next one is refused until <see cref="Bloqueio"/> passes. The key is
/// the TYPED identifier, so an unknown e-mail is held exactly like a real one and the lock tells nothing about who exists. State is in process memory (like the application's limiter): it is lost on
/// restart, and bounded, so typing random names cannot exhaust the memory. Thread safe.
/// </summary>
public sealed class TentativasDeLogin(int limite, TimeSpan bloqueio, TimeSpan janela, int maximoDeChaves = 10_000)
{
    private readonly Dictionary<string, Registro> _registros = new(StringComparer.Ordinal);
    private readonly Lock _trava = new();

    public int Limite { get; } = limite > 0 ? limite : throw new ArgumentOutOfRangeException(nameof(limite));

    public TimeSpan Bloqueio { get; } = bloqueio > TimeSpan.Zero ? bloqueio : throw new ArgumentOutOfRangeException(nameof(bloqueio));

    /// <summary>True when an attempt for <paramref name="chave"/> is refused right now (before any lookup or hashing).</summary>
    public bool Bloqueada(string chave, DateTimeOffset agora)
    {
        lock (_trava)
        {
            return _registros.TryGetValue(chave, out var registro) && registro.BloqueadaAte > agora;
        }
    }

    /// <summary>Counts a wrong attempt; the <see cref="Limite"/>-th one in the window starts the lock.</summary>
    public void RegistrarFalha(string chave, DateTimeOffset agora)
    {
        lock (_trava)
        {
            if (!_registros.TryGetValue(chave, out var registro) || agora - registro.UltimaFalha > janela)
            {
                if (_registros.Count >= maximoDeChaves)
                {
                    foreach (var vencida in _registros.Where(r => r.Value.BloqueadaAte <= agora && agora - r.Value.UltimaFalha > janela).Select(r => r.Key).ToList())
                    {
                        _registros.Remove(vencida);
                    }

                    if (_registros.Count >= maximoDeChaves)
                    {
                        return;
                    }
                }

                registro = new Registro(0, DateTimeOffset.MinValue, agora);
            }

            var falhas = registro.Falhas + 1;
            _registros[chave] = new Registro(falhas, falhas >= Limite ? agora + Bloqueio : registro.BloqueadaAte, agora);
        }
    }

    /// <summary>The right password clears the failures of that e-mail.</summary>
    public void RegistrarSucesso(string chave)
    {
        lock (_trava)
        {
            _registros.Remove(chave);
        }
    }

    private readonly record struct Registro(int Falhas, DateTimeOffset BloqueadaAte, DateTimeOffset UltimaFalha);
}
