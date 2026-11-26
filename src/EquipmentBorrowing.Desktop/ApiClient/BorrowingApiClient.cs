using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace EquipmentBorrowing.Desktop.ApiClient;

// ==================== API Response DTOs ====================

public class StudentDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("studentNumber")] public string StudentNumber { get; set; } = "";
    [JsonPropertyName("fullName")] public string FullName { get; set; } = "";
    [JsonPropertyName("contact")] public string? Contact { get; set; }
    [JsonPropertyName("isEligible")] public bool IsEligible { get; set; }

    // UI binding compatibility aliases
    [JsonIgnore] public string Name => FullName;
    [JsonIgnore] public string? ContactInfo => Contact;
    [JsonIgnore] public string EligibilityStatus => IsEligible ? "Eligible" : "Restricted";
    [JsonIgnore] public int MaxBorrowLimit => 3;
}

public class EquipmentDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("equipmentCode")] public string EquipmentCode { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("isAvailable")] public bool IsAvailable { get; set; }

    // UI binding compatibility aliases
    [JsonIgnore] public string Identifier => EquipmentCode;
    [JsonIgnore] public string AvailabilityStatus => IsAvailable ? "Available" : "Borrowed";
}

public class BorrowingDto
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("studentId")] public int StudentId { get; set; }
    [JsonPropertyName("studentNumber")] public string StudentNumber { get; set; } = "";
    [JsonPropertyName("studentName")] public string StudentName { get; set; } = "";
    [JsonPropertyName("equipmentId")] public int EquipmentId { get; set; }
    [JsonPropertyName("equipmentCode")] public string EquipmentCode { get; set; } = "";
    [JsonPropertyName("equipmentName")] public string EquipmentName { get; set; } = "";
    [JsonPropertyName("borrowedDate")] public string BorrowedDate { get; set; } = "";
    [JsonPropertyName("expectedReturnDate")] public string ExpectedReturnDate { get; set; } = "";
    [JsonPropertyName("actualReturnDate")] public string? ActualReturnDate { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";

    // UI binding compatibility aliases
    [JsonIgnore] public string EquipmentIdentifier => EquipmentCode;
    [JsonIgnore] public bool IsActive => Status == "Active";
    [JsonIgnore] public string StatusText => Status;
    [JsonIgnore] public string FormattedBorrowDate => BorrowedDate;
    [JsonIgnore] public string FormattedDueDate => ExpectedReturnDate;
    [JsonIgnore] public string FormattedReturnDate => ActualReturnDate ?? "—";
}

public class ErrorDto
{
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("message")] public string Message { get; set; } = "";
}

public class MultiCheckoutResponseDto
{
    [JsonPropertyName("borrowings")] public List<BorrowingDto> Borrowings { get; set; } = new();
}

// ==================== API Result Wrapper ====================

public class ApiResult<T>
{
    public bool Success { get; }
    public T? Data { get; }
    public string Message { get; }
    public bool IsConnectionError { get; }
    public bool IsServerError { get; }
    public int? StatusCode { get; }

    private ApiResult(
        bool success,
        T? data,
        string message,
        bool isConnectionError = false,
        bool isServerError = false,
        int? statusCode = null)
    {
        Success = success;
        Data = data;
        Message = message;
        IsConnectionError = isConnectionError;
        IsServerError = isServerError;
        StatusCode = statusCode;
    }

    public static ApiResult<T> Ok(T data, string message = "") => new(true, data, message, statusCode: 200);
    public static ApiResult<T> Fail(string message, int? statusCode = null, bool isServerError = false)
        => new(false, default, message, isConnectionError: false, isServerError: isServerError, statusCode: statusCode);
    public static ApiResult<T> ConnectionFail(string message)
        => new(false, default, message, isConnectionError: true, isServerError: false, statusCode: null);
}

// ==================== HTTP API Client ====================

