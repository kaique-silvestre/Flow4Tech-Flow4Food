using Flow4Tech.Kernel.Authorization;

namespace Flow4Tech.Organizacao.Application;

[PermissionCatalog]
public static class OrganizacaoPermissions
{
    public const string VerUnidades = "organizacao:ver-unidades";

    public const string TrocarUnidade = "organizacao:trocar-unidade";

    /// <summary>Read and change the layered settings of the organization and of the active unit (spec 5.7.3).</summary>
    public const string Configurar = "organizacao:configurar";

    /// <summary>Ask for an archived month to be put back in the database, for a limited time (F4-0319, ADR-036). Audited.</summary>
    public const string RestaurarArquivo = "dados:restaurar-arquivo";
}
