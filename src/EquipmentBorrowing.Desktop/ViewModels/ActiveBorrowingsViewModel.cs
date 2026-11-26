using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.ApiClient;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class ActiveBorrowingsViewModel : ViewModelBase
{
    private readonly BorrowingApiClient _apiClient;

    [ObservableProperty]
    private ObservableCollection<BorrowingDto> _activeBorrowings = new();

    [ObservableProperty]
    private BorrowingDto? _selectedBorrowing;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isError;

    public ActiveBorrowingsViewModel(BorrowingApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [RelayCommand]
    public async Task LoadActiveBorrowingsAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.GetBorrowingsAsync(status: "Active");
            if (result.Success && result.Data != null)
            {
                ActiveBorrowings = new ObservableCollection<BorrowingDto>(result.Data);
                IsError = false;
                if (!ActiveBorrowings.Any())
                {
                    StatusMessage = "No active borrowings recorded. All equipment items are accounted for.";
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
    public async Task ReturnSelectedEquipmentAsync()
    {
        if (SelectedBorrowing == null)
        {
            IsError = true;
            StatusMessage = "Please select an active borrowing to return.";
            return;
        }

        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.ReturnBorrowingAsync(SelectedBorrowing.Id);
            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Returned '{result.Data.EquipmentName}' ({result.Data.EquipmentCode}) on {result.Data.ActualReturnDate}.";
                await LoadActiveBorrowingsAsync();
            }
            else
            {
                IsError = true;
                StatusMessage = result.Message;
                if (result.StatusCode == 404 || result.StatusCode == 409)
                {
                    await LoadActiveBorrowingsAsync();
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }
}
