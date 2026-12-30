using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Inventory.Desktop.Api;
using Inventory.Desktop.Localization;
using Inventory.Desktop.Services;
using Inventory.Desktop.ViewModels;
using Inventory.Desktop.ViewModels.Infrastructure;
using Inventory.Desktop.ViewModels.Pages;
using Inventory.Desktop.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Inventory.Desktop;

/// <summary>Composition root: Generic Host (configuration, logging, DI) and application start.</summary>
public sealed partial class App : Application
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Indian conventions for dates and numbers (dd-MM-yyyy) in every control, including date pickers.
        var culture = System.Globalization.CultureInfo.GetCultureInfo("en-IN");
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        Views.Components.UiBehaviors.Register();
        _host = CreateHost(e.Args);
        _host.Start();
        DispatcherUnhandledException += OnUnhandledException;

        var services = _host.Services;
        Loc.Instance.ApplyCulture();
        services.GetRequiredService<ThemeService>().ApplyAll();
        var window = services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            // Process exit is the one place where waiting synchronously is acceptable.
            _host.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    internal static IHost CreateHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });
        // Debug output only: no credentials or records are logged, and nothing is written outside the machine.
        // (The Windows Event Log provider is not used: creating its source needs administrator rights.)
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();

        var baseAddress = new Uri(builder.Configuration["Api:BaseAddress"] ?? "http://127.0.0.1:5080/", UriKind.Absolute);
        if (!baseAddress.IsLoopback)
        {
            // The API is local-only (ADR-13); the client must never be pointed at another machine.
            throw new InvalidOperationException("Api:BaseAddress must be a loopback address (127.0.0.1 or localhost).");
        }

        var timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Api:TimeoutSeconds", 60));
        builder.Services.AddSingleton(builder.Configuration.GetSection("DemoLogin").Get<DemoLoginOptions>() ?? new DemoLoginOptions());
        builder.Services.AddDesktopServices(baseAddress, timeout);
        return builder.Build();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var logger = _host?.Services.GetService<ILogger<App>>();
        if (logger is not null)
        {
            Log.Unhandled(logger, e.Exception);
        }

        WriteErrorLog(e.Exception);
        e.Handled = true;

        // One dialog at a time: a dialog pumps messages, so a repeating fault must not open dialogs recursively.
        if (_showingError)
        {
            return;
        }

        _showingError = true;
        try
        {
            ShowUnexpectedError();
        }
        finally
        {
            _showingError = false;
        }
    }

    private bool _showingError;

    private const long MaxErrorLogBytes = 5 * 1024 * 1024;

    private string? _lastLoggedError;

    /// <summary>
    /// Local, per-user error log for diagnosis (exception type, message and stack only; never tokens or passwords).
    /// A fault that repeats on every layout pass is written once, and the file starts again beyond 5 MB.
    /// </summary>
    private void WriteErrorLog(Exception exception)
    {
        var signature = $"{exception.GetType().FullName}|{exception.Message}|{exception.InnerException?.Message}";
        if (signature == _lastLoggedError)
        {
            return;
        }

        _lastLoggedError = signature;
        try
        {
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InventorySystem", "Desktop");
            System.IO.Directory.CreateDirectory(folder);
            var path = System.IO.Path.Combine(folder, "errors.log");
            if (new System.IO.FileInfo(path) is { Exists: true, Length: > MaxErrorLogBytes })
            {
                System.IO.File.Delete(path);
            }

            System.IO.File.AppendAllText(path, $"{DateTime.UtcNow:O} {exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (System.IO.IOException)
        {
            // diagnosis only; never fail the application because of the log
        }
        catch (UnauthorizedAccessException)
        {
            // as above
        }
    }

    private void ShowUnexpectedError()
    {
        // Keep the application running; nothing is reported as saved unless the API confirmed it.
        MessageBox.Show(
            MainWindow,
            Loc.Instance["Error.Unexpected.Detail"],
            Loc.Instance["Error.Unexpected.Title"],
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }
}

internal static partial class Log
{
    [LoggerMessage(EventId = 2000, Level = LogLevel.Error, Message = "Unhandled exception in the desktop client")]
    public static partial void Unhandled(ILogger logger, Exception exception);
}

/// <summary>Service registration (also used by tests to build the same graph).</summary>
public static class DesktopServiceCollectionExtensions
{
    public static IServiceCollection AddDesktopServices(this IServiceCollection services, Uri baseAddress, TimeSpan timeout)
    {
        services.AddSingleton(_ => new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,             // loopback only: never consult system proxies (no network discovery traffic)
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        })
        {
            BaseAddress = baseAddress,
            Timeout = timeout,
        });
        services.AddSingleton<ApiSession>();
        services.AddSingleton<ApiClient>();
        services.AddSingleton<InventoryApi>();

        services.AddSingleton<PreferenceStore>();
        services.AddSingleton<PhoneScanReceiver>();
        services.AddSingleton<UsbScanReceiver>();
        services.AddSingleton(provider => new ScanSessionService(TimeProvider.System, provider.GetRequiredService<UserSession>()));
        services.AddSingleton<ThemeService>();
        services.AddSingleton<UserSession>();
        services.AddSingleton<CapabilityProbe>();
        services.AddSingleton<ReferenceData>();
        services.AddSingleton<StatusFeed>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<PageContext>();
        services.AddSingleton<Navigator>(sp =>
        {
            var navigator = new Navigator(key => (PageViewModel)sp.GetRequiredService(PageRegistry.TypeOf(key)), sp.GetRequiredService<UserSession>());
            sp.GetRequiredService<PageContext>().Navigator = navigator;
            return navigator;
        });

        services.AddSingleton<SignInViewModel>();
        services.AddSingleton<SetupViewModel>();
        services.AddSingleton<ChangePasswordViewModel>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<MainWindow>();

        foreach (var type in PageRegistry.AllTypes)
        {
            services.AddTransient(type);
        }

        return services;
    }
}
