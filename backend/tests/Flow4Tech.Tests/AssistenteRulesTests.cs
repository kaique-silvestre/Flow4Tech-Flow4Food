using System.Security.Cryptography;
using Flow4Tech.Assistente.Domain;
using Flow4Tech.Assistente.Infrastructure;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Flow4Tech.Tests;

/// <summary>F4-0372: the pure rules of the AI key and the vault that keeps it.</summary>
public sealed class AssistenteRulesTests
{
    private static readonly Guid Org = Guid.NewGuid();
    private static readonly Guid Unidade = Guid.NewGuid();

    private static CofreDeChaves Cofre() => new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    private static ChaveDeIa Chave(string provedor, int versao) => new(provedor, new byte[40], "wxyz", "m", "M", versao, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

    [Property]
    public bool A_key_that_is_read_can_always_travel_in_a_header(string? digitada) =>
        digitada is null || RegrasDaChave.Ler(digitada) is not { } chave || (chave.Length is >= RegrasDaChave.Minimo and <= RegrasDaChave.Maximo && chave.All(c => c is > ' ' and <= '~') && digitada.Contains(chave, StringComparison.Ordinal));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("curta")]
    [InlineData("chave-com espaco-no-meio-0123")]
    [InlineData("chave-com\r\nX-Outro: cabecalho-0123")]
    [InlineData("chave-com-acentuação-0123456789")]
    public void What_cannot_be_a_key_is_not_one(string? digitada) => Assert.Null(RegrasDaChave.Ler(digitada));

    [Fact]
    public void The_spaces_around_a_pasted_key_are_dropped_and_only_the_last_four_are_kept()
    {
        var chave = RegrasDaChave.Ler("  chave-de-teste-0123456789\n");
        Assert.Equal("chave-de-teste-0123456789", chave);
        Assert.Equal("6789", RegrasDaChave.Final(chave!));
        Assert.Null(RegrasDaChave.Ler(new string('a', RegrasDaChave.Maximo + 1)));
    }

    [Fact]
    public void The_unit_follows_the_organization_until_it_has_its_own_key_or_says_no()
    {
        var (casa, propria) = (Chave("p", 1), Chave("p", 1));
        var daOrganizacao = new ConfiguracaoDeIa(null, casa);
        Assert.Null(RegrasDaChave.Efetiva(null, null));
        Assert.Same(casa, RegrasDaChave.Efetiva(daOrganizacao, null));
        Assert.Same(propria, RegrasDaChave.Efetiva(daOrganizacao, new ConfiguracaoDeIa(Unidade, propria)));
        Assert.Same(propria, RegrasDaChave.Efetiva(null, new ConfiguracaoDeIa(Unidade, propria)));
        Assert.Null(RegrasDaChave.Efetiva(daOrganizacao, new ConfiguracaoDeIa(Unidade, null)));
    }

    [Property]
    public bool The_notice_holds_only_for_the_same_provider_and_a_text_not_older_than_the_one_in_force(bool mesmo, PositiveInt aceita, PositiveInt vigente)
    {
        ArgumentNullException.ThrowIfNull(aceita);
        ArgumentNullException.ThrowIfNull(vigente);
        return RegrasDaChave.PrecisaAceitar(Chave("a", aceita.Get), mesmo ? "a" : "b", vigente.Get) == (!mesmo || aceita.Get < vigente.Get);
    }

    [Fact]
    public void Without_a_key_the_notice_is_always_asked() => Assert.True(RegrasDaChave.PrecisaAceitar(null, "a", 1));

    /// <summary>The accepted version must keep meaning the text people read. Changed the text? Raise <see cref="AvisoDeEnvio.Versao"/> and this expectation together.</summary>
    [Fact]
    public void The_text_of_the_notice_is_the_one_of_its_version()
    {
        Assert.Equal(1, AvisoDeEnvio.Versao);
        Assert.Equal(
            [
                "Para responder, o assistente envia à Anthropic a pergunta e os dados da casa usados na resposta, como vendas, estoque e contas.",
                "Ele só usa o que a pessoa que pergunta já pode ver. O sistema não envia nome, telefone nem documento de clientes.",
                "A Anthropic trata esses dados pelas regras dela e cobra o uso direto na conta dona da chave.",
            ],
            AvisoDeEnvio.Texto("Anthropic"));
    }

