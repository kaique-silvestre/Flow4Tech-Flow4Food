using Flow4Tech.Api;
using Flow4Tech.Identidade.Application;
using Flow4Tech.Identidade.Infrastructure;
using Flow4Tech.Infrastructure.Archive;
using Flow4Tech.Infrastructure.Audit;
using Flow4Tech.Infrastructure.ColdStorage;
using Flow4Tech.Infrastructure.Data;
using Flow4Tech.Infrastructure.Outbox;
using Flow4Tech.Caixa.Application;
using Flow4Tech.Caixa.Infrastructure;
using Flow4Tech.Pagamentos.Infrastructure;
using Flow4Tech.Clientes.Application;
using Flow4Tech.Clientes.Infrastructure;
using Flow4Tech.Comandas.Application;
using Flow4Tech.Comandas.Infrastructure;
using Flow4Tech.Cardapio.Application;
using Flow4Tech.Cardapio.Infrastructure;
using Flow4Tech.Calendario.Application;
using Flow4Tech.Calendario.Infrastructure;
using Flow4Tech.Notificacoes.Application;
using Flow4Tech.Notificacoes.Infrastructure;
using Flow4Tech.Compras.Application;
using Flow4Tech.Compras.Infrastructure;
using Flow4Tech.Assistente.Application;
using Flow4Tech.Assistente.Infrastructure;
using Flow4Tech.Cozinha.Application;
using Flow4Tech.Cozinha.Infrastructure;
using Flow4Tech.Equipe.Application;
using Flow4Tech.Equipe.Infrastructure;
using Flow4Tech.Estoque.Application;
using Flow4Tech.Financeiro.Application;
using Flow4Tech.Financeiro.Infrastructure;
using Flow4Tech.Estoque.Infrastructure;
using Flow4Tech.Kernel;
using Flow4Tech.Organizacao.Infrastructure;
using Flow4Tech.Kernel.Authorization;
using Flow4Tech.Organizacao.Application;
using Flow4Tech.Pagamentos.Application;
using Flow4Tech.Permissoes.Application;
using Flow4Tech.Permissoes.Infrastructure;
using Flow4Tech.Plataforma.Infrastructure;
using Flow4Tech.Relatorios.Application;
using Flow4Tech.Relatorios.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.OpenApi;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

using System.Reflection;

var builder = WebApplication.CreateBuilder(args);

// Railway: PORT is injected; DATABASE_URL (postgres://...) is mapped when ConnectionStrings__Default is not set. Errors never echo the secret.
var listenUrl = HostBinding.ResolveUrl(
    builder.Configuration["PORT"],
    otherBindingConfigured: !string.IsNullOrWhiteSpace(builder.Configuration["URLS"]) || !string.IsNullOrWhiteSpace(builder.Configuration["HTTP_PORTS"]) || !string.IsNullOrWhiteSpace(builder.Configuration["HTTPS_PORTS"]));
if (listenUrl is not null)
{
    builder.WebHost.UseUrls(listenUrl);
}

// Operator console (F4-0250): `dotnet Flow4Tech.Api.dll operar <command> ...` runs a command and exits; it never listens. It connects with its OWN credential (OPERATOR_DATABASE_URL), never the application one.
var operatorConsole = args is ["operar", ..];
string? operatorConnection = null;
if (operatorConsole)
{
    operatorConnection = ConsoleDeOperacao.ConexaoDoOperador(builder.Configuration.GetConnectionString("Operator"), builder.Configuration["OPERATOR_DATABASE_URL"]);
    if (operatorConnection is null)
    {
        await Console.Out.WriteLineAsync("operar: no console credential: set OPERATOR_DATABASE_URL (postgres://...) or ConnectionStrings__Operator; the application credential is never used here.");
        return 2;
    }

    builder.Configuration["DATABASE_URL"] = null;
    builder.Configuration["ConnectionStrings:Default"] = operatorConnection;
}

