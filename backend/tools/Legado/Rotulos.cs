namespace Flow4Tech.Legado;

/// <summary>
/// What the files call each register. Real mode: the name as the old system has it. Anonymous mode: a label made only of the kind and the old numeric id ("Fornecedor 7"), the same in every file and in every
/// run, so the cycle can be repeated and the relations survive; no name, phone, e-mail, document or free text is ever derived from the real value, and the id mapping cannot undo it.
/// All decisions (valid, duplicated) are taken on the REAL values before labelling, so a rehearsal with anonymous data predicts the real run.
/// </summary>
internal sealed class Rotulos(bool anonimo)
{
    public bool Anonimo { get; } = anonimo;

    public string Categoria(long id, string? nome) => Anonimo ? $"Categoria {id}" : Real(id, nome);

    public string Produto(long id, string? nome) => Anonimo ? $"Produto {id}" : Real(id, nome);

    public string Insumo(long id, string? nome) => Anonimo ? $"Insumo {id}" : Real(id, nome);

    public string Fornecedor(long id, string? nome) => Anonimo ? $"Fornecedor {id}" : Real(id, nome);

    public string Metodo(long id, string? nome) => Anonimo ? $"Metodo {id}" : Real(id, nome);

    /// <summary>A person: <paramref name="pessoa"/> is "G7" (waiter 7) or "U3" (user 3), the same person in every file.</summary>
    public string Pessoa(string pessoa, string? nome) => Anonimo ? $"Pessoa {pessoa}" : Real(0, nome);

    public string Usuario(string pessoa, string? usuario) => Anonimo ? $"pessoa-{pessoa}" : usuario ?? string.Empty;

    /// <summary>A free-text or personal field (phone, e-mail, document, note, bar code, an unknown unit text): dropped in anonymous mode.</summary>
    public string? Livre(string? texto) => Anonimo ? null : texto;

    /// <summary>The number of a purchase note: kept as it is in real mode; in anonymous mode only its existence survives ("DOC-12").</summary>
    public string? Documento(long id, string? real) => Anonimo ? (string.IsNullOrWhiteSpace(real) ? null : $"DOC-{id}") : real;

    /// <summary>The payment method type as the closed list of the old system (dinheiro, credito, debito, pix, outro); any other text becomes "outro".</summary>
    public static string TipoDoMetodo(string? tipo) => Texto.Chave(tipo) switch
    {
        "DINHEIRO" => "dinheiro",
        "CREDITO" => "credito",
        "DEBITO" => "debito",
        "PIX" => "pix",
        _ => "outro",
    };

    public static string TipoDaCompra(string? tipo) => Texto.Chave(tipo) switch
    {
        "IMEDIATA" => "imediata",
        "AGENDADA" => "agendada",
        "A PRAZO" or "A_PRAZO" => "a_prazo",
        _ => "outro",
    };

    public static string StatusDaCompra(string? status) => Texto.Chave(status) switch
    {
        "RASCUNHO" => "rascunho",
        "CONFIRMADO" => "confirmado",
        "RECEBIDO" => "recebido",
        "PAGO" => "pago",
        "CANCELADO" => "cancelado",
        _ => "outro",
    };

    private static string Real(long id, string? nome) => string.IsNullOrWhiteSpace(nome) ? $"(sem nome, id {id})" : nome.Trim();
}
