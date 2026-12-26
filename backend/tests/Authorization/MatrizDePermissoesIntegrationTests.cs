using System.Globalization;
using Flow4Tech.Isolation.Tests;
using Flow4Tech.Kernel;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Domain;
using static Flow4Tech.Authorization.Tests.Fixtures;

namespace Flow4Tech.Authorization.Tests;

/// <summary>
/// F4-0249 (plan T3): the reviewed matrix <c>permissoes-matriz.txt</c> (profile x permission x limit x scope) against the real authorization engine. The file is the expectation, written and reviewed by
/// people; it is NOT read from <see cref="ModelosDePerfil"/>, so a profile that drifts (a permission added, dropped or its limit changed) fails here until the file is edited on purpose. The engine side runs over
/// PostgreSQL: the models are created as persisted profiles through <see cref="GestaoDePerfis"/> with the real catalog and every cell is asked through <c>DecidirAsync</c>.
/// </summary>
[Collection(PostgresDefinition.Name)]
public sealed class MatrizDePermissoesIntegrationTests(PostgresFixture postgres)
{
    private static readonly string[] Columns = ["garcom", "caixa", "gerente", "estoquista", "financeiro", "cozinha", "dono", "conta"];

    private sealed record Cell(bool Allowed, decimal? MaxPercent, long? MaxValueCents)
    {
        public bool Limited => MaxPercent is not null || MaxValueCents is not null;
    }