    [Property]
    public bool The_vault_gives_back_what_it_kept_and_only_in_the_same_place(NonEmptyString chave, bool daUnidade)
    {
        ArgumentNullException.ThrowIfNull(chave);

        // A lone surrogate is not text and does not survive UTF-8; a key is ASCII anyway.
        var texto = new string([.. chave.Get.Where(c => !char.IsSurrogate(c))]) + "x";
        var cofre = Cofre();
        Guid? unidade = daUnidade ? Unidade : null;
        var guardada = cofre.Guardar(Org, unidade, texto);
        return cofre.Abrir(Org, unidade, guardada) == texto
            && cofre.Abrir(Guid.NewGuid(), unidade, guardada) is null
            && cofre.Abrir(Org, daUnidade ? null : Unidade, guardada) is null
            && Cofre().Abrir(Org, unidade, guardada) is null;
    }

    [Property]
    public bool A_single_changed_byte_does_not_open(NonNegativeInt onde, byte troca)
    {
        ArgumentNullException.ThrowIfNull(onde);
        var cofre = Cofre();
        var guardada = cofre.Guardar(Org, null, "chave-de-teste-0123456789");
        guardada[onde.Get % guardada.Length] ^= (byte)(troca | 1);
        return cofre.Abrir(Org, null, guardada) is null;
    }

    [Fact]
    public void The_same_key_kept_twice_looks_different()
    {
        var cofre = Cofre();
        Assert.NotEqual(cofre.Guardar(Org, null, "chave-de-teste-0123456789"), cofre.Guardar(Org, null, "chave-de-teste-0123456789"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nao e base64")]
    [InlineData("Y3VydGE=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Without_32_bytes_the_vault_is_closed(string? mestra)
    {
        var cofre = new CofreDeChaves(mestra);
        Assert.False(cofre.Disponivel);
        Assert.Null(cofre.Abrir(Org, null, new byte[60]));
    }

    // ---- the conversation (F4-0373) ----

    [Property]
    public bool A_question_is_kept_clean_and_never_longer_than_allowed(string? digitada) =>
        RegrasDaConversa.Ler(digitada) is not { } texto
        || (texto.Length is > 0 and <= RegrasDaConversa.TamanhoDaPergunta && texto == texto.Trim() && texto.All(c => c is '\n' or '\t' || !char.IsControl(c)) && RegrasDaConversa.Ler(texto) == texto);

    [Property]
    public bool The_title_is_one_short_line(NonEmptyString digitada, PositiveInt vezes)
    {
        ArgumentNullException.ThrowIfNull(digitada);
        ArgumentNullException.ThrowIfNull(vezes);
        if (RegrasDaConversa.Ler(string.Concat(Enumerable.Repeat(digitada.Get + "\ud83c\udf7a", vezes.Get))) is not { } texto)
        {
            return true;
        }

        var titulo = RegrasDaConversa.Titulo(texto);
        return titulo.Length is > 0 and <= RegrasDaConversa.TamanhoDoTitulo && !titulo.Contains('\n', StringComparison.Ordinal) && !char.IsHighSurrogate(titulo[^1]) && (titulo.Length < 2 || !char.IsHighSurrogate(titulo[^2]) || char.IsLowSurrogate(titulo[^1]));
    }

    [Property]
    public bool What_is_remembered_is_the_latest_part_that_fits_in_order(PositiveInt[] tamanhos)
    {
        ArgumentNullException.ThrowIfNull(tamanhos);
        var trocas = tamanhos.Select((t, i) => new Troca(Guid.NewGuid(), "p" + i, new string('r', t.Get * 400 % 9000), [], EstadoDaTroca.Completa, null, DateTimeOffset.UnixEpoch)).ToList();
        var lembradas = RegrasDaConversa.Lembrar(trocas);
        var respondidas = trocas.Where(t => t.Resposta.Length > 0).ToList();
        return lembradas.Count <= RegrasDaConversa.TrocasEnviadas
            && lembradas.Sum(t => t.Pergunta.Length + t.Resposta.Length) <= RegrasDaConversa.TextoEnviado
            && lembradas.SequenceEqual(respondidas.TakeLast(lembradas.Count))
            && (respondidas.Count == 0 || lembradas.Count > 0);
    }

    [Property]
    public bool Only_an_answer_left_behind_changes_state_when_read(EstadoDaTroca gravado, int segundos)
    {
        var agora = DateTimeOffset.UnixEpoch.AddYears(50);
        var lido = RegrasDaConversa.Estado(gravado, agora.AddSeconds(-segundos), agora);
        return lido == (gravado == EstadoDaTroca.Andamento && segundos > RegrasDaConversa.Abandonada.TotalSeconds ? EstadoDaTroca.Interrompida : gravado);
    }
}
