using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Plataforma.Application;

namespace Flow4Tech.Api;

/// <summary>
/// The operator console (F4-0250): <c>dotnet Flow4Tech.Api.dll operar &lt;command&gt; --operador &lt;name&gt; ...</c>, run on the server by a person, never by HTTP. It builds the same container as the
/// API but connects with its OWN credential (<c>OPERATOR_DATABASE_URL</c> or <c>ConnectionStrings__Operator</c>, the role <c>flow4tech_operador</c>); the web application's credential gets no new power.
/// The work is in <see cref="OperacaoDePlataforma"/> (Identidade.Application), which the future Control Tower reuses; this class only reads the arguments and prints.
/// <para>The temporary credential of a new owner is written ONCE to the output stream given here (standard output) and nowhere else: no log, no audit, no file. Exit codes: 0 done or
/// already in the wanted state, 1 refused or failed, 2 bad arguments or configuration.</para>
/// <list type="bullet">
/// <item><c>criar-organizacao --operador N --chave K --nome N --unidade N --dono-email E --dono-nome N</c>: repeating it with the same key makes nothing new and shows no credential.</item>
/// <item><c>criar-super-admin --operador N --nome N --email E</c> (F4-0275): creates THE super admin of the Control Tower, the only way one exists. Repeating it for the same e-mail writes nothing and shows no credential; another e-mail while one exists is refused. The temporary credential is shown ONCE and must be changed at the first login.</item>
/// <item><c>suspender-organizacao --operador N --organizacao ID --motivo TEXT</c> and <c>reativar-organizacao --operador N --organizacao ID</c>.</item>
/// <item><c>reemitir-credencial --operador N --organizacao ID --conta ID</c>: a new temporary credential for an account that must still change it and never signed in; refused for any other.</item>
/// <item><c>revogar-sessoes --operador N --organizacao ID [--conta ID]</c>, or <c>--todas --confirmo REVOGAR-TODAS-AS-SESSOES</c> for every organization; an account that does not exist in the organization fails (code 1).</item>
/// <item><c>desativar-conta --operador N --organizacao ID --conta ID --motivo TEXT</c>: deactivates the account and ends its sessions; refused for the last active owner. Nothing undoes it today.</item>
/// <item><c>verificar-auditoria --operador N (--organizacao ID | --todas)</c>: verifies the audit hash chain; one short line per organization, never audit content; code 1 on any violation.</item>
/// </list>
/// </summary>
internal static class ConsoleDeOperacao
{
    public const string FlagSaidaRedirecionada = "permitir-saida-redirecionada";

    public const string ConfirmacaoDeTodas = "REVOGAR-TODAS-AS-SESSOES";

    /// <summary>The console's connection string, or null when none is configured. Never falls back to the application credential.</summary>
    public static string? ConexaoDoOperador(string? connectionString, string? url) => DatabaseUrl.Resolve(connectionString, url);

    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output, bool saidaInterativa, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        if (args.Count == 0 || !TryParse(args.Skip(1).ToList(), out var options))
        {
            return await Usage(output, "missing command or malformed arguments (expected --name value pairs)");
        }

        if (!OperacaoDePlataforma.OperadorEhValido(options.GetValueOrDefault("operador")))
        {
            return await Usage(output, "--operador is required: who is running this (3 to 80 letters, digits, . _ @ -)");
        }

        var operador = options["operador"];
        // A credential must never reach a platform log: the commands that show one refuse a standard output that is not a terminal, unless the operator says so explicitly.
        if (args[0] is "criar-organizacao" or "reemitir-credencial" or "criar-super-admin" && !saidaInterativa && !options.ContainsKey(FlagSaidaRedirecionada))
        {
            return await Usage(output, $"{args[0]} shows a temporary credential and standard output is not a terminal (logs would keep it): run it in an interactive session, or add --{FlagSaidaRedirecionada} knowing the output is captured");
        }

