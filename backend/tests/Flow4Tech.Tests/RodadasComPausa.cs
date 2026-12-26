using System.Reflection;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Domain;

namespace Flow4Tech.Tests;

/// <summary>The real rounds store, but the first read of the items of a comanda waits for <see cref="Antes"/>: the point of a receipt between the check for a repeat and the reading of the balance.</summary>
public class RodadasComPausa : DispatchProxy
{
    private IRodadasStore _real = null!;
    private Func<Task>? _antes;

    public static (IRodadasStore Store, Action<Func<Task>> Antes) Criar(IRodadasStore real)
    {
        var store = Create<IRodadasStore, RodadasComPausa>();
        var pausa = (RodadasComPausa)(object)store;
        pausa._real = real;
        return (store, antes => pausa._antes = antes);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name == nameof(IRodadasStore.ListarItensAsync) && Interlocked.Exchange(ref _antes, null) is { } antes)
        {
            return DepoisDeAsync(antes, (Task<IReadOnlyList<ItemDaComanda>>)targetMethod.Invoke(_real, args)!);
        }

        return targetMethod.Invoke(_real, args);
    }

    private static async Task<IReadOnlyList<ItemDaComanda>> DepoisDeAsync(Func<Task> antes, Task<IReadOnlyList<ItemDaComanda>> itens)
    {
        var lidos = await itens;
        await antes();
        return lidos;
    }
}