    private static string BackendFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "modules.dependencies.json")))
        {
            dir = dir.Parent;
        }

        return Path.Combine([dir?.FullName ?? throw new InvalidOperationException("backend root not found"), .. parts]);
    }

    private static string[] RealCatalog() => [.. File.ReadAllLines(BackendFile("permissions.catalog.txt")).Where(l => l.Length > 0)];

    private static Cell ParseCell(string text)
    {
        if (text == "-")
        {
            return new Cell(false, null, null);
        }

        Assert.StartsWith("A", text, StringComparison.Ordinal);
        decimal? percent = null;
        long? cents = null;
        foreach (var part in text.Split(':').Skip(1))
        {
            switch (part[0])
            {
                case 'p':
                    percent = decimal.Parse(part[1..], CultureInfo.InvariantCulture);
                    break;
                case 'v':
                    cents = long.Parse(part[1..], CultureInfo.InvariantCulture);
                    break;
                default:
                    Assert.Fail($"unknown limit '{part}' in cell '{text}'");
                    break;
            }
        }

        return new Cell(true, percent, cents);
    }

    private static Dictionary<string, Dictionary<string, Cell>> LoadMatrix()
    {
        var matrix = new Dictionary<string, Dictionary<string, Cell>>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(BackendFile("tests", "Authorization", "permissoes-matriz.txt")))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Assert.True(parts.Length == Columns.Length + 1, $"row '{parts[0]}' has {parts.Length - 1} cells, expected {Columns.Length}");
            Assert.True(matrix.TryAdd(parts[0], Columns.Zip(parts.Skip(1)).ToDictionary(c => c.First, c => ParseCell(c.Second), StringComparer.Ordinal)), $"row '{parts[0]}' is repeated");
        }

        return matrix;
    }

    [Fact]
    public void The_matrix_has_exactly_one_row_per_catalog_permission_so_a_new_permission_without_a_row_fails()
    {
        var catalog = RealCatalog();
        var rows = LoadMatrix().Keys.ToList();

        Assert.Empty(catalog.Except(rows, StringComparer.Ordinal));
        Assert.Empty(rows.Except(catalog, StringComparer.Ordinal));
    }

    [Fact]
    public void The_matrix_columns_are_the_six_models_in_order_and_each_limit_is_a_positive_number()
    {
        Assert.Equal(Columns.Take(6), ModelosDePerfil.Todos.Select(m => m.Chave));
        foreach (var (permission, row) in LoadMatrix())
        {
            foreach (var (column, cell) in row)
            {
                Assert.True(cell.MaxPercent is null or > 0 and <= 100, $"{permission}/{column}");
                Assert.True(cell.MaxValueCents is null or > 0, $"{permission}/{column}");
            }
        }

        // Only the models carry limits; the factory profiles are unlimited.
        Assert.All(LoadMatrix().Values, row => Assert.False(row["dono"].Limited || row["conta"].Limited));
        Assert.All(LoadMatrix().Values, row => Assert.True(row["dono"].Allowed));
    }

    private static readonly Money Huge = new(100_000_000_000, "BRL");

    private static async Task AssertCellAsync(PerfisTestEnv env, Guid person, string permission, string column, Cell cell)
    {
        var label = $"{column} {permission}";
        if (!cell.Allowed)
        {
            // Denied even when the operation facts are as generous as they can be: the refusal is the missing rule, not a missing fact.
            Assert.False((await env.DecideAsync(person, permission)).IsAllowed, label);
            Assert.False((await env.DecideAsync(person, permission, context: new DecisionContext(Huge, 100m))).IsAllowed, label);
            return;
        }

        if (!cell.Limited)
        {
            Assert.True((await env.DecideAsync(person, permission)).IsAllowed, label);
            Assert.True((await env.DecideAsync(person, permission, context: new DecisionContext(Huge, 100m))).IsAllowed, label);
            return;
        }

        // A limited permission is asked with the measured value; without it the engine fails closed.
        Assert.False((await env.DecideAsync(person, permission)).IsAllowed, label + " without the measured value");
        var atPercent = cell.MaxPercent ?? 0m;
        var atValue = new Money(cell.MaxValueCents ?? 0, "BRL");
        Assert.True((await env.DecideAsync(person, permission, context: new DecisionContext(cell.MaxValueCents is null ? null : atValue, cell.MaxPercent))).IsAllowed, label + " at the limit");
        if (cell.MaxPercent is { } p)
        {
            var above = new DecisionContext(cell.MaxValueCents is null ? null : atValue, p + 0.01m);
            Assert.False((await env.DecideAsync(person, permission, context: above)).IsAllowed, label + " just above the percent limit");
        }

        if (cell.MaxValueCents is { } v)
        {
            var above = new DecisionContext(new Money(v + 1, "BRL"), cell.MaxPercent is null ? null : atPercent);
            Assert.False((await env.DecideAsync(person, permission, context: above)).IsAllowed, label + " one cent above the value limit");
        }
    }

    [Fact]
    public async Task Every_cell_of_the_matrix_is_what_the_real_engine_decides_for_the_persisted_models_and_the_factory_profiles()
    {
        var matrix = LoadMatrix();
        await using var env = await PerfisTestEnv.CreateAsync(postgres, RealCatalog());
        var owner = await env.AddAccountAsync(owner: true);
        var created = await env.Gestao.CriarModelosAsync(PerfisTestEnv.As(owner));
        Assert.Equal(ResultadoGestao.Ok, created.Resultado);

        var people = new Dictionary<string, Guid> { ["dono"] = owner, ["conta"] = await env.AddAccountAsync(owner: false) };
        foreach (var model in created.Modelos)
        {
            var person = await env.AddAccountAsync(owner: false);
            Assert.Equal(ResultadoGestao.Ok, await env.Gestao.AtribuirAsync(PerfisTestEnv.As(owner), person, model.PerfilId!.Value));
            people[model.Chave] = person;
        }

        Assert.Equal(Columns.Order(StringComparer.Ordinal), people.Keys.Order(StringComparer.Ordinal));
        foreach (var (permission, row) in matrix)
        {
            foreach (var column in Columns)
            {
                await AssertCellAsync(env, people[column], permission, column, row[column]);
            }
        }
    }

    [Fact]
    public async Task The_models_carry_no_unit_scope_so_each_cell_holds_in_every_unit_and_a_unit_scoped_rule_holds_only_there()
    {
        var matrix = LoadMatrix();
        await using var env = await PerfisTestEnv.CreateAsync(postgres, RealCatalog());
        var owner = await env.AddAccountAsync(owner: true);
        var created = await env.Gestao.CriarModelosAsync(PerfisTestEnv.As(owner));
        var listed = await env.Gestao.ListarAsync(PerfisTestEnv.As(owner));
        Assert.All(listed.Perfis.SelectMany(p => p.Regras), r => Assert.Null(r.UnitId));

        var waiter = await env.AddAccountAsync(owner: false);
        Assert.Equal(ResultadoGestao.Ok, await env.Gestao.AtribuirAsync(PerfisTestEnv.As(owner), waiter, created.Modelos.Single(m => m.Chave == "garcom").PerfilId!.Value));
        var allowed = matrix.Where(r => r.Value["garcom"].Allowed).Select(r => r.Key).ToList();
        foreach (var permission in allowed)
        {
            Assert.True((await env.DecideAsync(waiter, permission, Unit1)).IsAllowed, permission);
            Assert.True((await env.DecideAsync(waiter, permission, Unit2)).IsAllowed, permission);
        }

        // The cashier-only permission, given to the waiter by an override scoped to unit 2: allowed there, nowhere else.
        Assert.False((await env.DecideAsync(waiter, "comanda:fechar", Unit2)).IsAllowed);
        Assert.Equal(ResultadoGestao.Ok, await env.Gestao.DefinirOverridesAsync(PerfisTestEnv.As(owner), waiter, [new RegraDeAcesso(RuleEffect.Allow, "comanda:fechar", UnitId: Unit2)]));
        Assert.True((await env.DecideAsync(waiter, "comanda:fechar", Unit2)).IsAllowed);
        Assert.False((await env.DecideAsync(waiter, "comanda:fechar", Unit1)).IsAllowed);
        Assert.False((await env.DecideAsync(waiter, "comanda:fechar")).IsAllowed);
    }

    [Fact]
    public async Task An_explicit_deny_wins_over_the_allow_of_the_model_limited_or_not()
    {
        await using var env = await PerfisTestEnv.CreateAsync(postgres, RealCatalog());
        var owner = await env.AddAccountAsync(owner: true);
        var created = await env.Gestao.CriarModelosAsync(PerfisTestEnv.As(owner));
        var manager = await env.AddAccountAsync(owner: false);
        Assert.Equal(ResultadoGestao.Ok, await env.Gestao.AtribuirAsync(PerfisTestEnv.As(owner), manager, created.Modelos.Single(m => m.Chave == "gerente").PerfilId!.Value));
        Assert.True((await env.DecideAsync(manager, "comanda:cancelar")).IsAllowed);
        Assert.True((await env.DecideAsync(manager, "comanda:desconto", context: new DecisionContext(new Money(15_000, "BRL"), 20m))).IsAllowed);

        Assert.Equal(ResultadoGestao.Ok, await env.Gestao.DefinirOverridesAsync(PerfisTestEnv.As(owner), manager, [new RegraDeAcesso(RuleEffect.Deny, "comanda:cancelar"), new RegraDeAcesso(RuleEffect.Deny, "comanda:desconto")]));

        Assert.False((await env.DecideAsync(manager, "comanda:cancelar")).IsAllowed);
        Assert.False((await env.DecideAsync(manager, "comanda:desconto", context: new DecisionContext(new Money(1, "BRL"), 1m))).IsAllowed);
        Assert.True((await env.DecideAsync(manager, "comanda:fechar")).IsAllowed);
    }

    [Fact]
    public async Task Nobody_changes_their_own_permissions_even_with_every_management_permission()
    {
        await using var env = await PerfisTestEnv.CreateAsync(postgres, RealCatalog());
        var owner = await env.AddAccountAsync(owner: true);
        var created = await env.Gestao.CriarModelosAsync(PerfisTestEnv.As(owner));
        var steward = await env.AddAccountAsync(owner: false);
        var held = await env.Gestao.CriarAsync(PerfisTestEnv.As(owner), "Gestor de acessos", new[] { PerfisPermissions.Ver, PerfisPermissions.Gerir, PerfisPermissions.Atribuir, "comanda:ver" }.Select(p => new RegraDeAcesso(RuleEffect.Allow, p)).ToList());
        Assert.Equal(ResultadoGestao.Ok, await env.Gestao.AtribuirAsync(PerfisTestEnv.As(owner), steward, held.Id!.Value));
        var cashier = created.Modelos.Single(m => m.Chave == "caixa").PerfilId!.Value;

        Assert.Equal(ResultadoGestao.AutoPromocao, await env.Gestao.AtribuirAsync(PerfisTestEnv.As(steward), steward, cashier));
        Assert.Equal(ResultadoGestao.AutoPromocao, await env.Gestao.DefinirOverridesAsync(PerfisTestEnv.As(steward), steward, [new RegraDeAcesso(RuleEffect.Allow, "comanda:ver")]));
        Assert.Equal(ResultadoGestao.AutoPromocao, await env.Gestao.SubstituirRegrasAsync(PerfisTestEnv.As(steward), ChavesDePerfil.Personalizado(held.Id!.Value), [new RegraDeAcesso(RuleEffect.Allow, PerfisPermissions.Gerir)]));
        Assert.False((await env.DecideAsync(steward, "comanda:receber-pagamento")).IsAllowed);
    }

    [Fact]
    public async Task An_operational_account_without_a_profile_gets_nothing_administrative_and_no_model_carries_administration()
    {
        var matrix = LoadMatrix();
        var administration = matrix.Keys.Where(p => p.StartsWith("perfil:", StringComparison.Ordinal) || p.StartsWith("permissao:", StringComparison.Ordinal) || p.StartsWith("usuario:", StringComparison.Ordinal) || p.StartsWith("sessao:ver-todas", StringComparison.Ordinal) || p == "sessao:revogar" || p == "organizacao:configurar").ToList();
        Assert.NotEmpty(administration);
        foreach (var permission in administration)
        {
            foreach (var column in Columns.Where(c => c != "dono"))
            {
                Assert.False(matrix[permission][column].Allowed, $"{column} {permission}");
            }
        }

        await using var env = await PerfisTestEnv.CreateAsync(postgres, RealCatalog());
        var plain = await env.AddAccountAsync(owner: false);
        foreach (var permission in administration)
        {
            Assert.False((await env.DecideAsync(plain, permission)).IsAllowed, permission);
        }

        // What concerns only the account itself is the whole of what it holds.
        Assert.Equal(7, matrix.Count(r => r.Value["conta"].Allowed));
    }
}
