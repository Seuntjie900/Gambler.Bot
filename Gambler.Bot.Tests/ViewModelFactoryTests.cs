using Gambler.Bot.Classes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gambler.Bot.Tests;

/// <summary>Each fake has the constructor shape of real view models in the app.</summary>
public class ViewModelFactoryTests
{
    // most view models: (ILogger)
    public class LoggerOnly(ILogger logger) { public ILogger Logger { get; } = logger; }

    // MainWindowViewModel: (ILogger<T>)
    public class TypedLogger(ILogger<TypedLogger> logger) { public ILogger Logger { get; } = logger; }

    // LiveChartsViewModel: (ILogger, bool isLive = true)
    public class WithDefault(ILogger logger, bool isLive = true) { public bool IsLive { get; } = isLive; }

    // HistoricChartsViewModel: (ILogger, AutoBet)
    public class Bot { }
    public class WithArgument(ILogger logger, Bot bot) { public Bot Bot { get; } = bot; }

    // LoginViewModel: (AutoBet, ILogger) and (ILogger); nothing registers the bot
    public class TwoConstructors
    {
        public TwoConstructors(Bot bot, ILogger logger) => UsedBot = true;
        public TwoConstructors(ILogger logger) { }
        public bool UsedBot { get; }
    }

    public class Service { }
    public class WithService(ILogger logger, Service service) { public Service Service { get; } = service; }

    sealed class Categories : ILoggerProvider
    {
        public List<string> Created { get; } = new();
        public ILogger CreateLogger(string categoryName)
        {
            Created.Add(categoryName);
            return Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        }
        public void Dispose() { }
    }

    static (IViewModelFactory Factory, Categories Categories) Build(Action<IServiceCollection>? configure = null)
    {
        var categories = new Categories();
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(categories));
        services.AddSingleton<IViewModelFactory, ViewModelFactory>();
        configure?.Invoke(services);
        return (services.BuildServiceProvider().GetRequiredService<IViewModelFactory>(), categories);
    }

    [Fact]
    public void APlainLogger_IsNamedAfterTheViewModel()
    {
        var (factory, categories) = Build();

        var vm = factory.Create<LoggerOnly>();

        Assert.NotNull(vm.Logger);
        Assert.Contains(typeof(LoggerOnly).FullName!.Replace("+", "."), categories.Created);
    }

    [Fact]
    public void ATypedLogger_ComesFromTheContainer()
    {
        var (factory, _) = Build();

        Assert.NotNull(factory.Create<TypedLogger>().Logger);
    }

    [Fact]
    public void OptionalParameters_KeepTheirDefaults_UnlessGiven()
    {
        var (factory, _) = Build();

        Assert.True(factory.Create<WithDefault>().IsLive);
        Assert.False(factory.Create<WithDefault>(false).IsLive);
    }

    [Fact]
    public void Arguments_FillTheirParameters()
    {
        var (factory, _) = Build();
        var bot = new Bot();

        Assert.Same(bot, factory.Create<WithArgument>(bot).Bot);
    }

    [Fact]
    public void WithTwoConstructors_TheOneItCanFillIsUsed()
    {
        var (factory, _) = Build();

        Assert.False(factory.Create<TwoConstructors>().UsedBot);
        Assert.True(factory.Create<TwoConstructors>(new Bot()).UsedBot);
    }

    [Fact]
    public void OtherParameters_ComeFromTheContainer()
    {
        var service = new Service();
        var (factory, _) = Build(s => s.AddSingleton(service));

        Assert.Same(service, factory.Create<WithService>().Service);
    }

    [Fact]
    public void AGivenLogger_IsUsedAsIs()
    {
        var (factory, categories) = Build();
        var mine = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        Assert.Same(mine, factory.Create<LoggerOnly>(mine).Logger);
        Assert.DoesNotContain(typeof(LoggerOnly).FullName!.Replace("+", "."), categories.Created);
    }

    [Fact]
    public void Current_BeforeStartUp_SaysSo()
    {
        // only this test touches Current, and only to read it unset
        var e = Assert.Throws<InvalidOperationException>(() => ViewModelFactory.Current);
        Assert.Contains("start-up", e.Message);
    }
}
