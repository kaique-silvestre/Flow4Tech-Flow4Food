using System.Net;

namespace Flow4Tech.Plataforma.Domain;

/// <summary>
/// The allow list of addresses of the Control Tower: single addresses (<c>203.0.113.7</c>, <c>::1</c>) and ranges (<c>10.0.0.0/8</c>). An entry that does not parse is a configuration error that stops the
/// host (it must not silently open or close the door). An EMPTY list allows nobody (deny by default) and an unknown address (null) is never allowed.
/// </summary>
public sealed class ListaDeIps
{
    private readonly List<(IPAddress Rede, int Prefixo)> _entradas = [];

    public ListaDeIps(IEnumerable<string> entradas)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        foreach (var texto in entradas.Select(e => e.Trim()).Where(e => e.Length > 0))
        {
            var partes = texto.Split('/', 2);
            if (!IPAddress.TryParse(partes[0], out var rede))
            {
                throw new FormatException("An address of the Control Tower allow list is not valid.");
            }

            var maximo = rede.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
            var prefixo = maximo;
            if (partes.Length == 2 && (!int.TryParse(partes[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out prefixo) || prefixo > maximo))
            {
                throw new FormatException("A range of the Control Tower allow list is not valid.");
            }

            _entradas.Add((Normalizar(rede), prefixo));
        }
    }

    public int Quantidade => _entradas.Count;

    public bool Permite(IPAddress? endereco)
    {
        if (endereco is null)
        {
            return false;
        }

        var bytes = Normalizar(endereco).GetAddressBytes();
        foreach (var (rede, prefixo) in _entradas)
        {
            var alvo = rede.GetAddressBytes();
            if (alvo.Length == bytes.Length && Combina(bytes, alvo, prefixo))
            {
                return true;
            }
        }

        return false;
    }

    private static IPAddress Normalizar(IPAddress endereco) => endereco.IsIPv4MappedToIPv6 ? endereco.MapToIPv4() : endereco;

    private static bool Combina(byte[] endereco, byte[] rede, int prefixo)
    {
        var inteiros = prefixo / 8;
        for (var i = 0; i < inteiros; i++)
        {
            if (endereco[i] != rede[i])
            {
                return false;
            }
        }

        var resto = prefixo % 8;
        if (resto == 0)
        {
            return true;
        }

        var mascara = (byte)(0xFF << (8 - resto));
        return (endereco[inteiros] & mascara) == (rede[inteiros] & mascara);
    }
}
