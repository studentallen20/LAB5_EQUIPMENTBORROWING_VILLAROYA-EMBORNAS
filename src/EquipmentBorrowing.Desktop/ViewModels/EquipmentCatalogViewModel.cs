using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.ApiClient;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class EquipmentCatalogViewModel : ViewModelBase
{
    private readonly BorrowingApiClient _apiClient;

    [ObservableProperty]
    private ObservableCollection<EquipmentDto> _equipmentList = new();

    [ObservableProperty]
    private EquipmentDto? _selectedEquipment;

    [ObservableProperty]
    private bool _showAvailableOnly;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isError;

    // Register Form Fields (UC-15)
    [ObservableProperty]
    private string _newIdentifier = string.Empty;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string? _newDescription;

    // Edit Form Fields (UC-16)
    [ObservableProperty]
    private string _editIdentifier = string.Empty;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string? _editDescription;

    [ObservableProperty]
    private bool _isEditing;

    public EquipmentCatalogViewModel(BorrowingApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    [RelayCommand]
    public async Task LoadEquipmentAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.GetEquipmentAsync(ShowAvailableOnly ? true : null);
            if (result.Success && result.Data != null)
            {
                EquipmentList = new ObservableCollection<EquipmentDto>(result.Data);
                IsError = false;
                if (!EquipmentList.Any())
                {
                    StatusMessage = ShowAvailableOnly
                        ? "No equipment is currently available."
                        : "No equipment records found in catalog.";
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
    public async Task RegisterEquipmentAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.CreateEquipmentAsync(NewIdentifier, NewName, NewDescription);
            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Registered equipment '{result.Data.Name}' ({result.Data.EquipmentCode}).";
                NewIdentifier = string.Empty;
                NewName = string.Empty;
                NewDescription = null;
                await LoadEquipmentAsync();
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
        if (SelectedEquipment == null)
        {
            IsError = true;
            StatusMessage = "Please select an equipment item to edit.";
            return;
        }

        EditIdentifier = SelectedEquipment.EquipmentCode;
        EditName = SelectedEquipment.Name;
        EditDescription = SelectedEquipment.Description;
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
        if (SelectedEquipment == null) return;

        IsLoading = true;
        StatusMessage = null;
        try
        {
            var result = await _apiClient.UpdateEquipmentAsync(
                SelectedEquipment.Id,
                EditIdentifier,
                EditName,
                EditDescription);

            if (result.Success && result.Data != null)
            {
                IsError = false;
                StatusMessage = $"Updated equipment '{result.Data.Name}' ({result.Data.EquipmentCode}).";
                IsEditing = false;
                await LoadEquipmentAsync();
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

    partial void OnShowAvailableOnlyChanged(bool value)
    {
        _ = LoadEquipmentAsync();
    }
}