        var operacao = (OperacaoDePlataforma)services.GetService(typeof(OperacaoDePlataforma))!;
        try
        {
            return Handlers.TryGetValue(args[0], out var handler)
                ? await handler(new Chamada(operacao, operador, options, output, services), cancellationToken)
                : await Usage(output, $"unknown command '{args[0]}'");
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException or Npgsql.NpgsqlException)
        {
            // Provider messages name the failing object, not a password; the connection string is never printed.
            await output.WriteLineAsync($"operar: failed: {ex.Message}");
            return 1;
        }
    }

    private sealed record Chamada(OperacaoDePlataforma Operacao, string Operador, Dictionary<string, string> Opcoes, TextWriter Saida, IServiceProvider Services);

    /// <summary>The ONE list of commands: the dispatcher and the usage line both read it, so a command cannot be dispatched without being listed.</summary>
    private static readonly Dictionary<string, Func<Chamada, CancellationToken, Task<int>>> Handlers = new(StringComparer.Ordinal)
    {
        ["criar-organizacao"] = (c, ct) => CriarAsync(c.Operacao, c.Operador, c.Opcoes, c.Saida, ct),
        ["criar-super-admin"] = (c, ct) => CriarSuperAsync((CriacaoDoSuperAdmin)c.Services.GetService(typeof(CriacaoDoSuperAdmin))!, c.Operador, c.Opcoes, c.Saida, ct),
        ["suspender-organizacao"] = (c, ct) => SuspenderAsync(c.Operacao, c.Operador, c.Opcoes, c.Saida, ct),
        ["reativar-organizacao"] = (c, ct) => ReativarAsync(c.Operacao, c.Operador, c.Opcoes, c.Saida, ct),
        ["reemitir-credencial"] = (c, ct) => ReemitirAsync(c.Operacao, c.Operador, c.Opcoes, c.Saida, ct),
        ["revogar-sessoes"] = (c, ct) => RevogarAsync(c.Operacao, c.Operador, c.Opcoes, c.Saida, ct),
        ["desativar-conta"] = (c, ct) => DesativarContaAsync(c.Operacao, c.Operador, c.Opcoes, c.Saida, ct),
        ["verificar-auditoria"] = (c, ct) => VerificarAuditoriaAsync(c.Operacao, c.Opcoes, c.Saida, ct),
    };

    /// <summary>Every command the console answers, in the order of the usage line.</summary>
    public static IReadOnlyCollection<string> Comandos => Handlers.Keys;

    private static async Task<int> CriarAsync(OperacaoDePlataforma operacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct)
    {
        var comando = new ComandoCriarOrganizacao(operador, o.GetValueOrDefault("chave") ?? "", o.GetValueOrDefault("nome") ?? "", o.GetValueOrDefault("unidade") ?? "", o.GetValueOrDefault("dono-email") ?? "", o.GetValueOrDefault("dono-nome") ?? "");
        var r = await operacao.CriarOrganizacaoAsync(comando, ct);
        switch (r.Status)
        {
            case StatusDaOperacao.Feito:
                await output.WriteLineAsync($"organizacao: {r.OrganizacaoId:D}");
                await output.WriteLineAsync($"unidade: {r.UnidadeId:D}");
                await output.WriteLineAsync($"dono: {r.DonoId:D}");
                await output.WriteLineAsync($"credencial-temporaria: {r.Credencial!.Valor}");
                await output.WriteLineAsync("A credencial aparece UMA unica vez e nao e guardada em lugar nenhum. A pessoa troca no primeiro acesso; ela vence em algumas horas.");
                return 0;
            case StatusDaOperacao.JaEstava:
                await output.WriteLineAsync($"organizacao: {r.OrganizacaoId:D}");
                await output.WriteLineAsync("ja existia: nada foi criado de novo e nenhuma credencial e mostrada (ela so aparece na criacao).");
                return 0;
            case StatusDaOperacao.ArgumentosDiferentes:
                await output.WriteLineAsync($"organizacao: {r.OrganizacaoId:D}");
                await output.WriteLineAsync($"operar: the key --chave was already used with other values; the stored values were kept and nothing was written. Differs: {string.Join(", ", r.Divergencias!)}");
                return 1;
            case StatusDaOperacao.DadosInvalidos:
                return await Usage(output, "criar-organizacao needs --chave (3 to 100 letters, digits, . _ -), --nome, --unidade, --dono-email and --dono-nome");
            default:
                await output.WriteLineAsync($"organizacao: {r.OrganizacaoId:D}");
                await output.WriteLineAsync("operar: the organization exists but the owner could not be created (e-mail already used elsewhere?). Repeat with the same --chave after fixing it.");
                return 1;
        }
    }

    private static async Task<int> CriarSuperAsync(CriacaoDoSuperAdmin criacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct)
    {
        var r = await criacao.CriarAsync(operador, o.GetValueOrDefault("nome"), o.GetValueOrDefault("email"), ct);
        switch (r.Status)
        {
            case StatusDaCriacaoDoSuper.Criado:
                await output.WriteLineAsync($"super-admin: {r.Id:D}");
                await output.WriteLineAsync($"credencial-temporaria: {r.Credencial!.Valor}");
                await output.WriteLineAsync("A credencial aparece UMA unica vez e nao e guardada em lugar nenhum. A troca no primeiro acesso e obrigatoria e ela vence em algumas horas.");
                return 0;
            case StatusDaCriacaoDoSuper.JaEstava:
                await output.WriteLineAsync($"super-admin: {r.Id:D}");
                await output.WriteLineAsync("ja existia: nada foi criado de novo e nenhuma credencial e mostrada (ela so aparece na criacao).");
                return 0;
            case StatusDaCriacaoDoSuper.OutroSuperJaExiste:
                await output.WriteLineAsync("operar: the platform already has a super admin with another e-mail (there is only one, protected); nothing was written.");
                return 1;
            default:
                return await Usage(output, "criar-super-admin needs --nome (up to 120 characters) and --email");
        }
    }

    private static async Task<int> ReemitirAsync(OperacaoDePlataforma operacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct)
    {
        if (!o.TryGetValue("organizacao", out var org) || !Guid.TryParse(org, out var organizacao) || !o.TryGetValue("conta", out var conta) || !Guid.TryParse(conta, out var contaId))
        {
            return await Usage(output, "reemitir-credencial needs --organizacao <id> and --conta <id>");
        }

        var r = await operacao.ReemitirCredencialAsync(operador, organizacao, contaId, ct);
        switch (r.Status)
        {
            case StatusDaOperacao.Feito:
                await output.WriteLineAsync($"credencial-temporaria: {r.Credencial!.Valor}");
                await output.WriteLineAsync("A credencial anterior deixou de valer. Esta aparece UMA unica vez e nao e guardada em lugar nenhum.");
                return 0;
            case StatusDaOperacao.NaoEncontrada:
                await output.WriteLineAsync("operar: account not found");
                return 1;
            case StatusDaOperacao.Recusada:
                await output.WriteLineAsync("operar: refused: only an active account that still must change its temporary credential and has never signed in can have it re-issued");
                return 1;
            default:
                return await Usage(output, "invalid arguments");
        }
    }

    private static async Task<int> SuspenderAsync(OperacaoDePlataforma operacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct) =>
        o.TryGetValue("organizacao", out var id) && Guid.TryParse(id, out var organizacao) && o.TryGetValue("motivo", out var motivo)
            ? await Reportar(await operacao.SuspenderAsync(operador, organizacao, motivo, ct), "organizacao suspensa", "ja estava suspensa", output)
            : await Usage(output, "suspender-organizacao needs --organizacao <id> and --motivo <text up to 500 characters>");

    private static async Task<int> ReativarAsync(OperacaoDePlataforma operacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct) =>
        o.TryGetValue("organizacao", out var id) && Guid.TryParse(id, out var organizacao)
            ? await Reportar(await operacao.ReativarAsync(operador, organizacao, ct), "organizacao reativada", "nao estava suspensa", output)
            : await Usage(output, "reativar-organizacao needs --organizacao <id>");

    private static async Task<int> RevogarAsync(OperacaoDePlataforma operacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct)
    {
        ResultadoDaRevogacao r;
        if (o.ContainsKey("todas"))
        {
            // Affects every organization: nothing happens without the exact confirmation text.
            if (o.GetValueOrDefault("confirmo") != ConfirmacaoDeTodas)
            {
                return await Usage(output, $"--todas affects EVERY organization: add --confirmo {ConfirmacaoDeTodas}");
            }

            r = await operacao.RevogarTudoAsync(operador, ct);
        }
        else if (o.TryGetValue("organizacao", out var id) && Guid.TryParse(id, out var organizacao))
        {
            if (o.TryGetValue("conta", out var conta))
            {
                if (!Guid.TryParse(conta, out var contaId))
                {
                    return await Usage(output, "--conta must be an account id");
                }

                r = await operacao.RevogarDaContaAsync(operador, organizacao, contaId, ct);
            }
            else
            {
                r = await operacao.RevogarDaOrganizacaoAsync(operador, organizacao, ct);
            }
        }
        else
        {
            return await Usage(output, "revogar-sessoes needs --organizacao <id> [--conta <id>], or --todas --confirmo <text>");
        }

        if (r.Status == StatusDaOperacao.FalhaParcial)
        {
            await output.WriteLineAsync($"sessoes revogadas: {r.Sessoes} em {r.Organizacoes} organizacao(oes)");
            await output.WriteLineAsync($"operar: FAILED for {r.Falhas!.Count} organization(s), the others were done: {string.Join(", ", r.Falhas.Select(f => f.ToString("D")))}. Run it again.");
            return 1;
        }

        if (r.Status == StatusDaOperacao.ContaNaoEncontrada)
        {
            await output.WriteLineAsync("operar: account not found in this organization; no session was revoked");
            return 1;
        }

        if (r.Status != StatusDaOperacao.Feito)
        {
            return await Reportar(r.Status, "", "", output);
        }

        await output.WriteLineAsync($"sessoes revogadas: {r.Sessoes} em {r.Organizacoes} organizacao(oes)");
        return 0;
    }

    private static async Task<int> DesativarContaAsync(OperacaoDePlataforma operacao, string operador, Dictionary<string, string> o, TextWriter output, CancellationToken ct)
    {
        if (!o.TryGetValue("organizacao", out var org) || !Guid.TryParse(org, out var organizacao) || !o.TryGetValue("conta", out var conta) || !Guid.TryParse(conta, out var contaId) || !o.TryGetValue("motivo", out var motivo))
        {
            return await Usage(output, "desativar-conta needs --organizacao <id>, --conta <id> and --motivo <text up to 500 characters>");
        }

        var r = await operacao.DesativarContaAsync(operador, organizacao, contaId, motivo, ct);
        switch (r.Status)
        {
            case StatusDaOperacao.Feito:
                await output.WriteLineAsync($"conta desativada: {contaId:D}; sessoes encerradas: {r.Sessoes}; convites pendentes criados por ela, revogados: {r.ConvitesRevogados}");
                await output.WriteLineAsync("Isto NAO desfaz o que a conta ja fez: outras contas que ela criou ou alterou, perfis e permissoes que concedeu e dados que gravou continuam como estao; revise-os (auditoria da conta).");
                await output.WriteLineAsync("Hoje nao ha como desfazer: nenhum comando, rota ou tela reativa uma conta (e uma decisao de produto). O historico e a auditoria da conta ficam.");
                return 0;
            case StatusDaOperacao.JaEstava:
                await output.WriteLineAsync("ja estava inativa: nada foi alterado");
                return 0;
            case StatusDaOperacao.ContaNaoEncontrada:
                await output.WriteLineAsync("operar: account not found in this organization (a typo in the id, or an account of another organization)");
                return 1;
            case StatusDaOperacao.NaoEncontrada:
                await output.WriteLineAsync("operar: organization not found");
                return 1;
            case StatusDaOperacao.Recusada:
                await output.WriteLineAsync("operar: refused: the account is the last active owner, and an organization is never left without one (make another owner first)");
                return 1;
            default:
                return await Usage(output, "desativar-conta needs --organizacao <id>, --conta <id> and --motivo <text up to 500 characters>");
        }
    }

    /// <summary>
    /// Verifies the audit hash chain of one organization or of all of them. One short line per organization: counts and the position/kind of a violation, never audit content. The verifier keeps its own state
    /// (the anchor in <c>auditoria_verificacao</c> and one outbox event per distinct violation, the same as the recurring job would); like that job it writes no audit record, because a read does not change
    /// the organization's data. A failure on one organization does not stop the others. Exit 1 on any violation or failure.
    /// </summary>
    private static async Task<int> VerificarAuditoriaAsync(OperacaoDePlataforma operacao, Dictionary<string, string> o, TextWriter output, CancellationToken ct)
    {
        var todas = o.ContainsKey("todas");
        Guid? alvo = null;
        if (o.TryGetValue("organizacao", out var texto))
        {
            if (todas || !Guid.TryParse(texto, out var id))
            {
                return await Usage(output, "verificar-auditoria needs --organizacao <id> OR --todas, not both");
            }

            alvo = id;
        }
        else if (!todas)
        {
            return await Usage(output, "verificar-auditoria needs --organizacao <id> OR --todas");
        }

        var (status, resultados) = await operacao.VerificarAuditoriaAsync(alvo, ct);
        if (status != StatusDaOperacao.Feito)
        {
            await output.WriteLineAsync("operar: organization not found");
            return 1;
        }

        var problemas = 0;
        foreach (var (organizacao, resumo, falhou) in resultados)
        {
            if (falhou || resumo is null)
            {
                problemas++;
                await output.WriteLineAsync($"{organizacao:D}: FAILED to verify; run it again");
            }
            else if (resumo.Integra)
            {
                await output.WriteLineAsync($"{organizacao:D}: ok ({resumo.Registros} registros)");
            }
            else
            {
                problemas++;
                await output.WriteLineAsync($"{organizacao:D}: VIOLATION {resumo.PrimeiroTipo} at sequence {resumo.PrimeiraSequencia} ({(resumo.ContagemLimitada ? $"{resumo.Violacoes} or more" : resumo.Violacoes.ToString(System.Globalization.CultureInfo.InvariantCulture))} violation(s) in {resumo.Registros} registros)");
            }
        }

        if (problemas > 0)
        {
            await output.WriteLineAsync($"operar: {problemas} of {resultados.Count} organization(s) with a violation or failure");
            return 1;
        }

        return 0;
    }

    private static async Task<int> Reportar(StatusDaOperacao status, string feito, string jaEstava, TextWriter output)
    {
        switch (status)
        {
            case StatusDaOperacao.Feito:
                await output.WriteLineAsync(feito);
                return 0;
            case StatusDaOperacao.JaEstava:
                await output.WriteLineAsync(jaEstava);
                return 0;
            case StatusDaOperacao.NaoEncontrada:
                await output.WriteLineAsync("operar: organization not found");
                return 1;
            default:
                return await Usage(output, "invalid arguments");
        }
    }

    private static async Task<int> Usage(TextWriter output, string problem)
    {
        await output.WriteLineAsync($"operar: {problem}");
        await output.WriteLineAsync($"usage: operar <{string.Join('|', Handlers.Keys)}> --operador <name> [--name value ...]  (docs/runbooks/console-de-operacao.md)");
        return 2;
    }

    /// <summary><c>--name value</c> pairs; <c>--todas</c> and <c>--permitir-saida-redirecionada</c> are the flags without a value.</summary>
    private static bool TryParse(List<string> args, out Dictionary<string, string> options)
    {
        options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || args[i].Length < 3)
            {
                return false;
            }

            var name = args[i][2..];
            if (name is "todas" or FlagSaidaRedirecionada)
            {
                options[name] = "";
                continue;
            }

            if (i + 1 >= args.Count || options.ContainsKey(name))
            {
                return false;
            }

            options[name] = args[++i];
        }

        return true;
    }
}
