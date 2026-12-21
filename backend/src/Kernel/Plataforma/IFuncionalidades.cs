namespace Flow4Tech.Kernel.Plataforma;

/// <summary>
/// The small door through which the application learns which areas are switched on for it (F4-0283). The platform decides (organization, then unit exception); the app only asks. Every call reads
/// the current state, so a change applies on the next request.
/// </summary>
public interface IFuncionalidades
{
    /// <summary>The keys of the features that are ON for the organization and, when given, the unit (a unit exception beats the organization's rule).</summary>
    Task<IReadOnlySet<string>> LigadasAsync(Guid organizacaoId, Guid? unidadeId, CancellationToken cancellationToken = default);
}

/// <summary>An announcement as the app shows it.</summary>
public sealed record ComunicadoDoApp(Guid Id, string Titulo, string Corpo, string Tipo, DateTimeOffset PublicadoEm, DateTimeOffset ExpiraEm);

/// <summary>The announcements of the platform delivered to the app (F4-0284): the ones aimed at the organization, not expired and not yet read by this person.</summary>
public interface IComunicadosDoApp
{
    Task<IReadOnlyList<ComunicadoDoApp>> PendentesAsync(IRequestContext request, CancellationToken cancellationToken = default);

    /// <summary>Marks it read for the person; false when it is not aimed at the organization or is expired (nothing written). Repeating is harmless.</summary>
    Task<bool> MarcarLidoAsync(IRequestContext request, Guid comunicadoId, CancellationToken cancellationToken = default);
}
