using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class HistoryViewModel : FilterableListViewModel<BrowserVisit>
{
    private readonly BrowserHistoryService historyService;
    private readonly BrowserProfileLocator profileLocator;
    private readonly ShellService shellService;
    private readonly AppLogger logger;

    private bool onlyMatches;
    private bool isBusy;
    private BrowserVisit? selectedVisit;
    private string summaryText = "История ещё не читалась";
    private string statusText = "Нажмите «Обновить», чтобы прочитать историю браузеров.";

    public HistoryViewModel(
        BrowserHistoryService historyService,
        BrowserProfileLocator profileLocator,
        ShellService shellService,
        AppLogger logger)
    {
        this.historyService = historyService;
        this.profileLocator = profileLocator;
        this.shellService = shellService;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
        OpenCommand = new RelayCommand(OpenSelected, () => selectedVisit is not null);
        CopyCommand = new RelayCommand(CopySelected, () => selectedVisit is not null);
    }

    public ICommand RefreshCommand { get; }

    public ICommand OpenCommand { get; }

    public ICommand CopyCommand { get; }

    public bool OnlyMatches
    {
        get => onlyMatches;
        set
        {
            if (SetProperty(ref onlyMatches, value))
            {
                View.Refresh();
                OnPropertyChanged(nameof(CountText));
            }
        }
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

    public BrowserVisit? SelectedVisit
    {
        get => selectedVisit;
        set
        {
            if (SetProperty(ref selectedVisit, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string SummaryText
    {
        get => summaryText;
        private set => SetProperty(ref summaryText, value);
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
    }

    public async Task RefreshAsync()
    {
        if (isBusy)
        {
            return;
        }

        IsBusy = true;
        StatusText = "Чтение истории браузеров...";

        try
        {
            var profiles = await Task.Run(profileLocator.FindProfiles).ConfigureAwait(true);
            var visits = await historyService.ReadAsync(profiles, CancellationToken.None).ConfigureAwait(true);

            Items.Clear();
            foreach (var visit in visits)
            {
                Items.Add(visit);
            }

            View.Refresh();
            OnPropertyChanged(nameof(CountText));

            var suspicious = visits.Count(visit => visit.IsSuspicious);

            SummaryText = profiles.Count == 0
                ? "Профили браузеров не найдены — браузеры не установлены или ещё не запускались"
                : $"Профилей: {profiles.Count} · записей: {visits.Count} · подозрительных: {suspicious}";

            StatusText = profiles.Count == 0
                ? "Нечего читать"
                : $"Обновлено в {DateTime.Now:HH:mm:ss}";

            logger.Info($"История браузеров обновлена: профилей {profiles.Count}, записей {visits.Count}.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось прочитать историю браузеров", exception);
            SummaryText = "История недоступна";
            StatusText = "Ошибка чтения, подробности в журнале";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OpenSelected()
    {
        if (selectedVisit is not null)
        {
            shellService.OpenUrl(selectedVisit.Url);
        }
    }

    private void CopySelected()
    {
        if (selectedVisit is not null)
        {
            shellService.CopyToClipboard(selectedVisit.Url);
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not BrowserVisit visit)
        {
            return false;
        }

        if (OnlyMatches && !visit.IsSuspicious)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();
        return ContainsText(visit.Url, search)
            || ContainsText(visit.Title, search)
            || ContainsText(visit.Browser, search)
            || ContainsText(visit.Profile, search)
            || ContainsText(visit.MatchedKeyword, search);
    }
}