var databaseConnection = DatabaseUrl.Resolve(builder.Configuration.GetConnectionString("Default"), builder.Configuration["DATABASE_URL"]);
if (databaseConnection is not null)
{
    builder.Configuration["ConnectionStrings:Default"] = databaseConnection;
}

// Structured technical log with scopes (CorrelationId rides in the scope). The framework's own request lines print the full URL, query string included
// (a ?token= would land in the log), so they are muted below Warning: CorrelationMiddleware writes the request line instead (method, route pattern, status).
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
// The permission catalog is generated from the module code (assemblies next to the host); the factory policy, the engine and the route check all read it.
var moduleCatalog = ModuleCatalog.Load(AppContext.BaseDirectory);
var moduleSettings = ModuleCatalog.LoadSettings(AppContext.BaseDirectory);
// x-permission (ticket 05): the contract tells every client which permission an operation needs, so the generated client and the screens can hide what a user may not do.
builder.Services.AddOpenApi(options => options.AddOperationTransformer((operation, context, _) =>
{
    if (context.Description.ActionDescriptor.EndpointMetadata.OfType<PermissionDeclaration>().FirstOrDefault() is { } declaration)
    {
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions["x-permission"] = new JsonNodeExtension(JsonValue.Create(declaration.Name));
    }

    return Task.CompletedTask;
}));
// The pool is capped below the application role's connection slots (Flow4Tech:Banco:PoolMaximo, per instance; see DatabasePool).
builder.Services.AddTenantData(
    provider => provider.GetRequiredService<IConfiguration>().GetConnectionString("Default"),
    provider => provider.GetRequiredService<IConfiguration>()["Flow4Tech:Banco:PoolMaximo"]);
