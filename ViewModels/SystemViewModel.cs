using System.Collections.ObjectModel;
using System.Windows.Input;
using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class SystemViewModel : FilterableListViewModel<SystemItem>
{
    private readonly SystemInventoryService inventoryService;
    private readonly ShellService shellService;
    private readonly AppLogger logger;
    private SteamAccount? selectedAccount;
    private bool isBusy;

    public SystemViewModel(SystemInventoryService inventoryService, ShellService shellService, AppLogger logger)
    {
        this.inventoryService = inventoryService;
        this.shellService = shellService;
        this.logger = logger;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !isBusy);
        OpenSteamProfileCommand = new RelayCommand(OpenSteamProfile, () => selectedAccount is not null);
    }

    public ObservableCollection<SteamAccount> SteamAccounts { get; } = new();

    public ICommand RefreshCommand { get; }

    public ICommand OpenSteamProfileCommand { get; }

    public string SteamSummary => SteamAccounts.Count == 0
        ? "Локальные аккаунты Steam не найдены (или Steam не установлен)"
        : $"Аккаунтов Steam на этом компьютере: {SteamAccounts.Count}";

    public SteamAccount? SelectedAccount
    {
        get => selectedAccount;
        set
        {
            if (SetProperty(ref selectedAccount, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public async Task RefreshAsync()
    {
        if (isBusy)
        {
            return;
        }

        isBusy = true;
        CommandManager.InvalidateRequerySuggested();

        try
        {
            var items = await Task.Run(inventoryService.CollectSystemItems).ConfigureAwait(true);
            var accounts = await Task.Run(inventoryService.ReadSteamAccounts).ConfigureAwait(true);

            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            SteamAccounts.Clear();
            foreach (var account in accounts)
            {
                SteamAccounts.Add(account);
            }

            OnPropertyChanged(nameof(SteamSummary));
        }
        catch (Exception exception)
        {
            logger.Error("Не удалось собрать сведения о системе", exception);
        }
        finally
        {
            isBusy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void OpenSteamProfile()
    {
        if (selectedAccount is not null)
        {
            shellService.OpenUrl(selectedAccount.ProfileUrl);
        }
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not SystemItem systemItem)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();
        return ContainsText(systemItem.Section, search)
            || ContainsText(systemItem.Name, search)
            || ContainsText(systemItem.Value, search);
    }
}
