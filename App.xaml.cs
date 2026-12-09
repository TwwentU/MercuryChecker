using System.Windows;
using PcChecker.Services;
using PcChecker.ViewModels;
using PcChecker.Views;

namespace PcChecker;

public partial class App : Application
{
    private AppLogger? logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        logger = new AppLogger();
        logger.Info($"Запуск MercuryChecker, версия {typeof(App).Assembly.GetName().Version}.");

        var splash = new SplashWindow();
        splash.Show();

        try
        {
            splash.SetStatus("Подготовка сканера...");
            SQLitePCL.Batteries_V2.Init();
            logger.Info("SQLite-провайдер инициализирован.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось инициализировать SQLite-провайдер, история браузеров будет недоступна", exception);
        }

        DispatcherUnhandledException += (_, args) =>
        {
            logger?.Error("Необработанное исключение", args.Exception);
            MessageBox.Show(
                $"Произошла непредвиденная ошибка: {args.Exception.Message}{Environment.NewLine}{Environment.NewLine}Журнал: {logger?.LogFilePath}",
                "PC-Checker",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        splash.SetStatus("Почти готово...");
        await splash.FinishAsync(TimeSpan.FromSeconds(3.4));

        var consentWindow = new ConsentWindow();
        var consentGiven = consentWindow.ShowDialog() == true;

        if (!consentGiven)
        {
            logger.Info("Пользователь отказался от проверки, приложение закрывается.");
            Shutdown();
            return;
        }

        logger.Info("Согласие на проверку получено.");

        var mainWindow = new MainWindow(new MainViewModel(new DialogService(), logger));
        MainWindow = mainWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        logger?.Info("Приложение закрыто.");
        base.OnExit(e);
    }
}
