using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.ApiClient;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class StudentManagementViewModel : ViewModelBase
{
    private readonly BorrowingApiClient _apiClient;

    [ObservableProperty]
    private ObservableCollection<StudentDto> _studentsList = new();

    [ObservableProperty]
    private StudentDto? _selectedStudent;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    // Register Form Fields (UC-12)
    [ObservableProperty]
    private string _newStudentNumber = string.Empty;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string? _newContactInfo;

    // Edit Form Fields (UC-13)
    [ObservableProperty]
    private string _editStudentNumber = string.Empty;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string? _editContactInfo;

    [ObservableProperty]
    private bool _isEditing;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isError;

    public StudentManagementViewModel(BorrowingApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [RelayCommand]
    public async Task LoadStudentsAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.GetStudentsAsync(SearchQuery);
            if (result.Success && result.Data != null)
            {
                StudentsList = new ObservableCollection<StudentDto>(result.Data);
                IsError = false;
                if (!StudentsList.Any())
                {
                    StatusMessage = "No student records found.";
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
    public async Task RegisterStudentAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.CreateStudentAsync(NewStudentNumber, NewName, NewContactInfo);
            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Registered student '{result.Data.FullName}' ({result.Data.StudentNumber}).";
                NewStudentNumber = string.Empty;
                NewName = string.Empty;
                NewContactInfo = null;
                await LoadStudentsAsync();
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
    public void StartEdit()
    {
        if (SelectedStudent == null)
        {
            IsError = true;
            StatusMessage = "Please select a student to edit.";
            return;
        }

        EditStudentNumber = SelectedStudent.StudentNumber;
        EditName = SelectedStudent.FullName;
        EditContactInfo = SelectedStudent.Contact;
        IsEditing = true;
        StatusMessage = null;
    }

    [RelayCommand]
    public void CancelEdit()
    {
        IsEditing = false;
        StatusMessage = null;
    }

    [RelayCommand]
    public async Task SaveEditAsync()
    {
        if (SelectedStudent == null) return;

        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.UpdateStudentAsync(
                SelectedStudent.Id,
                EditStudentNumber,
                EditName,
                EditContactInfo);

            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Updated student '{result.Data.FullName}' ({result.Data.StudentNumber}).";
                IsEditing = false;
                await LoadStudentsAsync();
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
    public async Task ToggleEligibilityAsync()
    {
        if (SelectedStudent == null)
        {
            IsError = true;
            StatusMessage = "Please select a student to toggle borrowing eligibility.";
            return;
        }

        IsLoading = true;
        StatusMessage = null;
        try
        {
            bool newStatus = !SelectedStudent.IsEligible;
            var result = await _apiClient.ChangeEligibilityAsync(SelectedStudent.Id, newStatus);
            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Student '{result.Data.FullName}' is now {result.Data.EligibilityStatus}.";
                await LoadStudentsAsync();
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
}
