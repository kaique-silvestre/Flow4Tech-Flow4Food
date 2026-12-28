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
}
