using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class BookmarksViewModel : FilterableListViewModel<BookmarkEntry>
{
    private readonly BookmarkService bookmarkService;
    private readonly BrowserProfileLocator profileLocator;
    private readonly ShellService shellService;
    private readonly AppLogger logger;

    private bool onlyMatches;
    private bool isBusy;
    private BookmarkEntry? selectedBookmark;
    private string summaryText = "Закладки ещё не читались";
    private string statusText = "Нажмите «Обновить», чтобы прочитать закладки.";

    public BookmarksViewModel(
        BookmarkService bookmarkService,
        BrowserProfileLocator profileLocator,
        ShellService shellService,
        AppLogger logger)
    {
        this.bookmarkService = bookmarkService;
        this.profileLocator = profileLocator;
        this.shellService = shellService;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
        OpenCommand = new RelayCommand(OpenSelected, () => selectedBookmark is not null);
        CopyCommand = new RelayCommand(CopySelected, () => selectedBookmark is not null);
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

    public BookmarkEntry? SelectedBookmark
    {
        get => selectedBookmark;
        set
        {
            if (SetProperty(ref selectedBookmark, value))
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
        StatusText = "Чтение закладок браузеров...";

        try
        {
            var profiles = await Task.Run(profileLocator.FindProfiles).ConfigureAwait(true);
            var entries = await bookmarkService.ReadAsync(profiles, CancellationToken.None).ConfigureAwait(true);

            Items.Clear();
            foreach (var entry in entries)
            {
                Items.Add(entry);
            }

            View.Refresh();
            OnPropertyChanged(nameof(CountText));

            var suspicious = entries.Count(entry => entry.IsSuspicious);

            SummaryText = profiles.Count == 0
                ? "Профили браузеров не найдены — браузеры не установлены или ещё не запускались"
                : $"Профилей: {profiles.Count} · закладок: {entries.Count} · подозрительных: {suspicious}";

            StatusText = profiles.Count == 0
                ? "Нечего читать"
                : $"Обновлено в {DateTime.Now:HH:mm:ss}";

            logger.Info($"Закладки обновлены: профилей {profiles.Count}, записей {entries.Count}.");
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось прочитать закладки браузеров", exception);
            SummaryText = "Закладки недоступны";
            StatusText = "Ошибка чтения, подробности в журнале";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OpenSelected()
    {
        if (selectedBookmark is not null)
        {
            shellService.OpenUrl(selectedBookmark.Url);
        }
    }

    private void CopySelected()
    {
        if (selectedBookmark is not null)
        {
            shellService.CopyToClipboard(selectedBookmark.Url);
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not BookmarkEntry bookmark)
        {
            return false;
        }

        if (OnlyMatches && !bookmark.IsSuspicious)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();
        return ContainsText(bookmark.Url, search)
            || ContainsText(bookmark.Title, search)
            || ContainsText(bookmark.Folder, search)
            || ContainsText(bookmark.Browser, search)
            || ContainsText(bookmark.MatchedKeyword, search);
    }
}
