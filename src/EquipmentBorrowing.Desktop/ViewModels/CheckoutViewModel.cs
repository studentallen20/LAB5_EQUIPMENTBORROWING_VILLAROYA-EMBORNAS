using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.ApiClient;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class EquipmentSelectionItem : ObservableObject
{
    public EquipmentDto Equipment { get; }

    [ObservableProperty]
    private bool _isSelected;

    public EquipmentSelectionItem(EquipmentDto equipment, bool isSelected = false)
    {
        Equipment = equipment;
        _isSelected = isSelected;
    }
}

public partial class CheckoutViewModel : ViewModelBase
{
    private readonly BorrowingApiClient _apiClient;

    [ObservableProperty]
    private ObservableCollection<StudentDto> _students = new();

    [ObservableProperty]
    private StudentDto? _selectedStudent;

    [ObservableProperty]
    private ObservableCollection<EquipmentSelectionItem> _availableEquipment = new();

    [ObservableProperty]
    private DateTimeOffset _expectedReturnDate = DateTimeOffset.Now.AddDays(7);

    [ObservableProperty]
    private bool _simulateTransactionFailure;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    private string _studentLoanInfo = string.Empty;

    public CheckoutViewModel(BorrowingApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [RelayCommand]
    public async Task LoadFormDataAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var studentsResult = await _apiClient.GetStudentsAsync();
            if (!studentsResult.Success)
            {
                IsError = true;
                StatusMessage = studentsResult.Message;
                return;
            }
            Students = new ObservableCollection<StudentDto>(studentsResult.Data ?? new());

            var eqResult = await _apiClient.GetEquipmentAsync(available: true);
            if (!eqResult.Success)
            {
                IsError = true;
                StatusMessage = eqResult.Message;
                return;
            }
            AvailableEquipment = new ObservableCollection<EquipmentSelectionItem>(
                (eqResult.Data ?? new()).Select(e => new EquipmentSelectionItem(e)));

            IsError = false;
            if (SelectedStudent != null)
            {
                await UpdateStudentLoanInfoAsync(SelectedStudent.Id);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task IssueSingleItemAsync()
    {
        if (SelectedStudent == null)
        {
            IsError = true;
            StatusMessage = "Please select a student.";
            return;
        }

        var selectedItems = AvailableEquipment.Where(x => x.IsSelected).ToList();
        if (selectedItems.Count != 1)
        {
            IsError = true;
            StatusMessage = "Single-item checkout requires exactly 1 equipment item to be selected.";
            return;
        }

        IsLoading = true;
        StatusMessage = null;
        try
        {
            string dueDateStr = ExpectedReturnDate.Date.ToString("yyyy-MM-dd");
            var result = await _apiClient.CreateBorrowingAsync(
                SelectedStudent.Id,
                selectedItems[0].Equipment.Id,
                dueDateStr);

            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Checked out '{result.Data.EquipmentName}' to {result.Data.StudentName} (Due {result.Data.ExpectedReturnDate}).";
                await LoadFormDataAsync();
            }
            else
            {
                IsError = true;
                StatusMessage = result.Message;
                if (result.StatusCode == 404 || result.StatusCode == 409)
                {
                    await LoadFormDataAsync();
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task IssueMultiItemAsync()
    {
        if (SelectedStudent == null)
        {
            IsError = true;
            StatusMessage = "Please select a student.";
            return;
        }

        var selectedItems = AvailableEquipment.Where(x => x.IsSelected).ToList();
        if (selectedItems.Count < 2)
        {
            IsError = true;
            StatusMessage = "Multi-item checkout (UC-06) requires at least two distinct equipment items.";
            return;
        }

        IsLoading = true;
        StatusMessage = null;
        try
        {
            var eqIds = selectedItems.Select(x => x.Equipment.Id).ToList();
            string dueDateStr = ExpectedReturnDate.Date.ToString("yyyy-MM-dd");

            var result = await _apiClient.MultiItemCheckoutAsync(
                SelectedStudent.Id,
                eqIds,
                dueDateStr,
                simulateFault: SimulateTransactionFailure);

            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Successfully checked out {result.Data.Borrowings.Count} items to {SelectedStudent.FullName} (Due {dueDateStr}).";
                await LoadFormDataAsync();
            }
            else
            {
                IsError = true;
                StatusMessage = result.Message;
                if (result.StatusCode == 404 || result.StatusCode == 409)
                {
                    await LoadFormDataAsync();
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSelectedStudentChanged(StudentDto? value)
    {
        if (value != null)
        {
            _ = UpdateStudentLoanInfoAsync(value.Id);
        }
        else
        {
            StudentLoanInfo = string.Empty;
        }
    }

    private async Task UpdateStudentLoanInfoAsync(int studentId)
    {
        try
        {
            var historyResult = await _apiClient.GetStudentBorrowingsAsync(studentId);
            var studentResult = await _apiClient.GetStudentAsync(studentId);
            if (historyResult.Success && studentResult.Success && studentResult.Data != null)
            {
                int active = historyResult.Data?.Count(b => b.IsActive) ?? 0;
                var student = studentResult.Data;
                StudentLoanInfo = $"Status: {student.EligibilityStatus} | Active Loans: {active} of {student.MaxBorrowLimit} max allowed";
            }
        }
        catch
        {
            StudentLoanInfo = string.Empty;
        }
    }
}