// A test environment lets its database sleep (F4-0384): after Flow4Tech:Banco:RepousoMinutos minutes without a request the background rounds stop touching it. Default 0: never rests. Never set it in
// production: while the host rests no reminder, notice or daily summary goes out.
builder.Services.AddRepouso(provider =>
{
    var minutos = provider.GetRequiredService<IConfiguration>().GetValue("Flow4Tech:Banco:RepousoMinutos", 0);
    return minutos > 0 ? TimeSpan.FromMinutes(minutos) : null;
});
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddAuditoria();
// The operator console verifies the audit chain through this door (F4-0267); Identidade does not reference the audit infrastructure.
builder.Services.AddSingleton<IVerificadorDeAuditoria, VerificadorDeAuditoria>();
// Outbox delivery (ADR-003): sweeps every Flow4Tech:Outbox:IntervaloSegundos seconds (default 1, so a round reaches the kitchen screen within 2 s, measured in F4-0334; 0 turns it off), with the application credential, one organization context at a time.
builder.Services.AddOutboxWorker(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Outbox:IntervaloSegundos", 1);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
// Layered settings (ticket 10): the catalog is collected from the modules; the SYSTEM layer of an option is its declared default, overridden by configuration (SettingDefinition.SystemConfigPath,
// which keeps the old Flow4Tech:Sessoes:* and Flow4Tech:Identidade:Bloqueio:* keys working). Read late, after every configuration source is loaded.
builder.Services.AddOrganizacao(
    moduleSettings,
    provider => definition => provider.GetRequiredService<IConfiguration>()[definition.SystemConfigPath]);
builder.Services.AddCardapio();
builder.Services.AddSingleton<FilaDeImportacoes>();
builder.Services.AddSingleton<IAvisoDeImportacao, AvisoDeImportacaoNaCentral>();
builder.Services.AddHostedService<ExecutorDeImportacoes>();
builder.Services.AddCaixa();
// Lock order (ADR-003, F4-0266): the outbox runs the consumers of one event in registration order, in one transaction. The reports consumers ask for the organization's shared reports lock, which a
// rebuild holds exclusively for as long as it runs, so they are registered before every module whose consumers audit or lock a business row (Estoque, Equipe): a waiting delivery then holds nothing
// the floor needs. Guarded by The_reports_consumer_is_the_first_one_of_every_event_it_listens_to.
// Daily summary (F4-0236): the round that generates the summary of the day that ended and sends the e-mails runs every Flow4Tech:Relatorios:ResumoDoDiaSegundos seconds (default 300; 0 turns it off).
builder.Services.AddRelatorios(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Relatorios:ResumoDoDiaSegundos", 300);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
},
provider =>
{
    // Monthly aggregates and long reports (F4-0307): the round that closes the months that ended and prepares the requested reports runs every Flow4Tech:Relatorios:AgregadosSegundos seconds (default 60; 0 turns it off).
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Relatorios:AgregadosSegundos", 60);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
},
provider =>
{
    // The accountant package (F4-0316): the round that prepares the requested ZIPs and removes the expired ones runs every Flow4Tech:Relatorios:PacoteDoContadorSegundos seconds (default 30; 0 turns it off).
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Relatorios:PacoteDoContadorSegundos", 30);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
// Low stock warnings (F4-0203): the reconciliation runs every Flow4Tech:Estoque:ReconciliacaoSegundos seconds (default 60; 0 turns it off).
builder.Services.AddEstoque(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Estoque:ReconciliacaoSegundos", 60);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
builder.Services.AddCompras();
builder.Services.AddEquipe();
builder.Services.AddSingleton<IEntregaDoResumo, EntregaDoResumoPorEmail>();
builder.Services.AddSingleton<IDiaDoRelatorio, DiaOperacionalDaUnidade>();
builder.Services.AddSingleton<IMudancasDoTempoAlvo, DiaOperacionalDaUnidade>();
builder.Services.AddSingleton<ConsultasDosRelatorios>();
builder.Services.AddSingleton<ICategoriasDoRelatorio>(provider => provider.GetRequiredService<ConsultasDosRelatorios>());
builder.Services.AddSingleton<INomesDeContas>(provider => provider.GetRequiredService<ConsultasDosRelatorios>());
builder.Services.AddSingleton<INomesDeQuemMudouPreco>(provider => provider.GetRequiredService<ConsultasDosRelatorios>());
builder.Services.AddSingleton<IPerfisDoDashboard, PerfisDoDashboardDaConta>();
builder.Services.AddSingleton<IHoraLocalDoRelatorio, HoraLocalDoRelatorioDaAgenda>();
builder.Services.AddNotificacoes();
builder.Services.AddSingleton<ICandidatosAoAviso, CandidatosAoAvisoDaOrganizacao>();
builder.Services.AddSingleton<IEmailDeAviso, EmailDeAvisoPorEmail>();
builder.Services.AddFinanceiro();
// Due-date notices (F4-0305): the round that raises "due soon / due today / overdue" runs every Flow4Tech:Financeiro:VencimentosSegundos seconds (default 600; 0 turns it off).
builder.Services.AddAvisosDeVencimento(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Financeiro:VencimentosSegundos", 600);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
builder.Services.AddSingleton<IDecisaoDePagamento, DecisaoDePagamentoDoOperador>();
builder.Services.AddSingleton<IDecisaoDeTransferencia, DecisaoDeTransferenciaDoOperador>();
builder.Services.AddCalendario();
// Reminders pushed to the center and e-mail (F4-0311): the round runs every Flow4Tech:Calendario:LembretesSegundos seconds (default 300; 0 turns it off).
builder.Services.AddLembretesDoCalendario(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Calendario:LembretesSegundos", 300);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
builder.Services.AddSingleton<IPermissaoDoCalendario, PermissaoDoOperador>();
builder.Services.AddSingleton<IDecisaoDeAjusteDeComissao, DecisaoDeAjusteDeComissaoDoOperador>();
builder.Services.AddSingleton<IPermissaoDeCompras, PermissaoDoOperador>();
builder.Services.AddSingleton<IPermissaoDeImportacao, PermissaoDoOperador>();
builder.Services.AddSingleton<IPermissaoDeRelatorios, PermissaoDoOperador>();
builder.Services.AddSingleton<IPermissaoDoEstoque, PermissaoDoOperador>();
builder.Services.AddSingleton<IDecisaoDeAjuste, DecisaoDeAjusteDeEstoque>();
builder.Services.AddScoped<IUnidadesDeTransferencia, UnidadesDeTransferencia>();
builder.Services.AddSingleton<IDecisaoDeConsumo, DecisaoDeConsumoInterno>();
builder.Services.AddPagamentos();
builder.Services.AddClientes();
builder.Services.AddSingleton<IPermissaoDeCliente, PermissaoDoOperador>();
builder.Services.AddComandas();
builder.Services.AddCozinha();
// AI assistant (F4-0372, ADR-043): ASSISTENTE_MASTER_KEY (base64, 32 bytes) protects the AI keys of the customers. Without it the host starts normally and the settings screen says the assistant is unavailable.
// Expired conversations (F4-0373) are deleted every Flow4Tech:Assistente:LimpezaSegundos seconds (default 3600; 0 turns it off).
builder.Services.AddAssistente(
    provider => provider.GetRequiredService<IConfiguration>()["ASSISTENTE_MASTER_KEY"],
    provider =>
    {
        var configuration = provider.GetRequiredService<IConfiguration>();
        var seconds = configuration.GetValue("Flow4Tech:Assistente:LimpezaSegundos", 3600);
        return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
    });
builder.Services.AddSingleton<IPermissaoDoAssistente, PermissaoDoOperador>();
builder.Services.AddSingleton<IUnidadesDoConsumo, UnidadesDoConsumo>();
builder.Services.AddSingleton<ITelasDaPessoa, TelasDaPessoa>();
builder.Services.AddConsultasDoAssistente();
builder.Services.AddAcoesDoAssistente();
// Kitchen papers nobody confirmed (F4-0331): the round runs every Flow4Tech:Cozinha:ImpressaoSegundos seconds (default 15; 0 turns it off).
builder.Services.AddRodadaDeImpressao(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Cozinha:ImpressaoSegundos", 15);
    return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
builder.Services.AddSingleton<IPermissaoDoOperador, PermissaoDoOperador>();
builder.Services.AddSingleton<IDecisaoDeCaixa, DecisaoDeCaixaDoOperador>();
builder.Services.AddSingleton<IDecisaoDePreco, DecisaoDePrecoDoCardapio>();
builder.Services.AddSingleton<IDecisaoDeDesconto, DecisaoDeDescontoDaComanda>();
builder.Services.AddSingleton<IDecisaoDeEstorno, DecisaoDeEstornoDoOperador>();
builder.Services.AddSingleton<IDecisaoDeFiado, DecisaoDeFiadoDoOperador>();
builder.Services.AddSingleton<IPermissaoDaComanda, PermissaoDoOperador>();
builder.Services.AddSingleton<IPermissaoDaCozinha, PermissaoDoOperador>();
builder.Services.AddSingleton<IDiaOperacional, DiaOperacionalDaUnidade>();
builder.Services.AddSingleton<IDiaDeValidade, DiaOperacionalDaUnidade>();
builder.Services.AddSingleton<IPermissaoDoChamador, PermissaoDoChamador>();
// Permissions on HTTP (ticket 05): one engine (IAuthorizationEngine.DecidirAsync), asked by the handler for every route that declares a permission.
builder.Services.AddPermissoes(moduleCatalog);
builder.Services.AddSingleton<IHorarioDeFuncionamento, HorarioDeFuncionamentoDaUnidade>();
builder.Services.AddSingleton<IHoraLocalDaUnidade, HoraLocalDaUnidadeDaAgenda>();
// The operating day (cap day, display numbers, agenda) is read from the dia-operacional.* options; replaces the module's own default resolver.
builder.Services.Replace(ServiceDescriptor.Singleton<IOperatingDayResolver, DiaOperacionalConfigurado>());
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddSingleton<IPerfisDoUsuario, PerfisDaConta>();
// Identidade (tickets 03 and 04): accounts, passwords, pre-authentication, sessions and tokens.
// Flow4Tech:Identidade:TempoMinimoDeLoginMs (default 400) is the response-time floor of a login attempt; Flow4Tech:Identidade:Hibp:Enabled turns on the k-anonymity breach check
// and Flow4Tech:Identidade:Hibp:IndisponivelRecusa (default false) makes an unreachable breach service refuse the password instead of accepting it;
// Flow4Tech:Identidade:CredencialTemporariaHoras (default 72) is how long a temporary credential works.
// Token keys are read lazily (SessionConfiguration), after all configuration is loaded; the session clocks and the lock policy are layered settings (IdentidadeSettings).
builder.Services.AddIdentidade(options =>
{
    options.TempoMinimoDeLogin = TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Flow4Tech:Identidade:TempoMinimoDeLoginMs", 400));
    options.UsarHibp = builder.Configuration.GetValue("Flow4Tech:Identidade:Hibp:Enabled", false);
    options.HibpIndisponivelRecusa = builder.Configuration.GetValue("Flow4Tech:Identidade:Hibp:IndisponivelRecusa", false);
    options.CredencialTemporariaHoras = builder.Configuration.GetValue("Flow4Tech:Identidade:CredencialTemporariaHoras", 72);
    // Ticket 09: Flow4Tech:Identidade:ConviteDias (7), RecuperacaoMinutos (60), Flow4Tech:App:BaseUrl (front end that receives the links), and Google (off without ClientId and ClientSecret):
    // Flow4Tech:Identidade:Google:ClientId|ClientSecret|RedirectUri (the /login/google/retorno of this API, registered at Google).
    options.ConviteDias = builder.Configuration.GetValue("Flow4Tech:Identidade:ConviteDias", 7);
    options.RecuperacaoMinutos = builder.Configuration.GetValue("Flow4Tech:Identidade:RecuperacaoMinutos", 60);
    options.UrlDoApp = new Uri(builder.Configuration["Flow4Tech:App:BaseUrl"] is { Length: > 0 } baseUrl ? baseUrl : "http://localhost:5173");
    options.Google = new OpcoesGoogle
    {
        ClientId = builder.Configuration["Flow4Tech:Identidade:Google:ClientId"],
        ClientSecret = builder.Configuration["Flow4Tech:Identidade:Google:ClientSecret"],
        RedirectUri = builder.Configuration["Flow4Tech:Identidade:Google:RedirectUri"] is { Length: > 0 } redirect ? new Uri(redirect) : null,
    };
});
// The address of the client (login throttling by address, new-login alert) and the scheme (HSTS). Behind a reverse proxy the peer is the proxy: with Flow4Tech:Rede:ProxyConfiavel=true the LAST
// entry of X-Forwarded-For and of X-Forwarded-Proto (the one the proxy itself wrote, ForwardLimit 1) becomes the client address and the scheme. Entries the client sent come BEFORE it and are
// never read. Safe only when the API is reachable ONLY through proxies that append/set exactly one entry: the platform proxy, and the front's Caddy, which sets a single X-Forwarded-For
// (the client address it resolved from its own trusted proxy) in frontend/app/Caddyfile (F4-0263). Default false.
var proxyConfiavel = builder.Configuration.GetValue("Flow4Tech:Rede:ProxyConfiavel", false);
if (proxyConfiavel)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}
// Control Tower (F4-0275): the platform administrators, their own tables and role (PLATFORM_DATABASE_URL, never the application credential) and the realm `control`. The operator console reaches the
// same tables with its own credential (it is a member of the platform role), which is how `operar criar-super-admin` runs.
builder.Services.AddPlataforma(
    provider => DatabaseUrl.Resolve(provider.GetRequiredService<IConfiguration>().GetConnectionString("Platform"), provider.GetRequiredService<IConfiguration>()["PLATFORM_DATABASE_URL"]) ?? operatorConnection,
    provider => PlataformaConfiguration.Opcoes(provider.GetRequiredService<IConfiguration>()),
    // The acts on organizations (F4-0277) use the PLATFORM credential with its narrow privilege (migration 0361), only in the web host: the operator credential never enters it.
    viaCredencialDaPlataforma: !operatorConsole);
// The routines of the subscription (F4-0286): end of trial, of tolerance and of the reading window, schedules and cancellations, run every Flow4Tech:Plataforma:AssinaturaRotinaSegundos seconds (default 60; 0 turns it off). Idempotent: several instances may run it.
builder.Services.AddRotinaDaAssinatura(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Plataforma:AssinaturaRotinaSegundos", 60);
    return seconds > 0 && !operatorConsole && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
// The notice of the archiving (F4-0317): 15 days before a month leaves the hot layer the owner is told once; the round runs every Flow4Tech:Plataforma:AvisoDeArquivamentoSegundos seconds (default 21600; 0 turns it off).
builder.Services.AddAvisoDeArquivamento(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var seconds = configuration.GetValue("Flow4Tech:Plataforma:AvisoDeArquivamentoSegundos", 21600);
    return seconds > 0 && !operatorConsole && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
});
// Monthly archiving (F4-0318, ADR-036): exists only when the cold layer is configured (COLD_STORAGE_MASTER_KEY). The routine is OFF unless Flow4Tech:Arquivamento:Ligado is true, and it only DELETES when
// Flow4Tech:Arquivamento:Apagar is true AND the cold layer is S3 (disk is dev only): the first real run needs a manual pg_dump and the owner's OK (docs/agents/dados-e-tenant.md). The hot period is the one of the Control Tower (plan over global, F4-0351);
// the window (JanelaInicioUtc..JanelaFimUtc, default 06..09 UTC) keeps it out of the peak.
// The request of a restoration (F4-0319) never reads the cold layer, so it is always there; the restoring routine below needs the layer. The Control Tower asks through the same register.
builder.Services.AddPedidosDeRestauracao();
builder.Services.AddSingleton<Flow4Tech.Plataforma.Application.IPedidoDeRestauracaoDeArquivo, PedidoDeRestauracaoDoControl>();
if (!string.IsNullOrWhiteSpace(builder.Configuration["COLD_STORAGE_MASTER_KEY"]) && !operatorConsole)
{
    builder.Services.AddArmazenamentoFrio(builder.Configuration);
    builder.Services.AddSingleton<IArquivoDoPacote, ArquivoDoPacoteNaCamadaFria>();
    builder.Services.AddSingleton<IGarantidorDeAgregadosDoMes, GarantidorDeAgregadosDoMes>();
    builder.Services.AddSingleton<IPrazosQuentes, PrazosQuentesDaPlataforma>();
    // Restoration of archived months (F4-0319): the routine runs every Flow4Tech:Arquivamento:RestauracaoSegundos (default 15; 0 off) and keeps the month RestauracaoDias days (default 30) before the archiving takes it again.
    builder.Services.AddSingleton<IAvisoDeRestauracao, AvisoDeRestauracaoNoCentro>();
    builder.Services.AddRestauracaoDeArquivo(
        provider => TimeSpan.FromDays(provider.GetRequiredService<IConfiguration>().GetValue("Flow4Tech:Arquivamento:RestauracaoDias", 30)),
        provider =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            var seconds = configuration.GetValue("Flow4Tech:Arquivamento:RestauracaoSegundos", 15);
            return seconds > 0 && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")) ? TimeSpan.FromSeconds(seconds) : null;
        });
    builder.Services.AddArquivamentoMensal(
        provider =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            return configuration.GetValue("Flow4Tech:Arquivamento:Apagar", false) && !string.IsNullOrWhiteSpace(configuration["COLD_STORAGE_S3_ENDPOINT"]);
        },
        provider =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            return configuration.GetValue("Flow4Tech:Arquivamento:Ligado", false) && !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default"))
                ? new ConfiguracaoDoArquivamento(TimeSpan.FromMinutes(configuration.GetValue("Flow4Tech:Arquivamento:IntervaloMinutos", 60)), configuration.GetValue("Flow4Tech:Arquivamento:JanelaInicioUtc", 6), configuration.GetValue("Flow4Tech:Arquivamento:JanelaFimUtc", 9))
                : null;
        });
}

// The operator console issues and reads no token, so it needs no signing key; it still reaches Sessoes (an operator revocation closes the impersonations left without a session, F4-0288).
builder.Services.Replace(ServiceDescriptor.Singleton<IEmissorDeTokens>(provider => operatorConsole
    ? new EmissorDoConsoleDeOperacao()
    : new JwtEmissorDeTokens(
        provider.GetRequiredService<IClock>(),
        SessionConfiguration.Tokens(provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<IHostEnvironment>()))));
// Login protection (ticket 08, spec 5.5): the thresholds are the system layer of the bloqueio.* settings (Flow4Tech:Identidade:Bloqueio:{FalhasEmail,FalhasOperacional,BloqueioBaseSegundos,
// BloqueioMaximoMinutos,FalhasPorIp,ContasPorIp,IpsPorConta}), read when the limiter is first needed (AddIdentidade builds it from ISettings), after every configuration source is loaded.
builder.Services.Replace(ServiceDescriptor.Singleton<ISeloDeTransacao>(provider => new SeloDeTransacaoHmac(
    SessionConfiguration.Tokens(provider.GetRequiredService<IConfiguration>(), provider.GetRequiredService<IHostEnvironment>()).AppKey,
    provider.GetRequiredService<IClock>())));
builder.Services.Replace(ServiceDescriptor.Singleton<IResponseTimeFloor>(provider => new ResponseTimeFloor(
    TimeSpan.FromMilliseconds(provider.GetRequiredService<IConfiguration>().GetValue("Flow4Tech:Identidade:TempoMinimoDeLoginMs", 400)))));
builder.Services.AddSingleton(provider => SessionConfiguration.Origins(provider.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<IUnidadesDaConta, UnidadesDaContaAdapter>();
builder.Services.AddSingleton<IAplicadorDeConvite, AplicadorDeConviteAdapter>();
builder.Services.AddScoped<RequestContextAccessor>();
builder.Services.AddScoped<IRequestContext>(provider => provider.GetRequiredService<RequestContextAccessor>());
// The one session source: the access token of the Authorization header, checked against the session row on every request (ticket 04). There is no test door.
builder.Services.AddScoped<ISessionSource, BearerSessionSource>();

var app = builder.Build();
PlataformaConfiguration.AvisarSeOEnderecoNaoEConfiavel(app.Configuration, app.Environment, app.Logger);
if (!string.IsNullOrWhiteSpace(app.Configuration["ASSISTENTE_MASTER_KEY"]) && !app.Services.GetRequiredService<ICofreDeChaves>().Disponivel)
{
    app.Logger.LogError("ASSISTENTE_MASTER_KEY is set but is not 32 bytes in base64: the AI assistant stays unavailable. Generate one with: openssl rand -base64 32");
}

// The operator console runs one command and exits; it needs no signing key.
if (operatorConsole)
{
    return await ConsoleDeOperacao.RunAsync(app.Services, args[1..], Console.Out, !Console.IsOutputRedirected, CancellationToken.None);
}

// Fail fast: outside Development/Testing the host does not start without the token signing key (Flow4Tech:Tokens:AppKey). The build-time OpenAPI generator
// (`-p:GenerateContract=true`) loads the host only to read its routes, serves nothing and has no secrets, so the check is skipped for it.
if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider")
{
    try
    {
        _ = app.Services.GetRequiredService<IEmissorDeTokens>();
    }
    catch (InvalidOperationException ex)
    {
        // A message and exit code 2 (bad configuration), not an unhandled exception with a stack trace: the text names the variable and the rule, never the key (F4-0267).
        await Console.Error.WriteLineAsync($"startup: invalid token configuration, the host will not start: {ex.Message}");
        return 2;
    }
}

if (proxyConfiavel)
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<CorrelationMiddleware>();
app.UseMiddleware<RouteGuardsMiddleware>();
app.UseMiddleware<RepousoMiddleware>();
app.UseMiddleware<RequestContextMiddleware>();
app.UseMiddleware<PermissionMiddleware>();
app.UseMiddleware<FuncionalidadeMiddleware>();
app.UseMiddleware<ControlMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/version", () => TypedResults.Ok(new VersionInfo(
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")))
    .WithName("getVersion")
    .RequirePermission(SistemaPermissions.VerVersao);

app.MapGet("/health/live", () => TypedResults.Ok(new HealthStatus("live")))
    .WithName("getHealthLive");

app.MapGet("/health/ready", async (IConfiguration configuration, CancellationToken cancellationToken) =>
{
    var connectionString = configuration.GetConnectionString("Default");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    try
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand("SELECT 1", connection);
        await command.ExecuteScalarAsync(timeout.Token);
        return Results.Ok(new HealthStatus("ready", BuildInfo.Commit(configuration)));
    }
    catch (Exception ex) when (ex is NpgsqlException or OperationCanceledException or InvalidOperationException or ArgumentException)
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
})
.WithName("getHealthReady")
.Produces<HealthStatus>()
.Produces(StatusCodes.Status503ServiceUnavailable);

app.MapOrganizacao();
app.MapSessao();
app.MapImpersonacao();
app.MapControl();
app.MapControlOrganizacoes();
app.MapControlImpersonacao();
app.MapControlUsuarios();
app.MapControlAuditoria();
app.MapControlParametros();
app.MapControlPlanos();
app.MapControlRetencao();
app.MapControlAssinaturas();
app.MapControlCobranca();
app.MapControlFuncionalidadesEComunicados();
app.MapAppPlataforma();
app.MapAssinaturaDoApp();
app.MapControlOperacao();
app.MapControlVisaoGeral();
app.MapAcesso();
app.MapConfiguracao();
app.MapAgenda();
app.MapCardapio();
app.MapMargem();
app.MapSimulador();
app.MapEstoque();
app.MapCompras();
app.MapEquipe();
app.MapComissoes();
app.MapRelatorios();
app.MapRelatoriosAgregados();
app.MapPacoteDoContador();
app.MapDashboard();
app.MapPainelAoVivo();
app.MapResumoDoDia();
app.MapFinanceiro();
app.MapContasFinanceiras();
app.MapContasAReceber();
app.MapFluxoDeCaixa();
app.MapOrcamento();
app.MapCalendario();
app.MapFinanceiroDoEvento();
app.MapResultadoDoEvento();
app.MapCozinha();
app.MapFilaDePreparo();
app.MapResumoDaCozinha();
app.MapImpressaoDaCozinha();
app.MapAssistente();
app.MapConversasDoAssistente();
app.MapDadosDoAssistente();
app.MapConsumoDoAssistente();
app.MapPropostasDoAssistente();
app.MapAvisos();
app.MapRestauracaoDeArquivo();
app.MapImportacaoDeEstoque();
app.MapImportacaoDeCadastros();
app.MapImportacaoEmMassa();
app.MapNfe();
app.MapCaixa();
app.MapComandas();
app.MapComandasFluxo();
app.MapMesas();
app.MapReservas();
app.MapPagamentos();
app.MapClientes();
app.MapFiado();
app.MapPerfis();
app.MapPromocoes();
app.MapPermissoesDoUsuario(moduleCatalog);

// Fail fast: a route without a catalog permission (or with an unknown one) stops the host from starting.
RoutePermissions.EnsureValid(
    ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints),
    moduleCatalog.ToHashSet(StringComparer.Ordinal));

await app.RunAsync();
return 0;

internal sealed record VersionInfo(string Version);

internal sealed record HealthStatus(string Status, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Commit = null);

internal partial class Program;
