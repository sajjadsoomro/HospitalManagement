using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public class PatientSearchViewModel : BaseViewModel
{
    private readonly IPatientDataManager _source;
    private readonly bool _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _pending;
    private string _term = "";
    private DateTime? _birth;
    private int _pages = 1;

    public PatientSearchViewModel(IPatientDataManager source, bool directory = false)
    {
        _source = source;
        _directory = directory;
        PreviousPageCommand = new AsyncRelayCommand(() => LoadAsync(CurrentPage - 1), () => CurrentPage > 1);
        NextPageCommand = new AsyncRelayCommand(() => LoadAsync(CurrentPage + 1), () => CurrentPage < _pages);
        ClearCommand = new RelayCommand(_ => { SearchTerm = ""; BirthDate = null; });
        if (directory) _ = RefreshAsync();
    }

    public ObservableCollection<PatientModel> Patients { get; } = new();
    public string SearchTerm
    {
        get => _term;
        set { _term = value; OnPropertyChanged(nameof(SearchTerm)); _ = LoadAsync(1, true); }
    }
    public DateTime? BirthDate
    {
        get => _birth;
        set { _birth = value; OnPropertyChanged(nameof(BirthDate)); _ = LoadAsync(1, true); }
    }
    public int CurrentPage { get; private set; } = 1;
    public bool HasMatchingNames { get; private set; }
    public string PageStatus { get; private set; } = "Search before registering a new patient.";
    public ICommand PreviousPageCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand ClearCommand { get; }
    public Task RefreshAsync() => LoadAsync(1);

    private async Task LoadAsync(int page, bool debounce = false)
    {
        _pending?.Cancel();
        using var request = new CancellationTokenSource();
        _pending = request;
        var token = request.Token;
        var empty = string.IsNullOrWhiteSpace(_term) && !_birth.HasValue;
        Patients.Clear();
        HasMatchingNames = false;
        OnPropertyChanged(nameof(HasMatchingNames));
        PageStatus = "Searching…";
        OnPropertyChanged(nameof(PageStatus));
        try
        {
            if (!_directory && empty)
            {
                PageStatus = "Search before registering a new patient.";
                _pages = CurrentPage = 1;
                return;
            }
            if (debounce) await Task.Delay(300, token);
            await _gate.WaitAsync(token);
            try
            {
                var size = empty ? 25 : 10;
                var result = await _source.SearchAsync(_term, _birth, page, size, token);
                token.ThrowIfCancellationRequested();
                foreach (var patient in result.Items) Patients.Add(patient);
                HasMatchingNames = result.Items.GroupBy(p => p.FirstName + " " + p.LastName, StringComparer.OrdinalIgnoreCase)
                    .Any(group => group.Count() > 1);
                OnPropertyChanged(nameof(HasMatchingNames));
                CurrentPage = page;
                _pages = Math.Max(1, (result.Total + size - 1) / size);
                PageStatus = result.Total == 0 ? "No matching patients. Check spelling or birth date." :
                    $"Page {page} of {_pages}";
            }
            finally { _gate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch { if (!token.IsCancellationRequested) PageStatus = "Search unavailable. Try again before registering."; }
        finally
        {
            if (_pending == request)
            {
                _pending = null;
                OnPropertyChanged(nameof(PageStatus));
                OnPropertyChanged(nameof(CurrentPage));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }
}
