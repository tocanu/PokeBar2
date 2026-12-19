using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Pokebar.Core.Diagnostics;
using Pokebar.Core.Localization;
using Pokebar.DesktopPet.Logging;
using Serilog;

namespace Pokebar.DesktopPet;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    private readonly ExceptionStormGuard _stormGuard = new();
    private bool _fatalShown;

    private Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        // ── Instância única ────────────────────────────────────────────────────
        // Mutex nomeado por usuário — permite que dois usuários do mesmo PC
        // rodem o app independentemente, mas bloqueia segunda instância no mesmo login.
        _instanceMutex = new Mutex(initiallyOwned: true,
            name: $"Global\\Pokebar_SingleInstance_{Environment.UserName}",
            out bool createdNew);

        if (!createdNew)
        {
            // Já existe uma instância rodando — avisar e sair silenciosamente
            System.Windows.MessageBox.Show(
                "Pokebar já está rodando.\nVerifique o ícone na bandeja do sistema.",
                "Pokebar",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            _instanceMutex.Dispose();
            Shutdown(0);
            return;
        }

        base.OnStartup(e);

        // Configurar logging antes de qualquer outra coisa
        LoggerSetup.ConfigureLogger();

        // Inicializar localização (detecta idioma do sistema ou salvo)
        _ = Localizer.Instance;
        Log.Information("Locale: {Culture}", Localizer.Instance.Culture);

        // Captura global de exceções não tratadas
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        Log.Information("Application startup complete");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("Application exiting with code {ExitCode}", e.ApplicationExitCode);
        LoggerSetup.CloseLogger();

        // Liberar mutex de instância única
        try { _instanceMutex?.ReleaseMutex(); } catch { /* já liberado */ }
        _instanceMutex?.Dispose();

        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception;
        Log.Fatal(exception, "Unhandled exception in AppDomain. IsTerminating: {IsTerminating}", e.IsTerminating);

        if (e.IsTerminating)
        {
            System.Windows.MessageBox.Show(
                Localizer.Get("error.fatal.message", exception?.Message ?? "Unknown"),
                Localizer.Get("error.fatal.title"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true; // Impede que o app feche

        var verdict = _stormGuard.Record(DateTime.UtcNow);

        if (verdict == StormVerdict.Suppress)
        {
            Log.Error(e.Exception, "Unhandled exception in UI thread (dialogo ja aberto)");
            return;
        }

        if (verdict == StormVerdict.Shutdown)
        {
            Log.Fatal(e.Exception, "Enxurrada de excecoes na UI thread - encerrando");
            if (_fatalShown) return;
            _fatalShown = true;
            System.Windows.MessageBox.Show(
                Localizer.Get("error.fatal.message", e.Exception.Message),
                Localizer.Get("error.fatal.title"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        Log.Error(e.Exception, "Unhandled exception in UI thread");
        try
        {
            System.Windows.MessageBox.Show(
                Localizer.Get("error.ui.message", e.Exception.Message),
                Localizer.Get("error.ui.title"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            _stormGuard.DialogClosed();
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unobserved task exception");
        e.SetObserved(); // Marca como observada para não crashar o app
    }
}

