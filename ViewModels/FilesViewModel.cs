using PcChecker.Models;
using PcChecker.Services;

namespace PcChecker.ViewModels;

public sealed class FilesViewModel : FilterableListViewModel<FileFinding>
{
    private readonly ShellService shellService;
    private FileFinding? selectedFinding;

    public FilesViewModel(ShellService shellService)
    {
        this.shellService = shellService;
        RevealCommand = new RelayCommand(
            () => shellService.RevealInExplorer(selectedFinding?.FullPath),
            () => selectedFinding is not null);
    }

    public RelayCommand RevealCommand { get; }

    public FileFinding? SelectedFinding
    {
        get => selectedFinding;
        set => SetProperty(ref selectedFinding, value);
    }

    protected override bool MatchesFilter(object item)
    {
        if (item is not FileFinding finding)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var search = SearchText.Trim();
        return ContainsText(finding.FileName, search)
            || ContainsText(finding.FullPath, search)
            || ContainsText(finding.Reason, search)
            || ContainsText(finding.Category, search);
    }
}
