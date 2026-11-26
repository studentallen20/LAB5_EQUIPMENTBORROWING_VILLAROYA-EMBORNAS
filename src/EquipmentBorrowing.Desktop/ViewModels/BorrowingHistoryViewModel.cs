using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.ApiClient;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class BorrowingHistoryViewModel : ViewModelBase
{
    private readonly BorrowingApiClient _apiClient;

    // Search & Filter (UC-09)
    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _statusFilter = "All"; // "All", "Active", "Returned"

    [ObservableProperty]
    private string _sortField = "BorrowDate"; // "BorrowDate", "DueDate"

    [ObservableProperty]
    private bool _sortAscending = false;

    [ObservableProperty]
    private ObservableCollection<BorrowingDto> _searchResults = new();

    // Student History (UC-07)
    [ObservableProperty]
    private ObservableCollection<StudentDto> _studentsList = new();

    [ObservableProperty]
    private StudentDto? _selectedHistoryStudent;

    [ObservableProperty]
    private ObservableCollection<BorrowingDto> _studentHistoryList = new();

    // Equipment History (UC-08)
    [ObservableProperty]
    private ObservableCollection<EquipmentDto> _equipmentList = new();

    [ObservableProperty]
    private EquipmentDto? _selectedHistoryEquipment;

    [ObservableProperty]
    private ObservableCollection<BorrowingDto> _equipmentHistoryList = new();

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isError;

    public BorrowingHistoryViewModel(BorrowingApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var studentsResult = await _apiClient.GetStudentsAsync();
            if (studentsResult.Success && studentsResult.Data != null)
                StudentsList = new ObservableCollection<StudentDto>(studentsResult.Data);

            var eqResult = await _apiClient.GetEquipmentAsync();
            if (eqResult.Success && eqResult.Data != null)
                EquipmentList = new ObservableCollection<EquipmentDto>(eqResult.Data);

            await ExecuteSearchAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ExecuteSearchAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            string apiSort = SortField == "DueDate" ? "expectedReturnDate" : "borrowedDate";
            string apiDir = SortAscending ? "asc" : "desc";

            var result = await _apiClient.GetBorrowingsAsync(
                SearchQuery,
                StatusFilter,
                apiSort,
                apiDir);

            if (result.Success && result.Data != null)
            {
                SearchResults = new ObservableCollection<BorrowingDto>(result.Data);
                IsError = false;
                if (!SearchResults.Any())
                {
                    StatusMessage = "No borrowing records match your criteria.";
                }
            }
            else
            {
                IsError = true;
                StatusMessage = result.Message;
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ResetSearchAsync()
    {
        SearchQuery = string.Empty;
        StatusFilter = "All";
        SortField = "BorrowDate";
        SortAscending = false;
        await ExecuteSearchAsync();
    }

    [RelayCommand]
    public async Task LoadStudentHistoryAsync()
    {
        if (SelectedHistoryStudent == null)
        {
            StudentHistoryList.Clear();
            return;
        }

        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.GetStudentBorrowingsAsync(SelectedHistoryStudent.Id);
            if (result.Success && result.Data != null)
            {
                StudentHistoryList = new ObservableCollection<BorrowingDto>(result.Data);
                IsError = false;
                if (!StudentHistoryList.Any())
                {
                    StatusMessage = $"No borrowing records found for {SelectedHistoryStudent.FullName}.";
                }
            }
            else
            {
                IsError = true;
                StatusMessage = result.Message;
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task LoadEquipmentHistoryAsync()
    {
        if (SelectedHistoryEquipment == null)
        {
            EquipmentHistoryList.Clear();
            return;
        }

        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.GetEquipmentBorrowingsAsync(SelectedHistoryEquipment.Id);
            if (result.Success && result.Data != null)
            {
                EquipmentHistoryList = new ObservableCollection<BorrowingDto>(result.Data);
                IsError = false;
                if (!EquipmentHistoryList.Any())
                {
                    StatusMessage = $"No borrowing history found for {SelectedHistoryEquipment.Name}.";
                }
            }
            else
            {
                IsError = true;
                StatusMessage = result.Message;
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectedHistoryStudentChanged(StudentDto? value)
    {
        _ = LoadStudentHistoryAsync();
    }

    partial void OnSelectedHistoryEquipmentChanged(EquipmentDto? value)
    {
        _ = LoadEquipmentHistoryAsync();
    }
}