public class BorrowingApiClient
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public BorrowingApiClient(HttpClient httpClient)
    {
        _http = httpClient;
    }

    // === Students ===

    public async Task<ApiResult<List<StudentDto>>> GetStudentsAsync(string? search = null)
    {
        return await SendGetAsync<List<StudentDto>>(
            string.IsNullOrWhiteSpace(search)
                ? "api/v1/students"
                : $"api/v1/students?search={Uri.EscapeDataString(search)}");
    }

    public async Task<ApiResult<StudentDto>> GetStudentAsync(int id)
        => await SendGetAsync<StudentDto>($"api/v1/students/{id}");

    public async Task<ApiResult<StudentDto>> CreateStudentAsync(string studentNumber, string fullName, string? contact)
        => await SendMutationAsync<StudentDto>(HttpMethod.Post, "api/v1/students",
            new { studentNumber, fullName, contact }, isCommit: false);

    public async Task<ApiResult<StudentDto>> UpdateStudentAsync(int id, string studentNumber, string fullName, string? contact)
        => await SendMutationAsync<StudentDto>(HttpMethod.Put, $"api/v1/students/{id}",
            new { studentNumber, fullName, contact }, isCommit: false);

    public async Task<ApiResult<StudentDto>> ChangeEligibilityAsync(int id, bool isEligible)
        => await SendMutationAsync<StudentDto>(HttpMethod.Patch, $"api/v1/students/{id}/eligibility",
            new { isEligible }, isCommit: false);

    // === Equipment ===

    public async Task<ApiResult<List<EquipmentDto>>> GetEquipmentAsync(bool? available = null)
    {
        var url = available == true ? "api/v1/equipment?available=true" : "api/v1/equipment";
        return await SendGetAsync<List<EquipmentDto>>(url);
    }

    public async Task<ApiResult<EquipmentDto>> CreateEquipmentAsync(string equipmentCode, string name, string? description)
        => await SendMutationAsync<EquipmentDto>(HttpMethod.Post, "api/v1/equipment",
            new { equipmentCode, name, description }, isCommit: false);

    public async Task<ApiResult<EquipmentDto>> UpdateEquipmentAsync(int id, string equipmentCode, string name, string? description)
        => await SendMutationAsync<EquipmentDto>(HttpMethod.Put, $"api/v1/equipment/{id}",
            new { equipmentCode, name, description }, isCommit: false);

    // === Borrowings ===

    public async Task<ApiResult<BorrowingDto>> CreateBorrowingAsync(int studentId, int equipmentId, string expectedReturnDate)
        => await SendMutationAsync<BorrowingDto>(HttpMethod.Post, "api/v1/borrowings",
            new { studentId, equipmentId, expectedReturnDate }, isCommit: true);

    public async Task<ApiResult<MultiCheckoutResponseDto>> MultiItemCheckoutAsync(
        int studentId, List<int> equipmentIds, string expectedReturnDate, bool simulateFault = false)
    {
        var url = simulateFault
            ? "api/v1/checkout-requests?simulateFault=true"
            : "api/v1/checkout-requests";
        return await SendMutationAsync<MultiCheckoutResponseDto>(HttpMethod.Post, url,
            new { studentId, equipmentIds, expectedReturnDate }, isCommit: true);
    }

    public async Task<ApiResult<BorrowingDto>> ReturnBorrowingAsync(int borrowingId)
        => await SendMutationAsync<BorrowingDto>(HttpMethod.Post, $"api/v1/borrowings/{borrowingId}/return",
            new { }, isCommit: true);

    public async Task<ApiResult<List<BorrowingDto>>> GetBorrowingsAsync(
        string? search = null, string? status = null, string? sort = null, string? direction = null)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add($"search={Uri.EscapeDataString(search)}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
        if (!string.IsNullOrWhiteSpace(sort)) query.Add($"sort={Uri.EscapeDataString(sort)}");
        if (!string.IsNullOrWhiteSpace(direction)) query.Add($"direction={Uri.EscapeDataString(direction)}");
        var url = "api/v1/borrowings" + (query.Any() ? "?" + string.Join("&", query) : "");

        return await SendGetAsync<List<BorrowingDto>>(url);
    }

    public async Task<ApiResult<List<BorrowingDto>>> GetStudentBorrowingsAsync(int studentId)
        => await SendGetAsync<List<BorrowingDto>>($"api/v1/students/{studentId}/borrowings");

    public async Task<ApiResult<List<BorrowingDto>>> GetEquipmentBorrowingsAsync(int equipmentId)
        => await SendGetAsync<List<BorrowingDto>>($"api/v1/equipment/{equipmentId}/borrowings");

    // === Health Check ===

    public async Task<ApiResult<bool>> CheckHealthAsync()
    {
        var res = await SendGetAsync<List<EquipmentDto>>("api/v1/equipment");
        if (res.Success) return ApiResult<bool>.Ok(true, $"API Connected ({_http.BaseAddress})");
        if (res.IsConnectionError) return ApiResult<bool>.ConnectionFail(res.Message);
        return ApiResult<bool>.Fail(res.Message, res.StatusCode, res.IsServerError);
    }

    // === Shared HTTP Helpers (BR-18 / BR-19 Transport vs Server Error Distinction) ===

    private async Task<ApiResult<T>> SendGetAsync<T>(string url)
    {
        try
        {
            var resp = await _http.GetAsync(url);
            if (resp.IsSuccessStatusCode)
            {
                var data = await resp.Content.ReadFromJsonAsync<T>(_jsonOptions);
                return ApiResult<T>.Ok(data!);
            }

            return await HandleErrorResponseAsync<T>(resp);
        }
        catch (HttpRequestException)
        {
            return ApiResult<T>.ConnectionFail(
                $"API Unreachable (No HTTP Response): Could not connect to {_http.BaseAddress}. Verify the API process is running.");
        }
        catch (TaskCanceledException)
        {
            return ApiResult<T>.ConnectionFail(
                $"API Request Timed Out (No HTTP Response): Server at {_http.BaseAddress} did not respond.");
        }
        catch (Exception ex)
        {
            return ApiResult<T>.Fail($"Unexpected client error: {ex.Message}");
        }
    }

    private async Task<ApiResult<T>> SendMutationAsync<T>(HttpMethod method, string url, object payload, bool isCommit)
    {
        try
        {
            using var req = new HttpRequestMessage(method, url)
            {
                Content = JsonContent.Create(payload, options: _jsonOptions)
            };
            var resp = await _http.SendAsync(req);

            if (resp.IsSuccessStatusCode)
            {
                var data = await resp.Content.ReadFromJsonAsync<T>(_jsonOptions);
                return ApiResult<T>.Ok(data!);
            }

            return await HandleErrorResponseAsync<T>(resp);
        }
        catch (HttpRequestException)
        {
            string msg = isCommit
                ? "Connection lost during commit — outcome is UNKNOWN (do not automatically retry). Refreshing state is required before retrying."
                : $"API Unreachable (No HTTP Response): Could not connect to {_http.BaseAddress}.";
            return ApiResult<T>.ConnectionFail(msg);
        }
        catch (TaskCanceledException)
        {
            string msg = isCommit
                ? "Request timed out during commit — outcome is UNKNOWN. Refresh state before retrying."
                : "API Request Timed Out (No HTTP Response).";
            return ApiResult<T>.ConnectionFail(msg);
        }
        catch (Exception ex)
        {
            return ApiResult<T>.Fail($"Unexpected client error: {ex.Message}");
        }
    }

    private static async Task<ApiResult<T>> HandleErrorResponseAsync<T>(HttpResponseMessage resp)
    {
        int code = (int)resp.StatusCode;
        bool is500 = code >= 500;
        string message;

        try
        {
            var err = await resp.Content.ReadFromJsonAsync<ErrorDto>(_jsonOptions);
            message = !string.IsNullOrWhiteSpace(err?.Message)
                ? err.Message
                : $"Server returned HTTP {code} ({resp.ReasonPhrase}).";
        }
        catch
        {
            message = $"Server returned HTTP {code} ({resp.ReasonPhrase}).";
        }

        if (is500)
        {
            message = $"Server/Database Error (HTTP {code}): {message}";
        }

        return ApiResult<T>.Fail(message, statusCode: code, isServerError: is500);
    }
}
