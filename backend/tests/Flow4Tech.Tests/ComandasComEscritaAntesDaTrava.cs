using System.Reflection;
using Flow4Tech.Comandas.Application;

namespace Flow4Tech.Tests;

/// <summary>
/// The real comandas store, but the first versioned bump waits for <see cref="Criar"/>'s hook: the point where another write of the same comanda commits after this request read it and before it takes
/// the row lock (F4-0382).
/// </summary>
public class ComandasComEscritaAntesDaTrava : DispatchProxy
{
    private IComandasStore _real = null!;
    private Func<Task>? _antes;

    public static IComandasStore Criar(IComandasStore real, Func<Task> antes)
    {
        var store = Create<IComandasStore, ComandasComEscritaAntesDaTrava>();
        var proxy = (ComandasComEscritaAntesDaTrava)(object)store;
        proxy._real = real;
        proxy._antes = antes;
        return store;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name == nameof(IComandasStore.AvancarVersaoAsync) && Interlocked.Exchange(ref _antes, null) is { } antes)
        {
            return DepoisDeAsync(antes, () => (Task<bool>)targetMethod.Invoke(_real, args)!);
        }

        return targetMethod.Invoke(_real, args);
    }

    private static async Task<bool> DepoisDeAsync(Func<Task> antes, Func<Task<bool>> avancar)
    {
        await antes();
        return await avancar();
    }
}
