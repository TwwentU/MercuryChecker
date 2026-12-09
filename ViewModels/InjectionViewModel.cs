using System.ComponentModel;
using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class InjectionViewModel : FilterableListViewModel<InjectionFinding>
{
    private readonly InjectionScannerService scanner;
    private readonly ShellService shellService;
    private readonly AppLogger logger;
    private InjectionFinding? selectedItem;
    private bool isBusy;
    private bool onlySuspicious;
    private string statusText = "Игра не запущена";

    public InjectionViewModel(InjectionScannerService scanner, ShellService shellService, AppLogger logger)
    {
        this.scanner = scanner;
        this.shellService = shellService;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
        RevealCommand = new RelayCommand(
            () => shellService.RevealInExplorer(selectedItem?.ModulePath),
            () => selectedItem is not null);
    }

    public ICommand RefreshCommand { get; }

    public ICommand RevealCommand { get; }

    public InjectionFinding? SelectedItem
    {
        get => selectedItem;
        set => SetProperty(ref selectedItem, value);
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool OnlySuspicious
    {
        get => onlySuspicious;
        set
        {
            if (SetProperty(ref onlySuspicious, value))
            {
                View.Refresh();
                OnPropertyChanged(nameof(CountText));
            }
        }
    }

    public async Task RefreshAsync()
    {
        if (isBusy)
        {
            return;
        }

        IsBusy = true;

        try
        {
            var items = await Task.Run(scanner.Scan).ConfigureAwait(true);

            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            var suspicious = items.Count(item => item.IsSuspicious);
            StatusText = items.Count == 0
                ? "GTA 5 / RageMP не запущены — модули процесса недоступны"
                : $"Модулей в процессе игры: {items.Count} · подозрительных: {suspicious}";

            logger.Info($"Чтение модулей игры завершено, модулей: {items.Count}, подозрительных: {suspicious}.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось прочитать модули процесса игры", exception);
            StatusText = "Ошибка чтения модулей процесса";
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not InjectionFinding finding)
        {
            return false;
        }

        if (OnlySuspicious && !finding.IsSuspicious)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();

        return ContainsText(finding.ModuleName, search)
            || ContainsText(finding.ProcessName, search)
            || ContainsText(finding.ModulePath, search)
            || ContainsText(finding.Reason, search)
            || ContainsText(finding.Company, search);
    }
}
